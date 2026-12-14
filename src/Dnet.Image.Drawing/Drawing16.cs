namespace Dnet.Image.Drawing;

/// <summary>A full-precision colour at a normalized position along a gradient.</summary>
public readonly record struct GradientStop16(double Offset, Rgba64 Colour);

public sealed partial class DrawingBrush
{
    private readonly GradientStop16[]? stops16;
    private readonly ushort[]? tile16;
    private readonly int tileWidth, tileHeight;
    internal bool Is16Bit => stops16 != null || tile16 != null;

    private DrawingBrush(Kind kind, double x, double y, double u, double v, GradientStop16[] stops)
        : this(kind, x, y, u, v, ValidateOffsets(stops)) => stops16 = stops.AsSpan().ToArray();

    private static GradientStop[] ValidateOffsets(GradientStop16[] stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        var offsets = new GradientStop[stops.Length];
        for (int i = 0; i < stops.Length; i++) offsets[i] = new(stops[i].Offset, default);
        return offsets;
    }

    private DrawingBrush(DrawingCanvas canvas, int x, int y)
    {
        kind = Kind.Pattern;
        tile16 = canvas.Snapshot16();
        tileWidth = canvas.Width;
        tileHeight = canvas.Height;
        this.x = x;
        this.y = y;
    }

    /// <summary>Create a full-precision solid fill.</summary>
    public static DrawingBrush Solid16(Rgba64 colour) =>
        new(Kind.Solid, 0, 0, 1, 0, new GradientStop16[] { new(0, colour), new(1, colour) });

    /// <summary>Use an RGBA16 colour wherever a brush is accepted.</summary>
    public static implicit operator DrawingBrush(Rgba64 colour) => Solid16(colour);

    /// <summary>Interpolate full-precision colours in premultiplied space along a line.</summary>
    public static DrawingBrush Linear16(double x1, double y1, double x2, double y2, params GradientStop16[] stops)
    {
        double dx = x2 - x1, dy = y2 - y1, square = dx * dx + dy * dy;
        return new(Kind.Linear, x1, y1, dx / square, dy / square, stops);
    }

    /// <summary>Interpolate full-precision colours along a radius.</summary>
    public static DrawingBrush Radial16(double x, double y, double radius, params GradientStop16[] stops)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        return new(Kind.Radial, x, y, 1 / radius, 0, stops);
    }

    /// <summary>Tile an independent, full-precision canvas snapshot.</summary>
    public static DrawingBrush Pattern16(DrawingCanvas tile, int offsetX = 0, int offsetY = 0) => new(tile, offsetX, offsetY);

    internal Rgba64 Sample16(double px, double py)
    {
        if (MapCoordinates != null) (px, py) = MapCoordinates(px, py);
        double dx = px - x, dy = py - y;
        if (tile16 != null)
        {
            int p = 4 * (Wrap(dy, tileHeight) * tileWidth + Wrap(dx, tileWidth));
            return new(tile16[p], tile16[p + 1], tile16[p + 2], tile16[p + 3]);
        }
        if (kind is Kind.Solid or Kind.Pattern)
            return stops16 == null ? Rgba64.FromRgba(Sample(px, py)) : stops16[0].Colour;
        double t = kind == Kind.Linear ? dx * u + dy * v : Math.Sqrt(dx * dx + dy * dy) * u;
        Rgba64 At(int i) => stops16 == null ? Rgba64.FromRgba(stops[i].Colour) : stops16[i].Colour;
        if (t <= stops[0].Offset) return At(0);
        if (t >= stops[^1].Offset) return At(stops.Length - 1);
        int right = 1;
        while (stops[right].Offset < t) right++;
        double w = (t - stops[right - 1].Offset) / (stops[right].Offset - stops[right - 1].Offset);
        var a = At(right - 1);
        var b = At(right);
        double wa = a.Alpha * (1 - w), wb = b.Alpha * w, alpha = wa + wb;
        if (alpha < .5) return default;
        ushort Mix(ushort start, ushort end) => (ushort)((start * wa + end * wb) / alpha + .5);
        return new(Mix(a.Red, b.Red), Mix(a.Green, b.Green), Mix(a.Blue, b.Blue), (ushort)(alpha + .5));
    }
}

public sealed partial class DrawingCanvas
{
    /// <summary>Fill a circle with any full-precision brush.</summary>
    public void FillCircle(double x, double y, double radius, DrawingBrush brush) =>
        FillEllipse(x, y, radius, radius, brush);

    /// <summary>Draw a line with a full-precision brush and round caps.</summary>
    public void DrawLine(double x1, double y1, double x2, double y2, double width, DrawingBrush brush) =>
        DrawPath(new DrawingPath().MoveTo(x1, y1).LineTo(x2, y2), width, brush);

    /// <summary>Composite RGBA16 pixels with optional single-channel opacity mask in source coordinates.</summary>
    public void DrawImage16(ReadOnlySpan<ushort> rgba, int width, int height, int x, int y,
        double opacity = 1, ReadOnlySpan<ushort> mask = default)
    {
        if (width <= 0 || height <= 0 || (long)width * height * 4 != rgba.Length)
            throw new ArgumentException("Expected full RGBA16 samples.", nameof(rgba));
        if (!mask.IsEmpty && mask.Length != width * height) throw new ArgumentException("Expected one sample per pixel.", nameof(mask));
        if (!(opacity >= 0 && opacity <= 1)) throw new ArgumentOutOfRangeException(nameof(opacity));
        if (wide != null && rgba.Overlaps(wide)) rgba = rgba.ToArray();
        if (wide != null && mask.Overlaps(wide)) mask = mask.ToArray();
        Blit([], width, height, x, y, opacity, null, wideData: rgba, alphaMask: mask);
    }
}
