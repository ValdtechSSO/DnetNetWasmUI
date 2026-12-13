// Sampling conventions adapted from Dnet.Image and image 0.24.9 (see LICENSE-image-MIT).
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Resize using pixel centres and the straight-channel sampling convention. Lanczos3 is the default.</summary>
    public ImageDocument16 Resize(int width, int height, SamplingFilter filter = SamplingFilter.Lanczos3)
    {
        if (filter == SamplingFilter.Nearest) return ResizeNearest(width, height);
        int radius = filter switch
        {
            SamplingFilter.Triangle => 1,
            SamplingFilter.CatmullRom => 2,
            SamplingFilter.Gaussian or SamplingFilter.Lanczos3 => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
        ValidateSize(width, height);
        if (width == Width && height == Height) return this;

        // Precompute both axes once for the animation. Keep only a single intermediate row.
        var columns = new FilterAxis(Width, width, filter, radius);
        var rows = new FilterAxis(Height, height, filter, radius);
        var row = new double[Width * 4];
        return ProcessFrames(width, height, 16, (src, dst) =>
        {
            for (int y = 0; y < height; y++)
            {
                var vertical = rows.Window(y);
                int offset = rows.Starts[y] * row.Length;
                Array.Clear(row);
                foreach (double weight in vertical)
                {
                    if (weight != 0)
                        for (int i = 0; i < row.Length; i++) row[i] += src[offset + i] * weight;
                    offset += row.Length;
                }

                for (int x = 0; x < width; x++)
                {
                    int p = columns.Starts[x] * 4;
                    double red = 0, green = 0, blue = 0, alpha = 0;
                    foreach (double weight in columns.Window(x))
                    {
                        red += row[p] * weight;
                        green += row[p + 1] * weight;
                        blue += row[p + 2] * weight;
                        alpha += row[p + 3] * weight;
                        p += 4;
                    }
                    int target = (y * width + x) * 4;
                    dst[target] = RoundSample(red);
                    dst[target + 1] = RoundSample(green);
                    dst[target + 2] = RoundSample(blue);
                    dst[target + 3] = RoundSample(alpha);
                }
            }
        });
    }

    private sealed class FilterAxis
    {
        internal readonly int[] Starts;
        private readonly int[] offsets;
        private readonly double[] weights;

        internal FilterAxis(int source, int target, SamplingFilter filter, int radius)
        {
            Starts = new int[target];
            offsets = new int[target + 1];
            double ratio = (double)source / target;
            double scale = Math.Max(1, ratio);
            double support = radius * scale;
            for (int i = 0; i < target; i++)
            {
                double centre = (i + 0.5) * ratio;
                Starts[i] = Math.Max(0, (int)Math.Floor(centre - support));
                int end = Math.Min(source, (int)Math.Ceiling(centre + support));
                offsets[i + 1] = checked(offsets[i] + (end - Starts[i]));
            }
            weights = new double[offsets[target]];
            for (int i = 0; i < target; i++)
            {
                double first = Starts[i] + 0.5 - (i + 0.5) * ratio;
                double total = 0;
                for (int j = offsets[i]; j < offsets[i + 1]; j++)
                {
                    double distance = Math.Abs((first + (j - offsets[i])) / scale);
                    weights[j] = Kernel(distance, filter);
                    total += weights[j];
                }
                for (int j = offsets[i]; j < offsets[i + 1]; j++) weights[j] /= total;
            }
        }

        internal ReadOnlySpan<double> Window(int i) => weights.AsSpan(offsets[i], offsets[i + 1] - offsets[i]);

        private static double Kernel(double x, SamplingFilter filter) => filter switch
        {
            SamplingFilter.Triangle => Math.Max(0, 1 - x),
            SamplingFilter.CatmullRom when x < 1 => 1 + x * x * (1.5 * x - 2.5),
            SamplingFilter.CatmullRom when x < 2 => 0.5 * (2 - x) * (2 - x) * (1 - x),
            SamplingFilter.Gaussian => Math.Exp(-2 * x * x),
            SamplingFilter.Lanczos3 when x < 3 => Sinc(x) * Sinc(x / 3),
            _ => 0
        };

        private static double Sinc(double x)
        {
            if (x == 0) return 1;
            if (x == 1 || x == 2) return 0;
            // The host libm and WASM can disagree by one ulp in sin, enough
            // to round an exact half-sample in opposite directions. Reduce
            // sin(pi*x) to [-pi/2, pi/2] and evaluate the same polynomial
            // on both targets. The next term is below 1.3e-18 on this interval.
            double t = Math.PI * (x <= .5 ? x : x <= 1.5 ? 1 - x : x <= 2.5 ? x - 2 : 3 - x);
            double square = t * t, polynomial = 1;
            for (int k = 21; k >= 3; k -= 2)
                polynomial = 1 - square * polynomial / (k * (k - 1));
            return t * polynomial / (Math.PI * x);
        }
    }

    /// <summary>Copy the nearest source sample at the centre of each destination cell.</summary>
    public ImageDocument16 ResizeNearest(int width, int height) => Sample(width, height, true);

    /// <summary>Copy the source sample at the top left of each destination cell.</summary>
    public ImageDocument16 Resample(int width, int height) => Sample(width, height, false);

    private ImageDocument16 Sample(int width, int height, bool centre)
    {
        ValidateSize(width, height);
        if (width == Width && height == Height) return this;
        int offset = centre ? 1 : 0;
        var columns = new int[width];
        for (int x = 0; x < width; x++) columns[x] = (int)((2L * x + offset) * Width / (2 * width));
        return ProcessFrames(width, height, BitDepth, (src, dst) =>
        {
            var input = MemoryMarshal.Cast<ushort, ulong>(src);
            var output = MemoryMarshal.Cast<ushort, ulong>(dst);
            for (int y = 0; y < height; y++)
            {
                int row = (int)((2L * y + offset) * Height / (2 * height)) * Width;
                for (int x = 0; x < width; x++) output[y * width + x] = input[row + columns[x]];
            }
        });
    }
}
