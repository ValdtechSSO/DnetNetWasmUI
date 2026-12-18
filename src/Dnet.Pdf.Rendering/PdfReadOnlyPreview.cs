using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

/// <summary>A bounded, content-free preview diagnostic. Page indices start at zero.
/// A null page refers to the document. Object IDs refer to the current graph,
/// except structural recovery notices, which use original IDs.</summary>
public sealed record PdfPreviewNotice(string Code,int? PageIndex,int? ObjectId);

/// <summary>One independent rendering attempt. Null pixels mean the page was unavailable.
/// Always display the notices alongside partial artwork.</summary>
public sealed record PdfPageView(RenderedPage? Image,IReadOnlyList<PdfPreviewNotice> Notices);

/// <summary>Isolated, read-only rendering for unsigned, unencrypted, non-XFA inputs.
/// No edit, extraction, signing or export operations. Never use partial artwork to
/// validate redactions or determine whether the document is complete.</summary>
public sealed class PdfReadOnlyPreview
{
    internal PdfDocument Source { get; }
    /// <summary>Number of available pages in logical order, after any structural recovery.</summary>
    public int PageCount => Source.PageCount;
    /// <summary>Document-wide notices, including structural losses. Also included in every page result.</summary>
    public IReadOnlyList<PdfPreviewNotice> Notices { get; } = [];

    /// <summary>Opens a private snapshot. Explicit structural recovery may reconstruct a single
    /// damaged classic revision in page-tree order, losing forms, annotations and metadata.
    /// No password, signature or permission checks are bypassed.</summary>
    public PdfReadOnlyPreview(byte[] pdf,bool recoverStructure=false)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        PdfDocument source;
        try { source=PdfDocument.Open(pdf); }
        catch (InvalidDataException) when (recoverStructure)
        {
            var result=PdfDocument.RecoverPreview(pdf);
            source=PdfDocument.Open(result.Bytes);
            var notices=new List<PdfPreviewNotice> { new("structure.rebuilt",null,null) };
            void Add(string code,int? id)
            {
                if (notices.Count<128) notices.Add(new(code,null,id));
                else if (notices.Count==128) notices.Add(new("notices.truncated",null,null));
            }
            if (result.TruncatedStreamId is int cut) Add("stream.truncated",cut);
            if (result.SkippedPageLinks>0) Add("links.skipped",null);
            foreach (int id in result.OmittedObjectIds) Add("page.omitted",id);
            foreach (int id in result.RepairedLengthIds) Add("length.repaired",id);
            foreach (int id in result.CorruptStreamIds) Add("stream.corrupt",id);
            Notices=notices.AsReadOnly();
        }
        Source=Validate(source);
    }

    internal PdfReadOnlyPreview(PdfDocument source) => Source=Validate(source);

    private static PdfDocument Validate(PdfDocument source) =>
        source.Restricted || source.HasXfa ? throw new NotSupportedException("Protected or dynamic PDF.") : source;

    /// <summary>Builds only the requested page. Bad resources are reported once per code and
    /// object. Unsafe page boundaries produce a null image. Argument errors, cancellation and
    /// raster size limits propagate to the caller.</summary>
    public PdfPageView Render(int index,double scale=1,CancellationToken cancellation=default)
    {
        if ((uint)index>=PageCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        cancellation.ThrowIfCancellationRequested();
        var notices=new List<PdfPreviewNotice>(Notices);
        var seen=new HashSet<(string,int)>();
        void Report(string code,int id)
        {
            if (seen.Count>128 || !seen.Add((code,id))) return;
            notices.Add(seen.Count<=128 ? new(code,index,id>0 ? id : null) : new("notices.truncated",index,null));
        }
        RenderedPage? image;
        try
        {
            var model=Source.ReadPreviewPage(index,Report,cancellation);
            cancellation.ThrowIfCancellationRequested();
            var page=model.Pages[0];
            if (seen.Count!=0 && page.Shapes.Count==0 && page.ArtifactWords.Count==0 && page.ArtifactPictures.Count==0)
            {
                notices.Add(new("page.unavailable",index,null));
                image=null;
            }
            else image=DocumentRendering.Render(model,1,page,scale,null,8,null,
                rejectedImage:()=>Report("image.decode",0));
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            notices.Add(new("page.unavailable",index,null));
            image=null;
        }
        cancellation.ThrowIfCancellationRequested();
        return new(image,notices.AsReadOnly());
    }
}
