using System.Text;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;

namespace Dnet.Image.Vector;

/// <summary>Arc-length queries on SVG subpaths using the drawing engine's adaptive curve subdivision.</summary>
public sealed class PathMeasure
{
    private readonly record struct Edge(DrawingPoint A, DrawingPoint B, double Start, double End, int Contour)
    {
        public DrawingPoint Point(double distance)
        {
            double t = Math.Clamp((distance - Start) / (End - Start), 0, 1);
            return new(A.X + t * (B.X - A.X), A.Y + t * (B.Y - A.Y));
        }
    }

    private readonly List<Edge> edges = [];

    /// <summary>Total length including closing segments, excluding moves.</summary>
    public double Length { get; }

    /// <summary>Measure a path in user units.</summary>
    public PathMeasure(string data)
    {
        int contour = 0;
        foreach (var points in DrawingPath.ParseSvg(data).Contours)
        {
            contour++;
            for (int i = 1; i < points.Count; i++)
            {
                var a = points[i-1];
                var b = points[i];
                double end = Length + double.Hypot(b.X-a.X, b.Y-a.Y);
                if (!double.IsFinite(end)) throw new FormatException("Invalid path length.");
                if (end > Length) edges.Add(new(a, b, Length, end, contour));
                Length = end;
            }
        }
    }

    /// <summary>Return the point and unit tangent at a distance clamped to this path.</summary>
    public (DrawingPoint Position, DrawingPoint Tangent) Sample(double distance)
    {
        if (!double.IsFinite(distance)) throw new ArgumentOutOfRangeException(nameof(distance));
        if (edges.Count == 0) throw new InvalidOperationException("No measurable segments.");
        int lo = 0, hi = edges.Count-1;
        while (lo < hi)
        {
            int m = (lo + hi) / 2;
            if (edges[m].End < distance) lo = m+1;
            else hi = m;
        }
        var e = edges[lo];
        return (e.Point(distance), new((e.B.X-e.A.X)/(e.End-e.Start), (e.B.Y-e.A.Y)/(e.End-e.Start)));
    }

    internal void Stroke(SceneRecorder target, double width, ScenePaint paint, string cap, double[]? pattern,
        double offset, double calibration)
    {
        if (edges.Count == 0) return;
        if (calibration <= 0 || pattern is { Length: 0 or > 256 } || pattern?.Any(n => n < 0) == true)
            throw new FormatException("Invalid dash pattern or pathLength.");
        if (pattern != null && pattern.Length % 2 == 1) pattern = [.. pattern, .. pattern];
        if (pattern == null || pattern.Sum() == 0) { pattern = [Length]; offset = 0; calibration = Length; }
        double scale = Length / calibration;
        for (int i = 0; i < pattern.Length; i++) pattern[i] *= scale;
        double period = pattern.Sum();
        double phase = offset * scale % period;
        if (!double.IsFinite(phase)) throw new FormatException("Invalid dash period.");
        if (phase < 0) phase += period;

        // A single filled outline avoids compositing overlapping sections of translucent strokes twice.
        var data = new StringBuilder();
        double r = width / 2;
        void Disc(DrawingPoint p) => data.Append(FormattableString.Invariant(
            $"M{p.X+r} {p.Y}a{r} {r} 0 1 1 {-width} 0a{r} {r} 0 1 1 {width} 0Z"));
        int budget = 65536, contour = 0, index = 0;
        double remaining = 0;
        bool joined = false;
        for (int k = 0; k < edges.Count; k++)
        {
            var e = edges[k];
            if (e.Contour != contour)
            {
                contour = e.Contour;
                index = 0;
                remaining = pattern[0] - phase;
                while (remaining < 0)
                {
                    if (--budget < 0) throw new InvalidDataException("Excessive dash expansion.");
                    index = (index+1) % pattern.Length;
                    remaining += pattern[index];
                }
                joined = false;
            }
            double pos = e.Start;
            while (pos < e.End)
            {
                if (--budget < 0 || data.Length > 262144) throw new InvalidDataException("Excessive dash expansion.");
                double step = Math.Min(remaining, e.End-pos);
                double end = step == e.End-pos ? e.End : pos+step;
                bool finish = step == remaining || end == e.End && (k+1 == edges.Count || edges[k+1].Contour != contour);
                if ((index & 1) == 0)
                {
                    var a = e.Point(pos);
                    var b = e.Point(end);
                    double dx = (e.B.X-e.A.X)*r/(e.End-e.Start), dy = (e.B.Y-e.A.Y)*r/(e.End-e.Start);
                    if (joined || cap == "round") Disc(a);
                    if (finish && cap == "round" && step > 0) Disc(b);
                    if (cap == "square")
                    {
                        if (!joined) a = new(a.X-dx, a.Y-dy);
                        if (finish) b = new(b.X+dx, b.Y+dy);
                    }
                    if (step > 0 || cap == "square")
                        data.Append(FormattableString.Invariant($"M{a.X+dy} {a.Y-dx}L{b.X+dy} {b.Y-dx}L{b.X-dy} {b.Y+dx}L{a.X-dy} {a.Y+dx}Z"));
                    joined = !finish;
                }
                pos = end;
                remaining -= step;
                if (remaining == 0)
                {
                    index = (index+1) % pattern.Length;
                    remaining = pattern[index];
                }
            }
        }
        if (data.Length > 262144) throw new InvalidDataException("Excessive dash expansion.");
        if (data.Length > 0) target.FillPath(data.ToString(), paint);
    }
}
