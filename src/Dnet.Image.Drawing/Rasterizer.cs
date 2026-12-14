using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image.Drawing;

public sealed partial class DrawingCanvas
{
    /// <summary>Use 16 scanlines and 1/256-pixel horizontal coverage for paths and clips.
    /// The default is the original 4 × 4 sampling grid. This setting applies to subsequent paths.</summary>
    public bool HighPrecisionCoverage { get; set; }

    private readonly List<Edge> edges = [];
    private int[] starts = [], active = [], counts = [];
    private uint[] hits = [];

    internal void ClearTile()
    {
        pixels.AsSpan().Clear();
        states.Clear();
        ResetClip();
        ResetTransform();
    }

    private readonly record struct Edge(double X, double Y, double EndY, double Slope, uint Direction, int Next);

    private void Rasterize(DrawingPath path, FillRule rule, DrawingBrush? brush, ushort[]? mask)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (rule is not (FillRule.NonZero or FillRule.EvenOdd)) throw new ArgumentOutOfRangeException(nameof(rule));
        // Bucket edges by first row. Zero is the empty list, other indices are one-based.
        if (starts.Length == 0) starts = new int[Height];
        else starts.AsSpan().Clear();
        edges.Clear();
        int samples = HighPrecisionCoverage ? 16 : 4;
        int scale = HighPrecisionCoverage ? 256 : 4;
        int area = samples * scale;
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
        if (active.Length < edges.Count)
        {
            active = new int[edges.Capacity];
            hits = new uint[edges.Capacity];
        }
        if (counts.Length == 0) counts = new int[Width];
        else counts.AsSpan().Clear();
        Rgba? solid = wide == null && clip == null && mask == null ? brush?.OpaqueSolid : null;
        int n = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int link = starts[y]; link != 0; link = edges[link - 1].Next)
                active[n++] = link - 1;
            int left = Width, right = 0;
            for (int s = 0; s < samples; s++)
            {
                double scan = y + (s + .5) / samples;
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
                    uint subpixel = (uint)(Math.Clamp(x, 0, Width) * scale + .5);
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
                        left = Math.Min(left, from / scale);
                        right = Math.Max(right, (to - 1) / scale + 1);
                        AddSpan(counts, from, to, scale);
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
                if (count == area && solid is { } opaque)
                {
                    int start = x;
                    while (x + 1 < right && counts[x + 1] == area) x++;
                    counts.AsSpan(start, x - start + 1).Clear();
                    FillOpaque(i, x - start + 1, opaque);
                    continue;
                }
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

    private void FillOpaque(int pixel, int length, Rgba colour)
    {
        var words = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan(pixel * 4, length * 4));
        uint rgba = (uint)(colour.Red | colour.Green << 8 | colour.Blue << 16 | 255 << 24);
        if (!BitConverter.IsLittleEndian) rgba = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(rgba);
        if (PackedSimd.IsSupported || Vector128.IsHardwareAccelerated)
        {
            var blocks = MemoryMarshal.Cast<uint, Vector128<uint>>(words);
            var value = Vector128.Create(rgba);
            for (int i = 0; i < blocks.Length; i++) blocks[i] = value;
            words = words[(blocks.Length * 4)..];
        }
        words.Fill(rgba);
    }

    private static void AddSpan(int[] counts, int from, int to, int scale)
    {
        int first = from / scale, last = (to - 1) / scale;
        if (first == last)
        {
            counts[first] += to - from;
            return;
        }
        counts[first] += scale - from % scale;
        int x = first + 1;
        if (PackedSimd.IsSupported || Vector128.IsHardwareAccelerated)
        {
            var blocks = MemoryMarshal.Cast<int, Vector128<int>>(counts.AsSpan(x, last - x));
            var amount = Vector128.Create(scale);
            for (int i = 0; i < blocks.Length; i++) blocks[i] += amount;
            x += blocks.Length * 4;
        }
        for (; x < last; x++) counts[x] += scale;
        counts[last] += to - last * scale;
    }
}
