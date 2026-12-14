using System.Globalization;
using System.Text;
using Dnet.Image.Drawing;

namespace Dnet.Image.Vector;

/// <summary>Set operation between two filled paths.</summary>
public enum PathOperation
{
    /// <summary>Either path.</summary>
    Union,
    /// <summary>Both paths.</summary>
    Intersection,
    /// <summary>First path outside the second.</summary>
    Difference,
    /// <summary>Exactly one path.</summary>
    Xor
}

/// <summary>Boolean operations on filled SVG geometry, using the same curve flattening as Drawing.</summary>
public static partial class PathBoolean
{
    private readonly record struct Edge(double X, double Y, double End, double Slope, int Wind, bool Second)
    {
        internal double At(double y) => X + (y - Y) * Slope;
    }

    /// <summary>Return SVG path data for a fill. Empty results use a move with no segments.</summary>
    public static string Combine(string first, string second, PathOperation operation, FillRule rule = FillRule.NonZero)
    {
        if (operation is < PathOperation.Union or > PathOperation.Xor) throw new ArgumentOutOfRangeException(nameof(operation));
        if (rule is not (FillRule.EvenOdd or FillRule.NonZero)) throw new ArgumentOutOfRangeException(nameof(rule));
        var edges = new List<Edge>();
        var levels = new SortedSet<double>();
        void Add(string data, bool right)
        {
            foreach (var contour in DrawingPath.ParseSvg(data).Contours)
            {
                var a = contour[^1];
                foreach (var b in contour)
                {
                    if (a.Y != b.Y)
                    {
                        if (edges.Count >= 2048) throw new InvalidDataException("Too many boolean path edges.");
                        var (lo, hi) = a.Y < b.Y ? (a, b) : (b, a);
                        var edge = new Edge(lo.X, lo.Y, hi.Y, (hi.X - lo.X) / (hi.Y - lo.Y), a.Y < b.Y ? 1 : -1, right);
                        levels.Add(lo.Y);
                        levels.Add(hi.Y);
                        // Split bands at every crossing so horizontal edge order is constant within each band.
                        foreach (var e in edges)
                        {
                            double top = Math.Max(e.Y, lo.Y), bottom = Math.Min(e.End, hi.Y);
                            if (bottom <= top || e.Slope == edge.Slope) continue;
                            double y = top + (e.At(top) - edge.At(top)) / (edge.Slope - e.Slope);
                            if (y > top && y < bottom) levels.Add(y);
                            if (levels.Count > 8192) throw new InvalidDataException("Too many intersections.");
                        }
                        edges.Add(edge);
                    }
                    a = b;
                }
            }
        }
        Add(first, false);
        Add(second, true);
        bool Inside(int winding) => rule == FillRule.NonZero ? winding != 0 : (winding & 1) != 0;
        var output = new StringBuilder();
        var active = new List<Edge>();
        double start = levels.Min;
        foreach (double end in levels)
        {
            double mid = (start + end) / 2;
            if (end == start) continue;
            active.Clear();
            foreach (var edge in edges) if (edge.Y <= mid && mid < edge.End) active.Add(edge);
            active.Sort((a, b) => a.At(mid).CompareTo(b.At(mid)));
            int left = 0, right = 0;
            Edge begin = default;
            bool filling = false;
            foreach (var edge in active)
            {
                if (edge.Second) right += edge.Wind; else left += edge.Wind;
                bool inside = operation switch
                {
                    PathOperation.Union => Inside(left) || Inside(right),
                    PathOperation.Intersection => Inside(left) && Inside(right),
                    PathOperation.Difference => Inside(left) && !Inside(right),
                    _ => Inside(left) != Inside(right)
                };
                if (inside && !filling) begin = edge;
                if (!inside && filling && edge.At(mid) > begin.At(mid))
                {
                    output.Append(CultureInfo.InvariantCulture,
                        $"M{begin.At(start)} {start}L{edge.At(start)} {start}L{edge.At(end)} {end}L{begin.At(end)} {end}Z");
                    if (output.Length > 262144) throw new InvalidDataException("Boolean path output exceeds the path limit.");
                }
                filling = inside;
            }
            start = end;
        }
        return output.Length == 0 ? "M0 0" : output.ToString();
    }
}
