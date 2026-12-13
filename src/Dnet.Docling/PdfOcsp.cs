using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.Docling;

internal sealed partial class PdfRevocation
{
    // One issuer-signed SingleResponse per offline OCSPResponse. Require
    // both issuer hashes as well as the serial and authenticate the exact TBS.
    private sealed record Response(string Serial,bool Revoked,ReadOnlyMemory<byte> Body,byte[] Signature,
        ReadOnlyMemory<byte> Name,byte[] NameHash,byte[] KeyHash,HashAlgorithmName IdHash,HashAlgorithmName Algorithm)
    {
        internal bool Matches(X509Certificate2 subject,X509Certificate2 issuer)
        {
            if (!Name.Span.SequenceEqual(issuer.SubjectName.RawData) ||
                !NameHash.AsSpan().SequenceEqual(PdfCms.Hash(IdHash,subject.IssuerName.RawData)) ||
                !KeyHash.AsSpan().SequenceEqual(PdfCms.Hash(IdHash,issuer.GetPublicKey())) ||
                issuer.Extensions.OfType<X509KeyUsageExtension>().Any(e =>
                    (e.KeyUsages & X509KeyUsageFlags.DigitalSignature) == 0)) return false;
            using var rsa = issuer.GetRSAPublicKey();
            return rsa is { KeySize: >= 2048 and <= 8192 } &&
                rsa.VerifyData(Body.Span,Signature,Algorithm,RSASignaturePadding.Pkcs1);
        }
    }

    private readonly List<Response> responses = [];

    private void ReadOcsp(byte[] bytes)
    {
        var zero = new Asn1Tag(TagClass.ContextSpecific,0,true);
        var one = new Asn1Tag(TagClass.ContextSpecific,1,true);
        var der = new AsnReader(bytes,AsnEncodingRules.DER);
        var envelope = der.ReadSequence();
        der.ThrowIfNotEmpty();
        if (!envelope.ReadEnumeratedBytes().Span.SequenceEqual(new byte[] { 0 })) return;
        var wrapper = envelope.ReadSequence(zero);
        envelope.ThrowIfNotEmpty();
        var response = wrapper.ReadSequence();
        wrapper.ThrowIfNotEmpty();
        if (response.ReadObjectIdentifier() != "1.3.6.1.5.5.7.48.1.1") return;
        var basic = new AsnReader(response.ReadOctetString(),AsnEncodingRules.DER);
        response.ThrowIfNotEmpty();
        var signed = basic.ReadSequence();
        basic.ThrowIfNotEmpty();
        var body = signed.PeekEncodedValue();
        var data = signed.ReadSequence();
        var algorithm = signed.ReadSequence();
        var hash = algorithm.ReadObjectIdentifier() switch
        {
            "1.2.840.113549.1.1.11" => HashAlgorithmName.SHA256,
            "1.2.840.113549.1.1.12" => HashAlgorithmName.SHA384,
            "1.2.840.113549.1.1.13" => HashAlgorithmName.SHA512,
            _ => default
        };
        if (hash == default) return;
        if (algorithm.HasData) algorithm.ReadNull();
        algorithm.ThrowIfNotEmpty();
        var signature = signed.ReadBitString(out int unused);
        if (unused != 0) return;
        if (signed.HasData) signed.ReadSequence(zero); // never trust a bundled responder certificate
        signed.ThrowIfNotEmpty();
        var responder = data.ReadSequence(one);
        var name = responder.ReadEncodedValue();
        responder.ThrowIfNotEmpty();
        var produced = data.ReadGeneralizedTime();
        var entries = data.ReadSequence();
        data.ThrowIfNotEmpty();
        var entry = entries.ReadSequence();
        entries.ThrowIfNotEmpty();
        var id = entry.ReadSequence();
        var digest = id.ReadSequence();
        var idHash = digest.ReadObjectIdentifier() switch
        {
            "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
            "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
            "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
            _ => default
        };
        if (idHash == default) return;
        if (digest.HasData) digest.ReadNull();
        digest.ThrowIfNotEmpty();
        var nameHash = id.ReadOctetString();
        var keyHash = id.ReadOctetString();
        var serial = id.ReadIntegerBytes().Span;
        if (serial.Length > 21 || (serial[0]&128) != 0) return;
        if (serial.Length > 1 && serial[0] == 0) serial = serial[1..];
        id.ThrowIfNotEmpty();
        bool revoked = entry.PeekTag().HasSameClassAndValue(one);
        if (revoked)
        {
            var revokedInfo = entry.ReadSequence(one);
            if (revokedInfo.ReadGeneralizedTime() > produced) return;
            if (revokedInfo.HasData) revokedInfo.ReadSequence(zero);
            revokedInfo.ThrowIfNotEmpty();
        }
        else entry.ReadNull(new Asn1Tag(TagClass.ContextSpecific,0));
        var issued = entry.ReadGeneralizedTime();
        var until = entry.ReadSequence(zero);
        var expires = until.ReadGeneralizedTime();
        until.ThrowIfNotEmpty();
        entry.ThrowIfNotEmpty();
        if (issued > produced || produced > instant || instant >= expires) return;
        responses.Add(new(Convert.ToHexString(serial),revoked,body,signature,name,nameHash,keyHash,idHash,hash));
    }
}
