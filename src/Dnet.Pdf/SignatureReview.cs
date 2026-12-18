using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Printable, caller-supplied caption in an unrotated page rectangle. The caption is
/// artwork and is never used to establish the signing identity.</summary>
public sealed record PdfSignatureAppearance(int PageIndex,PdfBox Area,string Caption);

/// <summary>Offline results for a named signature or document timestamp. Coverage refers to the
/// supplied bytes. A partial signature may authenticate an earlier revision only.</summary>
public sealed record PdfSignatureReview(string Name,string Coverage,int CoveredEnd,string Integrity,
    string? CertificateSha256,string? Chain,string? Revocation,string? Timestamp,
    string? TimestampChain,string? TimestampRevocation,string? CoveredByTimestamp)
{
    /// <summary>SHA-256 of the certificate for the embedded signature timestamp, when available.</summary>
    public string? TimestampCertificateSha256 { get; init; }

    /// <summary>Requires a trusted whole-file signature by a pinned signer. Supplying a timestamp pin also
    /// requires a verified signature timestamp, trusted TSA path and positive revocation evidence.</summary>
    public bool MatchesTrustPolicy(string signerSha256,string? timestampSha256=null)
    {
        static bool Match(string? actual,string expected) => expected is {Length:64} && expected.All(char.IsAsciiHexDigit) &&
            string.Equals(actual,expected,StringComparison.OrdinalIgnoreCase);
        return TrustedWholeFile && Match(CertificateSha256,signerSha256) &&
            (timestampSha256==null || Timestamp=="verified" && TimestampChain=="trusted" &&
                TimestampRevocation=="good" && Match(TimestampCertificateSha256,timestampSha256));
    }

    /// <summary>Whether this signature covers the entire file with a verified digest, a trusted
    /// signer path and positive revocation evidence. Does not assess qualified identity or PAdES level.</summary>
    public bool TrustedWholeFile => Coverage=="whole-file" && Integrity=="verified" &&
        Chain=="trusted" && Revocation=="good" &&
        (Timestamp==null || Timestamp=="verified" && (TimestampChain==null || TimestampChain=="trusted" && TimestampRevocation=="good"));
}

public sealed partial class PdfDocument
{
    // Managed path checks for hosts without an OS certificate store.
    internal static IReadOnlyDictionary<string,string> OfflineReview(byte[] pdf,PdfArchivePolicy policy,byte[] evidence)
    {
        if (evidence.Length>4194304 || pdf.Length>MaxBytes) throw new ArgumentException();
        var trust=new PdfArchiveTrust(policy,DateTimeOffset.UtcNow,null);
        var entries=new System.Formats.Asn1.AsnReader(evidence,System.Formats.Asn1.AsnEncodingRules.DER);
        int count=0;
        while (entries.HasData)
        {
            if (++count>16) throw new ArgumentException();
            trust.AddEvidence("/Revocation",entries.ReadEncodedValue());
        }
        return PdfReader.Read(new PdfInput(pdf),checkChain:trust.Check,addEvidence:trust.AddEvidence,allowBlank:true).Metadata;
    }

    /// <summary>Checks named signatures and document timestamps against explicit DER roots, the embedded DSS
    /// and optional additional CRLs or OCSP responses. No network lookups. Requires platform X509 support.</summary>
    public static IReadOnlyList<PdfSignatureReview> ReviewSignatures(byte[] pdf,IReadOnlyList<byte[]> trustedRoots,
        IReadOnlyList<byte[]>? evidence=null,DateTimeOffset? verificationTime=null)
    {
        var fields=DocumentConverter.ConvertPdfWithEmbeddedEvidence(pdf,"review.pdf",trustedRoots,evidence,
            verificationTime,MaxBytes).Metadata;
        return SignatureResults(fields);
    }

