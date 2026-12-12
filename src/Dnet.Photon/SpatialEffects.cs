// Adapted from photon-rs 0.3.3 effects.rs and perlin2d 0.2.6. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Photon;

public static partial class Effects
{
    private struct OilBin
    {
        public int Count;
        public long Red, Green, Blue;
    }

    /// <summary>Average the most frequent local intensity. The lowest intensity wins ties.
    /// A positive radius and at least two rows and columns are required.</summary>
    public static void Oil(PhotonImage image, int radius, double intensity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        if (image.Width < 2 || image.Height < 2)
            throw new ArgumentException("Oil requires at least two rows and two columns.", nameof(image));
        radius = Math.Min(radius, Math.Max(image.Width, image.Height));

        // At most 766 distinct sums occur. Compress adjacent sums with equal rounded
        // intensity so the histogram stays bounded even for very large intensity values.
        var lookup = new int[766];
        var last = 0u;
        var count = 1;
        for (var sum = 1; sum < lookup.Length; sum++)
        {
            var value = (uint)Math.Clamp(Math.Round(sum / 3d * intensity / 255d, MidpointRounding.AwayFromZero), 0d, uint.MaxValue);
            if (value != last) count++;
            lookup[sum] = count - 1;
            last = value;
        }

        var width = image.Width;
        var source = image.Buffer;
        var target = new byte[source.Length];
        var bins = new OilBin[count];
        for (var y = 0; y < image.Height; y++)
        {
            Array.Clear(bins);
            // The upstream neighbourhood excludes row zero and column zero.
            var top = Math.Max(1, y - radius);
            var bottom = Math.Min(image.Height - 1, y + radius);
            for (var column = 1; column < Math.Min(radius, width); column++)
                UpdateColumn(source, lookup, bins, width, column, top, bottom, 1);

            for (var x = 0; x < width; x++)
            {
                if (x + radius < width) UpdateColumn(source, lookup, bins, width, x + radius, top, bottom, 1);
                if (x - radius > 1) UpdateColumn(source, lookup, bins, width, x - radius - 1, top, bottom, -1);

                // Rust's HashMap iteration varies between runs. Keep a stable order in C#.
                var best = 0;
                for (var j = 1; j < bins.Length; j++)
                    if (bins[j].Count > bins[best].Count) best = j;
                ref var winner = ref bins[best];
                var i = (y * width + x) * 4;
                target[i] = (byte)(winner.Red / winner.Count);
                target[i + 1] = (byte)(winner.Green / winner.Count);
                target[i + 2] = (byte)(winner.Blue / winner.Count);
                target[i + 3] = 255;
            }
        }
        target.CopyTo(source, 0);
    }

    private static void UpdateColumn(byte[] pixels, int[] lookup, OilBin[] bins, int width, int x, int top, int bottom, int delta)
    {
        for (var y = top; y <= bottom; y++)
        {
            var i = (y * width + x) * 4;
            var red = pixels[i];
            var green = pixels[i + 1];
            var blue = pixels[i + 2];
            ref var bin = ref bins[lookup[red + green + blue]];
            bin.Count += delta;
            bin.Red += red * delta;
            bin.Green += green * delta;
            bin.Blue += blue * delta;
        }
    }

    /// <summary>Displace RGBA pixels using Photon's fixed two-octave Perlin noise with seed 101.</summary>
    public static void FrostedGlass(PhotonImage image)
    {
        if (image.Buffer.Length == 0) return;
        var width = image.Width;
        var height = image.Height;
        var source = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        var target = new uint[source.Length];
        // The noise coordinates are transposed in Photon. The second sample is 100 rows
        // ahead, so both lookups can share a grid of smoothed lattice points.
        var stride = width / 10 + 2;
        var rows = (height + 100) / 10 + 2;
        var lattice = new double[checked(stride * rows)];
        for (var y = 0; y < rows; y++)
            for (var x = 0; x < stride; x++)
                lattice[y * stride + x] = SmoothNoise(x + 101, y + 101);

        for (var y = 0; y < height; y++)
        {
            var v = y / 100d * 10d + 101;
            var shifted = (y + 100) / 100d * 10d + 101;
            for (var x = 0; x < width; x++)
            {
                var u = x / 100d * 10d + 101;
                var dy = Displacement(lattice, stride, u, v);
                var dx = Displacement(lattice, stride, u, shifted) * 4;
                var row = Math.Clamp((int)Math.Floor(y + dy), 0, height - 1);
                var col = Math.Clamp((int)Math.Floor(x + dx), 0, width - 1);
                target[y * width + x] = source[row * width + col];
            }
        }
        target.AsSpan().CopyTo(source);
    }

    private static double Displacement(double[] lattice, int stride, double u, double v)
    {
        var x = (int)u;
        var y = (int)v;
        var i = (y - 101) * stride + x - 101;
        var a = Interpolate(lattice[i], lattice[i + 1], u - x);
        var b = Interpolate(lattice[i + stride], lattice[i + stride + 1], u - x);
        var value = Interpolate(a, b, v - y);
        // Both octaves sample the same frequency. Keep the original f64 operation order.
        return (0.5 + 10 * (value + value * 10)) - 0.5;
    }

    private static double Interpolate(double a, double b, double weight)
    {
        var inverse = 1d - weight;
        var i2 = inverse * inverse;
        var w2 = weight * weight;
        return a * (3 * i2 - 2 * (i2 * inverse)) + b * (3 * w2 - 2 * (w2 * weight));
    }

    private static double SmoothNoise(int x, int y)
    {
        var corners = Noise(x - 1, y - 1) + Noise(x + 1, y - 1) + Noise(x - 1, y + 1) + Noise(x + 1, y + 1);
        var sides = Noise(x - 1, y) + Noise(x + 1, y) + Noise(x, y - 1) + Noise(x, y + 1);
        return 0.0625 * corners + 0.125 * sides + 0.25 * Noise(x, y);
    }

    private static double Noise(int x, int y)
    {
        var n = x + 57L * y;
        n = (n << 13) ^ n;
        var hash = unchecked(n * n * (n * 15731 + 789221) + 1376312589);
        return 1d - (hash & 0x7fffffff) * 0.931322574615478515625e-9;
    }
}
