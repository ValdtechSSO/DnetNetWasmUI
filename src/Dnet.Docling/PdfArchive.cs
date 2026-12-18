using System.Globalization;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

/// <summary>DER root accepted for the selected roles from From (inclusive) to Until (exclusive)
/// at the authenticated signature or timestamp time. Multiple windows for one root are allowed.</summary>
public sealed record PdfArchiveAnchor(byte[] Certificate,DateTimeOffset From,DateTimeOffset Until,
    bool Signatures = true,bool Timestamps = true);

/// <summary>Offline archive trust settings. MaxEvidenceAge limits the age of positive CRL and OCSP
/// thisUpdate values at each evidence check. The signed validity interval is always required.</summary>
public sealed record PdfArchivePolicy(IReadOnlyList<PdfArchiveAnchor> Anchors,TimeSpan? MaxEvidenceAge = null,
    Func<PdfArchiveProof,bool>? AcceptProof = null);

/// <summary>A document timestamp and the exclusive end of the revision it covers.</summary>
public sealed record PdfArchiveStamp(string Name,int CoveredEnd,DateTimeOffset Time);

/// <summary>One verified CMS object. Kind is signature, signature-timestamp or document-timestamp.
/// SecureThrough is the time of the next authenticated proof, or the verification time for the last seal.
/// Digest names follow HashAlgorithmName. TimestampPolicy is the signed policy OID of an RFC 3161 token.</summary>
public sealed record PdfArchiveProof(string SignatureName,string Kind,DateTimeOffset SecureThrough,
    string Digest,int RsaBits,string? ImprintDigest,string? TimestampPolicy)
{
    // Bind independent validation results to the exact signature value and
    // unpadded RFC 3161 tokens, even if the timestamps share an issue time.
    internal string? ValidationDigest { get; init; }
    internal string? ApprovalRange { get; init; }
    internal bool UnorderedCertificates { get; init; }

    /// <summary>ESS certificate identifier digest. Policies can exclude legacy SHA1 identifiers independently of SHA-2 signatures and imprints.</summary>
    public string? CertificateDigest { get; internal init; }

    /// <summary>CMS signature scheme verified for this proof, RSASSA-PKCS1-v1_5 or RSASSA-PSS.</summary>
    public string SignatureAlgorithm { get; internal init; } = "RSASSA-PKCS1-v1_5";
}

/// <summary>Offline PDF evidence report. Status is evidence-verified, failed or indeterminate.
/// Stamps are the candidate renewal sequence in file order. A successful evidence check does
/// not establish regulatory compliance, document permissions or a qualified signer identity.</summary>
public sealed record PdfArchiveReport(string Status,string Reason,string SignatureName,IReadOnlyList<PdfArchiveStamp> Stamps)
{
    /// <summary>Ordered signer and timestamp proofs after all embedded evidence checks succeed.</summary>
    public IReadOnlyList<PdfArchiveProof> Proofs { get; internal init; } = [];
}

internal sealed partial class PdfReader
{
    private Dict? archiveCatalog;
    private Dictionary<(string Key,bool Nested),PdfArchiveProof>? archiveProofs;

