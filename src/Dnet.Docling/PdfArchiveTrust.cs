using System.Formats.Asn1;
using System.Security.Cryptography;

namespace Dnet.Docling;

// Restricted offline path builder for archive evidence. Only a byte-identical
// caller anchor can terminate a path. No platform store or network access.
internal sealed class PdfArchiveTrust
{
    private sealed record Certificate(byte[] Serial,byte[] Issuer,DateTimeOffset From,DateTimeOffset Until,
        bool Ca,int PathLength,int Usage,bool TimestampOnly,bool HasTimestamp,byte[] Body,byte[] Signature,
        PdfCms.RsaScheme Algorithm,PdfRevocation.IssuerKey PublicKey,byte[]? SubjectId,byte[]? AuthorityId,PdfRevocation.Points? DistributionPoints);

    private readonly Dictionary<string,Certificate> roots = [];
    private readonly Dictionary<string,List<PdfArchiveAnchor>> windows = [];
    private readonly Dictionary<string,Certificate> embedded = [];
    private readonly PdfRevocation evidence;
    private readonly DateTimeOffset instant;
    private readonly DateTimeOffset? signerTime;
    private int operations = 1024;
    private long hashBudget = 64L*1024*1024;

    internal PdfArchiveTrust(PdfArchivePolicy policy,DateTimeOffset time,DateTimeOffset? signer)
    {
        var trustedRoots = policy.Anchors;
        instant = time;
        signerTime = signer;
        evidence = new PdfRevocation([],time,policy.MaxEvidenceAge);
        int budget = 4*1024*1024;
        foreach (var window in trustedRoots)
        {
            if (window == null || window.From >= window.Until || !(window.Signatures || window.Timestamps))
                throw new ArgumentException("Expected a nonempty trust window and role.",nameof(policy));
            var bytes = window.Certificate;
            if (bytes == null || (budget -= bytes.Length) < 0) throw new ArgumentException("Invalid root.",nameof(trustedRoots));
            Certificate anchor;
            try { anchor = Parse(bytes); }
            catch (InvalidDataException ex) { throw new ArgumentException("Expected a DER root certificate.",nameof(trustedRoots),ex); }
            if (!anchor.Ca || (anchor.Usage&4) == 0) throw new ArgumentException("A CA root is required.",nameof(trustedRoots));
            string id = anchor.PublicKey.Id;
            roots[id] = anchor;
            if (!windows.TryGetValue(id,out var entries)) windows[id] = entries = [];
            entries.Add(window);
        }
    }

    internal void AddEvidence(string type,ReadOnlyMemory<byte> bytes)
    {
        if (type != "/Certs") { evidence.Add(bytes); return; }
        try
        {
            var cert = Parse(bytes);
            embedded[cert.PublicKey.Id] = cert;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException) { }
    }

