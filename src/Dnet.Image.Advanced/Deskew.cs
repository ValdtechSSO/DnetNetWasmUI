namespace Dnet.Image.Advanced;

public static partial class AdvancedImage
{
    /// <summary>Estimate the clockwise angle of near-horizontal text or rules in degrees. Returns zero on weak evidence.</summary>
    public static double EstimateSkew(ReadOnlySpan<byte> rgba, int width, int height, double maxDegrees = 15) =>
        Skew([], rgba, width, height, maxDegrees);

    /// <summary>Estimate clockwise skew in RGBA16 at 0.1 degree resolution. The search limit ranges from 0.1 to 45 degrees.</summary>
    public static double EstimateSkew(ReadOnlySpan<ushort> rgba, int width, int height, double maxDegrees = 15) =>
        Skew(rgba, [], width, height, maxDegrees);

    private static double Skew(ReadOnlySpan<ushort> wide, ReadOnlySpan<byte> narrow, int width, int height,
        double maxDegrees)
    {
        CheckFeatures(wide.Length + narrow.Length, width, height);
        if (!(maxDegrees >= .1 && maxDegrees <= 45)) throw new ArgumentOutOfRangeException(nameof(maxDegrees));
        if (width < 3 || height < 3) return 0;
        var edges = EdgeSamples(wide, narrow, width, height, true);
        if (edges.Length < 8) return 0;

        int limit = (int)(maxDegrees * 10);
        var profile = new int[2 * (2 * width + height)];
        var offsets = new int[width];
        long baseline = ProjectionScore(edges, width, 0, offsets, profile);
        long best = baseline;
        int angle = 0;
        // A coarse sweep locates the dominant orientation. Refine in a
        // narrow window rather than recomputing every tenth-degree profile.
        for (int pass = 0; pass < 2; pass++)
        {
            int step = pass == 0 ? 5 : 1;
            int first = pass == 0 ? -(limit / step * step) : Math.Max(-limit, angle - 5);
            int last = pass == 0 ? limit : Math.Min(limit, angle + 5);
            for (int tick = first; tick <= last; tick += step)
            {
                if (tick == 0) continue;
                long score = ProjectionScore(edges, width, tick, offsets, profile);
                if (score > best || (score == best && Math.Abs(tick) < Math.Abs(angle)))
                {
                    best = score;
                    angle = tick;
                }
            }
        }
        // Reject small improvements on noisy or already straight images.
        return best >= edges.Length && best > 1.05 * baseline ? angle / 10d : 0;
    }

    private static long ProjectionScore(ReadOnlySpan<int> edges, int width, int tenths,
        int[] offsets, int[] profile)
    {
        double slope = Math.Tan(tenths * (Math.PI / 1800));
        for (int x = 0; x < width; x++) offsets[x] = width - (int)Math.Floor(x * slope + .5);
        // Keep light-to-dark and dark-to-light edges in separate bins.
        // Incremental summation counts pairs of edges on the same baseline.
        Array.Clear(profile);
        long pairs = 0;
        foreach (int point in edges)
        {
            int index = point < 0 ? ~point : point;
            int bin = index / width + offsets[index % width];
            if (point < 0) bin += profile.Length / 2;
            pairs += profile[bin]++;
        }
        return pairs;
    }

    /// <summary>Correct detected skew on the same canvas. Returns the original clockwise angle. Newly exposed areas are transparent.</summary>
    public static double Deskew(Span<byte> rgba, int width, int height, double maxDegrees = 15)
    {
        double angle = EstimateSkew(rgba, width, height, maxDegrees);
        if (angle == 0) return 0;
        var source = Widen(rgba);
        // Emit each row directly to the destination to avoid a second wide image.
        var row = new ushort[width * 4];
        double radians = angle * (Math.PI / 180), c = Math.Cos(radians), s = Math.Sin(radians);
        for (int y = 0; y < height; y++)
        {
            DeskewRow(source, row, width, height, y, c, s);
            Narrow(row, rgba.Slice(y * width * 4, width * 4));
        }
        return angle;
    }

    /// <summary>Correct detected skew in RGBA16 by bilinear resampling in premultiplied space, preserving the canvas size.</summary>
    public static double Deskew(Span<ushort> rgba, int width, int height, double maxDegrees = 15)
    {
        double angle = EstimateSkew(rgba, width, height, maxDegrees);
        if (angle == 0) return 0;
        var source = rgba.ToArray();
        double radians = angle * (Math.PI / 180), c = Math.Cos(radians), s = Math.Sin(radians);
        for (int y = 0; y < height; y++)
            DeskewRow(source, rgba.Slice(y * width * 4, width * 4), width, height, y, c, s);
        return angle;
    }

    private static void DeskewRow(ReadOnlySpan<ushort> source, Span<ushort> row,
        int width, int height, int y, double c, double s)
    {
        double cx = (width - 1) * .5, cy = (height - 1) * .5;
        for (int x = 0; x < width; x++)
        {
            double u = c * (x - cx) - s * (y - cy) + cx;
            double v = s * (x - cx) + c * (y - cy) + cy;
            int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
            double fx = u - x0, fy = v - y0;
            double alpha = 0, red = 0, green = 0, blue = 0;
            for (int j = 0; j < 2; j++)
            for (int i = 0; i < 2; i++)
            {
                int sx = x0 + i, sy = y0 + j;
                if ((uint)sx >= (uint)width || (uint)sy >= (uint)height) continue;
                int p = 4 * (sy * width + sx);
                double weight = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy) * source[p + 3];
                alpha += weight;
                red += weight * source[p];
                green += weight * source[p + 1];
                blue += weight * source[p + 2];
            }
            WritePremultiplied(row, x * 4, red, green, blue, alpha, 1);
        }
    }
}
