using System.Globalization;
using System.Text;
using Dnet.Image.Drawing;
using P = Dnet.Image.Drawing.DrawingPoint;

namespace Dnet.Image.Vector;

public static partial class PathBoolean
{
    private static P Mix(P a, P b, double t) => new(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
    private static double Distance(P a, P b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    // Monotone arcs have exact bounding boxes and a single crossing for a horizontal ray.
    private readonly record struct Arc(P A, P B, P C, P D, bool Cubic)
    {
        internal Arc Reverse() => new(D, C, B, A, Cubic);
        internal (Arc, Arc) Split(double t)
        {
            if (!Cubic)
            {
                var m = Mix(A, D, t);
                return (Line(A, m), Line(m, D));
            }
            var b = Mix(A, B, t);
            var c = Mix(B, C, t);
            var d = Mix(C, D, t);
            var u = Mix(b, c, t);
            var v = Mix(c, d, t);
            var p = Mix(u, v, t);
            return (new(A, b, u, p, true), new(p, v, d, D, true));
        }
        internal Arc Range(double start, double end) => Split(end).Item1.Split(start / end).Item2;
        internal P At(double t) => Cubic ? Split(t).Item1.D : Mix(A, D, t);
        internal int Winding(P point)
        {
            if ((A.Y > point.Y) == (D.Y > point.Y) || Math.Max(A.X, D.X) <= point.X) return 0;
            int sign = D.Y > A.Y ? 1 : -1;
            if (Math.Min(A.X, D.X) > point.X) return sign;
            if (!Cubic) return Mix(A, D, (point.Y - A.Y) / (D.Y - A.Y)).X > point.X ? sign : 0;
            double lo = 0, hi = 1;
            for (int i = 0; i < 44; i++)
            {
                double t = (lo + hi) / 2;
                if ((At(t).Y > point.Y) == (sign == 1)) hi = t;
                else lo = t;
            }
            return At(hi).X > point.X ? sign : 0;
        }
    }

    private static Arc Line(P a, P b) => new(a, a, b, b, false);
    private static void Extrema(double a, double b, double c, double d, List<double> cuts)
    {
        void Add(double t) { if (t > 0 && t < 1) cuts.Add(t); }
        double x = -a + 3*b - 3*c + d, y = a - 2*b + c, z = b - a;
        if (x == 0) { if (y != 0) Add(-z / (2*y)); return; }
        double disc = y*y - x*z;
        if (disc < 0) return;
        Add((-y + Math.Sqrt(disc)) / x);
        Add((-y - Math.Sqrt(disc)) / x);
    }

    private static void ReadCurves(string data, List<Arc> arcs)
    {
        int contour = 0;
        P start = default, last = default;
        void Add(Arc arc)
        {
            if (arcs.Count >= 1024) throw new InvalidDataException("Too many curve spans.");
            if (arc.A != arc.D) arcs.Add(arc);
        }
        DrawingPath.ParseSvg(data, (index, a, b, c, d, cubic) =>
        {
            if (index != contour)
            {
                Add(Line(last, start));
                start = a;
                contour = index;
            }
            last = d;
            if (!cubic) { Add(Line(a, d)); return; }
            var arc = new Arc(a, b, c, d, true);
            var cuts = new List<double> { 1 };
            Extrema(a.X, b.X, c.X, d.X, cuts);
            Extrema(a.Y, b.Y, c.Y, d.Y, cuts);
            cuts.Sort();
            double t = 0;
            foreach (double end in cuts)
            {
                if (end > t) Add(arc.Range(t, end));
                t = end;
            }
        });
        Add(Line(last, start));
    }

    /// <summary>Build closed, strokeable SVG contours. Retain cubic segments and approximate elliptical arcs with cubics.
    /// Throws for ambiguous or over-budget geometry. Use Combine for fill-only trapezoids.</summary>
    public static string CombineContours(string first, string second, PathOperation operation, FillRule rule = FillRule.NonZero)
    {
        if (operation is < PathOperation.Union or > PathOperation.Xor) throw new ArgumentOutOfRangeException(nameof(operation));
        if (rule is not (FillRule.EvenOdd or FillRule.NonZero)) throw new ArgumentOutOfRangeException(nameof(rule));
        var arcs = new List<Arc>();
        ReadCurves(first, arcs);
        int boundary = arcs.Count;
        ReadCurves(second, arcs);
        double scale = 1;
        var cuts = new List<double>[arcs.Count];
        for (int i = 0; i < arcs.Count; i++)
        {
            scale = Math.Max(scale, Distance(arcs[i].A, default));
            cuts[i] = [0, 1];
        }
        if (!double.IsFinite(scale) || scale > 1e8) throw new InvalidDataException("Path outside supported range.");
        double epsilon = scale * 1e-9;
        int budget = 2000000, crossings = 0;
        for (int i = 0; i < arcs.Count; i++)
        for (int j = 0; j < i; j++)
        {
            void Cut(double a, double b)
            {
                if (++crossings > 16384) throw new InvalidDataException("Too many curve intersections.");
                cuts[i].Add(a);
                cuts[j].Add(b);
            }
            void Visit(Arc a, double t, double u, Arc b, double v, double w, int depth)
            {
                if (--budget < 0) throw new InvalidDataException("Intersection budget exceeded.");
                if (Math.Max(a.A.X,a.D.X) < Math.Min(b.A.X,b.D.X) || Math.Max(b.A.X,b.D.X) < Math.Min(a.A.X,a.D.X) ||
                    Math.Max(a.A.Y,a.D.Y) < Math.Min(b.A.Y,b.D.Y) || Math.Max(b.A.Y,b.D.Y) < Math.Min(a.A.Y,a.D.Y)) return;
                double da = Distance(a.A,a.D), db = Distance(b.A,b.D);
                if (Math.Max(da,db) < epsilon || depth >= 80)
                {
                    Cut((t+u)/2, (v+w)/2);
                    return;
                }
                if (da >= db)
                {
                    var (left, right) = a.Split(.5);
                    Visit(left,t,(t+u)/2,b,v,w,depth+1);
                    Visit(right,(t+u)/2,u,b,v,w,depth+1);
                }
                else
                {
                    var (left, right) = b.Split(.5);
                    Visit(a,t,u,left,v,(v+w)/2,depth+1);
                    Visit(a,t,u,right,(v+w)/2,w,depth+1);
                }
            }
            var p = arcs[i];
            var q = arcs[j];
            if (p == q || p == q.Reverse()) continue;
            if (p.Cubic || q.Cubic) Visit(p,0,1,q,0,1,0);
            else
            {
                double dx = p.D.X-p.A.X, dy = p.D.Y-p.A.Y, ex = q.D.X-q.A.X, ey = q.D.Y-q.A.Y;
                double x = q.A.X-p.A.X, y = q.A.Y-p.A.Y, det = dx*ey-dy*ex;
                if (det != 0)
                {
                    double t = (x*ey-y*ex)/det, v = (x*dy-y*dx)/det;
                    if (t >= 0 && t <= 1 && v >= 0 && v <= 1) Cut(t,v);
                }
                else if (x*dy == y*dx)
                {
                    foreach (var point in new[] {p.A,p.D,q.A,q.D})
                    {
                        double t = dx != 0 ? (point.X-p.A.X)/dx : (point.Y-p.A.Y)/dy;
                        double v = ex != 0 ? (point.X-q.A.X)/ex : (point.Y-q.A.Y)/ey;
                        if (t >= 0 && t <= 1 && v >= 0 && v <= 1) Cut(t,v);
                    }
                }
            }
        }

        bool Contains(P point)
        {
            int l = 0, r = 0;
            for (int i = 0; i < arcs.Count; i++)
                if (i < boundary) l += arcs[i].Winding(point);
                else r += arcs[i].Winding(point);
            if (rule == FillRule.EvenOdd) { l &= 1; r &= 1; }
            return operation switch
            {
                PathOperation.Union => l != 0 || r != 0,
                PathOperation.Intersection => l != 0 && r != 0,
                PathOperation.Difference => l != 0 && r == 0,
                _ => (l != 0) != (r != 0)
            };
        }
        var edges = new List<Arc>();
        bool Near(P a, P b) => Distance(a,b) <= epsilon*8;
        for (int i = 0; i < arcs.Count; i++)
        {
            cuts[i].Sort();
            double start = 0;
            foreach (double end in cuts[i])
            {
                if (end <= start) continue;
                Arc part = arcs[i].Range(start,end);
                if (Near(part.A,part.D)) continue;
                start = end;
                var (a,b) = part.Split(.5);
                var m = a.D;
                var p = part.Cubic ? a.C : a.A;
                var q = part.Cubic ? b.B : b.D;
                double len = Distance(p,q);
                if (len == 0) continue;
                double x = (p.Y-q.Y)*epsilon*16/len, y = (q.X-p.X)*epsilon*16/len;
                bool left = Contains(new(m.X+x,m.Y+y));
                if (left == Contains(new(m.X-x,m.Y-y))) continue;
                if (!left) part = part.Reverse();
                if (edges.Count >= 4096) throw new InvalidDataException("Too many result edges.");
                bool duplicate = false;
                foreach (var edge in edges)
                    if (Near(edge.A,part.A) && Near(edge.D,part.D) && Near(edge.At(.5),m)) { duplicate = true; break; }
                if (!duplicate) edges.Add(part);
            }
        }
        var output = new StringBuilder();
        void Point(P p) => output.Append(p.X.ToString("G15", CultureInfo.InvariantCulture)).Append(' ')
            .Append(p.Y.ToString("G15", CultureInfo.InvariantCulture)).Append(' ');
        while (edges.Count != 0)
        {
            int index = edges.Count-1;
            var start = edges[index].A;
            output.Append('M');
            Point(start);
            while (true)
            {
                var edge = edges[index];
                edges.RemoveAt(index);
                if (edge.Cubic) { output.Append('C'); Point(edge.B); Point(edge.C); }
                else output.Append('L');
                Point(edge.D);
                if (Near(edge.D,start)) break;
                index = edges.FindIndex(next => Near(next.A,edge.D));
                if (index < 0) throw new InvalidDataException("Ambiguous curve intersection.");
            }
            output.Append('Z');
        }
        return output.Length == 0 ? "M0 0" : output.ToString();
    }
}
