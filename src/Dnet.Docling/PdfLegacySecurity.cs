using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Read-only compatibility with the legacy ISO 32000-1 Standard handler.
// Revisions 2–4 require the original MD5 and RC4 operations even for AESV2.
internal sealed partial class PdfSecurity
{
    private static ReadOnlySpan<byte> Padding =>
        [0x28,0xbf,0x4e,0x5e,0x4e,0x75,0x8a,0x41,0x64,0,0x4e,0x56,0xff,0xfa,1,8,
         0x2e,0x2e,0,0xb6,0xd0,0x68,0x3e,0x80,0x2f,0x0c,0xa9,0xfe,0x64,0x53,0x69,0x7a];

    // PDFDocEncoding replaces part of the Latin-1 range with typography.
    private static byte LegacyCharacter(char c)
    {
        if (c < 24 || c is >= ' ' and <= '~' or >= '\u00a1' and <= '\u00ff' and not '\u00ad') return (byte)c;
        if (c == '€') return 160;
        int index = "˘ˇˆ˙˝˛˚˜".IndexOf(c);
        if (index >= 0) return (byte)(24+index);
        index = "•†‡…—–ƒ⁄‹›−‰„“”‘’‚™ﬁﬂŁŒŠŸŽıłœšž".IndexOf(c);
        return index >= 0 ? (byte)(128+index) : throw Rejected();
    }

    private byte[] LegacyKey(Dict security,Dict trailer,string password,int revision,int permissions,out bool owner)
    {
        int bits = 40;
        if (revision > 2 && security.Get("/Length") is string length && !int.TryParse(length,out bits)) throw Invalid();
        if (bits < 40 || bits > 128 || bits%8 != 0 || revision == 4 && bits != 128) throw Unsupported();
        int n = bits/8;
        if (trailer.Get("/ID") is not List<object> { Count: > 0 } ids || ids[0] is not string token ||
            !token.StartsWith('(') || token.Length > 4097) throw Invalid();
        var id = Encoding.Latin1.GetBytes(token[1..]);
        var user = Field(security,"/U",32);
        var admin = Field(security,"/O",32);
        Span<byte> padded = stackalloc byte[32];
        Span<byte> digest = stackalloc byte[16];
        try
        {
            int used = Math.Min(password.Length,32);
            for (int i = 0; i < used; i++) padded[i] = LegacyCharacter(password[i]);
            Padding[..(32-used)].CopyTo(padded[used..]);
            byte[]? candidate = Validate(padded);
            owner = false;
            if (candidate == null || Restricted(permissions))
            {
                MD5.HashData(padded,digest);
                if (revision >= 3)
                    for (int j = 0; j < 50; j++) MD5.HashData(digest,digest);
                var decoded = admin.ToArray();
                try
                {
                    for (int j = revision == 2 ? 0 : 19; j >= 0; j--) Rc4(decoded,digest[..n],j);
                    var result = Validate(decoded);
                    if (result != null)
                    {
                        owner = true;
                        if (candidate != null) CryptographicOperations.ZeroMemory(candidate);
                        candidate = result;
                    }
                }
                finally { CryptographicOperations.ZeroMemory(decoded); }
            }
            return candidate ?? throw Rejected();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(padded);
            CryptographicOperations.ZeroMemory(digest);
        }

        byte[]? Validate(ReadOnlySpan<byte> credential)
        {
            bool clear = revision == 4 && !metadata;
            var bytes = new byte[68+id.Length+(clear ? 4 : 0)];
            credential.CopyTo(bytes);
            admin.CopyTo(bytes,32);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(64),permissions);
            id.CopyTo(bytes,68);
            if (clear) bytes.AsSpan(68+id.Length).Fill(255);
            Span<byte> hash = stackalloc byte[16];
            MD5.HashData(bytes,hash);
            CryptographicOperations.ZeroMemory(bytes);
            try
            {
                Span<byte> check = stackalloc byte[32];
                if (revision == 2)
                {
                    Padding.CopyTo(check);
                    Rc4(check,hash[..n]);
                }
                else
                {
                    for (int i = 0; i < 50; i++) MD5.HashData(hash[..n],hash);
                    Padding.CopyTo(bytes);
                    id.CopyTo(bytes,32);
                    check = check[..16];
                    MD5.HashData(bytes.AsSpan(0,32+id.Length),check);
                    for (int i = 0; i < 20; i++) Rc4(check,hash[..n],i);
                }
                return CryptographicOperations.FixedTimeEquals(check,user.AsSpan(0,check.Length)) ? hash[..n].ToArray() : null;
            }
            finally { CryptographicOperations.ZeroMemory(hash); }
        }
    }

    private static byte[] ObjectKey(byte[] key,int id,int generation,bool aes)
    {
        Span<byte> source = stackalloc byte[25];
        key.CopyTo(source);
        int i = key.Length;
        source[i++] = (byte)id;
        source[i++] = (byte)(id>>8);
        source[i++] = (byte)(id>>16);
        source[i++] = (byte)generation;
        source[i++] = (byte)(generation>>8);
        if (aes) { "sAlT"u8.CopyTo(source[i..]); i += 4; }
        MD5.HashData(source[..i],source);
        var result = source[..Math.Min(key.Length+5,16)].ToArray();
        CryptographicOperations.ZeroMemory(source);
        return result;
    }

    private static void Rc4(Span<byte> data,ReadOnlySpan<byte> key,int round = 0)
    {
        Span<byte> order = stackalloc byte[256];
        for (int i = 0; i < 256; i++) order[i] = (byte)i;
        int j = 0;
        for (int i = 0; i < 256; i++)
        {
            j = (j+order[i]+(round^key[i%key.Length]))&255;
            (order[i],order[j]) = (order[j],order[i]);
        }
        j = 0;
        for (int p = 0; p < data.Length; p++)
        {
            int i = (p+1)&255;
            j = (j+order[i])&255;
            (order[i],order[j]) = (order[j],order[i]);
            data[p] ^= order[(order[i]+order[j])&255];
        }
        CryptographicOperations.ZeroMemory(order);
    }
}
