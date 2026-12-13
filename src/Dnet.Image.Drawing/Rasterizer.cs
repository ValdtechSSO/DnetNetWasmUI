namespace Dnet.Image.Drawing;

public sealed partial class DrawingCanvas
{
    private const int Samples = 4;
    private readonly record struct Edge(double X, double Y, double EndY, double Slope, uint Direction, int Next);

    private void Rasterize(DrawingPath path, FillRule rule, DrawingBrush? brush, ushort[]? mask)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (rule is not (FillRule.NonZero or FillRule.EvenOdd)) throw new ArgumentOutOfRangeException(nameof(rule));
        // Bucket edges by first row. Zero is the empty list, other indices are one-based.
        var starts = new int[Height];
        var edges = new List<Edge>();
        int top = Height, bottom = 0;
        foreach (var contour in path.Contours)
        {
            var a = matrix.Map(contour[^1].X, contour[^1].Y);
            foreach (var point in contour)
            {
                var b = matrix.Map(point.X, point.Y);
                if (!double.IsFinite(b.X) || !double.IsFinite(b.Y))
                    throw new ArgumentException("Transformed point exceeds the numeric range.");
                bool down = b.Y > a.Y;
                var lo = down ? a : b;
                var hi = down ? b : a;
                a = b;
                if (lo.Y == hi.Y || hi.Y <= 0 || lo.Y >= Height) continue;
                int row = (int)Math.Max(0, lo.Y);
                top = Math.Min(top, row);
                bottom = Math.Max(bottom, (int)Math.Min(Height, Math.Ceiling(hi.Y)));
                edges.Add(new Edge(lo.X, lo.Y, hi.Y, (hi.X - lo.X) / (hi.Y - lo.Y), down ? 1u : 0u, starts[row]));
                starts[row] = edges.Count;
            }
        }
        if (edges.Count == 0) return;
        var inverse = matrix.Inverse();
        var active = new int[edges.Count];
        var hits = new uint[edges.Count];
        var counts = new byte[Width];
        int n = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int link = starts[y]; link != 0; link = edges[link - 1].Next)
                active[n++] = link - 1;
            int left = Width, right = 0;
            for (int s = 0; s < Samples; s++)
            {
                double scan = y + (s + .5) / Samples;
                int crossings = 0;
                for (int j = 0; j < n; j++)
                {
                    var edge = edges[active[j]];
                    if (scan >= edge.EndY)
                    {
                        active[j--] = active[--n];
                        continue;
                    }
                    if (scan < edge.Y) continue;
                    double x = edge.X + (scan - edge.Y) * edge.Slope;
                    uint subpixel = (uint)(Math.Clamp(x, 0, Width) * Samples + .5);
                    hits[crossings++] = (subpixel << 1) | edge.Direction;
                }
                if (crossings < 2) continue;
                Array.Sort(hits, 0, crossings);
                int wind = 0, from = 0;
                for (int j = 0; j < crossings; j++)
                {
                    int to = (int)(hits[j] >> 1);
                    if (from < to && (rule == FillRule.NonZero ? wind != 0 : (wind & 1) != 0))
                    {
                        left = Math.Min(left, from / Samples);
                        right = Math.Max(right, (to - 1) / Samples + 1);
                        AddSpan(counts, from, to);
                    }
                    wind += (hits[j] & 1) == 1 ? 1 : -1;
                    from = to;
                }
            }
            for (int x = left; x < right; x++)
            {
                int count = counts[x];
                if (count == 0) continue;
                counts[x] = 0;
                int i = y * Width + x;
                const int area = Samples * Samples;
                ushort coverage = wide == null ? (ushort)(257 * ((count * 255 + area / 2) / area))
                    : (ushort)((count * 65535 + area / 2) / area);
                if (mask != null) mask[i] = ClippedAlpha(i, coverage);
                else
                {
                    var point = inverse.Map(x + .5, y + .5);
                    if (wide != null || brush!.Is16Bit)
                    {
                        var ink = brush!.Sample16(point.X, point.Y);
                        PaintWide(i * 4, ink with { Alpha = Rgba64.Multiply(coverage, ink.Alpha) });
                        continue;
                    }
                    var colour = brush.Sample(point.X, point.Y);
                    Paint(i * 4, colour with { Alpha = Multiply(Rgba64.Round(coverage), colour.Alpha) });
                }
            }
        }
    }

    private static void AddSpan(byte[] counts, int from, int to)
    {
        int first = from / Samples, last = (to - 1) / Samples;
        if (first == last)
        {
            counts[first] += (byte)(to - from);
            return;
        }
        counts[first] += (byte)(Samples - from % Samples);
        for (int x = first + 1; x < last; x++) counts[x] += Samples;
        counts[last] += (byte)(to - last * Samples);
    }
}
