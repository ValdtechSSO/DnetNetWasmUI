using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

/// <summary>One rendered page in a virtual viewport. Page indices start at zero.</summary>
public sealed record PdfViewportPage(int Index,bool Visible,RenderedPage Image);

/// <summary>Indexes an unsigned PDF once and builds display artwork only for requested pages.
/// Single-threaded. The byte limit covers cached RGBA buffers, excluding the source, scratch and caller references.</summary>
public sealed class PdfVirtualViewer
{
    private readonly PdfDocument source;
    private readonly record struct Key(int Page,double Scale);
    private sealed record Entry(Key Key,RenderedPage Image,int Bytes);
    private readonly LinkedList<Entry> order=new();
    private readonly Dictionary<Key,LinkedListNode<Entry>> lookup=[];
    private readonly int capacity;

    /// <summary>Creates a viewer with a bounded least-recently-used cache. Zero disables caching.</summary>
    public PdfVirtualViewer(byte[] pdf,int capacity=16*1024*1024)
    {
        if (capacity<0) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity=capacity;
        source=PdfDocument.Open(pdf);
    }

    /// <summary>Total number of pages in the source.</summary>
    public int PageCount=>source.PageCount;
    /// <summary>Bytes held by the cached page rasters.</summary>
    public int CachedBytes { get; private set; }
    /// <summary>Number of cached page and scale combinations.</summary>
    public int CachedPages=>lookup.Count;
    /// <summary>Successful cache lookups since construction.</summary>
    public long CacheHits { get; private set; }
    /// <summary>Successful rasterizations since construction.</summary>
    public long RenderCount { get; private set; }

    /// <summary>Searches a page range in reading order without populating the raster cache.
    /// Each hit contains the displayed word rectangles for one occurrence.</summary>
    public IEnumerable<IReadOnlyList<PdfWordMatch>> Search(string query,int firstPage=0,int? pageCount=null,
        CancellationToken cancellation=default)
    {
        if ((uint)firstPage>=PageCount) throw new ArgumentOutOfRangeException(nameof(firstPage));
        int count=pageCount ?? PageCount-firstPage;
        if (count<=0 || count>PageCount-firstPage) throw new ArgumentOutOfRangeException(nameof(pageCount));
        using var stream=source.OpenOriginal();
        foreach (var match in PdfPreview.SearchPages(stream,query,firstPage,count,cancellation)) yield return match;
    }

    /// <summary>Drops cached rasters without invalidating previously returned images.</summary>
    public void ClearCache()
    {
        lookup.Clear();
        order.Clear();
        CachedBytes=0;
    }

    /// <summary>Renders one zero-based page at the specified pixels per point.</summary>
    public RenderedPage Render(int index,double scale=1,CancellationToken cancellation=default)
    {
        if ((uint)index>=PageCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        cancellation.ThrowIfCancellationRequested();
        var key=new Key(index,scale);
        if (lookup.TryGetValue(key,out var hit))
        {
            order.Remove(hit);
            order.AddFirst(hit);
            CacheHits++;
            return hit.Value.Image;
        }
        var single=source.CopyForViewing([index],cancellation);
        var image=new PdfPreview(single.Save(),0).Render(0,scale);
        cancellation.ThrowIfCancellationRequested();
        RenderCount++;
        int bytes=image.Pixels.Length;
        if (bytes>capacity) return image;
        while (order.Count>=128 || CachedBytes>capacity-bytes)
        {
            var last=order.Last!.Value;
            lookup.Remove(last.Key);
            order.RemoveLast();
            CachedBytes-=last.Bytes;
        }
        lookup.Add(key,order.AddFirst(new Entry(key,image,bytes)));
        CachedBytes+=bytes;
        return image;
    }

    /// <summary>Yields visible pages first, then alternating neighbors on both sides.
    /// Stop enumerating to avoid speculative work after a scroll. Up to 64 visible pages and 16 neighbors per side.</summary>
    public IEnumerable<PdfViewportPage> Viewport(int first,int count,double scale=1,int overscan=1,
        CancellationToken cancellation=default)
    {
        if ((uint)first>=PageCount || count is <1 or >64 || count>PageCount-first || overscan is <0 or >16)
            throw new ArgumentOutOfRangeException(nameof(first));
        int end=first+count;
        for (int i=first;i<end;i++) yield return new(i,true,Render(i,scale,cancellation));
        for (int n=0;n<overscan;n++)
        {
            if (end+n<PageCount) yield return new(end+n,false,Render(end+n,scale,cancellation));
            if (first>n) yield return new(first-1-n,false,Render(first-1-n,scale,cancellation));
        }
    }
}
