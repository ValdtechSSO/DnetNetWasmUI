namespace Dnet.Image.Drawing;

/// <summary>A point in canvas user coordinates.</summary>
public readonly record struct DrawingPoint(double X, double Y);

/// <summary>How overlapping contours determine the filled area.</summary>
public enum FillRule
{
    /// <summary>Fill wherever the signed winding count is nonzero.</summary>
    NonZero,
    /// <summary>Fill wherever the number of boundary crossings is odd.</summary>
    EvenOdd
}

/// <summary>Reusable path of line segments, curves and elliptical arcs. Coordinates are in user units.</summary>
public sealed partial class DrawingPath
{
    internal readonly List<List<DrawingPoint>> Contours = [];
    private Action<int, DrawingPoint, DrawingPoint, DrawingPoint, DrawingPoint, bool>? segment;
    private int count;
    private List<DrawingPoint> Current => Contours.Count == 0
        ? throw new InvalidOperationException("Start the path with MoveTo.") : Contours[^1];
    private DrawingPoint Last => Current[^1];

    private static DrawingPoint Point(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentException("Expected finite path coordinates.");
        return new DrawingPoint(x, y);
    }

    private void CheckCapacity()
    {
        if (count >= 262144) throw new InvalidOperationException("Path exceeds the point limit.");
    }

    private void Add(DrawingPoint point)
    {
        CheckCapacity();
        Current.Add(point);
        count++;
    }

    /// <summary>Start a new contour at the specified point.</summary>
    public DrawingPath MoveTo(double x, double y)
    {
        var p = Point(x, y);
        CheckCapacity();
        Contours.Add([p]);
        count++;
        return this;
    }

    /// <summary>Append a straight segment.</summary>
    public DrawingPath LineTo(double x, double y)
    {
        var end = Point(x, y);
        segment?.Invoke(Contours.Count, Last, Last, end, end, false);
        Add(end);
        return this;
    }

    /// <summary>Return to the first point of the current contour.</summary>
    public DrawingPath Close()
    {
        if (Last != Current[0]) LineTo(Current[0].X, Current[0].Y);
        return this;
    }

    /// <summary>Add a quadratic Bézier with one control point.</summary>
    public DrawingPath QuadraticTo(double cx, double cy, double x, double y)
    {
        var p = Last;
        return CubicTo((p.X + 2 * cx) / 3, (p.Y + 2 * cy) / 3, (x + 2 * cx) / 3, (y + 2 * cy) / 3, x, y);
    }

    /// <summary>Add a cubic Bézier with two control points.</summary>
    public DrawingPath CubicTo(double cx1, double cy1, double cx2, double cy2, double x, double y)
    {
        if (segment != null)
        {
            var end = Point(x, y);
            segment(Contours.Count, Last, Point(cx1, cy1), Point(cx2, cy2), end, true);
            Add(end);
            return this;
        }
        Flatten(Last, Point(cx1, cy1), Point(cx2, cy2), Point(x, y), 0);
        return this;
    }

    private static DrawingPoint Mid(DrawingPoint a, DrawingPoint b) => new(a.X * .5 + b.X * .5, a.Y * .5 + b.Y * .5);

    private void Flatten(DrawingPoint a, DrawingPoint b, DrawingPoint c, DrawingPoint d, int depth)
    {
        // Bound deviations from the chord, including collinear curves that double back.
        double ux = 3 * b.X - 2 * a.X - d.X, uy = 3 * b.Y - 2 * a.Y - d.Y;
        double vx = 3 * c.X - 2 * d.X - a.X, vy = 3 * c.Y - 2 * d.Y - a.Y;
        if (depth == 14 || (ux * ux + uy * uy <= .04 && vx * vx + vy * vy <= .04))
        {
            Add(d);
            return;
        }
        var ab = Mid(a, b);
        var bc = Mid(b, c);
        var cd = Mid(c, d);
        var abc = Mid(ab, bc);
        var bcd = Mid(bc, cd);
        var mid = Mid(abc, bcd);
        Flatten(a, ab, abc, mid, depth + 1);
        Flatten(mid, bcd, cd, d, depth + 1);
    }

