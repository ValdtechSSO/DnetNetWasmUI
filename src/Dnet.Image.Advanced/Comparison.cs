namespace Dnet.Image.Advanced;

/// <summary>Errors in sample units, number of differing pixels, PSNR in dB and mean luma SSIM.</summary>
public readonly record struct ImageComparison(double MeanSquaredError, double MeanAbsoluteError,
    int MaximumDifference, int DifferentPixels, double Psnr, double Ssim);

public static partial class AdvancedImage
{
    /// <summary>Compare two RGBA8 images. Alpha optionally counts towards the errors and PSNR. SSIM always uses RGB luma.</summary>
    public static ImageComparison Compare(ReadOnlySpan<byte> reference, ReadOnlySpan<byte> candidate,
        int width, int height, bool includeAlpha = false) =>
        CompareCore(new Samples(reference, default), new Samples(candidate, default), width, height, includeAlpha);

    /// <summary>Compare two RGBA16 images without quantization. PSNR is positive infinity for identical samples.</summary>
    public static ImageComparison Compare(ReadOnlySpan<ushort> reference, ReadOnlySpan<ushort> candidate,
        int width, int height, bool includeAlpha = false) =>
        CompareCore(new Samples(default, reference), new Samples(default, candidate), width, height, includeAlpha);

    private readonly ref struct Samples
    {
        private readonly ReadOnlySpan<byte> bytes;
        private readonly ReadOnlySpan<ushort> words;
        internal Samples(ReadOnlySpan<byte> narrow, ReadOnlySpan<ushort> wide)
        {
            bytes = narrow;
            words = wide;
        }

        internal int Length => bytes.IsEmpty ? words.Length : bytes.Length;
        internal int Maximum => bytes.IsEmpty ? 65535 : 255;
        internal int Read(int p) => bytes.IsEmpty ? words[p] : bytes[p];
        internal double Luma(int p) => .2126 * Read(p) + .7152 * Read(p + 1) + .0722 * Read(p + 2);
    }

    private static ImageComparison CompareCore(Samples a, Samples b, int width, int height, bool alpha)
    {
        Check(a.Length, width, height);
        Check(b.Length, width, height);
        long squares = 0, absolute = 0;
        int maximum = 0, changed = 0, channels = alpha ? 4 : 3;
        for (int p = 0; p < a.Length; p += 4)
        {
            int difference = 0;
            for (int c = 0; c < channels; c++)
            {
                int d = Math.Abs(a.Read(p + c) - b.Read(p + c));
                squares += (long)d * d;
                absolute += d;
                difference = Math.Max(difference, d);
            }
            if (difference > 0) changed++;
            maximum = Math.Max(maximum, difference);
        }
        if (maximum == 0) return new ImageComparison(0, 0, 0, 0, double.PositiveInfinity, 1);
        double count = width * height * channels;
        double mse = squares / count;
        return new ImageComparison(mse, absolute / count, maximum, changed,
            10 * Math.Log10((double)a.Maximum * a.Maximum / mse), StructuralSimilarity(a, b, width, height));
    }

    private struct Moments
    {
        internal double X, Y, XX, YY, XY;

        internal void Add(in Moments other, double weight)
        {
            X += weight * other.X;
            Y += weight * other.Y;
            XX += weight * other.XX;
            YY += weight * other.YY;
            XY += weight * other.XY;
        }
    }

    // Valid 11x11 Gaussian windows (sigma 1.5), population moments. Only the
    // last eleven horizontally filtered scanlines are needed for the vertical pass.
    private static double StructuralSimilarity(Samples a, Samples b, int width, int height)
    {
        int radius = Math.Min(5, (Math.Min(width, height) - 1) / 2);
        int size = 2 * radius + 1;
        Span<double> kernel = stackalloc double[11];
        double sum = 0;
        for (int i = -radius; i <= radius; i++)
            sum += kernel[i + radius] = Math.Exp(-(i * i) / 4.5);
        for (int i = 0; i < size; i++) kernel[i] /= sum;
        int columns = width - 2 * radius;
        var ring = new Moments[columns * size];
        var row = new Moments[width];
        double c1 = .0001 * a.Maximum * a.Maximum, c2 = .0009 * a.Maximum * a.Maximum;
        double score = 0;
        for (int y = 0; y < height; y++)
        {
            int start = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                double l = a.Luma(start + 4 * x), r = b.Luma(start + 4 * x);
                row[x] = new Moments { X = l, Y = r, XX = l * l, YY = r * r, XY = l * r };
            }
            int offset = y % size * columns;
            for (int x = 0; x < columns; x++)
            {
                Moments m = default;
                for (int k = 0; k < size; k++) m.Add(in row[x + k], kernel[k]);
                ring[offset + x] = m;
            }
            if (y < size - 1) continue;
            for (int x = 0; x < columns; x++)
            {
                Moments m = default;
                int index = offset + x;
                for (int k = 0; k < size; k++)
                {
                    index += columns;
                    if (index >= ring.Length) index -= ring.Length;
                    m.Add(in ring[index], kernel[k]);
                }
                double means = 2 * m.X * m.Y, energy = m.X * m.X + m.Y * m.Y;
                double covariance = 2 * m.XY - means, variance = m.XX + m.YY - energy;
                score += ((means + c1) * (covariance + c2)) / ((energy + c1) * (variance + c2));
            }
        }
        return Math.Clamp(score / (columns * (height - 2 * radius)), -1, 1);
    }
}
