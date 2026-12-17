using System.Buffers.Binary;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Standard PDF security handler, ISO 32000 §7.6. Reads only. Never persist a
// credential, expose a key, or send an encrypted stream into a text decoder.
internal sealed partial class PdfSecurity : IPdfDecryption
{
    private enum Cipher { Identity, Rc4, Aes128, Aes256 }
    private readonly Cipher strings, streams, embedded;
    private readonly bool metadata,editable;
    private readonly byte[] key;
    private readonly Aes aes = Aes.Create();

    private static NotSupportedException Unsupported() => new("Unsupported PDF encryption.");
    private static InvalidDataException Invalid() => new("Invalid encrypted PDF data.");
    private static UnauthorizedAccessException Rejected() => new("PDF password was not accepted.");

    internal PdfSecurity(Dict security,Func<ReadOnlyMemory<byte>,byte[]?> unwrap,bool editing=false)
    {
        byte[]? payload = null;
        try
        {
            editable=editing;
            if (security.Get("/Filter") is not "/Adobe.PubSec" || security.Get("/SubFilter") is not "/adbe.pkcs7.s5" ||
                security.Get("/V") is not "5" || security.Get("/StmF") is not string filter || filter == "/Identity" ||
                !Equals(filter,security.Get("/StrF")) || security.ContainsKey("/EFF") && !Equals(filter,security.Get("/EFF")) ||
                security.Get("/CF") is not Dict filters || filters.Get(filter) is not Dict spec ||
                spec.Get("/CFM") is not "/AESV3" || spec.Get("/AuthEvent") is not (null or "/DocOpen") ||
                spec.Get("/Recipients") is not List<object> { Count: > 0 and <= 256 } recipients) throw Unsupported();
            metadata = (spec.Get("/EncryptMetadata") ?? security.Get("/EncryptMetadata")) is not "false";
            strings = streams = embedded = Cipher.Aes256;
            var envelopes = new List<byte[]>();
            foreach (var value in recipients)
            {
                if (value is not string { Length: > 1 and <= 1048577 } token || token[0] != '(') throw Invalid();
                var envelope = Encoding.Latin1.GetBytes(token[1..]);
                envelopes.Add(envelope);
                payload ??= unwrap(envelope);
            }
            if (payload == null) throw new UnauthorizedAccessException("No matching PDF recipient.");
            if (payload.Length != 24) throw Invalid();
            int permissions=BinaryPrimitives.ReadInt32BigEndian(payload.AsSpan(20));
            // An unrestricted copy also requires the public-key handler's change-security permission.
            if (editing && permissions!=-1) throw new SecurityException("Full recipient permission required for editing.");
            if ((permissions & 16) == 0)
                throw new SecurityException("PDF extraction is restricted.");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(payload,0,20);
            foreach (var envelope in envelopes) hash.AppendData(envelope);
            if (!metadata) hash.AppendData([255,255,255,255]);
            key = hash.GetHashAndReset();
            aes.Key = key;
        }
        catch { aes.Dispose(); throw; }
        finally { if (payload != null) CryptographicOperations.ZeroMemory(payload); }
    }

    internal PdfSecurity(Dict security, Dict trailer, string password,bool editing=false)
    {
        try
        {
            editable=editing;
            if (security.Get("/Filter") is not "/Standard" || security.ContainsKey("/SubFilter")) throw Unsupported();
            if (!int.TryParse(security.Get("/P") as string,out int permissions)) throw Invalid();
            metadata = security.Get("/EncryptMetadata") is not "false";
            int revision = (security.Get("/V"),security.Get("/R")) switch
            {
                ("1","2") => 2, ("2","3") => 3, ("4","4") => 4, ("5","5") => 5, ("5","6") => 6,
                _ => throw Unsupported()
            };
            strings = Filter(security.Get("/StrF"));
            streams = Filter(security.Get("/StmF"));
            embedded = security.ContainsKey("/EFF") ? Filter(security.Get("/EFF")) : streams;
            if (password.Length > 4096) throw Rejected();
            bool owner;
            key = revision >= 5
                ? ModernKey(security,password,revision,permissions,out owner)
                : LegacyKey(security,trailer,password,revision,permissions,out owner);
            // An unrestricted editable copy can also be saved without encryption.
            if (!owner && Restricted(permissions))
            {
                CryptographicOperations.ZeroMemory(key);
                throw new SecurityException(editing ? "Owner permission required for editing." : "PDF extraction is restricted.");
            }

            Cipher Filter(object? name)
            {
                if (revision < 4) return Cipher.Rc4;
                if (name is null or "/Identity") return Cipher.Identity;
                if (name is not string id || security.Get("/CF") is not Dict filters ||
                    filters.Get(id) is not Dict spec || spec.Get("/AuthEvent") is not (null or "/DocOpen"))
                    throw Unsupported();
                return (revision,spec.Get("/CFM")) switch
                {
                    (4,"/AESV2") => Cipher.Aes128,
                    (4,"/V2") => Cipher.Rc4,
                    (5 or 6,"/AESV3") => Cipher.Aes256,
                    _ => throw Unsupported()
                };
            }
        }
        catch
        {
            aes.Dispose();
            throw;
        }
    }

