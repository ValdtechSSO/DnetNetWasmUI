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

/// <summary>One aligned pair. A null index indicates an insertion or deletion. Difference.PageIndex
/// is the row index in the comparison. Source indices start at zero.</summary>
public sealed record PdfAlignedDifference(int? BeforeIndex,int? AfterIndex,PdfPageDifference Difference);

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
            yield return ComparePair(other,i,i,i,left,right,scale,tolerance,includeMap,cancellation);
    }

    /// <summary>Aligns pages using exact nonempty text that occurs once on each side.
    /// Uses an ordered subset of those matches and pairs intervening pages by position.
    /// Repeated, moved or image-only pages can be ambiguous. Pixels and geometry are always compared.</summary>
    public IEnumerable<PdfAlignedDifference> CompareAlignedPages(PdfPreview other,double scale=1,byte tolerance=0,
        bool includeMap=false,CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        cancellation.ThrowIfCancellationRequested();
        var left=model.Blocks.ToLookup(b=>b.PageNumber);
        var right=other.model.Blocks.ToLookup(b=>b.PageNumber);
        Dictionary<string,int> Unique(ILookup<int?,DocumentBlock> pages)
        {
            var keys=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach (var group in pages)
            {
                cancellation.ThrowIfCancellationRequested();
                if (group.Key is not int page || page<1) continue;
                string text=PageText(group);
                if (!string.IsNullOrWhiteSpace(text) && !keys.TryAdd(text,page-1)) keys[text]=-1;
            }
            return keys;
        }
        var old=Unique(left);
        var current=Unique(right);
        // Longest increasing subsequence of matching right-side indices. Avoid a page-count squared matrix.
        var candidates=new List<(int Left,int Right,int Previous)>();
        var tails=new List<int>();
        foreach (var (text,x) in old.OrderBy(pair=>pair.Value))
        {
            if (x<0 || !current.TryGetValue(text,out int y) || y<0) continue;
            int lo=0,hi=tails.Count;
            while (lo<hi)
            {
                int mid=(lo+hi)/2;
                if (candidates[tails[mid]].Right<y) lo=mid+1;
                else hi=mid;
            }
            candidates.Add((x,y,lo==0 ? -1 : tails[lo-1]));
            if (lo==tails.Count) tails.Add(candidates.Count-1);
            else tails[lo]=candidates.Count-1;
        }
        var anchors=new Stack<(int Left,int Right)>();
        anchors.Push((PageCount,other.PageCount));
        for (int k=tails.Count==0 ? -1 : tails[^1];k>=0;k=candidates[k].Previous)
            anchors.Push((candidates[k].Left,candidates[k].Right));
        int a=0,b=0,row=0;
        PdfAlignedDifference Pair(int? x,int? y) => new(x,y,ComparePair(other,row++,x ?? PageCount,
            y ?? other.PageCount,left,right,scale,tolerance,includeMap,cancellation));
        foreach (var (x,y) in anchors)
        {
            while (a<x || b<y) yield return Pair(a<x ? a++ : null,b<y ? b++ : null);
            if (x<PageCount) yield return Pair(a++,b++);
        }
    }

    private PdfPageDifference ComparePair(PdfPreview other,int i,int x,int y,ILookup<int?,DocumentBlock> left,
        ILookup<int?,DocumentBlock> right,double scale,byte tolerance,bool includeMap,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        DocumentPage? a=x<PageCount ? model.Pages[x] : null;
        DocumentPage? b=y<other.PageCount ? other.model.Pages[y] : null;
        var before=left[x+1].ToArray();
        var after=right[y+1].ToArray();
        bool structure=a==null || b==null || a.Width!=b.Width || a.Height!=b.Height ||
            a.Rotation!=b.Rotation || a.Shapes.Count!=b.Shapes.Count || before.Length!=after.Length;
        for (int j=0;!structure && j<before.Length;j++)
        {
            var old=before[j];
            var current=after[j];
            structure=old.Kind!=current.Kind || old.HeadingLevel!=current.HeadingLevel ||
                !old.Rows.Select(r=>r.Count).SequenceEqual(current.Rows.Select(r=>r.Count));
        }
        var first=a==null ? null : Render(x,scale);
        cancellation.ThrowIfCancellationRequested();
        var second=b==null ? null : other.Render(y,scale);
        return ComparePixels(i,first,second,a==null ? null : PageText(before),b==null ? null : PageText(after),
            structure,tolerance,includeMap,cancellation);
    }

    private static string PageText(IEnumerable<DocumentBlock> blocks)=>string.Join("\n",blocks.Select(block=>block.Rows.Count==0
        ? block.Text : string.Join("\n",block.Rows.Select(row=>string.Join("\t",row)))));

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
