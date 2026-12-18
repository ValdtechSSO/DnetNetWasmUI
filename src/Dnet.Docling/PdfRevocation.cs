using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.Docling;

// Direct, complete RFC 5280 CRLs. An unsupported list provides no evidence.
// Only the exact issuer key from an already built path may vouch for a list.
internal sealed partial class PdfRevocation
{
    private sealed record ListData(ReadOnlyMemory<byte> Issuer,ReadOnlyMemory<byte> Body,PdfCms.RsaScheme Algorithm,
        byte[] Signature,HashSet<string> Revoked,DateTimeOffset Issued,HashSet<string>? Scope)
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
        catch (Exception ex) when (ex is AsnContentException or NotSupportedException) { }
    }

    internal sealed record IssuerKey(string Id,byte[] Name,byte[] Key,bool Crl,bool Sign,
        Func<ReadOnlyMemory<byte>,byte[],PdfCms.RsaScheme,bool> Verify);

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
                        rsa.VerifyData(body.Span,signature,algorithm.Digest,algorithm.Pss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1);
                });
            var extension=subject.Extensions["2.5.29.31"];
            var points=extension==null ? null : DistributionPoints(new AsnReader(extension.RawData,AsnEncodingRules.DER));
            string status = Check(subject.SerialNumberBytes.Span,key,points);
            if (status == "revoked") return status;
            complete &= status == "good";
        }
        return complete ? "good" : "unknown";
    }

    internal string Check(ReadOnlySpan<byte> serial,IssuerKey issuer,HashSet<string>? distributionPoints=null)
    {
        if (serial.Length > 1 && serial[0] == 0) serial = serial[1..];
        string id = Convert.ToHexString(serial);
        bool covered = false;
        foreach (var list in lists)
        {
            if (list.Scope!=null && (distributionPoints==null || !list.Scope.Overlaps(distributionPoints))) continue;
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
        var hash = PdfCms.SignatureAlgorithm(list);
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
                if (entry.HasData && !Extensions(entry.ReadSequence(),true,out _)) return null;
                entry.ThrowIfNotEmpty();
            }
        }
        HashSet<string>? scope=null;
        if (tbs.HasData)
        {
            var extensions = tbs.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,0,true));
            if (!Extensions(extensions.ReadSequence(),false,out scope)) return null;
            extensions.ThrowIfNotEmpty();
        }
        tbs.ThrowIfNotEmpty();
        return new ListData(issuer,body,hash,signature,revoked,issued,scope);
    }

    // RFC 5280 6.3.3. Support direct, all-reasons URI distribution points only.
    // These are opaque identifiers. Never fetch a URL from a certificate or a CRL.
    private static bool ReadPoint(AsnReader point,HashSet<string> names)
    {
        var tag=new Asn1Tag(TagClass.ContextSpecific,0,true);
        var name=point.ReadSequence(tag);
        var full=name.ReadSequence(tag);
        name.ThrowIfNotEmpty();
        if (point.HasData || !full.HasData) return false;
        int count=0;
        while (full.HasData)
        {
            if (++count>16 || names.Count>=32) return false;
            string uri=full.ReadCharacterString(UniversalTagNumber.IA5String,new Asn1Tag(TagClass.ContextSpecific,6));
            if (uri.Length is 0 or >2048 || uri.Any(c=>c<33 || c>126)) return false;
            names.Add(uri);
        }
        return true;
    }

    internal static HashSet<string>? DistributionPoints(AsnReader value)
    {
        try
        {
            var points=value.ReadSequence();
            value.ThrowIfNotEmpty();
            var names=new HashSet<string>(StringComparer.Ordinal);
            int count=0;
            while (points.HasData)
                if (++count>16 || !ReadPoint(points.ReadSequence(),names)) return null;
            return names.Count==0 ? null : names;
        }
        catch (AsnContentException) { return null; }
    }

    private static bool Extensions(AsnReader extensions,bool entry,out HashSet<string>? scope)
    {
        scope=null;
        // Exclude indirect, reason-limited, delta and unknown critical extensions.
        while (extensions.HasData)
        {
            var extension = extensions.ReadSequence();
            var oid = extension.ReadObjectIdentifier();
            if (oid is "2.5.29.27" or "2.5.29.29") return false;
            bool critical=extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean) && extension.ReadBoolean();
            var value = extension.ReadOctetString();
            if (oid=="2.5.29.28")
            {
                if (entry || !critical || scope!=null) return false;
                var encoded=new AsnReader(value,AsnEncodingRules.DER);
                scope=new(StringComparer.Ordinal);
                if (!ReadPoint(encoded.ReadSequence(),scope)) return false;
                encoded.ThrowIfNotEmpty();
            }
            else if (critical) return false;
            if (entry && oid == "2.5.29.21" && value.AsSpan().SequenceEqual(new byte[] { 10,1,8 })) return false;
            extension.ThrowIfNotEmpty();
        }
        return true;
    }
}
