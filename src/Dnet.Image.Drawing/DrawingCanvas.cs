namespace Dnet.Image.Drawing;

/// <summary>A mutable RGBA drawing surface. Shapes and images use source-over compositing and clip to the canvas.</summary>
public sealed partial class DrawingCanvas
{
    private readonly byte[] pixels;
    internal ReadOnlySpan<byte> Pixels8 => pixels;
    private readonly ushort[]? wide;

    /// <summary>True when the backing surface has 16 bits per channel.</summary>
    public bool Is16Bit => wide != null;

    /// <summary>Borrow the writable RGBA16 surface for compositing, including typography.</summary>
    public Span<ushort> Pixels16 => wide ?? throw new InvalidOperationException("Expected a 16-bit canvas.");

    /// <summary>Create an RGBA16 surface, optionally copying a complete interleaved buffer.</summary>
    public static DrawingCanvas Create16(int width, int height, ReadOnlySpan<ushort> source = default)
    {
        var canvas = new DrawingCanvas(width, height, true);
        if (!source.IsEmpty)
        {
            if (source.Length != canvas.Pixels16.Length) throw new ArgumentException("Expected a full RGBA16 frame.", nameof(source));
            source.CopyTo(canvas.Pixels16);
        }
        return canvas;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }
    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>Create a transparent canvas.</summary>
    public DrawingCanvas(int width, int height) : this(width, height, false) { }