    internal (string Chain,string? Revocation) Check(ReadOnlyMemory<byte> signer,
        IReadOnlyList<ReadOnlyMemory<byte>> intermediates,DateTimeOffset? timestamp,IReadOnlyList<string>? requiredChain)
    {
        var time = timestamp ?? signerTime ?? instant;
        var leaf = Parse(signer);
        if (time > instant || time < leaf.From || time > leaf.Until) return ("time-invalid","unknown");
        if (leaf.Ca || (leaf.Usage&192) == 0 || (timestamp.HasValue ? !leaf.TimestampOnly : leaf.HasTimestamp))
            return ("usage-invalid","unknown");
        var candidates = new Dictionary<string,Certificate>(embedded);
        foreach (var bytes in intermediates)
        {
            var cert = Parse(bytes);
            candidates[cert.PublicKey.Id] = cert;
        }
        foreach (var pair in roots) candidates[pair.Key] = pair.Value;
        var visited = new HashSet<string>();
        string status = Walk(leaf,0);
        return status switch
        {
            "good" => ("trusted","good"), "revoked" => ("revoked","revoked"),
            "unknown" => ("revocation-unknown","unknown"), _ => ("untrusted","unknown")
        };

        // Accept an indirect signer only when the child names it, the same
        // issuer certifies it for CRL signing and direct evidence covers it.
        IEnumerable<PdfRevocation.IssuerKey> Delegates(Certificate child,Certificate parent)
        {
            if (child.DistributionPoints is not { Delegated.Count:>0 } points) yield break;
            foreach (var cert in embedded.Values)
            {
                if (cert.Ca || cert.HasTimestamp || cert.Usage==255 || !cert.PublicKey.Crl ||
                    instant<cert.From || instant>cert.Until ||
                    !points.Delegated.ContainsKey(PdfRevocation.NameId(cert.PublicKey.Name)) ||
                    !cert.Issuer.AsSpan().SequenceEqual(parent.PublicKey.Name) ||
                    cert.AuthorityId!=null && parent.SubjectId!=null && !cert.AuthorityId.AsSpan().SequenceEqual(parent.SubjectId) ||
                    !parent.PublicKey.Verify(cert.Body,cert.Signature,cert.Algorithm) ||
                    evidence.Check(cert.Serial,parent.PublicKey,cert.DistributionPoints)!="good") continue;
                yield return cert.PublicKey;
            }
        }

        string Walk(Certificate child,int depth)
        {
            if (depth >= 12 || !visited.Add(child.PublicKey.Id)) return "untrusted";
            string best = "untrusted";
            foreach (var (id,parent) in candidates)
            {
                if (!parent.Ca || parent.HasTimestamp && !timestamp.HasValue || (parent.Usage&4) == 0 || parent.PathLength < depth || visited.Contains(id) ||
                    time < parent.From || time > parent.Until || !child.Issuer.AsSpan().SequenceEqual(parent.PublicKey.Name) ||
                    child.AuthorityId != null && parent.SubjectId != null && !child.AuthorityId.AsSpan().SequenceEqual(parent.SubjectId) ||
                    !parent.PublicKey.Verify(child.Body,child.Signature,child.Algorithm)) continue;
                bool root = windows.TryGetValue(id,out var entries);
                if (requiredChain!=null && (root ? depth!=requiredChain.Count :
                    depth>=requiredChain.Count || requiredChain[depth]!=id)) continue;
                if (root && !entries!.Any(w=>w.From <= time && time < w.Until &&
                    (timestamp.HasValue ? w.Timestamps : w.Signatures))) continue;
                string above = root ? "good" : Walk(parent,depth+1);
                if (above == "untrusted") continue;
                string local = evidence.Check(child.Serial,parent.PublicKey,child.DistributionPoints,Delegates(child,parent));
                if (above == "revoked" || local == "revoked") { best = "revoked"; break; }
                if (above == "good" && local == "good") { best = "good"; break; }
                best = "unknown";
            }
            visited.Remove(child.PublicKey.Id);
            return best;
        }
    }

    private static Asn1Tag Context(int number) => new(TagClass.ContextSpecific,number,true);
    private static DateTimeOffset Time(AsnReader value) =>
        value.PeekTag().HasSameClassAndValue(Asn1Tag.UtcTime) ? value.ReadUtcTime() : value.ReadGeneralizedTime();

    private static string Algorithm(AsnReader parent)
    {
        var value = parent.ReadSequence();
        string oid = value.ReadObjectIdentifier();
        if (value.HasData) value.ReadNull();
        value.ThrowIfNotEmpty();
        return oid;
    }

    private Certificate Parse(ReadOnlyMemory<byte> bytes)
    {
        try { return Read(bytes); }
        catch (AsnContentException ex) { throw new InvalidDataException("Invalid DER certificate.",ex); }
    }