    /// <summary>Append an SVG endpoint arc with axis rotation in degrees.</summary>
    public DrawingPath ArcTo(double rx, double ry, double rotation, bool largeArc, bool sweep, double x, double y)
    {
        var end = Point(x, y);
        var start = Last;
        if (!double.IsFinite(rx) || !double.IsFinite(ry) || !double.IsFinite(rotation))
            throw new ArgumentException("Expected finite arc parameters.");
        if (start == end) return this;
        if (rx == 0 || ry == 0) return LineTo(x, y);
        rx = Math.Abs(rx);
        ry = Math.Abs(ry);

        // SVG 2 implementation notes B.2.4. Transform endpoints to a unit circle.
        double angle = rotation % 360 * (Math.PI / 180);
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double dx = (start.X - x) / 2, dy = (start.Y - y) / 2;
        double u = (dx * cos + dy * sin) / rx, v = (dy * cos - dx * sin) / ry;
        double square = u * u + v * v;
        if (!double.IsFinite(square) || square == 0) throw new ArgumentException("Arc is outside the supported numeric range.");
        if (square > 1)
        {
            double scale = Math.Sqrt(square);
            rx *= scale;
            ry *= scale;
            u /= scale;
            v /= scale;
            square = 1;
        }
        double k = (largeArc == sweep ? -1 : 1) * Math.Sqrt((1 - square) / square);
        double a = v * k, b = -u * k;
        double cx = (start.X + x) / 2 + rx * a * cos - ry * b * sin;
        double cy = (start.Y + y) / 2 + rx * a * sin + ry * b * cos;
        double first = Math.Atan2(v - b, u - a);
        double span = Math.Atan2(-v - b, -u - a) - first;
        if (sweep && span < 0) span += 2 * Math.PI;
        if (!sweep && span > 0) span -= 2 * Math.PI;
        if (segment != null)
        {
            // Approximate arcs with cubic spans of at most a quarter turn.
            int parts = Math.Max(1, (int)Math.Ceiling(Math.Abs(span) * 2 / Math.PI));
            double turn = span / parts, factor = 4.0 / 3 * Math.Tan(turn / 4);
            DrawingPoint Map(double angle, double tangent)
            {
                double px = rx * (Math.Cos(angle) - tangent * Math.Sin(angle));
                double py = ry * (Math.Sin(angle) + tangent * Math.Cos(angle));
                return Point(cx + px * cos - py * sin, cy + px * sin + py * cos);
            }
            for (int i = 1; i <= parts; i++)
            {
                double t = first + i * turn;
                var p = Map(t - turn, factor);
                var q = Map(t, -factor);
                var r = i == parts ? end : Map(t, 0);
                CubicTo(p.X, p.Y, q.X, q.Y, r.X, r.Y);
            }
            return this;
        }
        double step = 2 * Math.Acos(Math.Max(0, 1 - .05 / Math.Max(rx, ry)));
        int steps = (int)Math.Clamp(Math.Ceiling(Math.Abs(span) / step), 1, 16384);
        for (int i = 1; i < steps; i++)
        {
            double t = first + span * i / steps;
            double px = rx * Math.Cos(t), py = ry * Math.Sin(t);
            LineTo(cx + px * cos - py * sin, cy + px * sin + py * cos);
        }
        Add(end);
        return this;
    }

    internal DrawingPath Ellipse(double x, double y, double rx, double ry) =>
        MoveTo(x + rx, y).ArcTo(rx, ry, 0, false, true, x - rx, y)
            .ArcTo(rx, ry, 0, false, true, x + rx, y).Close();

    internal static DrawingPath Rectangle(double x, double y, double w, double h, double radius)
    {
        if (!double.IsFinite(radius) || radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
        ArgumentOutOfRangeException.ThrowIfNegative(w);
        ArgumentOutOfRangeException.ThrowIfNegative(h);
        double r = Math.Min(radius, Math.Min(w, h) / 2);
        return new DrawingPath().MoveTo(x + r, y).LineTo(x + w - r, y)
            .ArcTo(r, r, 0, false, true, x + w, y + r).LineTo(x + w, y + h - r)
            .ArcTo(r, r, 0, false, true, x + w - r, y + h).LineTo(x + r, y + h)
            .ArcTo(r, r, 0, false, true, x, y + h - r).LineTo(x, y + r)
            .ArcTo(r, r, 0, false, true, x + r, y).Close();
    }
}
