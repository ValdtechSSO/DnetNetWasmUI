namespace Dnet.Pdf.Rendering;

/// <summary>Local OCR request with a zero-based page, language codes and a page PNG.
/// The provider returns level-five Tesseract TSV words.</summary>
public sealed record PdfOcrRequest(int PageIndex,IReadOnlyList<string> Languages,ReadOnlyMemory<byte> Png);

public sealed partial class PdfPreview
{
    /// <summary>Runs a caller-supplied local TSV engine serially with Unicode fallback fonts.
    /// Reports completed pages and accepted words. Cancellation or failure discards partial output.</summary>
    public async Task<byte[]> RecognizeLocalAsync(IReadOnlyList<string> languages,IReadOnlyList<byte[]> fonts,
        Func<PdfOcrRequest,CancellationToken,Task<string>> recognize,double minConfidence=30,
        Action<int,int>? progress=null,CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(recognize);
        ArgumentNullException.ThrowIfNull(languages);
        if (languages.Count is <1 or >8 || languages.Any(code=>string.IsNullOrEmpty(code) || code.Length>32 ||
            code.Any(ch=>!char.IsAsciiLetterOrDigit(ch) && ch!='_')) ||
            languages.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=languages.Count)
            throw new ArgumentException("Expected one to eight distinct local OCR language codes.",nameof(languages));
        if (!(minConfidence>=0 && minConfidence<=100)) throw new ArgumentOutOfRangeException(nameof(minConfidence));
        cancellation.ThrowIfCancellationRequested();
        var codes=Array.AsReadOnly(languages.ToArray());
        var session=BeginMultilingualOcr(fonts);
        while (session.Completed<PageCount)
        {
            cancellation.ThrowIfCancellationRequested();
            var request=new PdfOcrRequest(session.Completed,codes,session.NextPng());
            cancellation.ThrowIfCancellationRequested();
            var tsv=await recognize(request,cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            session.AcceptTsv(tsv,minConfidence);
            progress?.Invoke(session.Completed,session.Words);
        }
        cancellation.ThrowIfCancellationRequested();
        return session.Finish();
    }
}
