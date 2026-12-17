using System.Security.Cryptography;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Opens an unsigned Standard-handler PDF (R2–R6) using platform cryptography.
    /// Requires the owner password or unrestricted user permissions. Returns a new unencrypted
    /// base revision. Use SaveEncrypted to protect the result, including after any edits.</summary>
    public static PdfDocument OpenEncrypted(ReadOnlySpan<byte> pdf,string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        return OpenProtected(pdf,(parameters,trailer)=>new Dnet.Docling.PdfSecurity(parameters,trailer,password,editing:true));
    }

    private static PdfDocument OpenProtected(ReadOnlySpan<byte> pdf,Func<Dict,Dict,Dnet.Docling.IPdfDecryption> unlock)
    {
        if (pdf.Length>MaxBytes || !pdf.StartsWith("%PDF-"u8)) throw Invalid();
        var buffer=pdf.ToArray();
        try
        {
            var unlocked=new PdfDocument(buffer,unlock);
            // Never append cleartext changes to a ciphertext prefix, or retain an old encryption dictionary.
            return new PdfDocument(unlocked.Save());
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    /// <summary>Writes a PDF 2.0 full copy with the AES-256 standard handler (R6). Requires platform crypto.
    /// Both passwords must be distinct printable ASCII strings of 1–127 characters. All user operations are allowed.</summary>
    public byte[] SaveEncrypted(string password,string ownerPassword) =>
        SaveEncrypted(password,ownerPassword,PdfPermissions.All);

    /// <summary>Writes AES-256 R6 output with viewer permissions for the user password.
    /// Restrictions rely on the reader. The owner password always has full control.</summary>
    public byte[] SaveEncrypted(string password,string ownerPassword,PdfPermissions permissions)
    {
        static void Validate(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length>127 || value.Any(c=>c is < ' ' or > '~'))
                throw new ArgumentException("Expected 1–127 printable ASCII characters.");
        }
        Validate(password);
        Validate(ownerPassword);
        if (password == ownerPassword) throw new ArgumentException("Use separate owner and user passwords.");
        using var protection = new Protection();
        protection.Initialize(password,ownerPassword,PermissionWord(permissions));
        using var output = new MemoryStream();
        Write(output,PdfSaveMode.Full,protection);
        return output.ToArray();
    }

    private sealed partial class Protection : IProtection,IDisposable
    {
        private readonly Aes aes = Aes.Create();
        private readonly byte[] key = RandomNumberGenerator.GetBytes(32);
        public string Identifier { get; } = Binary(RandomNumberGenerator.GetBytes(16));
        public Dict Parameters { get; } = new()
        {
            ["/Filter"]="/Standard", ["/V"]="5", ["/Length"]="256", ["/R"]="6", ["/P"]="-4",
            ["/StrF"]="/StdCF", ["/StmF"]="/StdCF",
            ["/CF"]=new Dict { ["/StdCF"]=new Dict { ["/CFM"]="/AESV3", ["/Length"]="32", ["/AuthEvent"]="/DocOpen" } }
        };

        private static string Binary(byte[] value) => "("+Encoding.Latin1.GetString(value);

        public void Initialize(string user,string owner,int permissions)
        {
            byte[] binding = Credential("/U",user,[]);
            Credential("/O",owner,binding);
            aes.SetKey(key);
            var rights = RandomNumberGenerator.GetBytes(16);
            rights.AsSpan(0,8).Fill(255);
            Parameters["/P"]=I(permissions);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(rights,permissions);
            "Tadb"u8.CopyTo(rights.AsSpan(8));
            Parameters["/Perms"] = Binary(aes.EncryptEcb(rights,PaddingMode.None));
        }

        private byte[] Credential(string name,string password,byte[] binding)
        {
            byte[] raw = Encoding.ASCII.GetBytes(password);
            var entry = RandomNumberGenerator.GetBytes(48);
            var input = new byte[64*(raw.Length+64+48)];
            var output = new byte[input.Length];
            var digest = new byte[64];
            try
            {
                Dnet.Docling.PdfSecurity.ModernDigest(aes,raw,entry.AsSpan(32,8),binding,6,digest,input,output).CopyTo(entry);
                aes.SetKey(Dnet.Docling.PdfSecurity.ModernDigest(aes,raw,entry.AsSpan(40,8),binding,6,digest,input,output));
                Parameters[name] = Binary(entry);
                Parameters[name+"E"] = Binary(aes.EncryptCbc(key,new byte[16],PaddingMode.None));
                return entry;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
                CryptographicOperations.ZeroMemory(input);
                CryptographicOperations.ZeroMemory(output);
                CryptographicOperations.ZeroMemory(digest);
            }
        }

        public byte[] Encrypt(ReadOnlySpan<byte> plain)
        {
            var bytes = new byte[16+aes.GetCiphertextLengthCbc(plain.Length)];
            RandomNumberGenerator.Fill(bytes.AsSpan(0,16));
            aes.EncryptCbc(plain,bytes.AsSpan(0,16),bytes.AsSpan(16));
            return bytes;
        }

        public void Dispose()
        {
            CryptographicOperations.ZeroMemory(key);
            aes.Dispose();
        }
    }
}
