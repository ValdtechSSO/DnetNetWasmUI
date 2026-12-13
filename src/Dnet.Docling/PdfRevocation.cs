using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.Docling;

// Direct, complete RFC 5280 CRLs. An unsupported list provides no evidence.
// Only the exact issuer key from an already built path may vouch for a list.
internal sealed partial class PdfRevocation
{
    private sealed record ListData(ReadOnlyMemory<byte> Issuer,ReadOnlyMemory<byte> Body,HashAlgorithmName Algorithm,
        byte[] Signature,HashSet<string> Revoked,DateTimeOffset Issued)
    {
        private readonly Dictionary<string,bool> verified = [];

        internal bool SignedBy(IssuerKey issuer)
        {
            if (!issuer.Crl || !Issuer.Span.SequenceEqual(issuer.Name)) return false;
            if (verified.TryGetValue(issuer.Id,out bool valid)) return valid;
            return verified[issuer.Id] = issuer.Verify(Body,Signature,Algorithm);
        }
    }

    private readonly List<ListData> lists = [];

    private readonly DateTimeOffset instant;
    private readonly TimeSpan? maxAge;

    internal PdfRevocation(IReadOnlyList<byte[]> revocationLists,DateTimeOffset time,TimeSpan? maxAge = null)
    {
        this.maxAge = maxAge;
        instant = time;
        if (revocationLists.Count > 32) throw new ArgumentOutOfRangeException(nameof(revocationLists));
        int budget = 8*1024*1024;
        foreach (var list in revocationLists)
        {
            if (list == null || (budget -= list.Length) < 0)
                throw new ArgumentException("Invalid CRL input.",nameof(revocationLists));
            Add(list);
        }
    }

    internal void Add(ReadOnlyMemory<byte> data)
    {
        try
        {
            var bytes = data.ToArray();
            var reader = new AsnReader(bytes,AsnEncodingRules.DER).ReadSequence();
            if (reader.PeekTag().HasSameClassAndValue(Asn1Tag.Enumerated)) ReadOcsp(bytes);
            else if (Read(bytes,instant) is { } parsed) lists.Add(parsed);
        }
        catch (AsnContentException) { }
    }

    internal sealed record IssuerKey(string Id,byte[] Name,byte[] Key,bool Crl,bool Sign,
        Func<ReadOnlyMemory<byte>,byte[],HashAlgorithmName,bool> Verify);

    internal string Check(X509Chain chain)
    {
        bool complete = true;
        for (int i = 0; i+1 < chain.ChainElements.Count; i++)
        {
            var subject = chain.ChainElements[i].Certificate;
            var issuer = chain.ChainElements[i+1].Certificate;
            if (!subject.IssuerName.RawData.AsSpan().SequenceEqual(issuer.SubjectName.RawData)) return "unknown";
            var usage = issuer.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault();
            bool Allows(X509KeyUsageFlags flags) => usage == null || (usage.KeyUsages&flags) != 0;
            var key = new IssuerKey(issuer.GetCertHashString(HashAlgorithmName.SHA256),issuer.SubjectName.RawData,
                issuer.GetPublicKey(),Allows(X509KeyUsageFlags.CrlSign),Allows(X509KeyUsageFlags.DigitalSignature),
                (body,signature,algorithm) =>
                {
                    using var rsa = issuer.GetRSAPublicKey();
                    return rsa is { KeySize: >= 2048 and <= 8192 } &&
                        rsa.VerifyData(body.Span,signature,algorithm,RSASignaturePadding.Pkcs1);
                });
            string status = Check(subject.SerialNumberBytes.Span,key);
            if (status == "revoked") return status;
            complete &= status == "good";
        }
        return complete ? "good" : "unknown";
    }

    internal string Check(ReadOnlySpan<byte> serial,IssuerKey issuer)
    {
        if (serial.Length > 1 && serial[0] == 0) serial = serial[1..];
        string id = Convert.ToHexString(serial);
        bool covered = false;
        foreach (var list in lists)
        {
            if (!list.SignedBy(issuer)) continue;
            if (list.Revoked.Contains(id)) return "revoked";
            if (maxAge == null || instant-list.Issued <= maxAge) covered = true;
        }
        foreach (var response in responses)
        {
            if (response.Serial != id || !response.Matches(issuer)) continue;
            if (response.Revoked) return "revoked";
            if (maxAge == null || instant-response.Issued <= maxAge) covered = true;
        }
        return covered ? "good" : "unknown";
    }

    private static DateTimeOffset Time(AsnReader reader) =>
        reader.PeekTag().HasSameClassAndValue(Asn1Tag.UtcTime) ? reader.ReadUtcTime() : reader.ReadGeneralizedTime();

    private static ListData? Read(byte[] data,DateTimeOffset time)
    {
        var reader = new AsnReader(data,AsnEncodingRules.DER);
        var list = reader.ReadSequence();
        reader.ThrowIfNotEmpty();
        var body = list.PeekEncodedValue();
        var tbs = list.ReadSequence();
        if (!tbs.TryReadInt32(out int version) || version != 1) return null;
        if (!tbs.ReadEncodedValue().Span.SequenceEqual(list.PeekEncodedValue().Span)) return null;
        var algorithm = list.ReadSequence();
        var hash = algorithm.ReadObjectIdentifier() switch
        {
            "1.2.840.113549.1.1.11" => HashAlgorithmName.SHA256,
            "1.2.840.113549.1.1.12" => HashAlgorithmName.SHA384,
            "1.2.840.113549.1.1.13" => HashAlgorithmName.SHA512,
            _ => default
        };
        if (hash == default) return null;
        if (algorithm.HasData) algorithm.ReadNull();
        algorithm.ThrowIfNotEmpty();
        var signature = list.ReadBitString(out int unused);
        if (unused != 0) return null;
        list.ThrowIfNotEmpty();
        var issuer = tbs.ReadEncodedValue();
        var issued = Time(tbs);
        if (issued > time || Time(tbs) <= time) return null;
        var revoked = new HashSet<string>();
        if (tbs.HasData && tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence))
        {
            var entries = tbs.ReadSequence();
            while (entries.HasData)
            {
                var entry = entries.ReadSequence();
                var serial = entry.ReadIntegerBytes().Span;
                if (serial.Length > 21 || (serial[0]&128) != 0 || revoked.Count >= 100000) return null;
                if (serial.Length > 1 && serial[0] == 0) serial = serial[1..];
                if (Time(entry) > issued || !revoked.Add(Convert.ToHexString(serial))) return null;
                if (entry.HasData && !Extensions(entry.ReadSequence(),true)) return null;
                entry.ThrowIfNotEmpty();
            }
        }
        if (tbs.HasData)
        {
            var extensions = tbs.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,0,true));
            if (!Extensions(extensions.ReadSequence(),false)) return null;
            extensions.ThrowIfNotEmpty();
        }
        tbs.ThrowIfNotEmpty();
        return new ListData(issuer,body,hash,signature,revoked,issued);
    }

    private static bool Extensions(AsnReader extensions,bool entry)
    {
        // Exclude indirect, partitioned, delta and unknown critical extensions.
        while (extensions.HasData)
        {
            var extension = extensions.ReadSequence();
            var oid = extension.ReadObjectIdentifier();
            if (oid is "2.5.29.27" or "2.5.29.28" or "2.5.29.29") return false;
            if (extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean) && extension.ReadBoolean()) return false;
            var value = extension.ReadOctetString();
            if (entry && oid == "2.5.29.21" && value.AsSpan().SequenceEqual(new byte[] { 10,1,8 })) return false;
            extension.ThrowIfNotEmpty();
        }
        return true;
    }
}
