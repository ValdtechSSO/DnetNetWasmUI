using System.Buffers.Binary;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.Pdf;

/// <summary>Advisory user permissions. Assistive access is always allowed.</summary>
[Flags]
public enum PdfPermissions
{
    /// <summary>View only.</summary>
    View=0,
    /// <summary>Low resolution printing.</summary>
    Print=4,
    /// <summary>Modify page content.</summary>
    Modify=8,
    /// <summary>Extract text and graphics.</summary>
    Copy=16,
    /// <summary>Comment and fill forms.</summary>
    Annotate=32,
    /// <summary>Fill existing form fields.</summary>
    Fill=256,
    /// <summary>Assemble pages.</summary>
    Assemble=1024,
    /// <summary>Print at full resolution.</summary>
    PrintHighQuality=2048|Print,
    /// <summary>All operations.</summary>
    All=PrintHighQuality|Modify|Copy|Annotate|Fill|Assemble
}

public sealed partial class PdfDocument
{
    private static int PermissionWord(PdfPermissions permissions)
    {
        if ((permissions & ~PdfPermissions.All)!=0 || ((int)permissions & 2052)==2048)
            throw new ArgumentOutOfRangeException(nameof(permissions));
        return unchecked((int)0xfffff2c0) | (int)permissions;
    }

    /// <summary>Opens an unsigned Adobe.PubSec s5 AES-256 document as an unencrypted editable copy.
    /// Requires unrestricted recipient permissions. Supply a trusted local CMS provider that returns
    /// null for unrelated envelopes or a fresh 24-byte decrypted payload. The payload is cleared after use.
    /// Never authorize key access based on information from the PDF itself.</summary>
    public static PdfDocument OpenForRecipient(ReadOnlySpan<byte> pdf,Func<ReadOnlyMemory<byte>,byte[]?> unwrap)
    {
        ArgumentNullException.ThrowIfNull(unwrap);
        return OpenProtected(pdf,(parameters,_)=>new Dnet.Docling.PdfSecurity(parameters,unwrap,editing:true));
    }

    /// <summary>Writes an Adobe.PubSec s5 PDF with AES-256 and one RSA-OAEP SHA-256 CMS envelope per recipient.
    /// The caller authenticates the recipient certificates before use. Requires platform crypto.
    /// Restricted recipients cannot change encryption in a compliant viewer. No private key is requested.</summary>
    public byte[] SaveForCertificates(IReadOnlyList<X509Certificate2> recipients,PdfPermissions permissions=PdfPermissions.All)
        => SaveForCertificates(recipients,permissions,false);

