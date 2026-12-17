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
    {
        ArgumentNullException.ThrowIfNull(recipients);
        if (recipients.Count is <1 or >32) throw new ArgumentOutOfRangeException(nameof(recipients));
        using var protection=new Protection();
        protection.Recipients(recipients,PermissionWord(permissions),permissions==PdfPermissions.All);
        using var output=new MemoryStream();
        Write(output,PdfSaveMode.Full,protection);
        return output.ToArray();
    }

    private sealed partial class Protection
    {
        internal void Recipients(IReadOnlyList<X509Certificate2> certificates,int permissions,bool owner)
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
                    byte[] envelope=Envelope(cert,rsa,payload);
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

        // DER ContentInfo -> EnvelopedData -> KeyTransRecipientInfo and EncryptedContentInfo.
        private static byte[] Envelope(X509Certificate2 certificate,RSA rsa,ReadOnlySpan<byte> payload)
        {
            using var content=Aes.Create();
            content.KeySize=256;
            byte[] transport=content.Key;
            byte[] wrapped;
            try { wrapped=rsa.Encrypt(transport,RSAEncryptionPadding.OaepSHA256); }
            finally { CryptographicOperations.ZeroMemory(transport); }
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
                writer.WriteObjectIdentifier("1.2.840.113549.1.7.3");
                using var explicitValue=writer.PushSequence(zero);
                using var envelope=writer.PushSequence();
                writer.WriteInteger(0);
                using (writer.PushSetOf())
                using (writer.PushSequence())
                {
                    writer.WriteInteger(0);
                    using (writer.PushSequence())
                    {
                        writer.WriteEncodedValue(certificate.IssuerName.RawData);
                        writer.WriteIntegerUnsigned(certificate.SerialNumberBytes.Span);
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
