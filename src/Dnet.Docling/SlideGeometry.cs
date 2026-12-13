namespace Dnet.Docling;

// PresentationML group coordinates are local to the child viewport. A shape's
// normalized unit square maps into that viewport before its ancestors apply.
internal static class SlideGeometry
{
    private static double Points(Part? node,string key) =>
        long.TryParse(node?.Attr(key),out long value) ? value/12700d : 0;

    internal static Dictionary<Part,PdfMatrix> Groups(Part slide)
    {
        var result = new Dictionary<Part,PdfMatrix>();
        Visit(slide,PdfMatrix.Identity);
        return result;

        void Visit(Part part,PdfMatrix parent)
        {
            foreach (var child in part.Children)
            {
                if (child.Name is "sp" or "pic" or "cxnSp" or "graphicFrame")
                {
                    if (parent != PdfMatrix.Identity) result.Add(child,parent);
                    continue;
                }
                var current = parent;
                if (child.Name == "grpSp" && child.Child("grpSpPr")?.Child("xfrm") is { } group &&
                    group.Child("off") is { } off && group.Child("ext") is { } ext)
                {
                    var origin = group.Child("chOff");
                    var size = group.Child("chExt") ?? ext;
                    double w = Points(size,"cx"), h = Points(size,"cy");
                    if (w > 0 && h > 0)
                        current = Frame(group,parent,off,ext).Apply(new(1/w,0,0,1/h,0,0))
                            .Shift(-Points(origin,"x"),-Points(origin,"y"));
                }
                if (child.Children.Count > 0) Visit(child,current);
            }
        }
    }

    internal static PdfMatrix Frame(Part properties,PdfMatrix parent,Part off,Part ext)
    {
        double x = Points(off,"x"), y = Points(off,"y"), w = Points(ext,"cx"), h = Points(ext,"cy");
        int.TryParse(properties.Attr("rot"),out int angle);
        double radians = angle*(Math.PI/10800000);
        double cos = Math.Round(Math.Cos(radians),14), sin = Math.Round(Math.Sin(radians),14);
        double sx = properties.Attr("flipH") is "1" or "true" ? -w : w;
        double sy = properties.Attr("flipV") is "1" or "true" ? -h : h;
        var matrix = parent.Shift(x+w/2,y+h/2).Apply(new(cos*sx,sin*sx,-sin*sy,cos*sy,0,0)).Shift(-.5,-.5);
        if (!(Math.Abs(matrix.A)+Math.Abs(matrix.B)+Math.Abs(matrix.C)+Math.Abs(matrix.D)+
              Math.Abs(matrix.E)+Math.Abs(matrix.F) < 1e9)) throw new InvalidDataException("Slide transform exceeds bounds.");
        return matrix;
    }

    internal static DocumentBox Bounds(PdfMatrix m) => new(
        m.E+Math.Min(0,m.A)+Math.Min(0,m.C),m.F+Math.Min(0,m.B)+Math.Min(0,m.D),
        m.E+Math.Max(0,m.A)+Math.Max(0,m.C),m.F+Math.Max(0,m.B)+Math.Max(0,m.D));

    internal static void Draw(Part style,PdfMatrix matrix,List<DocumentShape> shapes,Func<Part?,int?> color)
    {
        var pen = style.Child("ln");
        int? stroke = color(pen?.Child("solidFill")), fill = color(style.Child("solidFill"));
        if (stroke == null && fill == null) return;
        string preset = style.Child("prstGeom")?.Attr("prst") ?? "rect";
        (double X,double Y)[] points = preset switch
        {
            "line" or "straightConnector1" => [(0,0),(1,1)],
            "rect" => [(0,0),(1,0),(1,1),(0,1)],
            "triangle" => [(.5,0),(1,1),(0,1)],
            "rtTriangle" => [(0,0),(1,1),(0,1)],
            "diamond" => [(.5,0),(1,.5),(.5,1),(0,.5)],
            "hexagon" => [(.25,0),(.75,0),(1,.5),(.75,1),(.25,1),(0,.5)],
            "pentagon" => [(.5,0),(1,.38),(.81,1),(.19,1),(0,.38)],
            "parallelogram" => [(.25,0),(1,0),(.75,1),(0,1)],
            "trapezoid" => [(.25,0),(.75,0),(1,1),(0,1)],
            "rightArrow" => [(0,.25),(.5,.25),(.5,0),(1,.5),(.5,1),(.5,.75),(0,.75)],
            "leftArrow" => [(1,.25),(.5,.25),(.5,0),(0,.5),(.5,1),(.5,.75),(1,.75)],
            "ellipse" => Ellipse(),
            _ => []
        };
        if (points.Length == 0) return;
        if (shapes.Count+points.Length >= 100000) throw new InvalidDataException("Slide shape limit.");
        var edges = new List<(double X1,double Y1,double X2,double Y2)>();
        for (int i = 0; i < (points.Length == 2 ? 1 : points.Length); i++)
        {
            var a = points[i];
            var b = points[(i+1)%points.Length];
            var from = matrix.Shift(a.X,a.Y);
            var to = matrix.Shift(b.X,b.Y);
            edges.Add((from.E,from.F,to.E,to.F));
        }
        if (points.Length > 2 && fill is int rgb)
        {
            var box = Bounds(matrix);
            shapes.Add(new(box.Left,box.Top,box.Right,box.Bottom,rgb,0,true)
            {
                Path = preset == "rect" && matrix.B == 0 && matrix.C == 0 ? null : new(edges.AsReadOnly(),false)
            });
        }
        if (stroke is int ink)
        {
            double width = Points(pen,"w");
            foreach (var edge in edges)
                shapes.Add(new(edge.X1,edge.Y1,edge.X2,edge.Y2,ink,width > 0 ? width : 1,false));
        }

        static (double,double)[] Ellipse()
        {
            var curve = new (double,double)[48];
            for (int i = 0; i < curve.Length; i++)
            {
                double angle = 2*Math.PI*i/curve.Length;
                curve[i] = (.5+.5*Math.Cos(angle),.5+.5*Math.Sin(angle));
            }
            return curve;
        }
    }
}
