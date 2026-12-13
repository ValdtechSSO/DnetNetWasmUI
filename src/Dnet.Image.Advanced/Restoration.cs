using System.Runtime.InteropServices;

namespace Dnet.Image.Advanced;

public static partial class AdvancedImage
{
    /// <summary>Replace nonzero mask pixels from the surrounding colours, one inward contour at a time.</summary>
    public static void Inpaint(Span<byte> rgba, int width, int height, ReadOnlySpan<byte> mask, int radius = 3) =>
        Inpaint([], rgba, width, height, mask, radius);

    /// <summary>Fill a byte mask on an RGBA16 surface. Radius ranges from 1 through 16. At least one pixel must remain unmasked.</summary>
    public static void Inpaint(Span<ushort> rgba, int width, int height, ReadOnlySpan<byte> mask, int radius = 3) =>
        Inpaint(rgba, [], width, height, mask, radius);

    private static void Inpaint(Span<ushort> rgba, Span<byte> narrow, int width, int height, ReadOnlySpan<byte> mask, int radius)
    {
        Check(rgba.Length + narrow.Length, width, height);
        if (radius is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(radius));
        if (mask.Length != width * height) throw new ArgumentException("Expected one mask byte per pixel.", nameof(mask));
        int holes = 0;
        foreach (byte value in mask) if (value != 0) holes++;
        if (holes == 0) return;
        if (holes == mask.Length) throw new ArgumentException("At least one pixel must be unmasked.", nameof(mask));

        // States 0, 1, 2 and 3 mean known, unknown, queued and restored.
        // Byte images retain full precision only for restored pixels. Their
        // four discarded input bytes hold the offset until final rounding.
        var offsets = MemoryMarshal.Cast<byte, int>(narrow);
        Span<ushort> output = narrow.IsEmpty ? rgba : new ushort[4 * holes];
        var state = new byte[mask.Length];
        var queue = new int[holes];
        for (int i = 0; i < mask.Length; i++)
            if (mask[i] != 0) state[i] = 1;
        int count = 0;
        for (int i = 0; i < state.Length; i++)
        {
            if (state[i] == 0) continue;
            int x = i % width;
            if ((x > 0 && state[i - 1] == 0) || (x + 1 < width && state[i + 1] == 0) ||
                (i >= width && state[i - width] == 0) || (i + width < state.Length && state[i + width] == 0)) Add(i);
        }

        for (int first = 0; first < count;)
        {
            int end = count;
            for (int k = first; k < end; k++)
            {
                int i = queue[k], x = i % width, y = i / width;
                double weights = 0, alpha = 0, red = 0, green = 0, blue = 0;
                for (int row = Math.Max(0, y - radius); row <= Math.Min(height - 1, y + radius); row++)
                for (int col = Math.Max(0, x - radius); col <= Math.Min(width - 1, x + radius); col++)
                {
                    int j = row * width + col;
                    if (state[j] is 1 or 2) continue;
                    int d2 = (col - x) * (col - x) + (row - y) * (row - y);
                    if (d2 > radius * radius) continue;
                    int p = 4 * j;
                    double w = 1d / d2;
                    weights += w;
                    if (!narrow.IsEmpty && state[j] == 0)
                    {
                        w *= narrow[p + 3] * 257;
                        alpha += w;
                        red += narrow[p] * 257 * w;
                        green += narrow[p + 1] * 257 * w;
                        blue += narrow[p + 2] * 257 * w;
                        continue;
                    }
                    if (!narrow.IsEmpty) p = offsets[j];
                    w *= output[p + 3];
                    alpha += w;
                    red += output[p] * w;
                    green += output[p + 1] * w;
                    blue += output[p + 2] * w;
                }

                // Every queued pixel touches a known neighbour, even for radius 1.
                int dest = 4 * i;
                if (!narrow.IsEmpty) offsets[i] = dest = 4 * k;
                WritePremultiplied(output, dest, red, green, blue, alpha, weights);
                if (x > 0) Add(i - 1);
                if (x + 1 < width) Add(i + 1);
                if (y > 0) Add(i - width);
                if (y + 1 < height) Add(i + width);
            }
            while (first < end) state[queue[first++]] = 3;
        }
        if (!narrow.IsEmpty)
            for (int k = 0; k < count; k++)
                Narrow(output.Slice(4 * k, 4), narrow.Slice(4 * queue[k], 4));

        void Add(int i)
        {
            if (state[i] != 1) return;
            state[i] = 2;
            queue[count++] = i;
        }
    }

    private static void WritePremultiplied(Span<ushort> rgba, int p, double red, double green, double blue,
        double alpha, double weights)
    {
        ushort a = (ushort)(alpha / weights + .5);
        if (a == 0)
        {
            rgba.Slice(p, 4).Clear();
            return;
        }
        rgba[p] = (ushort)(red / alpha + .5);
        rgba[p + 1] = (ushort)(green / alpha + .5);
        rgba[p + 2] = (ushort)(blue / alpha + .5);
        rgba[p + 3] = a;
    }

