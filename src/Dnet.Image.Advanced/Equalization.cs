namespace Dnet.Image.Advanced;

public static partial class AdvancedImage
{
    // One set of algorithms for both precisions, with no conversion of the image.
    private readonly ref struct Surface
    {
        private readonly Span<byte> narrow;
        private readonly Span<ushort> wide;
        internal Surface(Span<byte> bytes, Span<ushort> words)
        {
            narrow = bytes;
            wide = words;
        }

        internal int Length => narrow.IsEmpty ? wide.Length : narrow.Length;
        internal int Maximum => narrow.IsEmpty ? 65535 : 255;
        internal int Read(int p) => narrow.IsEmpty ? wide[p] : narrow[p];
        internal void Write(int p, int value)
        {
            if (narrow.IsEmpty) wide[p] = (ushort)value;
            else narrow[p] = (byte)value;
        }

        // Rounded encoded Rec. 709 luma. Coefficients sum to 65536.
        internal int Luma(int p) => (int)((13933u * (uint)Read(p) + 46871u * (uint)Read(p + 1)
            + 4732u * (uint)Read(p + 2) + 32768u) >> 16);

        internal void Shift(int p, int delta)
        {
            for (int c = 0; c < 3; c++) Write(p + c, Math.Clamp(Read(p + c) + delta, 0, Maximum));
        }
    }

    /// <summary>Equalize encoded luma of visible RGBA8 pixels in place. Preserve alpha and hidden colours.</summary>
    public static void EqualizeHistogram(Span<byte> rgba, int width, int height) =>
        Equalize(new Surface(rgba, default), width, height);

    /// <summary>Equalize visible RGBA16 pixels with a full 65,536-bin luma histogram.</summary>
    public static void EqualizeHistogram(Span<ushort> rgba, int width, int height) =>
        Equalize(new Surface(default, rgba), width, height);

    private static void Equalize(Surface pixels, int width, int height)
    {
        Check(pixels.Length, width, height);
        var counts = new int[pixels.Maximum + 1];
        int total = 0;
        for (int p = 0; p < pixels.Length; p += 4)
        {
            if (pixels.Read(p + 3) == 0) continue;
            counts[pixels.Luma(p)]++;
            total++;
        }
        if (total == 0) return;
        int first = 0;
        while (counts[first] == 0) first++;
        int range = total - counts[first];
        if (range == 0) return;
        counts[first] = -first;
        long cumulative = 0;
        for (int i = first + 1; i < counts.Length; i++)
        {
            cumulative += counts[i];
            counts[i] = (int)((cumulative * pixels.Maximum + range / 2) / range) - i;
        }
        for (int p = 0; p < pixels.Length; p += 4)
            if (pixels.Read(p + 3) != 0) pixels.Shift(p, counts[pixels.Luma(p)]);
    }

    /// <summary>Apply contrast-limited adaptive histogram equalization to RGBA8. Clip limit is relative to mean bin population.</summary>
    public static void Clahe(Span<byte> rgba, int width, int height, int tileSize = 64, double clipLimit = 2) =>
        Adaptive(new Surface(rgba, default), width, height, tileSize, clipLimit);

    /// <summary>Apply adaptive luma equalization to RGBA16 with interpolation between bins and tile centres.</summary>
    public static void Clahe(Span<ushort> rgba, int width, int height, int tileSize = 64, double clipLimit = 2) =>
        Adaptive(new Surface(default, rgba), width, height, tileSize, clipLimit);

