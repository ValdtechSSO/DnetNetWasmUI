namespace Dnet.Image.Drawing;

public sealed partial class DrawingCanvas
{
    private readonly record struct Matrix(double A, double B, double C, double D, double E, double F)
    {
        internal DrawingPoint Map(double x, double y) => new(A * x + C * y + E, B * x + D * y + F);
        internal bool Finite => double.IsFinite(A) && double.IsFinite(B) && double.IsFinite(C)
            && double.IsFinite(D) && double.IsFinite(E) && double.IsFinite(F);

        internal Matrix Inverse()
        {
            double det = A * D - B * C;
            if (det == 0 || !double.IsFinite(det)) throw new ArgumentException("Expected an invertible transform.");
            return new Matrix(D / det, -B / det, -C / det, A / det, (C * F - D * E) / det, (B * E - A * F) / det);
        }
    }

    private static Matrix Identity => new(1, 0, 0, 1, 0, 0);
    private Matrix matrix = Identity;
    private ushort[]? clip, tileClip;

    // SceneLayers calls this only at the root of a reusable, untransformed RGBA8 tile.
    internal void ClipTile(int x, int y, int width, int height)
    {
        if (tileClip == null) tileClip = new ushort[Width * Height];
        else tileClip.AsSpan().Clear();
        for (int row = y; row < y + height; row++)
            tileClip.AsSpan(row * Width + x, width).Fill(ushort.MaxValue);
        clip = tileClip;
    }

    internal Span<byte> TilePixels => pixels;
    private readonly Stack<(Matrix Transform, ushort[]? Clip)> states = new();

    /// <summary>Save the current transform and clipping region. Drawing operations still modify the canvas.</summary>
    public void Save() => states.Push((matrix, clip));

    /// <summary>Restore the most recently saved transform and clipping region.</summary>
    public void Restore()
    {
        if (states.Count == 0) throw new InvalidOperationException("No saved canvas state.");
        (matrix, clip) = states.Pop();
    }

    /// <summary>Postmultiply by an invertible affine map (ax + cy + e, bx + dy + f).</summary>
    public void Transform(double a, double b, double c, double d, double e, double f)
    {
        var m = matrix;
        var next = new Matrix(m.A * a + m.C * b, m.B * a + m.D * b, m.A * c + m.C * d, m.B * c + m.D * d,
            m.A * e + m.C * f + m.E, m.B * e + m.D * f + m.F);
        if (!next.Finite || !next.Inverse().Finite) throw new ArgumentException("Expected a finite transform.");
        matrix = next;
    }

    /// <summary>Translate in user units.</summary>
    public void Translate(double x, double y) => Transform(1, 0, 0, 1, x, y);

    /// <summary>Scale by nonzero horizontal and vertical factors.</summary>
    public void Scale(double x, double y) => Transform(x, 0, 0, y, 0, 0);

    /// <summary>Rotate clockwise in degrees about the current origin.</summary>
    public void Rotate(double degrees)
    {
        double angle = degrees % 360 * (Math.PI / 180);
        double c = Math.Cos(angle), s = Math.Sin(angle);
        Transform(c, s, -s, c, 0, 0);
    }

    /// <summary>Reset the transform to the identity without changing the current clip.</summary>
    public void ResetTransform() => matrix = Identity;

    /// <summary>Intersect the clip with a path evaluated under the current transform.</summary>
    public void ClipPath(DrawingPath path, FillRule rule = FillRule.NonZero)
    {
        var coverage = new ushort[Width * Height];
        Rasterize(path, rule, null, coverage);
        clip = coverage;
    }

    /// <summary>Intersect the clip with the alpha channel of a canvas-sized mask in device coordinates.</summary>
    public void ClipMask(RgbaImage mask)
    {
        CheckMask(mask, Width, Height);
        var coverage = new ushort[Width * Height];
        var data = mask.Pixels;
        for (int i = 0; i < coverage.Length; i++)
            coverage[i] = ClippedAlpha(i, (ushort)(data[i * 4 + 3] * 257));
        clip = coverage;
    }

    /// <summary>Allow drawing anywhere on the canvas.</summary>
    public void ResetClip() => clip = null;

    private static void CheckMask(RgbaImage mask, int width, int height)
    {
        if (mask.Width != width || mask.Height != height) throw new ArgumentException("Mask dimensions must match.", nameof(mask));
    }

    /// <summary>Intersect with a canvas-sized, single-channel 16-bit opacity mask.</summary>
    public void ClipMask16(ReadOnlySpan<ushort> alpha)
    {
        if (alpha.Length != Width * Height) throw new ArgumentException("Expected one sample per pixel.", nameof(alpha));
        var coverage = new ushort[alpha.Length];
        for (int i = 0; i < alpha.Length; i++) coverage[i] = ClippedAlpha(i, alpha[i]);
        clip = coverage;
    }

    private ushort ClippedAlpha(int i, ushort alpha) => clip == null ? alpha : wide != null
        ? Rgba64.Multiply(alpha, clip[i]) : (ushort)(257 * Multiply(Rgba64.Round(alpha), Rgba64.Round(clip[i])));
    private static byte Multiply(byte a, byte b) => (byte)((a * b + 127) / 255);
}
