namespace Dnet.Image.Advanced;

public static partial class AdvancedImage
{
    /// <summary>Deblur RGB with Richardson–Lucy iterations and a Gaussian point spread function. Alpha is preserved.</summary>
    public static void Deconvolve(Span<byte> rgba, int width, int height, double sigma = 1.2, int iterations = 5) =>
        Deconvolve(new DeconvolutionPixels([], rgba), width, height, sigma, iterations);

    /// <summary>Deblur RGBA16 using 1–32 Richardson–Lucy iterations. The Gaussian sigma is in pixels, from 0.1 to 8.</summary>
    public static void Deconvolve(Span<ushort> rgba, int width, int height, double sigma = 1.2, int iterations = 5) =>
        Deconvolve(new DeconvolutionPixels(rgba, []), width, height, sigma, iterations);

    // Each channel stays unchanged until its entire reconstruction finishes.
    // Keep the original data in place and widen byte samples only on access.
    private readonly ref struct DeconvolutionPixels
    {
        private readonly Span<ushort> wide;
        private readonly Span<byte> narrow;

        internal DeconvolutionPixels(Span<ushort> wide, Span<byte> narrow)
        {
            this.wide = wide;
            this.narrow = narrow;
        }

        internal int Length => wide.Length + narrow.Length;

        internal ushort this[int i]
        {
            get => wide.IsEmpty ? (ushort)(narrow[i] * 257) : wide[i];
            set
            {
                if (wide.IsEmpty) narrow[i] = (byte)((value + 128) / 257);
                else wide[i] = value;
            }
        }
    }

    private static void Deconvolve(DeconvolutionPixels rgba, int width, int height, double sigma, int iterations)
    {
        Check(rgba.Length, width, height);
        if (!(sigma >= .1 && sigma <= 8)) throw new ArgumentOutOfRangeException(nameof(sigma));
        if (iterations is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(iterations));

        var blur = new GaussianProjection(width, height, sigma);
        int n = width * height;
        var estimate = new float[n];
        var work = new float[n];
        float[]? coverage = null;
        for (int i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] == 65535) continue;
            coverage = new float[n];
            for (int p = 0; p < n; p++) coverage[p] = rgba[4 * p + 3] / 65535f;
            blur.Apply(coverage, coverage);
            break;
        }

        // Reuse two single-channel planes. With partial coverage, estimate
        // premultiplied intensity E. The predicted straight colour is B(E)/B(A).
        // Weight the observed/predicted ratio by A and normalize its back
        // projection by B(A). B is symmetric with half-sample reflection.
        for (int c = 0; c < 3; c++)
        {
            for (int i = 0; i < n; i++)
            {
                float a = coverage == null ? 1 : rgba[4 * i + 3] / 65535f;
                estimate[i] = a * rgba[4 * i + c];
            }

            for (int iteration = 0; iteration < iterations; iteration++)
            {
                blur.Apply(estimate, work);
                for (int i = 0; i < n; i++)
                {
                    float value = rgba[4 * i + c];
                    if (coverage != null) value *= coverage[i] * (rgba[4 * i + 3] / 65535f);
                    work[i] = work[i] > 1e-12f ? value / work[i] : 0;
                }
                blur.Apply(work, work);
                for (int i = 0; i < n; i++)
                {
                    float correction = work[i];
                    if (coverage != null && coverage[i] > 0) correction /= coverage[i];
                    float limit = coverage == null ? 65535 : rgba[4 * i + 3];
                    estimate[i] = Math.Min(limit, estimate[i] * correction);
                }
            }

            for (int i = 0; i < n; i++)
            {
                int alpha = rgba[4 * i + 3];
                if (alpha == 0) continue;
                rgba[4 * i + c] = (ushort)(estimate[i] * (65535d / alpha) + .5);
            }
        }
    }

    private sealed class GaussianProjection
    {
        private readonly int width, height, radius, depth;
        private readonly float[] kernel, rows;
        private readonly int[] offsets;

        internal GaussianProjection(int width, int height, double sigma)
        {
            this.width = width;
            this.height = height;
            radius = (int)Math.Ceiling(3 * sigma);
            kernel = new float[2 * radius + 1];
            double sum = 0;
            for (int j = -radius; j <= radius; j++)
            {
                double coefficient = Math.Exp(-(j * j) / (2 * sigma * sigma));
                sum += coefficient;
                kernel[radius + j] = (float)coefficient;
            }
            for (int j = 0; j < kernel.Length; j++) kernel[j] /= (float)sum;
            depth = Math.Min(kernel.Length, height);
            rows = new float[depth * width];
            offsets = new int[kernel.Length];
        }

        private static int Reflect(int i, int length)
        {
            if ((uint)i < (uint)length) return i;
            i %= 2 * length;
            if (i < 0) i += 2 * length;
            return i < length ? i : 2 * length - 1 - i;
        }

        // Once the horizontal pass has read a row, only its filtered values
        // are needed. This makes the vertical pass safe on aliased planes.
        internal void Apply(ReadOnlySpan<float> input, Span<float> output)
        {
            int read = 0;
            for (int y = 0; y < height; y++)
            {
                int end = Math.Min(height, y + radius + 1);
                for (; read < end; read++)
                {
                    int start = (read % depth) * width;
                    var row = input.Slice(read * width, width);
                    for (int x = 0; x < width; x++)
                    {
                        double sum = 0;
                        if (x >= radius && x < width - radius)
                        {
                            for (int k = 0; k < kernel.Length; k++)
                                sum += kernel[k] * row[x - radius + k];
                        }
                        else
                        {
                            for (int k = 0; k < kernel.Length; k++)
                                sum += kernel[k] * row[Reflect(x - radius + k, width)];
                        }
                        rows[start + x] = (float)sum;
                    }
                }
                for (int k = 0; k < kernel.Length; k++)
                    offsets[k] = (Reflect(y - radius + k, height) % depth) * width;
                int dest = y * width;
                for (int x = 0; x < width; x++)
                {
                    double sum = 0;
                    for (int k = 0; k < kernel.Length; k++)
                        sum += kernel[k] * rows[offsets[k] + x];
                    output[dest + x] = (float)sum;
                }
            }
        }
    }
}