    private static void Adaptive(Surface pixels, int width, int height, int tileSize, double clipLimit)
    {
        Check(pixels.Length, width, height);
        if (tileSize is < 8 or > 4096) throw new ArgumentOutOfRangeException(nameof(tileSize));
        if (!(clipLimit >= 1 && clipLimit <= 65536)) throw new ArgumentOutOfRangeException(nameof(clipLimit));
        int columns = (width - 1) / tileSize + 1;
        int rows = (height - 1) / tileSize + 1;
        int bins = pixels.Maximum == 255 ? 256 : tileSize < 32 ? 256 : tileSize < 64 ? 1024 : 4096;
        int step = (pixels.Maximum + 1) / bins;
        var counts = new int[bins];
        // Equalize in place. Read the next row of tile histograms before changing
        // any pixels in it. Memory scales with width, independent of image height.
        var upper = new int[checked(columns * (bins + 1))];
        var lower = new int[upper.Length];
        BuildRow(pixels, width, height, 0, tileSize, clipLimit, counts, upper, step);
        int y = 0;
        for (int row = 0; row < rows; row++)
        {
            int next = Math.Min(row + 1, rows - 1);
            if (next != row) BuildRow(pixels, width, height, next, tileSize, clipLimit, counts, lower, step);
            double y0 = Centre(row, tileSize, height), y1 = Centre(next, tileSize, height);
            int end = row == next ? height : (int)Math.Ceiling(y1);
            for (; y < end; y++)
            {
                double fy = y1 == y0 ? 0 : Math.Max(0, (y - y0) / (y1 - y0));
                int x = 0;
                for (int col = 0; col < columns; col++)
                {
                    int right = Math.Min(col + 1, columns - 1);
                    double x0 = Centre(col, tileSize, width), x1 = Centre(right, tileSize, width);
                    int stop = col == right ? width : (int)Math.Ceiling(x1);
                    int leftOffset = col * (bins + 1), rightOffset = right * (bins + 1);
                    for (; x < stop; x++)
                    {
                        int p = (y * width + x) * 4;
                        if (pixels.Read(p + 3) == 0) continue;
                        int value = pixels.Luma(p);
                        double fx = x1 == x0 ? 0 : Math.Max(0, (x - x0) / (x1 - x0));
                        int bin = value / step;
                        double fraction = (value % step + 1d) / step;
                        double top = Blend(At(upper, leftOffset + bin, fraction), At(upper, rightOffset + bin, fraction), fx);
                        double bottom = Blend(At(lower, leftOffset + bin, fraction), At(lower, rightOffset + bin, fraction), fx);
                        pixels.Shift(p, (int)Math.Floor(Blend(top, bottom, fy) + .5));
                    }
                }
            }
            (upper, lower) = (lower, upper);
        }

        static double Centre(int i, int size, int limit) => i * size + (Math.Min(size, limit - i * size) - 1) * .5;
        static double At(int[] map, int i, double f) => Blend(map[i], map[i + 1], f);
        static double Blend(double a, double b, double f) => a + (b - a) * f;
    }

    private static void BuildRow(Surface pixels, int width, int height, int row, int size,
        double clip, int[] histogram, int[] maps, int step)
    {
        int bins = histogram.Length, offset = 0;
        for (int x = 0; x < width; x += size, offset += bins + 1)
        {
            Array.Clear(histogram);
            int last = Math.Min(width, x + size);
            int total = 0, occupied = 0;
            for (int y = row * size; y < Math.Min(height, (row + 1) * size); y++)
            {
                int end = (y * width + last) * 4;
                for (int p = (y * width + x) * 4; p < end; p += 4)
                {
                    if (pixels.Read(p + 3) == 0) continue;
                    if (++histogram[pixels.Luma(p) / step] == 1) occupied++;
                    total++;
                }
            }
            if (occupied <= 1)
            {
                maps.AsSpan(offset, bins + 1).Clear();
                continue;
            }
            int cap = Math.Max(1, (int)Math.Min(total, clip * total / bins));
            int excess = 0;
            for (int i = 0; i < bins; i++)
            {
                if (histogram[i] > cap)
                {
                    excess += histogram[i] - cap;
                    histogram[i] = cap;
                }
            }
            // Distribute the clipped population evenly, including the remainder.
            // Store deltas at bin boundaries so flat neighbours contribute identity.
            int sum = 0;
            maps[offset] = 0;
            for (int i = 1; i <= bins; i++)
            {
                sum += histogram[i - 1];
                long cumulative = sum + ((long)excess * i + bins / 2) / bins;
                maps[offset + i] = (int)((cumulative * pixels.Maximum + total / 2) / total) - (i * step - 1);
            }
        }
    }
}
