using System.Runtime.InteropServices;
using Dnet.Image;

namespace Dnet.Docling;

/// <summary>Pixel rectangle relative to the upper left of an unrotated page.</summary>
public readonly record struct PageRegion(int X, int Y, int Width, int Height);

/// <summary>Immutable page raster after clockwise page rotation.</summary>
public sealed class RenderedPage
{
    private readonly RgbaImage? rotated;
    // Only the Lab may recycle an unrotated buffer after private cache eviction.
    // Public callers always receive independent snapshots.
    internal byte[]? Buffer { get; }

    internal RenderedPage(byte[] pixels, int rotation, PageRegion region, int outlined, int positioned)
    {
        if (rotation == 0) Buffer = pixels;
        else if (rotation is 90 or 180 or 270)
        {
            // Exact PDF quarter turns need only a pixel permutation. Passing through
            // the general shear stage can shift a row and introduce transparent edges.
            int width=region.Width,height=region.Height;
            var bytes=new byte[pixels.Length];
            var source=MemoryMarshal.Cast<byte,uint>(pixels.AsSpan());
            var target=MemoryMarshal.Cast<byte,uint>(bytes.AsSpan());
            if (rotation==180)
            {
                source.CopyTo(target);
                target.Reverse();
                rotated=RgbaImage.TakeOwnership(bytes,width,height);
            }
            else
            {
                int step=rotation==90 ? height : -height;
                for (int y=0;y<height;y++)
                {
                    int at=rotation==90 ? height-1-y : (width-1)*height+y;
                    for (int x=0;x<width;x++,at+=step) target[at]=source[y*width+x];
                }
                rotated=RgbaImage.TakeOwnership(bytes,height,width);
            }
        }
        else rotated = Transform.Rotate(RgbaImage.TakeOwnership(pixels,region.Width,region.Height),rotation);
        Region = region;
        OutlinedWords = outlined;
        PositionedWords = positioned;
    }

    /// <summary>Requested area before rotation.</summary>
    public PageRegion Region { get; }
    /// <summary>Output width in pixels.</summary>
    public int Width => rotated?.Width ?? Region.Width;
    /// <summary>Output height in pixels.</summary>
    public int Height => rotated?.Height ?? Region.Height;
    /// <summary>Top-down, row-major RGBA8 pixels.</summary>
    public ReadOnlySpan<byte> Pixels => rotated == null ? Buffer : rotated.Pixels;
    /// <summary>Words painted using font outlines.</summary>
    public int OutlinedWords { get; }
    /// <summary>Positioned words processed, including those outside the region.</summary>
    public int PositionedWords { get; }
    /// <summary>Encodes this raster as PNG.</summary>
    public byte[] ToPng() => PdfImage.PagePng(Pixels,Width,Height);
}

/// <summary>Single-consumer least-recently-used cache for an immutable document snapshot.
/// It also keeps the clip, group and mask buffers of its latest render for the next page.</summary>
public sealed class PageRenderCache
{
    private readonly record struct Key(int Page, double Scale, PageRegion? Area, int Samples);
    private readonly DoclingDocument document;
    private readonly int capacity;
    private readonly List<(Key Key, RenderedPage Image)> entries = [];
    private readonly PageScratch scratch;
    private int used;

    /// <summary>Creates a cache with a byte limit for retained RGBA buffers.
    /// Working buffers kept between renders have a separate limit of the same size.</summary>
    public PageRenderCache(DoclingDocument document, int capacity = 32 * 1024 * 1024)
    {
        this.document = document ?? throw new ArgumentNullException(nameof(document));
        this.capacity = capacity >= 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        scratch = new PageScratch(capacity);
    }

    /// <summary>Returns a cached raster or renders a new page or region.</summary>
    public RenderedPage RenderPage(int number, double scale = 1, PageRegion? region = null, int samples = 8)
        => RenderPageCore(number,scale,region,samples,null,false);

    internal RenderedPage RenderPageCore(int number,double scale,PageRegion? region,int samples,byte[]? reusable,bool recycle)
    {
        var key = new Key(number,scale,region,samples);
        for (int i = entries.Count-1; i >= 0; i--)
        {
            var entry = entries[i];
            if (entry.Key != key) continue;
            entries.RemoveAt(i);
            entries.Add(entry);
            return entry.Image;
        }
        if (number < 1 || number > document.Pages.Count) throw new ArgumentOutOfRangeException(nameof(number));
        var image = DocumentRendering.Render(document,number,document.Pages[number-1],scale,region,samples,null,reusable,recycle ? this : null,scratch);
        int size = image.Pixels.Length;
        if (size > capacity) return image;
        MakeRoom(size);
        entries.Add((key,image));
        used += size;
        return image;
    }

    // Only the worker owns all references to these pages. Reclaim matching
    // storage before allocation, never while the entry is still reachable.
    internal byte[]? MakeRoom(int size)
    {
        if (size > capacity) return null;
        byte[]? buffer = null;
        while (used > capacity-size || entries.Count >= 128)
        {
            var image = entries[0].Image;
            entries.RemoveAt(0);
            used -= image.Pixels.Length;
            if (image.Buffer?.Length == size) buffer = image.Buffer;
        }
        return buffer;
    }
}
