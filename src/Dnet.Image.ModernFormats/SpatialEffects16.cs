// Adapted from Dnet.Image, photon-rs 0.3.3 effects.rs and perlin2d 0.2.6. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    private struct OilBin
    {
        internal int Count, Slot;
        internal long Red, Green, Blue;
    }

    /// <summary>Average the most frequent local intensity, resolving ties towards darker bins. Requires a positive radius and two rows and columns.</summary>
    public ImageDocument16 Oil(int radius, double intensity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        if (!double.IsFinite(intensity) || intensity < 0) throw new ArgumentOutOfRangeException(nameof(intensity));
        if (Width < 2 || Height < 2) throw new ArgumentException("Oil requires at least two rows and two columns.");
        ValidateSize(Width, Height);
        radius = Math.Min(radius, Math.Max(Width, Height));

        // Above this limit every possible RGB sum already has a distinct bin.
        const int maxSum = 3 * ushort.MaxValue;
        intensity = Math.Min(intensity, maxSum);
        var bins = new OilBin[(int)(intensity + 0.5) + 1];
        var active = new int[bins.Length];
        int used = 0;

        void UpdateColumn(ReadOnlySpan<ushort> pixels, int x, int top, int bottom, int delta)
        {
            for (int y = top; y <= bottom; y++)
            {
                int i = (y * Width + x) * 4;
                int r = pixels[i], g = pixels[i + 1], b = pixels[i + 2];
                int index = (int)((r + g + b) * intensity / maxSum + 0.5);
                ref var bin = ref bins[index];
                if (bin.Count == 0)
                {
                    bin.Slot = used;
                    active[used++] = index;
                }
                bin.Count += delta;
                bin.Red += r * delta;
                bin.Green += g * delta;
                bin.Blue += b * delta;
                if (bin.Count == 0)
                {
                    int moved = active[--used];
                    active[bin.Slot] = moved;
                    bins[moved].Slot = bin.Slot;
                }
            }
        }

        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            for (int y = 0; y < Height; y++)
            {
                // Photon excludes the first row and first column from every neighbourhood.
                int top = Math.Max(1, y - radius), bottom = Math.Min(Height - 1, y + radius);
                for (int x = 1; x < Math.Min(radius, Width); x++) UpdateColumn(src, x, top, bottom, 1);
                for (int x = 0; x < Width; x++)
                {
                    if (x + radius < Width) UpdateColumn(src, x + radius, top, bottom, 1);
                    if (x - radius > 1) UpdateColumn(src, x - radius - 1, top, bottom, -1);

                    int best = active[0];
                    for (int j = 1; j < used; j++)
                    {
                        int candidate = active[j];
                        if (bins[candidate].Count > bins[best].Count ||
                            (bins[candidate].Count == bins[best].Count && candidate < best)) best = candidate;
                    }
                    ref var winner = ref bins[best];
                    int p = (y * Width + x) * 4;
                    dst[p] = (ushort)(winner.Red / winner.Count);
                    dst[p + 1] = (ushort)(winner.Green / winner.Count);
                    dst[p + 2] = (ushort)(winner.Blue / winner.Count);
                    dst[p + 3] = ushort.MaxValue;
                }
                while (used > 0) bins[active[--used]] = default;
            }
        });
    }

    /// <summary>Displace complete RGBA samples using the same fixed two-octave Perlin noise on every frame.</summary>
    public ImageDocument16 FrostedGlass()
    {
        ValidateSize(Width, Height);
        int stride = Width / 10 + 2, rows = (Height + 100) / 10 + 2;
        var lattice = new double[stride * rows];
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < stride; x++)
            lattice[y * stride + x] = SmoothNoise(x + 101, y + 101);

        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            var input = MemoryMarshal.Cast<ushort, ulong>(src);
            var output = MemoryMarshal.Cast<ushort, ulong>(dst);
            for (int y = 0; y < Height; y++)
            {
                double v = y / 100d * 10d + 101;
                double shifted = (y + 100) / 100d * 10d + 101;
                for (int x = 0; x < Width; x++)
                {
                    double u = x / 100d * 10d + 101;
                    double dy = Displacement(lattice, stride, u, v);
                    double dx = Displacement(lattice, stride, u, shifted) * 4;
                    int row = Math.Clamp((int)Math.Floor(y + dy), 0, Height - 1);
                    int col = Math.Clamp((int)Math.Floor(x + dx), 0, Width - 1);
                    output[y * Width + x] = input[row * Width + col];
                }
            }
        });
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