    /// <summary>Optionally addresses the recipient by its certificate Subject Key Identifier extension.</summary>
    public byte[] SaveForCertificates(IReadOnlyList<X509Certificate2> recipients,PdfPermissions permissions,bool useKeyIdentifier)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        if (recipients.Count is <1 or >32) throw new ArgumentOutOfRangeException(nameof(recipients));
        using var protection=new Protection();
        protection.Recipients(recipients,PermissionWord(permissions),permissions==PdfPermissions.All,useKeyIdentifier);
        using var output=new MemoryStream();
        Write(output,PdfSaveMode.Full,protection);
        return output.ToArray();
    }

    internal static PdfDocument? OpenInteractive(byte[] pdf)
    {
        try { return Open(pdf); }
        catch (Dnet.Docling.PdfRecipientRequiredException) { return null; }
    }

    internal byte[] ProtectRecipients(byte[] bundle,PdfPermissions permissions)
    {
        if (bundle.Length is 0 or >4194304) throw Invalid();
        var input=new AsnReader(bundle,AsnEncodingRules.DER);
        var certificates=new List<X509Certificate2>();
        var ids=new HashSet<string>();
        try
        {
            while (input.HasData)
            {
                var der=input.ReadEncodedValue();
                if (der.Length>131072 || certificates.Count==32) throw Invalid();
                var cert=X509CertificateLoader.LoadCertificate(der.Span);
                certificates.Add(cert);
                if (!ids.Add(Convert.ToHexString(cert.IssuerName.RawData)+"."+cert.SerialNumber)) throw Invalid();
            }
            return SaveForCertificates(certificates,permissions);
        }
        finally { foreach (var cert in certificates) cert.Dispose(); }
    }

    internal static byte[] UnlockRecipient(byte[] pdf,byte[] der,byte[] pkcs8)
    {
        try
        {
            if (der.Length is 0 or >131072 || pkcs8.Length is 0 or >32768) throw Invalid();
            var input=new AsnReader(der,AsnEncodingRules.DER);
            using var cert=X509CertificateLoader.LoadCertificate(input.ReadEncodedValue().Span);
            input.ThrowIfNotEmpty();
            using var rsa=RSA.Create();
            rsa.ImportPkcs8PrivateKey(pkcs8,out int read);
            if (read!=pkcs8.Length) throw Invalid();
            return OpenWithRecipientKey(pdf,cert,rsa).Save();
        }
        finally { CryptographicOperations.ZeroMemory(pkcs8); }
    }

    /// <summary>Opens an unrestricted Adobe.PubSec s5 copy with a caller-selected RSA key,
    /// including a non-exportable provider key. Requires RSA-OAEP SHA-256 support.
    /// The caller owns both objects and authorizes any hardware or PIN interaction.</summary>
    public static PdfDocument OpenWithRecipientKey(ReadOnlySpan<byte> pdf,X509Certificate2 certificate,RSA privateKey)
    {
        return OpenForRecipient(pdf,RecipientProvider(certificate,privateKey));
    }

    private static Func<ReadOnlyMemory<byte>,byte[]?> RecipientProvider(X509Certificate2 certificate,RSA privateKey)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(privateKey);
        if (privateKey.KeySize is <2048 or >8192 ||
            !privateKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(certificate.PublicKey.ExportSubjectPublicKeyInfo()))
            throw new CryptographicException("Expected the RSA key for the selected recipient.");
        int remaining=32;
        return envelope=>
        {
            if (--remaining<0) throw Invalid();
            return Protection.Unwrap(certificate,privateKey,envelope);
        };
    }

    /// <summary>Writes an encrypted copy and signs the ciphertext with a detached CMS supplied by the host.
    /// Requires an unsigned document. Check the returned signature and the identity of each recipient independently.</summary>
    public byte[] SignForCertificates(IReadOnlyList<X509Certificate2> recipients,PdfCmsSigner signer,
        PdfPermissions permissions=PdfPermissions.All,bool useKeyIdentifier=false,int capacity=16384)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        ArgumentNullException.ThrowIfNull(signer);
        if (recipients.Count is <1 or >32) throw new ArgumentOutOfRangeException(nameof(recipients));
        var copy=Open(Save());
        using var protection=new Protection();
        protection.Recipients(recipients,PermissionWord(permissions),permissions==PdfPermissions.All,useKeyIdentifier);
        var bytes=copy.PrepareSignature("approval",capacity,false,false,null,null,null,out var slot,protection);
        slot.Complete(bytes,signer);
        return bytes;
    }

    /// <summary>Reviews detached signatures over original ciphertext without saving a decrypted document.
    /// Requires extraction permission. Without explicit trust roots only integrity and coverage are checked.</summary>
    public static IReadOnlyList<PdfSignatureReview> ReviewRecipientSignatures(ReadOnlySpan<byte> pdf,
        X509Certificate2 certificate,RSA privateKey,IReadOnlyList<byte[]>? trustedRoots=null,
        IReadOnlyList<byte[]>? evidence=null,DateTimeOffset? verificationTime=null)
    {
        if (pdf.Length>MaxBytes || !pdf.StartsWith("%PDF-"u8)) throw Invalid();
        var unwrap=RecipientProvider(certificate,privateKey);
        using var trust=trustedRoots==null ? null : new Dnet.Docling.PdfTrust(trustedRoots,
            verificationTime ?? DateTimeOffset.UtcNow,evidence ?? []);
        var ciphertext=new Dnet.Docling.PdfInput(pdf.ToArray());
        var buffer=pdf.ToArray();
        try
        {
            bool encrypted=false;
            var model=Dnet.Docling.PdfReader.Read(new Dnet.Docling.PdfInput(buffer),unlock:(parameters,_)=>
            {
                encrypted=true;
                return new Dnet.Docling.PdfSecurity(parameters,unwrap);
            },checkChain:trust==null ? null : trust.Check,addEvidence:trust==null ? null : trust.AddEvidence,
                allowBlank:true,signatureInput:ciphertext);
            if (!encrypted) throw Invalid();
            return SignatureResults(model.Metadata);
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    /// <summary>Opens an unrestricted recipient copy using a single-key, password-protected
    /// PKCS#12 bundle. The caller retains ownership of the input and password.</summary>
    public static PdfDocument OpenWithRecipientPfx(ReadOnlySpan<byte> pdf,ReadOnlySpan<byte> pfx,ReadOnlySpan<char> password)
    {
        if (pfx.Length is 0 or >1048576 || password.Length is 0 or >1024) throw Invalid();
        var limits=new Pkcs12LoaderLimits
        {
            MaxKeys=1, MaxCertificates=16, MacIterationLimit=600000,
            IndividualKdfIterationLimit=600000, TotalKdfIterationLimit=1200000
        };
        var storage=OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
        using var cert=X509CertificateLoader.LoadPkcs12(pfx,password,storage,limits);
        using var rsa=cert.GetRSAPrivateKey() ?? throw Invalid();
        return OpenWithRecipientKey(pdf,cert,rsa);
    }

    private sealed partial class Protection
    {
        internal void Recipients(IReadOnlyList<X509Certificate2> certificates,int permissions,bool owner,bool useKeyIdentifier=false)
        {
            Span<byte> payload=stackalloc byte[24];
            RandomNumberGenerator.Fill(payload[..20]);
            BinaryPrimitives.WriteInt32BigEndian(payload[20..],permissions | (owner ? 3 : 1));
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(payload[..20]);
            var recipients=new List<object>();
            try
            {
                var now=DateTime.UtcNow;
                foreach (var cert in certificates)
                {
                    using var rsa=cert.GetRSAPublicKey();
                    if (rsa==null || rsa.KeySize is <2048 or >8192 || cert.NotBefore.ToUniversalTime()>now ||
                        cert.NotAfter.ToUniversalTime()<now ||
                        cert.Extensions.OfType<X509KeyUsageExtension>().Any(u=>(u.KeyUsages & X509KeyUsageFlags.KeyEncipherment)==0))
                        throw new CryptographicException("Expected a current RSA key encipherment certificate.");
                    byte[] envelope=Envelope(cert,rsa,payload,useKeyIdentifier);
                    recipients.Add(Binary(envelope));
                    hash.AppendData(envelope);
                }
                hash.GetHashAndReset(key);
                aes.SetKey(key);
            }
            finally { CryptographicOperations.ZeroMemory(payload); }
            const string filter="/DefaultCryptFilter";
            Parameters.Clear();
            Parameters["/Filter"]="/Adobe.PubSec";
            Parameters["/SubFilter"]="/adbe.pkcs7.s5";
            Parameters["/V"]="5";
            Parameters["/Length"]="256";
            Parameters["/StrF"]=Parameters["/StmF"]=filter;
            Parameters["/CF"]=new Dict { [filter]=new Dict { ["/CFM"]="/AESV3",["/Length"]="256",
                ["/AuthEvent"]="/DocOpen",["/Recipients"]=recipients,["/EncryptMetadata"]="true" } };
        }

        private static byte[] OaepAlgorithm()
        {
            var writer=new AsnWriter(AsnEncodingRules.DER);
            var zero=new Asn1Tag(TagClass.ContextSpecific,0,true);
            var one=new Asn1Tag(TagClass.ContextSpecific,1,true);
            void Digest()
            {
                using var algorithm=writer.PushSequence();
                writer.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1");
                writer.WriteNull();
            }
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.2.840.113549.1.1.7");
                using var parameters=writer.PushSequence();
                using (writer.PushSequence(zero)) Digest();
                using (writer.PushSequence(one))
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.2.840.113549.1.1.8");
                    Digest();
                }
            }
            return writer.Encode();
        }

        // Accept only the explicit OAEP-SHA256/MGF1-SHA256 and AES-256-CBC
        // profile emitted below. Match the recipient before using the private key.
        internal static byte[]? Unwrap(X509Certificate2 cert,RSA rsa,ReadOnlyMemory<byte> der)
        {
            var zero=new Asn1Tag(TagClass.ContextSpecific,0,true);
            var input=new AsnReader(der,AsnEncodingRules.DER);
            var outer=input.ReadSequence();
            input.ThrowIfNotEmpty();
            if (outer.ReadObjectIdentifier()!="1.2.840.113549.1.7.3") throw Invalid();
            var explicitValue=outer.ReadSequence(zero);
            outer.ThrowIfNotEmpty();
            var envelope=explicitValue.ReadSequence();
            explicitValue.ThrowIfNotEmpty();
            if (!envelope.TryReadInt32(out int version) || version is not (0 or 2)) throw Invalid();
            var recipients=envelope.ReadSetOf();
            var recipient=recipients.ReadSequence();
            recipients.ThrowIfNotEmpty();
            if (recipient.ReadInteger()!=version) throw Invalid();
            if (version==2)
            {
                var ski=recipient.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific,0));
                if (KeyId(cert) is not byte[] expected || !ski.AsSpan().SequenceEqual(expected)) return null;
            }
            else
            {
                var id=recipient.ReadSequence();
                if (!id.ReadEncodedValue().Span.SequenceEqual(cert.IssuerName.RawData) ||
                    !id.ReadIntegerBytes().Span.SequenceEqual(cert.SerialNumberBytes.Span)) return null;
                id.ThrowIfNotEmpty();
            }
            if (!recipient.ReadEncodedValue().Span.SequenceEqual(OaepAlgorithm())) throw Invalid();
            var wrapped=recipient.ReadOctetString();
            recipient.ThrowIfNotEmpty();
            var content=envelope.ReadSequence();
            envelope.ThrowIfNotEmpty();
            if (content.ReadObjectIdentifier()!="1.2.840.113549.1.7.1") throw Invalid();
            var cipher=content.ReadSequence();
            if (cipher.ReadObjectIdentifier()!="2.16.840.1.101.3.4.1.42") throw Invalid();
            var iv=cipher.ReadOctetString();
            cipher.ThrowIfNotEmpty();
            var encrypted=content.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific,0));
            content.ThrowIfNotEmpty();
            if (iv.Length!=16 || encrypted.Length!=32 || wrapped.Length!=rsa.KeySize/8) throw Invalid();
            var key=rsa.Decrypt(wrapped,RSAEncryptionPadding.OaepSHA256);
            try
            {
                if (key.Length!=32) throw Invalid();
                using var aes=Aes.Create();
                aes.SetKey(key);
                return aes.DecryptCbc(encrypted,iv);
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }

        private static byte[]? KeyId(X509Certificate2 certificate) =>
            certificate.Extensions.OfType<X509SubjectKeyIdentifierExtension>().SingleOrDefault()?.SubjectKeyIdentifier
                is {Length:>0 and <=128} value ? Convert.FromHexString(value) : null;

        // DER ContentInfo -> EnvelopedData -> KeyTransRecipientInfo and EncryptedContentInfo.
        private static byte[] Envelope(X509Certificate2 certificate,RSA rsa,ReadOnlySpan<byte> payload,bool useKeyIdentifier)
        {
            using var content=Aes.Create();
            content.KeySize=256;
            byte[] transport=content.Key;
            byte[] wrapped;
            try { wrapped=rsa.Encrypt(transport,RSAEncryptionPadding.OaepSHA256); }
            finally { CryptographicOperations.ZeroMemory(transport); }
            var writer=new AsnWriter(AsnEncodingRules.DER);
            var zero=new Asn1Tag(TagClass.ContextSpecific,0,true);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.2.840.113549.1.7.3");
                using var explicitValue=writer.PushSequence(zero);
                using var envelope=writer.PushSequence();
                int version=useKeyIdentifier ? 2 : 0;
                writer.WriteInteger(version);
                using (writer.PushSetOf())
                using (writer.PushSequence())
                {
                    writer.WriteInteger(version);
                    if (useKeyIdentifier)
                        writer.WriteOctetString(KeyId(certificate) ?? throw new CryptographicException("Missing recipient key identifier."),
                            new Asn1Tag(TagClass.ContextSpecific,0));
                    else using (writer.PushSequence())
                    {
                        writer.WriteEncodedValue(certificate.IssuerName.RawData);
                        writer.WriteIntegerUnsigned(certificate.SerialNumberBytes.Span);
                    }
                    writer.WriteEncodedValue(OaepAlgorithm());
                    writer.WriteOctetString(wrapped);
                }
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.2.840.113549.1.7.1");
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("2.16.840.1.101.3.4.1.42");
                        writer.WriteOctetString(content.IV);
                    }
                    writer.WriteOctetString(content.EncryptCbc(payload,content.IV),new Asn1Tag(TagClass.ContextSpecific,0));
                }
            }
            return writer.Encode();
        }
    }
}
