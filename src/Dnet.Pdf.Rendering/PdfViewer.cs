using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

/// <summary>A word located on a zero-based page. Bounds are fractions of the rotated display from the top left.</summary>
public readonly record struct PdfWordMatch(int PageIndex,string Text,double Left,double Top,double Right,double Bottom)
{
    /// <summary>Rounds outwards to rendered pixels, optionally adding padding on each side.</summary>
    public PixelBox Bounds(int width,int height,int padding = 0)
    {
        if (!(Left>=0 && Left<Right && Right<=1 && Top>=0 && Top<Bottom && Bottom<=1) ||
            padding is <0 or >4096 || width is <1 or >1000000 || height is <1 or >1000000)
            throw new ArgumentOutOfRangeException(nameof(PdfWordMatch));
        int x = Math.Max(0,(int)Math.Floor(Left*width)-padding);
        int y = Math.Max(0,(int)Math.Floor(Top*height)-padding);
        return new(x,y,Math.Min(width,(int)Math.Ceiling(Right*width)+padding)-x,
            Math.Min(height,(int)Math.Ceiling(Bottom*height)+padding)-y);
    }
}

public sealed partial class PdfPreview
{
    /// <summary>Number of pages in this snapshot.</summary>
    public int PageCount => model.Pages.Count;

    /// <summary>Suggests locations in the extracted text. Ignores case and returns whole word boxes
    /// for substring hits. Does not detect text in pixels or guarantee discovery of sensitive material.</summary>
    public IEnumerable<PdfWordMatch> FindWords(string query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        return LocatedWords().Where(word=>word.Text.Contains(query,StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Returns the word rectangles for each whole phrase on a single page in extracted order.
    /// Results are suggestions for review. Punctuation is significant and case is ignored.</summary>
    public IEnumerable<IReadOnlyList<PdfWordMatch>> FindPhrase(string phrase)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phrase);
        if (phrase.Length>4096) throw new ArgumentOutOfRangeException(nameof(phrase));
        string[] words=phrase.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if (words.Length>64) throw new ArgumentOutOfRangeException(nameof(phrase));
        return Phrases(LocatedWords(),words);
    }

    private static IEnumerable<IReadOnlyList<PdfWordMatch>> Phrases(IEnumerable<PdfWordMatch> source,string[] words)
    {
        var window=new Queue<PdfWordMatch>();
        int page=-1;
        foreach (var word in source)
        {
            if (word.PageIndex!=page) { window.Clear(); page=word.PageIndex; }
            window.Enqueue(word);
            if (window.Count<words.Length) continue;
            if (window.Select(w=>w.Text).SequenceEqual(words,StringComparer.OrdinalIgnoreCase))
                yield return window.ToArray();
            window.Dequeue();
        }
    }

    private IEnumerable<PdfWordMatch> LocatedWords()
    {
        foreach (var block in model.Blocks)
        {
            if (block.PageNumber is not int number || number<1 || number>PageCount) continue;
            foreach (var match in Locate(model.Pages[number-1],block)) yield return match;
        }
    }

    private static IEnumerable<PdfWordMatch> Locate(DocumentPage page,DocumentBlock block)
    {
        foreach (var word in block.Words)
        {
            var box = word.Box;
            double l = Math.Clamp(box.Left/page.Width,0,1), r = Math.Clamp(box.Right/page.Width,0,1);
            double t = Math.Clamp(box.Top/page.Height,0,1), b = Math.Clamp(box.Bottom/page.Height,0,1);
            if (!(l<r && t<b)) continue;
            var (x,y,right,bottom) = page.Rotation switch
            {
                90 => (1-b,l,1-t,r),
                180 => (1-r,1-b,1-l,1-t),
                270 => (t,1-r,b,1-l),
                _ => (l,t,r,b)
            };
            yield return new(page.Number-1,word.Text,x,y,right,bottom);
        }
    }

    /// <summary>Searches up to pageCount pages from a zero-based start. A single term matches substrings,
    /// multiple terms match whole consecutive words on one page. Holds the stream position during enumeration
    /// and restores it on disposal. Uses the same input and physical read budgets as RenderPage.</summary>
    public static IEnumerable<IReadOnlyList<PdfWordMatch>> SearchPages(Stream source,string query,
        int firstPage=0,int pageCount=int.MaxValue,CancellationToken cancellation=default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (firstPage<0 || pageCount<1 || query.Length>4096) throw new ArgumentOutOfRangeException();
        var terms=query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length>64) throw new ArgumentOutOfRangeException(nameof(query));
        foreach (var (page,blocks) in PdfDocument.SearchRange(source,firstPage,pageCount,cancellation))
        {
            var words=blocks.SelectMany(block=>Locate(page,block));
            if (terms.Length==1)
            {
                foreach (var word in words)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (word.Text.Contains(terms[0],StringComparison.OrdinalIgnoreCase)) yield return new[]{word};
                }
            }
            else foreach (var hit in Phrases(words,terms))
            {
                cancellation.ThrowIfCancellationRequested();
                yield return hit;
            }
        }
    }

    /// <summary>Rasterizes every page and paints the reviewed rectangles black. Use matches from this snapshot.
    /// Inspect the output visually before sharing it. Only supplied regions are covered.</summary>
    public byte[] MaskedDocument(IEnumerable<PdfWordMatch> reviewed,double scale = 1,int padding = 2,
        CancellationToken cancellation = default)
    {
        var selected = new Dictionary<int,List<PdfWordMatch>>();
        int count = 0;
        foreach (var item in reviewed)
        {
            cancellation.ThrowIfCancellationRequested();
            if (++count>4096 || (uint)item.PageIndex>=PageCount) throw new ArgumentOutOfRangeException(nameof(reviewed));
            if (!selected.TryGetValue(item.PageIndex,out var list)) selected[item.PageIndex] = list = [];
            list.Add(item);
        }
        if (count==0) throw new ArgumentException("Expected reviewed regions.",nameof(reviewed));
        var result = new PdfDocument();
        for (int i=0;i<PageCount;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var page = Render(i,scale);
            PixelBox[] masks = selected.TryGetValue(i,out var entries)
                ? entries.Select(m=>m.Bounds(page.Width,page.Height,padding)).ToArray() : [];
            AddRaster(result,page,i,masks);
        }
        cancellation.ThrowIfCancellationRequested();
        return result.Save();
    }
}

