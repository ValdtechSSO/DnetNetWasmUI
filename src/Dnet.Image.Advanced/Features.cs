namespace Dnet.Image.Advanced;

/// <summary>A line x cos(angle) + y sin(angle) = distance, in pixel coordinates. The normal angle is clockwise in [0,180).</summary>
public readonly record struct ImageLine(double AngleDegrees, double Distance, int Votes);

/// <summary>Pixel coordinates and the normalized minimum eigenvalue of the local gradient tensor.</summary>
public readonly record struct ImageCorner(int X, int Y, double Score);

public static partial class AdvancedImage
{
    // Advance one row at a time. Both sample depths use the same full-range
    // integer luminance after composition on white, ignoring hidden colours.
    private sealed class GradientRows(int width)
    {
        private int[] top = new int[width], mid = new int[width], bottom = new int[width];

        internal void Push(ReadOnlySpan<ushort> wide, ReadOnlySpan<byte> narrow, int y)
        {
            (top, mid, bottom) = (mid, bottom, top);
            int p = y * width * 4;
            if (wide.IsEmpty)
            {
                for (int x = 0; x < width; x++, p += 4)
                    bottom[x] = Luma16(narrow[p] * 257, narrow[p + 1] * 257, narrow[p + 2] * 257, narrow[p + 3] * 257);
            }
            else
            {
                for (int x = 0; x < width; x++, p += 4)
                    bottom[x] = Luma16(wide[p], wide[p + 1], wide[p + 2], wide[p + 3]);
            }
        }

        private static int Luma16(int r, int g, int b, int alpha)
        {
            int value = (54 * r + 183 * g + 19 * b + 128) >> 8;
            return 65535 - (int)(((uint)(65535 - value) * (uint)alpha + 32767) / 65535);
        }

        internal void Sobel(int x, out int dx, out int dy)
        {
            int a = bottom[x + 1] - top[x - 1], b = top[x + 1] - bottom[x - 1];
            dx = a + b + 2 * (mid[x + 1] - mid[x - 1]);
            dy = a - b + 2 * (bottom[x] - top[x]);
        }
    }

    private static void CheckFeatures(int length, int width, int height)
    {
        Check(length, width, height);
        if (width > 32768 || height > 32768 || width * height > 67108864)
            throw new ArgumentException("Feature analysis supports up to 32768 pixels per side and 64 Mi pixels.");
    }

    /// <summary>Find up to 256 prominent lines using Sobel edges and Hough voting. Zero minimum votes selects an adaptive threshold.</summary>
    public static ImageLine[] DetectLines(ReadOnlySpan<byte> rgba, int width, int height, int maxLines = 32, int minVotes = 0) =>
        Hough([], rgba, width, height, maxLines, minVotes);

    /// <summary>Find lines on an RGBA16 surface in descending order of sampled Hough votes.</summary>
    public static ImageLine[] DetectLines(ReadOnlySpan<ushort> rgba, int width, int height, int maxLines = 32, int minVotes = 0) =>
        Hough(rgba, [], width, height, maxLines, minVotes);