    // Compare the signed object graph, including stream locations in the
    // immutable prefix. Only allow DSS changes and new, non-visual timestamp
    // fields. Other legitimate edits need a separate permissions policy.
    private static bool SameContent(PdfReader original,PdfReader updated,HashSet<string>? following=null)
    {
        // Explicit multi-approval mode permits only new invisible, inert
        // widgets appended to both Fields and the original page annotations.
        var added=new HashSet<Reference>();
        var widgets=new HashSet<Reference>();
        bool Approval(object value)
        {
            return following!=null && value is Reference r && updated.Optional(r) is Dict field &&
                field.Get("/FT") is "/Sig" && field.Get("/Type") is "/Annot" && field.Get("/Subtype") is "/Widget" &&
                field.Get("/F") is "132" && field.Get("/Rect") is List<object> and ["0","0","0","0"] &&
                FieldText(field.Get("/T")) is string name && following.Contains(name) &&
                field.Keys.All(k=>k is "/FT" or "/T" or "/V" or "/Type" or "/Subtype" or "/F" or "/Rect" or "/P") &&
                updated.Optional(field.Get("/V")) is Dict sig && sig.Get("/Type") is "/Sig" &&
                sig.Get("/SubFilter") is "/ETSI.CAdES.detached";
        }
        var seen = new HashSet<Reference>();
        int budget = 500000;
        bool Same(object? before,object? after,int depth)
        {
            if (--budget < 0 || depth > 128) return false;
            if (before is Reference reference)
            {
                if (!Equals(reference,after)) return false;
                if (!seen.Add(reference)) return true;
                return Same(original.objects.GetValueOrDefault(reference.Id),updated.objects.GetValueOrDefault(reference.Id),depth+1);
            }
            if (before is List<object> array)
            {
                if (after is not List<object> items || array.Count != items.Count) return false;
                for (int i = 0; i < array.Count; i++)
                    if (!Same(array[i],items[i],depth+1)) return false;
                return true;
            }
            if (before is not Dict a) return Equals(before,after);
            if (after is not Dict b || a.Offset != b.Offset || a.Length != b.Length) return false;
            bool catalog = a == original.archiveCatalog && b == updated.archiveCatalog;
            bool form = a == original.acroForm && b == updated.acroForm;
            bool page=following is { Count:>0 } && a.Get("/Type") is "/Page";
            if (page && b.ContainsKey("/Annots"))
            {
                var old=original.Optional(a.Get("/Annots")) as List<object>;
                if (old==null && a.ContainsKey("/Annots")) return false;
                old ??= [];
                if (updated.Optional(b.Get("/Annots")) is not List<object> current || current.Count<old.Count) return false;
                for (int i=0;i<old.Count;i++) if (!Same(old[i],current[i],depth+1)) return false;
                for (int i=old.Count;i<current.Count;i++)
                    if (current[i] is not Reference r || !Approval(r) || !widgets.Add(r) ||
                        updated.Optional(((Dict)updated.Optional(r)!).Get("/P"))!=b) return false;
            }
            foreach (var (key,value) in a)
            {
                if (catalog && key == "/DSS" || form && key == "/Fields" ||
                    page && key=="/Annots" && b.ContainsKey(key)) continue;
                if (!b.TryGetValue(key,out var item) || !Same(value,item,depth+1)) return false;
            }
            if (b.Keys.Any(k=>!a.ContainsKey(k) && !(catalog && k == "/DSS" || page && k=="/Annots"))) return false;
            if (!form) return true;
            if (original.Optional(a.Get("/Fields")) is not List<object> fields ||
                updated.Optional(b.Get("/Fields")) is not List<object> expanded || expanded.Count < fields.Count) return false;
            for (int i = 0; i < fields.Count; i++)
                if (!Same(fields[i],expanded[i],depth+1)) return false;
            for (int i = fields.Count; i < expanded.Count; i++)
            {
                if (Approval(expanded[i]))
                {
                    if (!added.Add((Reference)expanded[i])) return false;
                    continue;
                }
                if (updated.Optional(expanded[i]) is not Dict field || field.Get("/FT") is not "/Sig" ||
                    field.Keys.Any(k=>k is not ("/FT" or "/T" or "/V")) ||
                    updated.Optional(field.Get("/V")) is not Dict stamp || !updated.documentStamps.Contains(stamp)) return false;
            }
            return true;
        }
        return Same(original.archiveCatalog,updated.archiveCatalog,0) && added.SetEquals(widgets) && added.Count==(following?.Count ?? 0);
    }

