using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.Docling;

// RFC 5280 CRLs. Delta evidence requires a complete list with the same
// issuing distribution point and signing key. Never follow embedded URLs.
internal sealed partial class PdfRevocation
{
    private sealed record ListData(ReadOnlyMemory<byte> Issuer,ReadOnlyMemory<byte> Body,PdfCms.RsaScheme Algorithm,
        byte[] Signature,Dictionary<string,Dictionary<string,int>> Entries,DateTimeOffset Issued,CrlExtensions Info)
    {
        private readonly Dictionary<string,bool> verified = [];

        internal bool SignedBy(IssuerKey issuer)
        {
            if (!issuer.Crl || !Issuer.Span.SequenceEqual(issuer.Name)) return false;
            if (verified.TryGetValue(issuer.Id,out bool valid)) return valid;
            return verified[issuer.Id] = issuer.Verify(Body,Signature,Algorithm);
        }
    }

    private sealed class CrlExtensions
    {
        internal HashSet<string>? Scope;
        internal byte[]? Point;
        internal bool Indirect;
        internal System.Numerics.BigInteger? Number,Base;
        internal string? EntryIssuer;
        internal int Reason;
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

    internal string Check(ReadOnlySpan<byte> serial,IssuerKey issuer,Points? distributionPoints=null,
        IEnumerable<IssuerKey>? delegates=null)
    {
        if (serial.Length > 1 && serial[0] == 0) serial = serial[1..];
        string id = Convert.ToHexString(serial);
        bool covered = false;
        string authority=NameId(issuer.Name);
        var signers=new List<IssuerKey>{issuer};
        if (delegates!=null && distributionPoints?.Delegated.Count>0) signers.AddRange(delegates);
        foreach (var signer in signers)
        {
            bool direct=signer==issuer;
            var names=direct ? distributionPoints?.Direct : distributionPoints?.Delegated.GetValueOrDefault(NameId(signer.Name));
            // A certificate which names only delegated CRL signers cannot
            // borrow positive status from an unscoped issuer list.
            bool delegatedOnly=direct && distributionPoints is { Direct.Count:0, Delegated.Count:>0 };
            if (!direct && names==null) continue;
            foreach (var list in lists)
            {
                if (list.Info.Base!=null || !direct && !list.Info.Indirect ||
                    list.Info.Scope!=null && (names==null || !list.Info.Scope.Overlaps(names)) ||
                    !list.SignedBy(signer)) continue;
                var reason=list.Entries.GetValueOrDefault(authority)?.GetValueOrDefault(id,-1) ?? -1;
                var issued=list.Issued;
                // Apply the highest matching cumulative delta, independent of input order.
                ListData? delta=null;
                if (list.Info.Number is { } number)
                foreach (var candidate in lists)
                {
                    if (candidate.Info.Base is not { } first || first>number || candidate.Info.Number<=number ||
                        candidate.Issued<list.Issued || !candidate.Info.Point.AsSpan().SequenceEqual(list.Info.Point) ||
                        !candidate.SignedBy(signer)) continue;
                    if (delta!=null && candidate.Info.Number==delta.Info.Number &&
                        !candidate.Body.Span.SequenceEqual(delta.Body.Span)) return "unknown";
                    if (delta==null || candidate.Info.Number>delta.Info.Number) delta=candidate;
                }
                if (delta!=null)
                {
                    int update=delta.Entries.GetValueOrDefault(authority)?.GetValueOrDefault(id,-1) ?? -1;
                    if (update==8 && reason==6) reason=-1; // release from certificateHold only
                    else if (update>=0 && update!=8) reason=update;
                    issued=delta.Issued;
                }
                if (reason>=0) return "revoked";
                if (!delegatedOnly && (maxAge==null || instant-issued<=maxAge)) covered=true;
            }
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
        var revoked=new Dictionary<string,Dictionary<string,int>>();
        var current=NameId(issuer.Span);
        int count=0;
        bool indirectEntry=false,removed=false;
        if (tbs.HasData && tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence))
        {
            var entries = tbs.ReadSequence();
            while (entries.HasData)
            {
                var entry = entries.ReadSequence();
                var serial = entry.ReadIntegerBytes().Span;
                if (serial.Length > 21 || (serial[0]&128) != 0 || ++count>100000) return null;
                if (serial.Length > 1 && serial[0] == 0) serial = serial[1..];
                if (Time(entry)>issued) return null;
                var item=new CrlExtensions();
                if (entry.HasData && !Extensions(entry.ReadSequence(),true,item)) return null;
                if (item.EntryIssuer!=null) { current=item.EntryIssuer; indirectEntry=true; }
                if (!revoked.TryGetValue(current,out var partition)) revoked[current]=partition=[];
                if (!partition.TryAdd(Convert.ToHexString(serial),item.Reason)) return null;
                removed |= item.Reason==8;
                entry.ThrowIfNotEmpty();
            }
        }
        var info=new CrlExtensions();
        if (tbs.HasData)
        {
            var extensions = tbs.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,0,true));
            if (!Extensions(extensions.ReadSequence(),false,info)) return null;
            extensions.ThrowIfNotEmpty();
        }
        tbs.ThrowIfNotEmpty();
        if (indirectEntry && !info.Indirect || removed && info.Base==null ||
            info.Base!=null && (info.Number==null || info.Base>=info.Number)) return null;
        return new ListData(issuer,body,hash,signature,revoked,issued,info);
    }

    // RFC 5280 6.3.3. Match all-reasons URI distribution points by issuer.
    // These are opaque identifiers. Never fetch a URL from a certificate or a CRL.
    private static bool ReadPoint(AsnReader point,HashSet<string> names)
    {
        var tag=new Asn1Tag(TagClass.ContextSpecific,0,true);
        var name=point.ReadSequence(tag);
        var full=name.ReadSequence(tag);
        name.ThrowIfNotEmpty();
        if (!full.HasData) return false;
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

    internal sealed class Points
    {
        internal readonly HashSet<string> Direct=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,HashSet<string>> Delegated=new(StringComparer.Ordinal);
    }

    internal static string NameId(ReadOnlySpan<byte> name)=>Convert.ToHexString(SHA256.HashData(name));

    private static string DirectoryName(AsnReader names)
    {
        var name=names.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,4,true));
        names.ThrowIfNotEmpty();
        if (!name.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence)) throw new NotSupportedException();
        var id=NameId(name.ReadEncodedValue().Span);
        name.ThrowIfNotEmpty();
        return id;
    }

    internal static Points? DistributionPoints(AsnReader value)
    {
        try
        {
            var points=value.ReadSequence();
            value.ThrowIfNotEmpty();
            var result=new Points();
            int count=0;
            while (points.HasData)
            {
                var point=points.ReadSequence();
                var names=new HashSet<string>(StringComparer.Ordinal);
                if (++count>16 || !ReadPoint(point,names)) return null;
                if (!point.HasData) result.Direct.UnionWith(names);
                else
                {
                    string signer=DirectoryName(point.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,2,true)));
                    point.ThrowIfNotEmpty();
                    if (!result.Delegated.TryGetValue(signer,out var set)) result.Delegated[signer]=set=[];
                    set.UnionWith(names);
                }
            }
            return count==0 ? null : result;
        }
        catch (Exception ex) when (ex is AsnContentException or NotSupportedException) { return null; }
    }

    private static bool Extensions(AsnReader extensions,bool entry,CrlExtensions info)
    {
        var seen=new HashSet<string>();
        while (extensions.HasData)
        {
            var extension=extensions.ReadSequence();
            var oid=extension.ReadObjectIdentifier();
            if (!seen.Add(oid) || seen.Count>64) return false;
            bool critical=extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean) && extension.ReadBoolean();
            var raw=extension.ReadOctetString();
            extension.ThrowIfNotEmpty();
            var value=new AsnReader(raw,AsnEncodingRules.DER);
            switch (oid)
            {
                case "2.5.29.20":
                case "2.5.29.27":
                    if (entry || critical!=(oid=="2.5.29.27") || raw.Length>22) return false;
                    var number=value.ReadInteger();
                    if (number.Sign<0) return false;
                    if (critical) info.Base=number;
                    else info.Number=number;
                    break;
                case "2.5.29.28":
                    if (entry || !critical) return false;
                    info.Point=raw;
                    var point=value.ReadSequence();
                    if (point.HasData && point.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific,0)))
                    {
                        info.Scope=new(StringComparer.Ordinal);
                        if (!ReadPoint(point,info.Scope)) return false;
                    }
                    if (point.HasData) info.Indirect=point.ReadBoolean(new Asn1Tag(TagClass.ContextSpecific,4));
                    if (point.HasData || info.Scope==null && !info.Indirect) return false;
                    break;
                case "2.5.29.29":
                    if (!entry || !critical) return false;
                    info.EntryIssuer=DirectoryName(value.ReadSequence());
                    break;
                case "2.5.29.21":
                    if (!entry || critical) return false;
                    var reason=value.ReadEnumeratedBytes().Span;
                    if (reason.Length!=1 || reason[0] is 7 or >10) return false;
                    info.Reason=reason[0];
                    break;
                default:
                    if (critical) return false;
                    continue;
            }
            value.ThrowIfNotEmpty();
        }
        return true;
    }
}