    private Certificate Read(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > 131072) throw new NotSupportedException();
        var input = new AsnReader(bytes,AsnEncodingRules.DER);
        var cert = input.ReadSequence();
        input.ThrowIfNotEmpty();
        byte[] body = cert.PeekEncodedValue().ToArray();
        var tbs = cert.ReadSequence();
        var version = tbs.ReadSequence(Context(0));
        if (!version.TryReadInt32(out int v) || v != 2) throw new NotSupportedException();
        version.ThrowIfNotEmpty();
        var serial = tbs.ReadIntegerBytes().ToArray();
        if (serial.Length > 21 || serial[0] >= 128 || !serial.AsSpan().ContainsAnyExcept((byte)0) ||
            !tbs.PeekEncodedValue().Span.SequenceEqual(cert.PeekEncodedValue().Span)) throw new InvalidDataException();
        tbs.ReadEncodedValue();
        var hash = PdfCms.SignatureAlgorithm(cert);
        var signature = cert.ReadBitString(out int unused);
        cert.ThrowIfNotEmpty();
        if (unused != 0) throw new InvalidDataException();
        var issuer = tbs.ReadEncodedValue().ToArray();
        var validity = tbs.ReadSequence();
        var from = Time(validity);
        var until = Time(validity);
        validity.ThrowIfNotEmpty();
        if (!tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence)) throw new InvalidDataException();
        var subject = tbs.ReadEncodedValue().ToArray();
        if (subject.Length <= 2 || issuer.Length <= 2) throw new NotSupportedException();
        var spki = tbs.ReadSequence();
        if (Algorithm(spki) != "1.2.840.113549.1.1.1") throw new NotSupportedException();
        var key = spki.ReadBitString(out unused);
        spki.ThrowIfNotEmpty();
        if (unused != 0) throw new InvalidDataException();

        bool ca = false, tsa = false, onlyTsa = false, hasEku = false;
        int limit = int.MaxValue, usage = 255;
        byte[]? ski = null, aki = null;
        PdfRevocation.Points? distributionPoints=null;
        var outer = tbs.ReadSequence(Context(3));
        tbs.ThrowIfNotEmpty();
        var extensions = outer.ReadSequence();
        outer.ThrowIfNotEmpty();
        var seen = new HashSet<string>();
        while (extensions.HasData)
        {
            var ext = extensions.ReadSequence();
            string oid = ext.ReadObjectIdentifier();
            if (!seen.Add(oid) || seen.Count > 64) throw new InvalidDataException();
            bool critical = ext.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean) && ext.ReadBoolean();
            var value = new AsnReader(ext.ReadOctetString(),AsnEncodingRules.DER);
            ext.ThrowIfNotEmpty();
            switch (oid)
            {
                case "2.5.29.19":
                    var basic = value.ReadSequence();
                    ca = basic.HasData && basic.ReadBoolean();
                    if (ca && !critical) throw new NotSupportedException();
                    if (basic.HasData && (!ca || !basic.TryReadInt32(out limit) || limit < 0)) throw new InvalidDataException();
                    basic.ThrowIfNotEmpty();
                    break;
                case "2.5.29.15":
                    var flags = value.ReadBitString(out _);
                    if (flags.Length is < 1 or > 2) throw new InvalidDataException();
                    usage = flags[0];
                    break;
                case "2.5.29.37":
                    hasEku = true;
                    var usages = value.ReadSequence();
                    int count = 0;
                    while (usages.HasData)
                    {
                        if (++count > 64) throw new NotSupportedException();
                        tsa |= usages.ReadObjectIdentifier() == "1.3.6.1.5.5.7.3.8";
                    }
                    // A CA restricted to timestamping may only certify TSA paths.
                    // RFC 3161 still requires a critical, exclusive EKU on the end entity.
                    if (!tsa || count!=1) throw new NotSupportedException();
                    onlyTsa = critical;
                    break;
                case "2.5.29.31":
                    distributionPoints=PdfRevocation.DistributionPoints(value);
                    if (critical && distributionPoints==null) throw new NotSupportedException();
                    continue;
                case "2.5.29.14": ski = value.ReadOctetString(); break;
                case "2.5.29.35":
                    var authority = value.ReadSequence();
                    aki = authority.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific,0));
                    authority.ThrowIfNotEmpty();
                    break;
                default:
                    if (critical || oid is "2.5.29.30" or "2.5.29.33" or "2.5.29.36" or "2.5.29.54")
                        throw new NotSupportedException();
                    continue;
            }
            value.ThrowIfNotEmpty();
        }
        if (!ca && (hasEku && !onlyTsa || seen.Contains("2.5.29.15") && (usage&4) != 0)) throw new NotSupportedException();
        var publicKey = new PdfRevocation.IssuerKey(Convert.ToHexString(SHA256.HashData(bytes.Span)),subject,key,
            (usage&2) != 0,(usage&128) != 0,Verify);
        return new(serial,issuer,from,until,ca,limit,usage,onlyTsa,tsa,body,signature,hash,publicKey,ski,aki,distributionPoints);

        bool Verify(ReadOnlyMemory<byte> data,byte[] signed,PdfCms.RsaScheme scheme)
        {
            if (--operations < 0 || (hashBudget -= data.Length) < 0) throw new NotSupportedException();
            try { PdfCms.VerifyRsa(key,signed,PdfCms.Hash(scheme.Digest,data.ToArray()),scheme); return true; }
            catch (Exception ex) when (ex is AsnContentException or InvalidDataException or NotSupportedException) { return false; }
        }
    }
}