    private static IReadOnlyList<PdfSignatureReview> SignatureResults(IReadOnlyDictionary<string,string> fields)
    {
        var reviews=new List<PdfSignatureReview>();
        foreach (var (key,coverage) in fields)
        {
            if (!key.StartsWith("signature.",StringComparison.Ordinal) || !key.EndsWith(".coverage",StringComparison.Ordinal)) continue;
            string prefix=key[..^".coverage".Length];
            string? Get(string suffix) => fields.GetValueOrDefault(prefix+suffix);
            int.TryParse(Get(".coveredEnd"),NumberStyles.None,CultureInfo.InvariantCulture,out int end);
            reviews.Add(new(prefix["signature.".Length..],coverage,end,Get(".integrity") ?? "unchecked",
                Get(".certificateSha256"),Get(".chain"),Get(".revocation"),Get(".timestamp"),
                Get(".timestampChain"),Get(".timestampRevocation"),Get(".coveredByTimestamp"))
                { TimestampCertificateSha256=Get(".timestampCertificateSha256") });
        }
        return reviews.OrderBy(r=>r.CoveredEnd).ToArray();
    }

    /// <summary>Appends a detached approval, optionally visible. Returns only if the new signature covers
    /// the result, matches the expected SHA-256 leaf fingerprint and passes offline trust and revocation
    /// checks. Review any earlier revisions independently.</summary>
    public static byte[] AppendVerifiedSignature(ReadOnlySpan<byte> original,string name,PdfCmsSigner signer,
        string expectedCertificateSha256,IReadOnlyList<byte[]> trustedRoots,IReadOnlyList<byte[]> evidence,
        PdfSignatureAppearance? appearance=null,int capacity=16384)
    {
        if (expectedCertificateSha256 is not { Length:64 } || !expectedCertificateSha256.All(char.IsAsciiHexDigit))
            throw new ArgumentException("Expected a SHA-256 certificate fingerprint.",nameof(expectedCertificateSha256));
        ArgumentNullException.ThrowIfNull(trustedRoots);
        ArgumentNullException.ThrowIfNull(evidence);
        if (trustedRoots.Count is <1 or >32) throw new ArgumentOutOfRangeException(nameof(trustedRoots));
        var bytes=Open(original).AddSignature(name,signer,capacity,true,false,appearance:appearance);
        var approval=ReviewSignatures(bytes,trustedRoots,evidence).SingleOrDefault(r=>r.Name==name);
        if (approval is not { TrustedWholeFile:true } || approval.CoveredEnd!=bytes.Length ||
            !string.Equals(approval.CertificateSha256,expectedCertificateSha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("New signature did not pass signer, coverage and trust checks.");
        return bytes;
    }

    private Dict SignatureArtwork(PdfSignatureAppearance appearance)
    {
        var (index,area,caption)=appearance;
        ArgumentException.ThrowIfNullOrWhiteSpace(caption);
        string text=Latin(caption);
        var crop=Page(index).CropBox;
        double w=area.Width,h=area.Height,size=Math.Min(12,Math.Min(h-6,(w-8)/(.6*caption.Length)));
        if (!(size>=5 && area.X>=crop.X && area.Y>=crop.Y &&
            area.X+w<=crop.X+crop.Width && area.Y+h<=crop.Y+crop.Height))
            throw new ArgumentException("Signature must fit inside the crop box at a readable size.");
        var normal=StreamObject(new Dict { ["/Subtype"]="/Form",["/Type"]="/XObject",
            ["/BBox"]=new PdfBox(0,0,w,h).Array(),["/Resources"]=new Dict{["/Font"]=new Dict{["/F"]=Font()}} },
            Encoding.ASCII.GetBytes($"q 0.94 0.97 1 rg 0 0 {N(w)} {N(h)} re f 0.06 0.16 0.28 rg "+
                $"BT /F {N(size)} Tf 4 {N((h-size)/2+.2*size)} Td <{text}> Tj ET Q"));
        return new Dict{["/N"]=normal};
    }
}
