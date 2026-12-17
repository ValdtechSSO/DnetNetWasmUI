using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

/// <summary>A new standalone PDF and the zero-based pages that required rasterization.</summary>
public sealed record PdfRedactionResult(byte[] Content,IReadOnlyList<int> RasterizedPages);

public sealed partial class PdfPreview
{
    /// <summary>Replaces selected LayoutBlocks on one page as a single paragraph in a top-left,
    /// unrotated rectangle in points. Preserves surrounding composition and wraps at word boundaries.
    /// Fails on overflow or overlap with other text. Review graphics and reading order. Not redaction.</summary>
    public PdfDocument RewriteParagraph(IReadOnlyList<int> blocks,DocumentBox area,string text,byte[] regular,
        byte[]? bold=null,double? fontSize=null,double lineSpacing=1.2,CancellationToken cancellation=default)
    {
        ValidateWords(null,cancellation);
        var result=new PdfDocument();
        var painter=new PdfDocument.RecoveredText(result,regular,bold,true);
        var edited=painter.Paragraph(model,blocks,area,text,fontSize,lineSpacing,cancellation);
        painter.Compose(edited,null,Decode,cancellation);
        return result;
    }

    /// <summary>Removes reviewed whole words and intersecting words from a new, unsigned copy.
    /// Rebuilds simple paths and selectable text with a caller-provided font. Complex pages use
    /// masked pixels. Verify all regions visually. Does not discover other copies of the information.</summary>
    public PdfRedactionResult RedactWords(IEnumerable<PdfWordMatch> reviewed,byte[] regular,
        double paddingPoints=1,double rasterScale=2,CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!(paddingPoints>=0 && paddingPoints<=100 && rasterScale>=.25 && rasterScale<=8))
            throw new ArgumentOutOfRangeException(nameof(paddingPoints));
        var selected=reviewed.Take(4097).ToArray();
        if (selected.Length is 0 or >4096) throw new ArgumentException("Expected 1–4096 matches.",nameof(reviewed));
        var unknown=selected.ToHashSet();
        unknown.ExceptWith(LocatedWords());
        if (unknown.Count!=0) throw new ArgumentException("Expected matches from this preview.",nameof(reviewed));
        var zones=new Dictionary<int,List<DocumentBox>>();
        var masks=new Dictionary<int,List<PdfWordMatch>>();
        foreach (var m in selected.Distinct())
        {
            var page=model.Pages[m.PageIndex];
            double x=m.Left,y=m.Top,r=m.Right,b=m.Bottom;
            var (left,top,right,bottom)=page.Rotation switch
            {
                90=>(y,1-r,b,1-x),180=>(1-r,1-b,1-x,1-y),270=>(1-b,x,1-y,r),_=>(x,y,r,b)
            };
            if (!zones.TryGetValue(m.PageIndex,out var list))
            {
                zones[m.PageIndex]=list=[];
                masks[m.PageIndex]=[];
            }
            list.Add(new(Math.Max(0,left*page.Width-paddingPoints),Math.Max(0,top*page.Height-paddingPoints),
                Math.Min(page.Width,right*page.Width+paddingPoints),Math.Min(page.Height,bottom*page.Height+paddingPoints)));
            masks[m.PageIndex].Add(m);
        }
        var rasterized=new List<int>();
        var output=PdfDocument.Redacted(model,regular,zones,(doc,index)=>
        {
            var pixels=Render(index,rasterScale);
            int pad=(int)Math.Ceiling(paddingPoints*rasterScale);
            var boxes=masks.GetValueOrDefault(index)?.Select(m=>m.Bounds(pixels.Width,pixels.Height,pad)).ToArray();
            AddRaster(doc,pixels,index,boxes ?? []);
            rasterized.Add(index);
        },cancellation);
        cancellation.ThrowIfCancellationRequested();
        return new(output.Save(),rasterized);
    }
}