    /// <summary>Reduce noise with a spatial and RGB Gaussian weighting, preserving alpha.</summary>
    public static void BilateralFilter(Span<byte> rgba, int width, int height, int radius = 2,
        double spatialSigma = 1.5, double rangeSigma = .08) =>
        BilateralFilter([], rgba, width, height, radius, spatialSigma, rangeSigma);

    /// <summary>Filter RGBA16 using a square radius 1–16, spatial sigma in pixels and range sigma in normalized RGB units.</summary>
    public static void BilateralFilter(Span<ushort> rgba, int width, int height, int radius = 2,
        double spatialSigma = 1.5, double rangeSigma = .08) =>
        BilateralFilter(rgba, [], width, height, radius, spatialSigma, rangeSigma);

    private static void BilateralFilter(Span<ushort> rgba, Span<byte> narrow, int width, int height,
        int radius, double spatialSigma, double rangeSigma)
    {
        Check(rgba.Length + narrow.Length, width, height);
        if (radius is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(radius));
        if (!(spatialSigma > 0 && double.IsFinite(spatialSigma))) throw new ArgumentOutOfRangeException(nameof(spatialSigma));
        if (!(rangeSigma > 0 && double.IsFinite(rangeSigma))) throw new ArgumentOutOfRangeException(nameof(rangeSigma));
        // Smaller sigmas give zero weight even to the smallest nonzero difference.
        if (spatialSigma < .01 || rangeSigma < 1e-7) return;
        double range = .5 / (65535 * rangeSigma) / (65535 * rangeSigma);
        var falloff = GaussianFalloff.Values;
        int side = 2 * radius + 1;
        var spatial = new double[side * side];
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
            spatial[(y + radius) * side + x + radius] = Math.Exp(-.5 * (x * x + y * y) / spatialSigma / spatialSigma);

        // Only flush a completed output row after its last use as input.
        int stride = width * 4, depth = Math.Min(radius + 1, height);
        var rows = new ushort[depth * stride];
        for (int y = 0; y < height; y++)
        {
            int first = Math.Max(0, y - radius), last = Math.Min(height - 1, y + radius);
            var row = rows.AsSpan(y % depth * stride, stride);
            if (narrow.IsEmpty) rgba.Slice(y * stride, stride).CopyTo(row);
            else
                for (int i = 0; i < stride; i++) row[i] = (ushort)(narrow[y * stride + i] * 257);
            for (int x = 0; x < width; x++)
            {
                int p = x * 4;
                if (row[p + 3] == 0) continue;
                double r = row[p], g = row[p + 1], b = row[p + 2];
                double red = 0, green = 0, blue = 0, total = 0;
                int left = Math.Max(x - radius, 0), right = Math.Min(x + radius, width - 1);
                for (int j = first; j <= last; j++)
                {
                    int index = (j + radius - y) * side + radius - x;
                    int src = j * stride + 4 * left;
                    for (int i = left; i <= right; i++, src += 4)
                    {
                        int sr, sg, sb, sa;
                        if (narrow.IsEmpty)
                        {
                            sr = rgba[src];
                            sg = rgba[src + 1];
                            sb = rgba[src + 2];
                            sa = rgba[src + 3];
                        }
                        else
                        {
                            sr = narrow[src] * 257;
                            sg = narrow[src + 1] * 257;
                            sb = narrow[src + 2] * 257;
                            sa = narrow[src + 3] * 257;
                        }
                        double dr = sr - r, dg = sg - g, db = sb - b;
                        double t = (dr * dr + dg * dg + db * db) * range;
                        if (t >= GaussianFalloff.Limit) continue;
                        t *= GaussianFalloff.Steps;
                        int k = (int)t;
                        double colour = falloff[k] + (falloff[k + 1] - falloff[k]) * (t - k);
                        double weight = colour * spatial[index + i] * sa;
                        total += weight;
                        red += weight * sr;
                        green += weight * sg;
                        blue += weight * sb;
                    }
                }
                row[p] = (ushort)(red / total + .5);
                row[p + 1] = (ushort)(green / total + .5);
                row[p + 2] = (ushort)(blue / total + .5);
            }
            if (y >= radius)
                FlushBilateralRow(rows, rgba, narrow, y - radius, depth, stride);
        }
        for (int y = Math.Max(0, height - radius); y < height; y++)
            FlushBilateralRow(rows, rgba, narrow, y, depth, stride);
    }

    private static void FlushBilateralRow(ushort[] rows, Span<ushort> rgba, Span<byte> narrow, int y, int depth, int stride)
    {
        var row = rows.AsSpan(y % depth * stride, stride);
        if (narrow.IsEmpty) row.CopyTo(rgba[(y * stride)..]);
        else Narrow(row, narrow[(y * stride)..]);
    }

    // One small table per process. Linear interpolation avoids exp in the pixel loop.
    private static class GaussianFalloff
    {
        internal const int Limit = 36;
        internal const int Steps = 256;
        internal static readonly double[] Values = Create();

        private static double[] Create()
        {
            var values = new double[Limit * Steps + 1];
            for (int i = 0; i < values.Length; i++) values[i] = Math.Exp(-i / (double)Steps);
            return values;
        }
    }
}
