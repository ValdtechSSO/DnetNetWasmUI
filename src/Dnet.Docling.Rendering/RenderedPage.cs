using Dnet.Photon;

namespace Dnet.Docling;

/// <summary>Pixel rectangle relative to the upper left of an unrotated page.</summary>
public readonly record struct PageRegion(int X, int Y, int Width, int Height);

/// <summary>Immutable page raster after clockwise page rotation.</summary>
public sealed class RenderedPage
{
    private readonly PhotonImage image;

    internal RenderedPage(PhotonImage image, PageRegion region, int outlined, int positioned)
    {
        this.image = image;
        Region = region;
        OutlinedWords = outlined;
        PositionedWords = positioned;
    }

    /// <summary>Requested area before rotation.</summary>
    public PageRegion Region { get; }
    /// <summary>Output width in pixels.</summary>
    public int Width => image.Width;
    /// <summary>Output height in pixels.</summary>
    public int Height => image.Height;
    /// <summary>Top-down, row-major RGBA8 pixels.</summary>
    public ReadOnlySpan<byte> Pixels => image.Pixels;
    /// <summary>Words painted using font outlines.</summary>
    public int OutlinedWords { get; }
    /// <summary>Positioned words processed, including those outside the region.</summary>
    public int PositionedWords { get; }
    /// <summary>Encodes this raster as PNG.</summary>
    public byte[] ToPng() => image.GetBytes();
}

/// <summary>Single-consumer least-recently-used cache for an immutable document snapshot.</summary>
public sealed class PageRenderCache
{
    private readonly record struct Key(int Page, double Scale, PageRegion? Area, int Samples);
    private readonly DoclingDocument document;
    private readonly int capacity;
    private readonly List<(Key Key, RenderedPage Image)> entries = [];
    private int used;

    /// <summary>Creates a cache with a byte limit for retained RGBA buffers.</summary>
    public PageRenderCache(DoclingDocument document, int capacity = 32 * 1024 * 1024)
    {
        this.document = document ?? throw new ArgumentNullException(nameof(document));
        this.capacity = capacity >= 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
    }

    /// <summary>Returns a cached raster or renders a new page or region.</summary>
    public RenderedPage RenderPage(int number, double scale = 1, PageRegion? region = null, int samples = 8)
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
        var image = document.RenderPage(number,scale,region,samples);
        int size = image.Pixels.Length;
        if (size > capacity) return image;
        while (used > capacity-size || entries.Count >= 128)
        {
            used -= entries[0].Image.Pixels.Length;
            entries.RemoveAt(0);
        }
        entries.Add((key,image));
        used += size;
        return image;
    }
}
