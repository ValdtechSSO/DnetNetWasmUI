using System;
using Dnet.Docling;

namespace Dnet.Docling;

// Construct the swept area of a circular pen in user space and transform its
// boundary into page space. All pieces wind in the same direction. One fill
// per painting operation preserves opacity at joins and self-intersections.
internal sealed class PdfStrokeRaster(OutlineRaster raster,double scale)
{
    private readonly record struct Point(double X,double Y)
    {
        public static Point operator +(Point a,Point b) => new(a.X+b.X,a.Y+b.Y);
        public static Point operator -(Point a,Point b) => new(a.X-b.X,a.Y-b.Y);
        public static Point operator *(Point a,double f) => new(a.X*f,a.Y*f);
        public Point Normal => new(-Y,X);
    }

    private Point first, last, firstDirection, lastDirection;
    private double a,b,c,d,det,limit;
    private int cap,join,rgb,steps;
    private bool open;

    public void Begin(DocumentStroke style,int color)
    {
        raster.BeginStroke();
        cap = style.Cap;
        join = style.Join;
        limit = style.MiterLimit;
        rgb = color;
        (a,b,c,d) = (style.A,style.B,style.C,style.D);
        det = a*d-b*c;
        if (a == 0 && b == 0 && c == 0 && d == 0 || det != 0 && double.IsFinite(det))
            EnsureVisiblePen();
        double radius = Math.Sqrt(a*a+b*b+c*c+d*d)*scale;
        // Bound chord error and the tessellation of very large round pens.
        steps = (int)Math.Clamp(Math.Ceiling(Math.PI*Math.Sqrt(2*radius)),8,128);
    }

    // A circular pen under the PDF transform becomes an ellipse. Its squared
    // radii are the eigenvalues of M * transpose(M). Limit only the thin
    // axes, without changing the path, its dash pattern or the stored width.
    private void EnsureVisiblePen()
    {
        double minimum = .5/scale;
        double xx = a*a+c*c, yy = b*b+d*d, xy = a*b+c*d;
        double delta = xx-yy;
        double major = Math.Sqrt((xx+yy+Math.Sqrt(delta*delta+4*xy*xy))/2);
        if (major <= minimum)
        {
            a = d = minimum;
            b = c = 0;
        }
        else
        {
            // The product of the radii is the absolute determinant. Using it
            // avoids cancellation for almost parallel columns under shear.
            if (Math.Abs(det) >= minimum*major || !double.IsFinite(major)) return;
            double angle = .5*Math.Atan2(2*xy,delta);
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            (a,b,c,d) = (major*cos,major*sin,-minimum*sin,minimum*cos);
        }
        det = a*d-b*c;
    }

    private Point Offset(Point origin,Point v) => new(origin.X+a*v.X+c*v.Y,origin.Y+b*v.X+d*v.Y);
    private void Edge(Point p,Point q) => raster.StrokeEdge(p.X,p.Y,q.X,q.Y);

    public void Segment(DocumentShape shape)
    {
        if (det == 0 || !double.IsFinite(det)) return;
        var style = shape.Stroke!;
        var p = new Point(shape.X1,shape.Y1);
        var q = new Point(shape.X2,shape.Y2);
        if (open && (style.StartsContour || p != last)) EndOpen();
        var delta = q-p;
        // Invert the linear part only. Translation is already in p and q.
        double x = (d*delta.X-c*delta.Y)/det, y = (a*delta.Y-b*delta.X)/det;
        double length = Math.Sqrt(x*x+y*y);
        if (length == 0)
        {
            if (cap == 1 && !open) Round(p);
            return;
        }
        if (!double.IsFinite(length)) return;
        var direction = new Point(x/length,y/length);
        if (!open)
        {
            first = p;
            firstDirection = direction;
            open = true;
        }
        else Join(p,lastDirection,direction);
        var n = direction.Normal;
        Quad(Offset(p,n),Offset(p,n*-1),Offset(q,n*-1),Offset(q,n));
        last = q;
        lastDirection = direction;
        if (style.ClosesContour && last == first)
        {
            Join(first,lastDirection,firstDirection);
            open = false;
        }
    }

    private void Quad(Point p,Point q,Point r,Point s)
    {
        Edge(p,q);
        Edge(q,r);
        Edge(r,s);
        Edge(s,p);
    }

    private void Join(Point p,Point before,Point after)
    {
        double cross = before.X*after.Y-before.Y*after.X;
        double dot = before.X*after.X+before.Y*after.Y;
        if (cross == 0 && dot > 0) return;
        if (join == 1) { Round(p); return; }
        if (cross == 0) return;
        var u = cross > 0 ? before.Normal*-1 : after.Normal;
        var v = cross > 0 ? after.Normal*-1 : before.Normal;
        var left = Offset(p,u);
        var right = Offset(p,v);
        // A miter is the intersection of the two outer offset lines.
        // Its length in pen radii is sqrt(2 / (1 + dot)).
        if (join == 0 && 1+dot > 0 && 2/(1+dot) <= limit*limit)
            Quad(p,left,Offset(p,(u+v)*(1/(1+dot))),right);
        else
        {
            Edge(p,left);
            Edge(left,right);
            Edge(right,p);
        }
    }

    private void Round(Point center)
    {
        var start = Offset(center,new(1,0));
        var prev = start;
        for (int i = 1; i < steps; i++)
        {
            double angle = 2*Math.PI*i/steps;
            var point = Offset(center,new(Math.Cos(angle),Math.Sin(angle)));
            Edge(prev,point);
            prev = point;
        }
        Edge(prev,start);
    }

    private void Cap(Point p,Point outward)
    {
        if (cap == 1) Round(p);
        if (cap != 2) return;
        var n = outward.Normal;
        Quad(Offset(p,n),Offset(p,n*-1),Offset(p,outward-n),Offset(p,outward+n));
    }

    private void EndOpen()
    {
        Cap(first,firstDirection*-1);
        Cap(last,lastDirection);
        open = false;
    }

    public void Finish()
    {
        if (open) EndOpen();
        raster.EndStroke(rgb);
    }
}