/// <summary>Reusable viewer state for a PDF snapshot. Page indices start at zero.</summary>
public sealed class PdfViewer
{
    /// <summary>Creates a viewer with a bounded render cache.</summary>
    public PdfViewer(byte[] pdf,int capacity = 16*1024*1024) => Preview = new(pdf,capacity);

    /// <summary>Read-only snapshot for search, regional rendering and export.</summary>
    public PdfPreview Preview { get; }
    /// <summary>Last successfully rendered page index.</summary>
    public int PageIndex { get; private set; }
    /// <summary>Last successfully rendered scale in pixels per point.</summary>
    public double Scale { get; private set; } = 1;

    /// <summary>Renders a page and commits navigation only after successful rendering.</summary>
    public RenderedPage Navigate(int index,double scale = 1)
    {
        if ((uint)index>=Preview.PageCount) throw new ArgumentOutOfRangeException(nameof(index));
        var page = Preview.Render(index,scale);
        PageIndex = index;
        Scale = scale;
        return page;
    }

    /// <summary>Finds the next page matching a word, wrapping to the first page. Returns -1 if absent.</summary>
    public int FindNextPage(string query,int? after = null)
    {
        int origin = after ?? PageIndex;
        if ((uint)origin>=Preview.PageCount) throw new ArgumentOutOfRangeException(nameof(after));
        int first = int.MaxValue, next = int.MaxValue;
        var hits=query.Any(char.IsWhiteSpace) ? Preview.FindPhrase(query).Select(p=>p[0]) : Preview.FindWords(query);
        foreach (var match in hits)
        {
            first = Math.Min(first,match.PageIndex);
            if (match.PageIndex>origin) next = Math.Min(next,match.PageIndex);
        }
        return next<int.MaxValue ? next : first<int.MaxValue ? first : -1;
    }
}
