using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Verified bytes and evidence for the entire requested sequence. Renewed indicates
/// whether the host supplied fresh evidence and a document timestamp during this operation.</summary>
public sealed record PdfArchiveMaintenance(byte[] Document,IReadOnlyList<PdfArchiveReport> Approvals,bool Renewed);

public sealed partial class PdfDocument
{
    /// <summary>Verifies every listed approval in signing order against the same snapshot.
    /// Requires all approvals before the first seal. Subsequent approvals must be invisible.
    /// Require every status to be evidence-verified. Does not determine regulatory compliance.</summary>
    public static IReadOnlyList<PdfArchiveReport> ValidateArchiveApprovals(ReadOnlySpan<byte> pdf,
        IReadOnlyList<string> approvals,PdfArchivePolicy policy,DateTimeOffset? verificationTime=null)
    {
        ArgumentNullException.ThrowIfNull(approvals);
        ArgumentNullException.ThrowIfNull(policy);
        if (pdf.Length>MaxBytes || approvals.Count is <1 or >8 || (long)pdf.Length*approvals.Count>MaxBytes ||
            policy.Anchors.Count is <1 or >32 || policy.MaxEvidenceAge<=TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(approvals));
        var names=approvals.ToArray();
        if (names.Any(n=>string.IsNullOrWhiteSpace(n) || n.Length>127 || n.Contains('.')) ||
            names.Distinct(StringComparer.Ordinal).Count()!=names.Length) throw new ArgumentException("Expected distinct flat approval names.");
        var snapshot=pdf.ToArray();
        var now=verificationTime ?? DateTimeOffset.UtcNow;
        policy=policy with { Anchors=policy.Anchors.ToArray() };
        var results=new List<PdfArchiveReport>();
        foreach (var name in names)
        {
            var report=PdfReader.ValidateArchive(snapshot,name,policy,now,names);
            if (report.Status=="evidence-verified" && (!report.Proofs.Any(p=>p.Kind=="signature-timestamp") ||
                policy.AcceptProof!=null && !report.Proofs.All(policy.AcceptProof)))
                report=report with {Status="indeterminate",Reason="proof-policy-rejected"};
            results.Add(report);
        }
        return results.AsReadOnly();
    }

    /// <summary>Revalidates the complete sequence. Once the latest seal reaches the requested age,
    /// obtains evidence from the trusted host and appends exactly one seal. Run periodically on
    /// the last accepted copy. The host sets a renewal interval shorter than evidence validity.</summary>
    public static PdfArchiveMaintenance MaintainArchive(ReadOnlySpan<byte> pdf,IReadOnlyList<string> approvals,
        PdfArchivePolicy policy,TimeSpan interval,string nextSeal,
        Func<IReadOnlyList<PdfArchiveReport>,PdfDssEvidence> refresh,PdfCmsSigner timestamp)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        ArgumentNullException.ThrowIfNull(timestamp);
        if (interval<TimeSpan.Zero || pdf.Length>MaxBytes) throw new ArgumentOutOfRangeException(nameof(interval));
        ArgumentNullException.ThrowIfNull(policy);
        if (policy.Anchors.Count is <1 or >32 || policy.Anchors.Sum(a=>(long)a.Certificate.Length)>4194304)
            throw new ArgumentOutOfRangeException(nameof(policy));
        policy=policy with {Anchors=policy.Anchors.Select(a=>a with {Certificate=a.Certificate.ToArray()}).ToArray()};
        var snapshot=pdf.ToArray();
        var before=ValidateArchiveApprovals(snapshot,approvals,policy);
        static void Require(IReadOnlyList<PdfArchiveReport> reports)
        {
            foreach (var report in reports)
                if (report.Status!="evidence-verified")
                    throw new InvalidDataException("Archive approval rejected. "+report.SignatureName+" "+report.Reason);
        }
        Require(before);
        if (DateTimeOffset.UtcNow-before[0].Stamps[^1].Time<interval) return new(snapshot,before,false);
        var names=before.Select(r=>r.SignatureName).ToArray();
        var updated=SealArchive(snapshot,names[^1],nextSeal,refresh(before),timestamp,policy,out _);
        var after=ValidateArchiveApprovals(updated,names,policy);
        Require(after);
        return new(updated,after,true);
    }
}