    private static ImageLine[] Hough(ReadOnlySpan<ushort> wide, ReadOnlySpan<byte> narrow, int width, int height,
        int maxLines, int minVotes)
    {
        CheckFeatures(wide.Length + narrow.Length, width, height);
        if (maxLines is < 0 or > 256) throw new ArgumentOutOfRangeException(nameof(maxLines));
        ArgumentOutOfRangeException.ThrowIfNegative(minVotes);
        if (maxLines == 0 || width < 3 || height < 3) return [];
        var edges = EdgeSamples(wide, narrow, width, height, false);
        if (edges.Length < 2) return [];

        double diagonal = Math.Sqrt((double)width * width + (double)height * height);
        int step = (int)Math.Ceiling(diagonal / 4096);
        int radius = (int)Math.Ceiling(diagonal / step);
        int stride = 2 * radius + 1;
        var votes = new int[stride * 180];
        int peak = 0;
        // Vote for all normals. Restriction to local gradient angles would
        // discard shallow, stair-stepped lines on low-resolution scans.
        for (int angle = 0; angle < 180; angle++)
        {
            double theta = angle * (Math.PI / 180);
            double c = Math.Cos(theta) / step, s = Math.Sin(theta) / step;
            int row = angle * stride + radius;
            foreach (int i in edges)
            {
                int bin = (int)Math.Floor((i % width) * c + (i / width) * s + .5);
                peak = Math.Max(peak, ++votes[row + bin]);
            }
        }

        if (minVotes == 0) minVotes = Math.Max(4, (peak + 2) / 3);
        if (minVotes > peak) return [];
        var peaks = new FeaturePeaks();
        for (int i = 0; i < votes.Length; i++)
        {
            if (votes[i] < minVotes) continue;
            int angle = i / stride, distance = i % stride - radius;
            bool keep = true;
            for (int t = angle - 2; t <= angle + 2 && keep; t++)
            {
                // A wrap by 180 degrees reverses the sign of the distance.
                int d = t is < 0 or >= 180 ? -distance : distance;
                int row = (t + 180) % 180 * stride + radius;
                for (int j = Math.Max(-radius, d - 2); j <= Math.Min(radius, d + 2); j++)
                {
                    int other = row + j;
                    if (votes[other] > votes[i] || (votes[other] == votes[i] && other < i))
                    {
                        keep = false;
                        break;
                    }
                }
            }
            if (keep) peaks.Add(i, votes[i]);
        }

        peaks.Sort();
        var result = new ImageLine[Math.Min(maxLines, peaks.Count)];
        for (int i = 0; i < result.Length; i++)
        {
            int index = peaks.Index(i);
            result[i] = new(index / stride, (index % stride - radius) * step, votes[index]);
        }
        return result;
    }

    private static ReadOnlySpan<int> EdgeSamples(ReadOnlySpan<ushort> wide, ReadOnlySpan<byte> narrow,
        int width, int height, bool horizontal)
    {
        int capacity = Math.Min(width * height, horizontal ? 32768 : 65536);
        var edges = new int[capacity];
        var rows = new GradientRows(width);
        rows.Push(wide, narrow, 0);
        rows.Push(wide, narrow, 1);
        int seen = 0;
        uint seed = 0x5EED;
        for (int y = 1; y < height - 1; y++)
        {
            rows.Push(wide, narrow, y + 1);
            for (int x = 1; x < width - 1; x++)
            {
                rows.Sobel(x, out int dx, out int dy);
                if (Math.Abs(dx) + Math.Abs(dy) < 32768 || (horizontal && Math.Abs(dx) > Math.Abs(dy))) continue;
                // Deterministic reservoir sampling caps work without favouring
                // the top of a tall page. Deskew keeps the contrast polarity.
                int slot = seen++;
                if (slot >= capacity)
                {
                    seed = unchecked(seed * 1664525u + 1013904223u);
                    slot = (int)(((ulong)seed * (uint)seen) >> 32);
                    if (slot >= capacity) continue;
                }
                int index = y * width + x;
                edges[slot] = horizontal && dy < 0 ? ~index : index;
            }
        }
        return edges.AsSpan(0, Math.Min(seen, capacity));
    }

    // Positive float bits sort by magnitude. Prefer the earliest raster
    // coordinate on ties, independent of the runtime's sort stability.
    private sealed class FeaturePeaks
    {
        private long[] entries = new long[128];
        internal int Count { get; private set; }

        internal void Add(int index, float score)
        {
            if (Count == entries.Length) Array.Resize(ref entries, Count * 2);
            entries[Count++] = ((long)BitConverter.SingleToInt32Bits(score) << 32) | (uint)(int.MaxValue - index);
        }

        internal void Sort() => Array.Sort(entries, 0, Count);
        internal int Index(int position) => int.MaxValue - unchecked((int)entries[Count - position - 1]);
        internal float Score(int position) => BitConverter.Int32BitsToSingle((int)(entries[Count - position - 1] >> 32));
    }

    /// <summary>Detect Shi–Tomasi corners with a relative quality threshold and a minimum Euclidean spacing in pixels.</summary>
    public static ImageCorner[] DetectCorners(ReadOnlySpan<byte> rgba, int width, int height, int maxCorners = 128,
        double quality = .01, int minDistance = 5) => Corners([], rgba, width, height, maxCorners, quality, minDistance);

