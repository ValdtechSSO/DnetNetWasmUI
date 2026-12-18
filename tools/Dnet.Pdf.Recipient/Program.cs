using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dnet.Pdf;

// Local bridge for providers unavailable to WebAssembly. A file cannot choose a
// device, certificate, output path or PIN. The OS owns any device authentication.
bool review=args is ["--review-store",_,_];
if (!review && (args.Length!=4 || args[0] is not ("--store" or "--pfx")))
{
    Console.Error.WriteLine("Usage: Dnet.Pdf.Recipient (--store SHA256 | --pfx bundle.pfx) input.pdf output.pdf");
    Console.Error.WriteLine("   or: Dnet.Pdf.Recipient --review-store SHA256 input.pdf");
    return 2;
}

try
{
    if (review)
    {
        var input=Read(args[2],32*1024*1024);
        var results=WithStore(args[1],(cert,key)=>PdfDocument.ReviewRecipientSignatures(input,cert,key));
        Console.WriteLine("Integrity only. Signer trust was not evaluated.");
        foreach (var item in results) Console.WriteLine($"{item.Integrity} {item.Coverage} {item.CoveredEnd}");
        return results.Any(r=>r is { Integrity:"verified",Coverage:"whole-file" }) && results.All(r=>r.Integrity=="verified") ? 0 : 1;
    }
    if (File.Exists(args[3])) throw new IOException("Choose a new output file.");
    var bytes=Read(args[2],32*1024*1024);
    var doc=args[0]=="--store" ? WithStore(args[1],(cert,key)=>PdfDocument.OpenWithRecipientKey(bytes,cert,key)) : FromBundle(bytes,args[1]);
    string password=Secret("New PDF opening password");
    string owner=Secret("Different PDF owner password");
    var encrypted=doc.SaveEncrypted(password,owner,PdfPermissions.All);
    if (encrypted.Length>32*1024*1024) throw new InvalidDataException("Output exceeds the Lab limit.");
    using var output=new FileStream(args[3],FileMode.CreateNew,FileAccess.Write,FileShare.None);
    output.Write(encrypted);
    Console.WriteLine("Created an unrestricted password-protected AES-256 copy.");
    return 0;
}
catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException or
    System.Security.SecurityException or NotSupportedException or InvalidOperationException or ArgumentException or InvalidDataException)
{
    Console.Error.WriteLine("Recipient operation failed. Check the recipient, permissions, credentials, file size and destination.");
    return 1;
}

static byte[] Read(string path,int limit)
{
    using var input=File.OpenRead(path);
    if (input.Length<1 || input.Length>limit) throw new InvalidDataException();
    var bytes=new byte[(int)input.Length];
    input.ReadExactly(bytes);
    return bytes;
}

static T WithStore<T>(string fingerprint,Func<X509Certificate2,RSA,T> use)
{
    if (fingerprint.Length!=64 || !fingerprint.All(char.IsAsciiHexDigit)) throw new ArgumentException();
    using var store=new X509Store(StoreName.My,StoreLocation.CurrentUser);
    store.Open(OpenFlags.ReadOnly|OpenFlags.OpenExistingOnly);
    var certificates=store.Certificates;
    try
    {
        var cert=certificates.Cast<X509Certificate2>().Single(c=>string.Equals(
            c.GetCertHashString(HashAlgorithmName.SHA256),fingerprint,StringComparison.OrdinalIgnoreCase));
        using var key=cert.GetRSAPrivateKey() ?? throw new CryptographicException();
        return use(cert,key);
    }
    finally { foreach (var cert in certificates) cert.Dispose(); }
}

static PdfDocument FromBundle(byte[] bytes,string path)
{
    var bundle=Read(path,1048576);
    try { return PdfDocument.OpenWithRecipientPfx(bytes,bundle,Secret("PFX password")); }
    finally { CryptographicOperations.ZeroMemory(bundle); }
}

static string Secret(string prompt)
{
    if (Console.IsInputRedirected) throw new InvalidOperationException("Interactive console required.");
    Console.Error.Write(prompt+" > ");
    var buffer=new char[1024];
    try
    {
        int n=0;
        while (true)
        {
            var key=Console.ReadKey(intercept:true);
            if (key.Key==ConsoleKey.Enter) return new string(buffer,0,n);
            if (key.Key==ConsoleKey.Escape) throw new InvalidOperationException();
            if (key.Key==ConsoleKey.Backspace) { if (n>0) n--; continue; }
            if (char.IsControl(key.KeyChar)) continue;
            if (n==buffer.Length) throw new ArgumentException();
            buffer[n++]=key.KeyChar;
        }
    }
    finally { Array.Clear(buffer); Console.Error.WriteLine(); }
}
