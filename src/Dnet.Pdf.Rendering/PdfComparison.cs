using Dnet.Docling;
using Dnet.Image;

namespace Dnet.Pdf.Rendering;

/// <summary>One positional page comparison. Missing pages have null text. The optional PNG highlights
/// changed pixels in red on a white background. Bounds refer to the top-left display raster.</summary>
public sealed record PdfPageDifference(int PageIndex,string? BeforeText,string? AfterText,
    bool StructureChanged,int Width,int Height,int ChangedPixels,PixelBox? Bounds,byte[]? DifferencePng)
{
    /// <summary>Whether recovered text differs, including an added or removed page.</summary>
    public bool TextChanged=>BeforeText!=AfterText;
    /// <summary>Whether any of the three comparisons found a difference.</summary>
    public bool Changed=>TextChanged || StructureChanged || ChangedPixels!=0;
}

public sealed partial class PdfPreview
{
    /// <summary>Compares page count, outline destinations, field definitions and the recovered tag hierarchy.
    /// Use ComparePages for per-page geometry, text and pixels.</summary>
    public bool SameStructure(PdfPreview other)
    {
        ArgumentNullException.ThrowIfNull(other);
        static (string,int?,string?,string?,string?) Tag(DocumentStructureNode n)=>
            (n.Role,n.Parent?.Index,n.Title,n.Language,n.AlternativeText);
        static (string,string,int) Field(PdfFormField f)=>(f.Name,f.Kind,f.MaxLength);
        return PageCount==other.PageCount && model.Bookmarks.SequenceEqual(other.model.Bookmarks) &&
            model.Structure.Select(Tag).SequenceEqual(other.model.Structure.Select(Tag)) &&
            model.PdfFields.Select(Field).SequenceEqual(other.model.PdfFields.Select(Field));
    }

    /// <summary>Compares corresponding pages in order. The threshold is an inclusive per-channel
    /// tolerance. Pixels outside either page count as changed. Enumerate lazily to bound image memory.</summary>
    public IEnumerable<PdfPageDifference> ComparePages(PdfPreview other,double scale=1,byte tolerance=0,
        bool includeMap=false,CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        cancellation.ThrowIfCancellationRequested();
        var left=model.Blocks.ToLookup(b=>b.PageNumber);
        var right=other.model.Blocks.ToLookup(b=>b.PageNumber);
        for (int i=0;i<Math.Max(PageCount,other.PageCount);i++)
        {
            cancellation.ThrowIfCancellationRequested();
            DocumentPage? a=i<PageCount ? model.Pages[i] : null;
            DocumentPage? b=i<other.PageCount ? other.model.Pages[i] : null;
            var before=left[i+1].ToArray();
            var after=right[i+1].ToArray();
            bool structure=a==null || b==null || a.Width!=b.Width || a.Height!=b.Height ||
                a.Rotation!=b.Rotation || a.Shapes.Count!=b.Shapes.Count || before.Length!=after.Length;
            for (int j=0;!structure && j<before.Length;j++)
            {
                var old=before[j];
                var current=after[j];
                structure=old.Kind!=current.Kind || old.HeadingLevel!=current.HeadingLevel ||
                    !old.Rows.Select(r=>r.Count).SequenceEqual(current.Rows.Select(r=>r.Count));
            }
            static string Text(DocumentBlock[] blocks)=>string.Join("\n",blocks.Select(block=>block.Rows.Count==0
                ? block.Text : string.Join("\n",block.Rows.Select(row=>string.Join("\t",row)))));
            var first=a==null ? null : Render(i,scale);
            cancellation.ThrowIfCancellationRequested();
            var second=b==null ? null : other.Render(i,scale);
            yield return ComparePixels(i,first,second,a==null ? null : Text(before),b==null ? null : Text(after),
                structure,tolerance,includeMap,cancellation);
        }
    }

    private static PdfPageDifference ComparePixels(int index,RenderedPage? a,RenderedPage? b,
        string? before,string? after,bool structure,byte tolerance,bool includeMap,CancellationToken cancellation)
    {
        int w=Math.Max(a?.Width ?? 0,b?.Width ?? 0),h=Math.Max(a?.Height ?? 0,b?.Height ?? 0);
        if ((long)w*h>16000000) throw new InvalidDataException("Comparison exceeds 16 million pixels.");
        var pixels=includeMap ? new byte[4*w*h] : null;
        int left=w,top=h,right=-1,bottom=-1,count=0;
        for (int y=0;y<h;y++)
        {
            cancellation.ThrowIfCancellationRequested();
            var rowA=a!=null && y<a.Height ? a.Pixels.Slice(4*y*a.Width,a.Width*4) : default;
            var rowB=b!=null && y<b.Height ? b.Pixels.Slice(4*y*b.Width,b.Width*4) : default;
            for (int x=0;x<w;x++)
            {
                int k=4*x;
                bool changed=(k<rowA.Length)!=(k<rowB.Length);
                if (k<rowA.Length && k<rowB.Length)
                    for (int c=0;c<4;c++)
                        if (Math.Abs(rowA[k+c]-rowB[k+c])>tolerance) { changed=true;break; }
                if (changed)
                {
                    left=Math.Min(left,x); top=Math.Min(top,y);
                    right=Math.Max(right,x); bottom=y; count++;
                }
                if (pixels!=null)
                {
                    int offset=y*4*w+k;
                    pixels[offset]=pixels[offset+3]=255;
                    pixels[offset+1]=pixels[offset+2]=changed ? (byte)0 : (byte)255;
                }
            }
        }
        byte[]? png=pixels==null ? null : new ImageDocument(new RgbaImage(pixels,w,h)).Encode(ImageFileFormat.Png);
        return new(index,before,after,structure,w,h,count,
            count==0 ? null : new PixelBox(left,top,right-left+1,bottom-top+1),png);
    }
}