    /// <summary>Detect up to 4096 Shi–Tomasi corners on an RGBA16 surface. Quality is in (0,1].</summary>
    public static ImageCorner[] DetectCorners(ReadOnlySpan<ushort> rgba, int width, int height, int maxCorners = 128,
        double quality = .01, int minDistance = 5) => Corners(rgba, [], width, height, maxCorners, quality, minDistance);

    private static ImageCorner[] Corners(ReadOnlySpan<ushort> wide, ReadOnlySpan<byte> narrow, int width, int height,
        int maxCorners, double quality, int minDistance)
    {
        CheckFeatures(wide.Length + narrow.Length, width, height);
        if (maxCorners is < 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(maxCorners));
        if (!(quality > 0 && quality <= 1)) throw new ArgumentOutOfRangeException(nameof(quality));
        if (minDistance is < 1 or > 32768) throw new ArgumentOutOfRangeException(nameof(minDistance));
        if (maxCorners == 0 || width < 3 || height < 3) return [];

        var peaks = new FeaturePeaks();
        var rows = new GradientRows(width);
        rows.Push(wide, narrow, 0);
        rows.Push(wide, narrow, 1);
        var xx = new double[3 * width];
        var xy = new double[3 * width];
        var yy = new double[3 * width];
        var scores = new float[3 * width];
        // Three rows of gradients feed a 3x3 tensor. Three response rows
        // then suffice to find local maxima without a full-frame score map.
        for (int y = 1; y <= height; y++)
        {
            int row = y % 3 * width;
            if (y < height - 1)
            {
                rows.Push(wide, narrow, y + 1);
                for (int x = 1; x < width - 1; x++)
                {
                    rows.Sobel(x, out int dx, out int dy);
                    xx[row + x] = (double)dx * dx;
                    xy[row + x] = (double)dx * dy;
                    yy[row + x] = (double)dy * dy;
                }
            }
            else
            {
                xx.AsSpan(row, width).Clear();
                xy.AsSpan(row, width).Clear();
                yy.AsSpan(row, width).Clear();
            }
            if (y < 2) continue;
            int scoreRow = (y - 1) % 3 * width;
            if (y < height)
            {
                double a = 0, b = 0, c = 0;
                for (int x = 1; x < width; x++)
                {
                    for (int j = x; j < xx.Length; j += width)
                    {
                        a += xx[j];
                        b += xy[j];
                        c += yy[j];
                        if (x >= 3)
                        {
                            a -= xx[j - 3];
                            b -= xy[j - 3];
                            c -= yy[j - 3];
                        }
                    }
                    if (x < 2) continue;
                    double small = .5 * (a + c - Math.Sqrt((a - c) * (a - c) + 4 * b * b));
                    scores[scoreRow + x - 1] = (float)(small / (9d * 4 * 65535 * 4 * 65535));
                }
            }
            else scores.AsSpan(scoreRow, width).Clear();
            if (y < 3) continue;
            int previous = (y - 3) % 3 * width;
            int current = (y - 2) % 3 * width;
            for (int x = 1; x < width - 1; x++)
            {
                float value = scores[current + x];
                if (value <= 0 || value <= scores[current + x - 1] || value < scores[current + x + 1]) continue;
                bool keep = true;
                for (int i = x - 1; i <= x + 1; i++)
                    if (value <= scores[previous + i] || value < scores[scoreRow + i]) keep = false;
                if (keep) peaks.Add((y - 2) * width + x, value);
            }
        }

        if (peaks.Count == 0) return [];
        peaks.Sort();
        var result = new ImageCorner[Math.Min(maxCorners, peaks.Count)];
        double threshold = peaks.Score(0) * quality;
        int count = 0;
        for (int i = 0; i < peaks.Count && count < result.Length; i++)
        {
            float score = peaks.Score(i);
            if (score < threshold) break;
            int index = peaks.Index(i), x = index % width, y = index / width;
            bool keep = true;
            for (int j = 0; j < count; j++)
            {
                int dx = x - result[j].X, dy = y - result[j].Y;
                if (dx * dx + dy * dy >= minDistance * minDistance) continue;
                keep = false;
                break;
            }
            if (keep) result[count++] = new(x, y, score);
        }
        return count == result.Length ? result : result.AsSpan(0, count).ToArray();
    }
}