    private bool Restricted(int permissions) => editable ? permissions!=-4 : (permissions&16)==0;

    public void Dispose()
    {
        aes.Dispose();
        CryptographicOperations.ZeroMemory(key);
    }

    private static byte[] Field(Dict security,string name,int length) =>
        security.Get(name) is string s && s.Length == length+1 && s[0] == '('
            ? Encoding.Latin1.GetBytes(s[1..]) : throw Invalid();

    // ISO 32000-2 algorithms 2.A and 2.B. The owner hash additionally binds
    // the complete user entry. The permissions block is independent of CBC.
    private byte[] ModernKey(Dict security,string password,int revision,int permissions,out bool owner)
    {
        var user = Field(security,"/U",48);
        var admin = Field(security,"/O",48);
        var raw = Encoding.UTF8.GetBytes(password);
        var pass = raw.AsSpan(0,Math.Min(127,raw.Length));
        var digest = new byte[64];
        var input = new byte[64*(pass.Length+64+48)];
        var output = new byte[input.Length];
        try
        {
            // Prefer a user credential when it grants the requested access.
            bool accepted = Match(user,default);
            owner = (!accepted || Restricted(permissions)) && Match(admin,user);
            if (!accepted && !owner) throw Rejected();
            var encrypted = Field(security,owner ? "/OE" : "/UE",32);
            var entry = owner ? admin : user;
            aes.SetKey(Hash(entry.AsSpan(40,8),owner ? user : default));
            var fileKey = aes.DecryptCbc(encrypted,new byte[16],PaddingMode.None);
            try
            {
                aes.Key = fileKey;
                var rights = aes.DecryptEcb(Field(security,"/Perms",16),PaddingMode.None);
                if (BinaryPrimitives.ReadInt32LittleEndian(rights) != permissions ||
                    BinaryPrimitives.ReadInt32LittleEndian(rights.AsSpan(4)) != -1 ||
                    rights[8] != (metadata ? 'T' : 'F') || !rights.AsSpan(9,3).SequenceEqual("adb"u8)) throw Invalid();
                return fileKey;
            }
            catch
            {
                CryptographicOperations.ZeroMemory(fileKey);
                throw;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
            CryptographicOperations.ZeroMemory(digest);
            CryptographicOperations.ZeroMemory(input);
            CryptographicOperations.ZeroMemory(output);
        }

        bool Match(byte[] entry,ReadOnlySpan<byte> extra) =>
            CryptographicOperations.FixedTimeEquals(entry.AsSpan(0,32),Hash(entry.AsSpan(32,8),extra));

        ReadOnlySpan<byte> Hash(ReadOnlySpan<byte> salt,ReadOnlySpan<byte> extra) =>
            ModernDigest(aes,raw,salt,extra,revision,digest,input,output);
    }

    // Shared with Dnet.Pdf's R6 writer. All scratch arrays belong to the caller.
    internal static ReadOnlySpan<byte> ModernDigest(Aes aes,byte[] raw,ReadOnlySpan<byte> salt,
        ReadOnlySpan<byte> extra,int revision,byte[] digest,byte[] input,byte[] output)
    {
        var secret = raw.AsSpan(0,Math.Min(127,raw.Length));
        secret.CopyTo(input);
        salt.CopyTo(input.AsSpan(secret.Length));
        extra.CopyTo(input.AsSpan(secret.Length+8));
        int length = SHA256.HashData(input.AsSpan(0,secret.Length+8+extra.Length),digest);
        if (revision == 6)
        {
            int rounds = 0, last;
            do
            {
                secret.CopyTo(input);
                digest.AsSpan(0,length).CopyTo(input.AsSpan(secret.Length));
                extra.CopyTo(input.AsSpan(secret.Length+length));
                int unit = secret.Length+length+extra.Length;
                for (int i = 1; i < 64; i *= 2) input.AsSpan(0,i*unit).CopyTo(input.AsSpan(i*unit));
                aes.SetKey(digest.AsSpan(0,16));
                int size = aes.EncryptCbc(input.AsSpan(0,64*unit),digest.AsSpan(16,16),output,PaddingMode.None);
                int sum = 0;
                for (int i = 0; i < 16; i++) sum += output[i];
                var block = output.AsSpan(0,size);
                length = (sum%3) switch
                {
                    0 => SHA256.HashData(block,digest),
                    1 => SHA384.HashData(block,digest),
                    _ => SHA512.HashData(block,digest)
                };
                last = block[^1];
                rounds++;
            } while (rounds < 64 || last > rounds-32);
        }
        return digest.AsSpan(0,32);
    }

    public object Decode(object value,int id,int generation,byte[] buffer,Func<object?,object?> resolve)
    {
        if (value is string text && text.StartsWith('(') && strings != Cipher.Identity)
        {
            var data = Encoding.Latin1.GetBytes(text[1..]);
            int size = Decrypt(data,strings,id,generation);
            return "("+Encoding.Latin1.GetString(data,0,size);
        }
        if (value is List<object> array)
        {
            for (int i = 0; i < array.Count; i++) array[i] = Decode(array[i],id,generation,buffer,resolve);
        }
        if (value is not Dict dict || dict.Get("/Type") is "/XRef") return value;
        bool signature = dict.Get("/Type") is "/Sig" or "/DocTimeStamp" || dict.ContainsKey("/ByteRange");
        foreach (var name in dict.Keys.ToArray())
            if (!signature || name != "/Contents") dict[name] = Decode(dict[name],id,generation,buffer,resolve);
        if (dict.Offset == 0 || !metadata && dict.Get("/Type") is "/Metadata") return dict;
        var filter = resolve(dict.Get("/Filter"));
        if (filter is "/Crypt" || filter is List<object> chain && chain.Contains("/Crypt")) throw Unsupported();
        var cipher = dict.Get("/Type") is "/EmbeddedFile" ? embedded : streams;
        if (!int.TryParse(resolve(dict.Get("/Length")) as string,out int length) || length < 0 || length > dict.Length)
            throw Invalid();
        dict.Length = Decrypt(buffer.AsSpan(dict.Offset,length),cipher,id,generation);
        // Keep shared indirect lengths intact when removing the AES IV and padding.
        if (editable) dict["/Length"]=dict.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return dict;
    }

    private int Decrypt(Span<byte> data,Cipher cipher,int id,int generation)
    {
        if (cipher == Cipher.Identity || data.IsEmpty) return data.Length;
        if (cipher != Cipher.Aes256)
        {
            var local = ObjectKey(key,id,generation,cipher == Cipher.Aes128);
            try
            {
                if (cipher == Cipher.Rc4) { Rc4(data,local); return data.Length; }
                aes.Key = local;
            }
            finally { CryptographicOperations.ZeroMemory(local); }
        }
        if (data.Length < 32 || data.Length%16 != 0) throw Invalid();
        var plain = aes.DecryptCbc(data[16..],data[..16],PaddingMode.PKCS7);
        plain.CopyTo(data);
        CryptographicOperations.ZeroMemory(plain);
        return plain.Length;
    }
}

internal sealed partial class PdfReader
{
    // This buffer belongs to the reader. Decrypted streams fit inside their
    // original spans, including those in incremental revisions.
    internal static DoclingDocument ReadProtected(byte[] ownedBuffer,string password)
    {
        try
        {
            return Read(ownedBuffer,unlock:(security,trailer) => new PdfSecurity(security,trailer,password));
        }
        catch (CryptographicException ex) { throw new InvalidDataException("Invalid encrypted PDF data.",ex); }
        finally { CryptographicOperations.ZeroMemory(ownedBuffer); }
    }
}
