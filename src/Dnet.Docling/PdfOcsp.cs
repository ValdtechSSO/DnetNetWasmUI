using System.Formats.Asn1;
using System.Security.Cryptography;

namespace Dnet.Docling;

internal sealed partial class PdfRevocation
{
    // A batch shares one authenticated ResponseData object. Require
    // both issuer hashes as well as the serial and authenticate the exact TBS.
    private sealed record Response(string Serial,bool Revoked,ReadOnlyMemory<byte> Body,byte[] Signature,
        ReadOnlyMemory<byte> Responder,bool ByKey,byte[] NameHash,byte[] KeyHash,HashAlgorithmName IdHash,PdfCms.RsaScheme Algorithm,DateTimeOffset Issued)
    {
        internal bool Matches(IssuerKey issuer) =>
            // RFC 6960 uses SHA-1 only as a responder identifier here.
            issuer.Sign && Responder.Span.SequenceEqual(ByKey ? SHA1.HashData(issuer.Key) : issuer.Name) &&
            NameHash.AsSpan().SequenceEqual(PdfCms.Hash(IdHash,issuer.Name)) &&
            KeyHash.AsSpan().SequenceEqual(PdfCms.Hash(IdHash,issuer.Key)) &&
            issuer.Verify(Body,Signature,Algorithm);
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
        var hash = PdfCms.SignatureAlgorithm(signed);
        var signature = signed.ReadBitString(out int unused);
        if (unused != 0) return;
        if (signed.HasData) signed.ReadSequence(zero); // never trust a bundled responder certificate
        signed.ThrowIfNotEmpty();
        var two = new Asn1Tag(TagClass.ContextSpecific,2,true);
        bool byKey = data.PeekTag().HasSameClassAndValue(two);
        var responder = data.ReadSequence(byKey ? two : one);
        ReadOnlyMemory<byte> name = byKey ? responder.ReadOctetString() : responder.ReadEncodedValue();
        responder.ThrowIfNotEmpty();
        var produced = data.ReadGeneralizedTime();
        var entries = data.ReadSequence();
        data.ThrowIfNotEmpty();
        if (produced > instant || !entries.HasData) return;
        // Parse the entire envelope before publishing even one status.
        var batch = new List<Response>();
        int remaining = 128;
        while (entries.HasData)
        {
            if (--remaining < 0 || !ReadEntry(entries.ReadSequence())) return;
        }
        responses.AddRange(batch);

        bool ReadEntry(AsnReader entry)
        {
            var id = entry.ReadSequence();
            var digest = id.ReadSequence();
            var idHash = digest.ReadObjectIdentifier() switch
            {
                "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
                "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
                "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
                _ => default
            };
            if (idHash == default) return false;
            if (digest.HasData) digest.ReadNull();
            digest.ThrowIfNotEmpty();
            var nameHash = id.ReadOctetString();
            var keyHash = id.ReadOctetString();
            var serial = id.ReadIntegerBytes().Span;
            if (serial.Length > 21 || (serial[0]&128) != 0) return false;
            if (serial.Length > 1 && serial[0] == 0) serial = serial[1..];
            id.ThrowIfNotEmpty();
            bool revoked = entry.PeekTag().HasSameClassAndValue(one);
            if (revoked)
            {
                var revokedInfo = entry.ReadSequence(one);
                if (revokedInfo.ReadGeneralizedTime() > produced) return false;
                if (revokedInfo.HasData) revokedInfo.ReadSequence(zero);
                revokedInfo.ThrowIfNotEmpty();
            }
            else entry.ReadNull(new Asn1Tag(TagClass.ContextSpecific,0));
            var issued = entry.ReadGeneralizedTime();
            var until = entry.ReadSequence(zero);
            var expires = until.ReadGeneralizedTime();
            until.ThrowIfNotEmpty();
            entry.ThrowIfNotEmpty();
            if (issued > produced || expires <= issued) return false;
            if (instant < expires)
                batch.Add(new(Convert.ToHexString(serial),revoked,body,signature,name,byKey,nameHash,keyHash,idHash,hash,issued));
            return true;
        }
    }
}
