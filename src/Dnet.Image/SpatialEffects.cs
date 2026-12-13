// Adapted from photon-rs 0.3.3 effects.rs and perlin2d 0.2.6. See THIRD-PARTY-NOTICES.md.
using System.Numerics;
using System.Runtime.InteropServices;

namespace Dnet.Image;

public static partial class Effects
{
    private struct OilBin
    {
        public int Count;
        public long Red, Green, Blue;
    }

    /// <summary>Average the most frequent local intensity. The lowest intensity wins ties.
    /// A positive radius and at least two rows and columns are required.</summary>
    public static void Oil(RgbaImage image, int radius, double intensity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        if (image.Width < 2 || image.Height < 2)
            throw new ArgumentException("Oil requires at least two rows and two columns.", nameof(image));
        radius = Math.Min(radius, Math.Max(image.Width, image.Height));

        // At most 766 distinct sums occur. Compress adjacent sums with equal rounded
        // intensity so the histogram stays bounded even for very large intensity values.
        var lookup = image.FilterColumns(766);
        lookup[0] = 0;
        var last = 0u;
        var count = 1;
        for (var sum = 1; sum < 766; sum++)
        {
            var value = (uint)Math.Clamp(Math.Round(sum / 3d * intensity / 255d, MidpointRounding.AwayFromZero), 0d, uint.MaxValue);
            if (value != last) count++;
            lookup[sum] = count - 1;
            last = value;
        }

        var width = image.Width;
        var source = image.Buffer;
        // A source row can be replaced as soon as its last neighbourhood has
        // been evaluated. Keep just the pending output rows, in cyclic order.
        var stride = width * 4;
        var rows = Math.Min(radius + 1, image.Height);
        var target = image.FilterRows(rows * stride);
        if (count <= 64 && radius <= 4 && BitConverter.IsLittleEndian)
        {
            SmallOil(source, target, lookup, width, image.Height, radius);
            return;
        }
        // Use stack storage for small histograms only. Every row clears all bins.
        Span<OilBin> bins = count <= 64 ? stackalloc OilBin[count] : new OilBin[count];
        for (var y = 0; y < image.Height; y++)
        {
            bins.Clear();
            var row = y % rows * stride;
            var top = Math.Max(1, y - radius);
            var bottom = Math.Min(image.Height - 1, y + radius);
            var best = 0;
            // The upstream neighbourhood excludes row zero and column zero.
            for (var column = 1; column < Math.Min(radius, width); column++)
                best = AddColumn(source, lookup, bins, width, column, top, bottom, best);

            for (var x = 0; x < width; x++)
            {
                if (x + radius < width)
                    best = AddColumn(source, lookup, bins, width, x + radius, top, bottom, best);
                if (x - radius > 1)
                {
                    bool removedWinner = false;
                    for (int j = top; j <= bottom; j++)
                    {
                        int k = (j * width + x - radius - 1) * 4;
                        int index = lookup[source[k] + source[k + 1] + source[k + 2]];
                        removedWinner |= index == best;
                        ref var bin = ref bins[index];
                        bin.Count--;
                        bin.Red -= source[k];
                        bin.Green -= source[k + 1];
                        bin.Blue -= source[k + 2];
                    }
                    // Other counts only fell. Rescan only if the winner fell too.
                    if (removedWinner)
                    {
                        best = 0;
                        int maximum = bins[0].Count;
                        for (var j = 1; j < bins.Length; j++)
                        {
                            int frequency = bins[j].Count;
                            if (frequency <= maximum) continue;
                            best = j;
                            maximum = frequency;
                        }
                    }
                }
                ref var winner = ref bins[best];
                var i = row + x * 4;
                target[i] = (byte)(winner.Red / winner.Count);
                target[i + 1] = (byte)(winner.Green / winner.Count);
                target[i + 2] = (byte)(winner.Blue / winner.Count);
                target[i + 3] = 255;
            }
            if (y >= radius) Flush(y - radius);
        }
        for (int y = Math.Max(0, image.Height - radius); y < image.Height; y++) Flush(y);

        void Flush(int y) => target.AsSpan(y % rows * stride, stride).CopyTo(source.AsSpan(y * stride));
    }

