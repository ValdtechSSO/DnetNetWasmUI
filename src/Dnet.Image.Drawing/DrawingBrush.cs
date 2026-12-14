namespace Dnet.Image.Drawing;

/// <summary>A colour at a normalized position along a gradient.</summary>
public readonly record struct GradientStop(double Offset, Rgba Colour);

/// <summary>Immutable fill or stroke sampled at pixel centres in user coordinates.</summary>
public sealed partial class DrawingBrush
{
    private enum Kind { Solid, Linear, Radial, Pattern }
    private readonly Kind kind;
    private readonly Rgba colour;
    internal Rgba? OpaqueSolid => kind == Kind.Solid && !Is16Bit && colour.Alpha == 255 ? colour : null;
    private readonly double x, y, u, v;
    private readonly GradientStop[] stops = [];
    private readonly RgbaImage? tile;

    private DrawingBrush(Rgba colour) => this.colour = colour;

    private DrawingBrush(RgbaImage tile, int x, int y, bool owned = false)
    {
        kind = Kind.Pattern;
        this.tile = owned ? tile : new RgbaImage(tile.Pixels, tile.Width, tile.Height);
        this.x = x;
        this.y = y;
    }

    private DrawingBrush(Kind kind, double x, double y, double u, double v, GradientStop[] stops)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(u) || !double.IsFinite(v)
            || (u == 0 && v == 0)) throw new ArgumentException("Expected a finite gradient with positive length.");
        ArgumentNullException.ThrowIfNull(stops);
        if (stops.Length < 2) throw new ArgumentException("Supply at least two stops.", nameof(stops));
        double last = -1;
        foreach (var stop in stops)
        {
            if (!(stop.Offset >= 0 && stop.Offset <= 1 && stop.Offset > last))
                throw new ArgumentException("Expected strictly increasing offsets between zero and one.", nameof(stops));
            last = stop.Offset;
        }
        this.kind = kind;
        this.x = x;
        this.y = y;
        this.u = u;
        this.v = v;
        this.stops = stops.AsSpan().ToArray();
    }

    /// <summary>Create a solid colour brush.</summary>
    public static DrawingBrush Solid(Rgba colour) => new(colour);

    /// <summary>Use a colour wherever a brush is accepted.</summary>
    public static implicit operator DrawingBrush(Rgba colour) => Solid(colour);

    /// <summary>Project onto the gradient axis and extend the endpoint colours.</summary>
    public static DrawingBrush Linear(double x1, double y1, double x2, double y2, params GradientStop[] stops)
    {
        double dx = x2 - x1, dy = y2 - y1, square = dx * dx + dy * dy;
        return new DrawingBrush(Kind.Linear, x1, y1, dx / square, dy / square, stops);
    }

    /// <summary>Interpolate from the centre to a positive radius.</summary>
    public static DrawingBrush Radial(double x, double y, double radius, params GradientStop[] stops)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        return new DrawingBrush(Kind.Radial, x, y, 1 / radius, 0, stops);
    }

    /// <summary>Repeat a private copy of an image in both directions with nearest-neighbour sampling.</summary>
    public static DrawingBrush Pattern(RgbaImage tile, int offsetX = 0, int offsetY = 0) => new(tile, offsetX, offsetY);

    // Only for images owned exclusively by immutable scene commands.
    internal static DrawingBrush SceneImage(RgbaImage image) => new(image, 0, 0, true);

    private static int Wrap(double n, int size)
    {
        // Replaying the same pixel in a translated dirty tile may shift an exact
        // texel boundary by a few floating-point ulps after matrix inversion.
        double nearest = Math.Round(n);
        if (Math.Abs(n - nearest) < 1e-10) n = nearest;
        int i = (int)(Math.Floor(n) % size);
        return i < 0 ? i + size : i;
    }

    // Scene gradients may live in object-bounding-box or transformed user coordinates.
    internal Func<double, double, DrawingPoint>? MapCoordinates { private get; set; }

    internal Rgba Sample(double px, double py)
    {
        if (kind == Kind.Solid) return colour;
        if (MapCoordinates != null) (px, py) = MapCoordinates(px, py);
        double dx = px - x, dy = py - y;
        if (tile != null)
        {
            int p = 4 * (Wrap(dy, tile.Height) * tile.Width + Wrap(dx, tile.Width));
            var data = tile.Pixels;
            return new Rgba(data[p], data[p + 1], data[p + 2], data[p + 3]);
        }
        double t = kind == Kind.Linear ? dx * u + dy * v : Math.Sqrt(dx * dx + dy * dy) * u;
        if (t <= stops[0].Offset) return stops[0].Colour;
        if (t >= stops[^1].Offset) return stops[^1].Colour;
        int i = 1;
        while (stops[i].Offset < t) i++;
        var left = stops[i - 1];
        var right = stops[i];
        double w = (t - left.Offset) / (right.Offset - left.Offset);
        var a = left.Colour;
        var b = right.Colour;
        double wa = a.Alpha * (1 - w), wb = b.Alpha * w, alpha = wa + wb;
        if (alpha < .5) return default;
        byte Mix(byte start, byte end) => (byte)((start * wa + end * wb) / alpha + .5);
        return new Rgba(Mix(a.Red, b.Red), Mix(a.Green, b.Green), Mix(a.Blue, b.Blue), (byte)(alpha + .5));
    }
}
