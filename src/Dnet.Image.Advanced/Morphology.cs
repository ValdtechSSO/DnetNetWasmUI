namespace Dnet.Image.Advanced;

/// <summary>Extrema over a square neighbourhood, clipped at the image boundary.</summary>
public enum MorphologyOperation
{
    /// <summary>Minimum.</summary>
    Erode,
    /// <summary>Maximum.</summary>
    Dilate,
    /// <summary>Erode, then dilate.</summary>
    Open,
    /// <summary>Dilate, then erode.</summary>
    Close
}

public static partial class AdvancedImage
{
    /// <summary>Filter RGB independently, preserving alpha, or filter only alpha. Radius zero is identity.</summary>
    public static void Morphology(Span<byte> rgba, int width, int height, MorphologyOperation operation,
        int radius = 1, bool alphaOnly = false) =>
        Morph(new Surface(rgba, default), width, height, operation, radius, alphaOnly);

    /// <summary>Filter RGBA16 in place with a square neighbourhood. The optional alpha-only mode preserves RGB.</summary>
    public static void Morphology(Span<ushort> rgba, int width, int height, MorphologyOperation operation,
        int radius = 1, bool alphaOnly = false) =>
        Morph(new Surface(default, rgba), width, height, operation, radius, alphaOnly);

    private static void Morph(Surface pixels, int width, int height, MorphologyOperation operation,
        int radius, bool alphaOnly)
    {
        Check(pixels.Length, width, height);
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        if (operation is < MorphologyOperation.Erode or > MorphologyOperation.Close)
            throw new ArgumentOutOfRangeException(nameof(operation));
        if (radius == 0) return;
        int length = Math.Max(width, height);
        radius = Math.Min(radius, length - 1);
        var indices = new int[length];
        var values = new ushort[length];
        bool maximum = operation is MorphologyOperation.Dilate or MorphologyOperation.Close;
        int passes = operation is MorphologyOperation.Open or MorphologyOperation.Close ? 2 : 1;
        for (int pass = 0; pass < passes; pass++, maximum = !maximum)
        {
            for (int c = alphaOnly ? 3 : 0; c < (alphaOnly ? 4 : 3); c++)
            {
                for (int y = 0; y < height; y++) Line(pixels, y * width * 4 + c, 4, width);
                for (int x = 0; x < width; x++) Line(pixels, x * 4 + c, width * 4, height);
            }
        }

        // A monotonic queue holds original samples, even after their positions
        // have been overwritten. Every sample enters and leaves at most once.
        void Line(Surface data, int start, int stride, int count)
        {
            int head = 0, tail = 0, next = 0;
            for (int i = 0; i < count; i++)
            {
                if (head < tail && indices[head] < i - radius) head++;
                int end = Math.Min(count - 1, i + radius);
                for (; next <= end; next++)
                {
                    int value = data.Read(start + next * stride);
                    while (tail > head && (maximum ? values[tail - 1] <= value : values[tail - 1] >= value)) tail--;
                    indices[tail] = next;
                    values[tail++] = (ushort)value;
                }
                data.Write(start + i * stride, values[head]);
            }
        }
    }
}