    // Oil always outputs opaque pixels. Use the discarded alpha for the bin
    // index, so a pixel revisited in neighbouring windows is classified once.
    private static void SmallOil(byte[] source, byte[] target, int[] lookup, int width, int height, int radius)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(source.AsSpan());
        var output = MemoryMarshal.Cast<byte, uint>(target.AsSpan());
        for (int i = 0; i < pixels.Length; i++)
        {
            uint rgb = pixels[i];
            uint bin = (uint)lookup[(byte)rgb + (byte)(rgb >> 8) + (byte)(rgb >> 16)];
            pixels[i] = (rgb & 0xffffff) | (bin << 24);
        }

        // Even while adding a column before removing the old one there are
        // at most 10*9 samples. Each channel sum fits in 16 bits.
        Span<ulong> sums = stackalloc ulong[64];
        // The high lane holds the count. One read-modify-write updates
        // all four fields without carries (90 * 255 < 65536).
        Span<ulong> members = stackalloc ulong[91];
        int rows = Math.Min(radius + 1, height);
        for (int y = 0; y < height; y++)
        {
            sums.Clear();
            members.Clear();
            int top = Math.Max(1, y - radius) * width;
            int bottom = Math.Min(height - 1, y + radius) * width;
            int row = y % rows * width;
            int max = 0;
            for (int x = 1 - radius; x < width; x++)
            {
                if (x + radius < width)
                {
                    for (int k = top; k <= bottom; k += width)
                    {
                        uint p = pixels[k + x + radius];
                        int bin = (int)(p >> 24);
                        ulong sumBefore = sums[bin];
                        sums[bin] = sumBefore + Pack(p);
                        int n = (int)(sumBefore >> 48);
                        ulong bit = 1UL << bin;
                        members[n] &= ~bit;
                        members[n + 1] |= bit;
                        max = Math.Max(max, n + 1);
                    }
                }
                if (x < 0) continue;
                if (x - radius > 1)
                {
                    for (int k = top; k <= bottom; k += width)
                    {
                        uint p = pixels[k + x - radius - 1];
                        int bin = (int)(p >> 24);
                        ulong sumBefore = sums[bin];
                        sums[bin] = sumBefore - Pack(p);
                        int n = (int)(sumBefore >> 48);
                        ulong bit = 1UL << bin;
                        members[n] &= ~bit;
                        members[n - 1] |= bit;
                    }
                    while (members[max] == 0) max--;
                }
                // The first set bit implements the lowest-intensity tie rule.
                ulong sum = sums[BitOperations.TrailingZeroCount(members[max])];
                output[row + x] = (ushort)sum / (uint)max | ((ushort)(sum >> 16) / (uint)max << 8)
                    | ((ushort)(sum >> 32) / (uint)max << 16) | 0xff000000u;
            }
            if (y >= radius) Flush(y - radius);
        }
        for (int y = Math.Max(0, height - radius); y < height; y++) Flush(y);

        void Flush(int y) => target.AsSpan(y % rows * width * 4, width * 4).CopyTo(source.AsSpan(y * width * 4));
        static ulong Pack(uint p) => (1UL << 48) | (byte)p | ((ulong)(p & 0xff00) << 8) | ((ulong)(p & 0xff0000) << 16);
    }

    private static int AddColumn(byte[] pixels, int[] lookup, Span<OilBin> bins, int width, int x, int top, int bottom, int best)
    {
        for (var y = top; y <= bottom; y++)
        {
            var i = (y * width + x) * 4;
            int index = lookup[pixels[i] + pixels[i + 1] + pixels[i + 2]];
            ref var bin = ref bins[index];
            bin.Count++;
            bin.Red += pixels[i];
            bin.Green += pixels[i + 1];
            bin.Blue += pixels[i + 2];
            if (bin.Count > bins[best].Count || (bin.Count == bins[best].Count && index < best))
                best = index;
        }
        return best;
    }

    /// <summary>Displace RGBA pixels using the fixed two-octave Perlin noise with seed 101.</summary>
    public static void FrostedGlass(RgbaImage image)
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