    private DrawingCanvas(int width, int height, bool highPrecision)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        int length = checked(width * height * 4);
        pixels = highPrecision ? [] : new byte[length];
        if (highPrecision) wide = new ushort[length];
    }

    /// <summary>Copy an existing image into a new canvas.</summary>
    public DrawingCanvas(RgbaImage source) : this(source.Width, source.Height) => source.Pixels.CopyTo(pixels);

    /// <summary>Return an independent copy of the current canvas.</summary>
    public RgbaImage Snapshot()
    {
        if (wide == null) return new(pixels, Width, Height);
        var bytes = new byte[wide.Length];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = Rgba64.Round(wide[i]);
        return RgbaImage.TakeOwnership(bytes, Width, Height);
    }

    // For an 8-bit canvas that is dropped after drawing. The caller receives the pixel array
    // itself instead of a copy, so nothing may draw on this canvas afterwards.
    internal byte[] ReleasePixels() =>
        wide == null ? pixels : throw new InvalidOperationException("Expected an 8-bit canvas.");

    // The image adopts the pixels of a canvas that is dropped after drawing.
    internal RgbaImage Release() => RgbaImage.TakeOwnership(ReleasePixels(), Width, Height);

    // Writable pixels of an image that the caller created and that nothing else can reach yet.
    // A layer is finished in this array instead of in a copy of it.
    internal static byte[] PixelsOf(RgbaImage owned) => owned.Buffer;

    /// <summary>Copy all channels at 16 bits, expanding an 8-bit surface when necessary.</summary>
    public ushort[] Snapshot16()
    {
        if (wide != null) return wide.AsSpan().ToArray();
        var result = new ushort[pixels.Length];
        for (int i = 0; i < result.Length; i++) result[i] = (ushort)(pixels[i] * 257);
        return result;
    }

    /// <summary>Fill an axis-aligned rectangle specified by its top left corner and size.</summary>
    public void FillRectangle(int x, int y, int width, int height, Rgba colour)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        if (matrix != Identity)
        {
            FillPath(DrawingPath.Rectangle(x, y, width, height, 0), colour);
            return;
        }
        long right = Math.Min(Width, (long)x + width), bottom = Math.Min(Height, (long)y + height);
        if (clip == null && wide == null && colour.Alpha == 255 && right > Math.Max(x, 0))
        {
            int left = Math.Max(x, 0);
            for (int row = Math.Max(0, y); row < bottom; row++)
                FillOpaque(row * Width + left, (int)right - left, colour);
            return;
        }
        for (int row = Math.Max(0, y); row < bottom; row++)
        for (int col = Math.Max(0, x); col < right; col++)
            Paint((row * Width + col) * 4, colour);
    }

    /// <summary>Draw a clipped copy of another image with its top left corner at (x, y).</summary>
    public void DrawImage(RgbaImage source, int x, int y) =>
        Blit(source.Pixels, source.Width, source.Height, x, y, 1, null);

    /// <summary>Fill an antialiased circle. Coordinates are measured from the top left pixel edge.</summary>
    public void FillCircle(double x, double y, double radius, Rgba colour)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        if (matrix == Identity) Stroke(x, y, x, y, radius, colour);
        else FillEllipse(x, y, radius, radius, colour);
    }

    /// <summary>Draw an antialiased line with round end caps and a positive width in pixels.</summary>
    public void DrawLine(double x1, double y1, double x2, double y2, double width, Rgba colour)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        if (matrix == Identity) Stroke(x1, y1, x2, y2, width / 2, colour);
        else DrawPath(new DrawingPath().MoveTo(x1, y1).LineTo(x2, y2), width, colour);
    }

    private void Stroke(double x1, double y1, double x2, double y2, double radius, Rgba colour)
    {
        double dx = x2 - x1, dy = y2 - y1, lengthSquared = dx * dx + dy * dy;
        if (!double.IsFinite(lengthSquared) || !double.IsFinite(radius))
            throw new ArgumentException("Expected finite coordinates and stroke size.");
        int left = (int)Math.Clamp(Math.Min(x1, x2) - radius, 0, Width);
        int right = (int)Math.Clamp(Math.Ceiling(Math.Max(x1, x2) + radius), 0, Width);
        int top = (int)Math.Clamp(Math.Min(y1, y2) - radius, 0, Height);
        int bottom = (int)Math.Clamp(Math.Ceiling(Math.Max(y1, y2) + radius), 0, Height);
        for (int y = top; y < bottom; y++)
        for (int x = left; x < right; x++)
        {
            double u = x + 0.5 - x1, v = y + 0.5 - y1;
            double t = lengthSquared == 0 ? 0 : Math.Clamp((u * dx + v * dy) / lengthSquared, 0, 1);
            u -= t * dx;
            v -= t * dy;
            double coverage = Math.Clamp(radius + 0.5 - Math.Sqrt(u * u + v * v), 0, 1);
            if (wide != null)
            {
                var ink = Rgba64.FromRgba(colour);
                PaintWide((y * Width + x) * 4, ink with { Alpha = (ushort)(ink.Alpha * coverage + .5) });
                continue;
            }
            byte alpha = (byte)(colour.Alpha * coverage + 0.5);
            if (alpha != 0) Paint((y * Width + x) * 4, new Rgba(colour.Red, colour.Green, colour.Blue, alpha));
        }
    }

    private void PaintWide(int p, Rgba64 colour)
    {
        if (wide == null) Paint(p, colour.ToRgba());
        else colour.Over(wide, p, ClippedAlpha(p / 4, colour.Alpha));
    }

    private void Paint(int p, Rgba colour)
    {
        if (wide != null)
        {
            PaintWide(p, Rgba64.FromRgba(colour));
            return;
        }
        int alpha = Rgba64.Round(ClippedAlpha(p / 4, (ushort)(colour.Alpha * 257)));
        if (alpha == 0) return;
        if (alpha == 255)
        {
            pixels[p] = colour.Red;
            pixels[p + 1] = colour.Green;
            pixels[p + 2] = colour.Blue;
            pixels[p + 3] = 255;
            return;
        }
        int source = alpha * 255;
        int dest = pixels[p + 3] * (255 - alpha);
        int total = source + dest;
        byte Mix(int src, int dst) => (byte)((src * source + dst * dest + total / 2) / total);
        pixels[p] = Mix(colour.Red, pixels[p]);
        pixels[p + 1] = Mix(colour.Green, pixels[p + 1]);
        pixels[p + 2] = Mix(colour.Blue, pixels[p + 2]);
        pixels[p + 3] = (byte)((total + 127) / 255);
    }
}