    // Do not infer proof of existence from a later revision's catalog. Reopen
    // each signed prefix and use only the evidence available in that prefix.
    internal static PdfArchiveReport ValidateArchive(byte[] input,string name,PdfArchivePolicy policy,DateTimeOffset now,string[]? expected=null)
    {
        var stamps = new List<PdfArchiveStamp>();
        PdfArchiveReport Result(string reason,string status = "indeterminate") =>
            new(status,reason,name,stamps.AsReadOnly());
        long budget = 128L*1024*1024;
        PdfReader Open(int end,DateTimeOffset instant,DateTimeOffset? signerTime = null)
        {
            if ((budget -= end) < 0) throw new NotSupportedException();
            var data = end == input.Length ? input : input[..end];
            var reader = new PdfReader(new PdfInput(data)) { archiveProofs = [] };
            var trust = new PdfArchiveTrust(policy,instant,signerTime);
            reader.checkChain = trust.Check;
            var catalog = reader.archiveCatalog = reader.Index(null);
            reader.ReadDss(catalog,trust.AddEvidence);
            reader.acroForm = reader.Optional(catalog.Get("/AcroForm")) as Dict;
            reader.ReadFields(catalog,null);
            reader.checkChain = null;
            return reader;
        }
        // A damaged or unlinked timestamp must not disappear from the chain
        // merely because the normal metadata reader could not verify it.
        static bool Complete(PdfReader reader) =>
            reader.documentStamps.Count == (reader.verifiedRanges?.Count(r => r.Timestamp) ?? 0) &&
            !reader.objects.Values.OfType<Dict>().Any(d => IsStamp(d) && !reader.documentStamps.Contains(d));
        static bool Intact(PdfReader reader,SignedRange range) =>
            reader.metadata.GetValueOrDefault(range.Key+".integrity") == "verified" &&
            reader.verifiedRanges?.Contains(range) == true;
        static bool Trusted(PdfReader reader,string key,bool nested = false) =>
            reader.metadata.GetValueOrDefault(key+(nested ? ".timestampChain" : ".chain")) == "trusted" &&
            reader.metadata.GetValueOrDefault(key+(nested ? ".timestampRevocation" : ".revocation")) == "good";
        bool RevisionEnd(int end) => System.Text.Encoding.ASCII.GetString(input,Math.Max(0,end-64),Math.Min(end,64))
            .TrimEnd().EndsWith("%%EOF",StringComparison.Ordinal);
        try
        {
            if (!input.AsSpan().StartsWith("%PDF-"u8)) return Result("invalid-header","failed");
            var latest = Open(input.Length,now);
            string key = "signature."+name;
            if (latest.metadata.GetValueOrDefault(key+".integrity") == "invalid") return Result("invalid-signature","failed");
            var signer = latest.verifiedRanges?.FirstOrDefault(r=>r.Key == key && !r.Timestamp);
            if (signer == null || !Intact(latest,signer)) return Result("signature-unavailable");
            if (!signer.Profile) return Result("unsupported-signature-profile");
            if (!RevisionEnd(signer.End)) return Result("invalid-signed-revision","failed");
            if (!Complete(latest)) return Result("unverified-document-timestamp");
            var seals = latest.verifiedRanges!.Where(r=>r.Timestamp && r.End > signer.End).OrderBy(r=>r.End).ToArray();
            HashSet<string>? following=null;
            if (expected!=null)
            {
                var approvals=latest.verifiedRanges!.Where(r=>!r.Timestamp).OrderBy(r=>r.End).ToArray();
                if (latest.approvalCount!=expected.Length || approvals.Length!=expected.Length ||
                    !approvals.Select(r=>r.Key).SequenceEqual(expected.Select(n=>"signature."+n)) ||
                    approvals.Any(r=>!Intact(latest,r) || !r.Profile) ||
                    latest.verifiedRanges!.Any(r=>r.Timestamp && r.Gap<approvals[^1].End))
                    return Result("approval-sequence");
                for (int i=1;i<approvals.Length;i++)
                    if (approvals[i].Gap<approvals[i-1].End) return Result("overlapping-approvals","failed");
                following=expected.Skip(Array.IndexOf(expected,name)+1).ToHashSet(StringComparer.Ordinal);
            }
            if (seals.Length == 0) return Result("missing-document-timestamp");
            if (seals.Length > 16) return Result("renewal-limit");
            foreach (var seal in seals)
            {
                if (!seal.Profile || !Intact(latest,seal) || seal.Time == null) return Result("unsupported-document-timestamp");
                stamps.Add(new(seal.Key["signature.".Length..],seal.End,seal.Time.Value));
            }
            if (seals[^1].End != input.Length) return Result("unsealed-tail","failed");
            if (seals[^1].Time > now) return Result("timestamp-order","failed");
            if (!Trusted(latest,seals[^1].Key)) return Result("latest-timestamp-trust-or-revocation");
            var original = Open(signer.End,now);
            if (!Complete(original) || !Intact(original,signer)) return Result("signed-revision-mismatch","failed");

            // The token supplies a candidate time for building the signer
            // path. Accept it only if the first seal authenticates that same
            // token and includes evidence for its TSA and the signer.
            DateTimeOffset? signerTime = null;
            if (original.metadata.TryGetValue(key+".timestamp",out var token))
            {
                if (token != "verified" || !DateTimeOffset.TryParse(original.metadata.GetValueOrDefault(key+".timestampUtc"),
                    CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var issued))
                    return Result("signature-timestamp-evidence");
                if (issued > seals[0].Time) return Result("timestamp-order","failed");
                signerTime = issued;
            }
            var proofs = new List<PdfArchiveProof>();
            SignedRange previous = signer;
            foreach (var seal in seals)
            {
                if (previous.End > seal.Gap || !RevisionEnd(seal.End)) return Result("overlapping-revisions","failed");
                var instant = seal.Time!.Value;
                if (instant > now || previous.Time > instant) return Result("timestamp-order","failed");
                var revision = Open(seal.End,instant,previous.Timestamp ? null : signerTime);
                if (!Complete(revision) || revision.verifiedRanges!.Any(r=>r.Timestamp && !Intact(latest,r)) ||
                    !Intact(revision,seal) || !Intact(revision,previous) || !Intact(revision,signer))
                    return Result("revision-mismatch","failed");
                if (!SameContent(original,revision,following)) return Result("document-changed-after-signing");
                if (!Trusted(revision,seal.Key)) return Result("timestamp-evidence");
                if (!Trusted(revision,previous.Key))
                    return revision.metadata.GetValueOrDefault(previous.Key+".chain") == "revoked"
                        ? Result("revoked","failed") : Result("missing-historical-evidence");
                var proof = revision.archiveProofs![(previous.Key,false)];
                if (!previous.Timestamp && signerTime.HasValue)
                {
                    if (revision.metadata.GetValueOrDefault(key+".timestamp") != "verified" || !Trusted(revision,key,true) ||
                        revision.metadata.GetValueOrDefault(key+".timestampUtc") != original.metadata[key+".timestampUtc"])
                        return Result("signature-timestamp-evidence");
                    proofs.Add(proof with { SecureThrough = signerTime.Value });
                    proof = revision.archiveProofs[(key,true)];
                }
                proofs.Add(proof with { SecureThrough = instant });
                previous = seal;
            }
            proofs.Add(latest.archiveProofs![(previous.Key,false)] with { SecureThrough = now });
            return Result("embedded-evidence-chain","evidence-verified") with { Proofs = proofs.AsReadOnly() };
        }
        catch (NotSupportedException) { return Result("unsupported-or-limit"); }
        catch (InvalidDataException) { return Result("invalid-revision","failed"); }
    }
}
