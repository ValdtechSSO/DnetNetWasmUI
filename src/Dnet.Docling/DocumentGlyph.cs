namespace Dnet.Docling;

public readonly partial struct DocumentGlyph
{
    internal void IncludeY(double scale,ref double min,ref double max)
    {
        foreach (ref readonly var point in points.Span)
        {
            double y=(transform.B*point.X+transform.D*point.Y+transform.F)*scale;
            min=Math.Min(min,y);
            max=Math.Max(max,y);
        }
    }

    /// <summary>Traces closed contours as directed segments in unrotated page coordinates.
    /// The tolerance controls quadratic subdivision in page units, up to 64 segments per curve.</summary>
    public void Trace(Action<double,double,double,double> line, double tolerance = 1d/32)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!double.IsFinite(tolerance) || tolerance <= 0) throw new ArgumentOutOfRangeException(nameof(tolerance));
        var span=points.Span;
        int start = 0;
        for (int end = 0; end < PointCount; end++)
        {
            if (!span[end].End) continue;
            var a = TransformPoint(span[start]);
            var first = (a.X,a.Y);
            if (!a.OnCurve)
            {
                var b=TransformPoint(span[end]);
                first=b.OnCurve ? (b.X,b.Y) : Mid(first,(b.X,b.Y));
            }
            var current = first;
            (double X,double Y)? control = null;
            for (int i = a.OnCurve ? start+1 : start; i <= end; i++)
            {
                var point = TransformPoint(span[i]);
                var next = (point.X,point.Y);
                if (control is { } c)
                {
                    var to = point.OnCurve ? next : Mid(c,next);
                    Curve(current,c,to);
                    current = to;
                }
                else if (point.OnCurve)
                {
                    Segment(current,next);
                    current = next;
                }
                control = point.OnCurve ? null : next;
            }
            if (control is { } last) Curve(current,last,first);
            else Segment(current,first);
            start = end+1;
        }

        static (double X,double Y) Mid((double X,double Y) a, (double X,double Y) b) => ((a.X+b.X)/2,(a.Y+b.Y)/2);

        void Segment((double X,double Y) a, (double X,double Y) b)
        {
            if (a != b) line(a.X,a.Y,b.X,b.Y);
        }

        void Curve((double X,double Y) a, (double X,double Y) b, (double X,double Y) c)
        {
            double bend = Math.Abs(a.X-2*b.X+c.X)+Math.Abs(a.Y-2*b.Y+c.Y);
            int steps = (int)Math.Clamp(Math.Ceiling(Math.Sqrt(bend/(4*tolerance))),1,64);
            var previous = a;
            for (int j = 1; j <= steps; j++)
            {
                double t = (double)j/steps, s = 1-t;
                var next = (s*s*a.X+2*s*t*b.X+t*t*c.X,s*s*a.Y+2*s*t*b.Y+t*t*c.Y);
                Segment(previous,next);
                previous = next;
            }
        }
    }
}
