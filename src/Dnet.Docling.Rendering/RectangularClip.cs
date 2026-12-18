namespace Dnet.Docling;

// Two opposite vertical edges with identical extents have the same coverage
// as OutlineRaster's horizontal integration and vertical subscan centres.
internal readonly record struct RectangularClip(double Left,double Right,double Top,double Bottom)
{
    internal static bool TryCreate(DocumentPath path,double scale,int ox,int oy,out RectangularClip clip)
    {
        clip=default;
        if (path.Segments.Count is <4 or >8) return false;
        // Producers can split either vertical side at the starting point.
        // Merge contiguous directed edges only. Gaps, overlaps and extra
        // contours retain the general winding-rule scan converter.
        Span<(double X,double Start,double End)> sides=stackalloc (double,double,double)[2];
        int count=0;
        foreach (var (x1,y1,x2,y2) in path.Segments)
        {
            if (y1==y2) continue;
            if (x1!=x2) return false;
            double x=x1*scale-ox,a=y1*scale-oy,b=y2*scale-oy;
            if (!(x is >=-1e7 and <=1e7 && a is >=-1e7 and <=1e7 && b is >=-1e7 and <=1e7)) return false;
            if (a==b) continue;
            int side=0;
            while (side<count && sides[side].X!=x) side++;
            if (side==count)
            {
                if (count==2) return false;
                sides[count++]=(x,a,b);
            }
            else
            {
                ref var edge=ref sides[side];
                if ((a<b)!=(edge.Start<edge.End)) return false;
                if (a==edge.End) edge.End=b;
                else if (b==edge.Start) edge.Start=a;
                else return false;
            }
        }
        if (count!=2 || sides[0].Start!=sides[1].End || sides[0].End!=sides[1].Start) return false;
        clip=new(Math.Min(sides[0].X,sides[1].X),Math.Max(sides[0].X,sides[1].X),
            Math.Min(sides[0].Start,sides[0].End),Math.Max(sides[0].Start,sides[0].End));
        return true;
    }

    internal int Coverage(int x,int y,int samples)
    {
        if (x+1<=Left || x>=Right || y+1<=Top || y>=Bottom) return 0;
        if (x>=Left && x+1<=Right && y>=Top && y+1<=Bottom) return 255;
        double span=Math.Min(x+1d,Right)-Math.Max(x,Left),area=0;
        for (int i=0;i<samples;i++)
        {
            double scan=y+(i+.5)/samples;
            if (scan>=Top && scan<Bottom) area+=span;
        }
        return (int)Math.Round(area*(255d/samples));
    }
}
