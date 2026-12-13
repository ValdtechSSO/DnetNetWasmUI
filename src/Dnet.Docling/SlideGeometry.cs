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

    internal static void Draw(Part style,PdfMatrix matrix,List<DocumentShape> shapes,Func<Part?,int?> color,OfficeLayout layout,ref int pathBudget)
    {
        var pen = style.Child("ln");
        int? stroke = color(pen?.Child("solidFill")), fill = color(style.Child("solidFill"));
        if (stroke == null && fill == null) return;
        if (style.Child("custGeom") is { } geometry)
        {
            if (geometry.Child("pathLst") is not { } paths) { layout.Warn("slide-geometry"); return; }
            foreach (var path in paths.Children)
            {
                if ((pathBudget -= 1+path.Children.Count) < 0) throw new InvalidDataException("Slide path limit.");
                var segments = Flatten(path,matrix,geometry,style.Child("xfrm")?.Child("ext"),ref pathBudget);
                if (segments == null) layout.Warn("slide-geometry");
                if (segments == null || segments.Count == 0) continue;
                if ((pathBudget -= segments.Count) < 0 || shapes.Count+segments.Count >= 100000)
                    throw new InvalidDataException("Slide path limit.");
                if (fill is int paint && path.Attr("fill") != "none" && segments.Count >= 3)
                {
                    var contour = segments.Select(e=>(e.X1,e.Y1,e.X2,e.Y2)).ToList();
                    shapes.Add(new(contour.Min(e=>e.X1),contour.Min(e=>e.Y1),contour.Max(e=>e.X1),contour.Max(e=>e.Y1),paint,0,true)
                        { Path = new(contour.AsReadOnly(),false) });
                }
                if (stroke is int lineColor && path.Attr("stroke") is not ("0" or "false"))
                {
                    double thickness = Points(pen,"w");
                    foreach (var e in segments)
                        if (e.Stroke) shapes.Add(new(e.X1,e.Y1,e.X2,e.Y2,lineColor,thickness > 0 ? thickness : 1,false));
                }
            }
            return;
        }
        string preset = style.Child("prstGeom")?.Attr("prst") ?? "rect";
        double Adjustment(string key,double fallback)
        {
            var guide = style.Child("prstGeom")?.Child("avLst")?.Children.FirstOrDefault(g=>g.Attr("name")==key);
            return guide?.Attr("fmla") is { } formula && formula.StartsWith("val ",StringComparison.Ordinal) &&
                int.TryParse(formula.AsSpan(4),out int value) && value is >= -1000000 and <= 1000000 ? value/100000d : fallback;
        }
        bool elbow = preset is "bentConnector2" or "bentConnector3" or "bentConnector4" or "bentConnector5";
        double joint = elbow ? Adjustment("adj1",.5) : 0;
        double bend = elbow ? Adjustment("adj2",.5) : 0;
        double last = elbow ? Adjustment("adj3",.75) : 0;
        (double X,double Y)[] points = preset switch
        {
            "line" or "straightConnector1" => [(0,0),(1,1)],
            "bentConnector2" => [(0,0),(1,0),(1,1)],
            "bentConnector3" => [(0,0),(joint,0),(joint,1),(1,1)],
            "bentConnector4" => [(0,0),(joint,0),(joint,bend),(1,bend),(1,1)],
            "bentConnector5" => [(0,0),(joint,0),(joint,bend),(last,bend),(last,1),(1,1)],
            "cube" => [(0,.25),(.25,0),(1,0),(1,.75),(.75,1),(0,1)],
            "round2SameRect" => Rounded(1d/6).Skip(18).Concat([(1d,1d),(0d,1d)]).ToArray(),
            "flowChartAlternateProcess" => Rounded(1d/6),
            "cloud" => Cloud(),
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
            "upArrow" => [(.25,1),(.25,.5),(0,.5),(.5,0),(1,.5),(.75,.5),(.75,1)],
            "downArrow" => [(.25,0),(.75,0),(.75,.5),(1,.5),(.5,1),(0,.5),(.25,.5)],
            "leftRightArrow" => [(0,.5),(.25,0),(.25,.25),(.75,.25),(.75,0),(1,.5),(.75,1),(.75,.75),(.25,.75),(.25,1)],
            "upDownArrow" => [(.5,0),(1,.25),(.75,.25),(.75,.75),(1,.75),(.5,1),(0,.75),(.25,.75),(.25,.25),(0,.25)],
            "chevron" => [(0,0),(.75,0),(1,.5),(.75,1),(0,1),(.25,.5)],
            "plus" => [(0,.33),(.33,.33),(.33,0),(.67,0),(.67,.33),(1,.33),(1,.67),(.67,.67),(.67,1),(.33,1),(.33,.67),(0,.67)],
            "roundRect" or "flowChartTerminator" => Rounded(preset == "roundRect" ? 1d/6 : .5),
            "octagon" => Polygon(8,Math.PI/8),
            "heptagon" => Polygon(7), "decagon" => Polygon(10), "dodecagon" => Polygon(12,Math.PI/12),
            "star4" or "star5" or "star6" or "star7" or "star8" or "star10" or "star12" or "star16" or "star24" or "star32"
                => Polygon(int.Parse(preset.AsSpan(4),System.Globalization.CultureInfo.InvariantCulture)*2,0,true),
            "ellipse" or "donut" => Ellipse(),
            _ => []
        };
        if (points.Length == 0) { layout.Warn("slide-geometry"); return; }
        if (shapes.Count+points.Length >= 100000) throw new InvalidDataException("Slide shape limit.");
        var edges = new List<(double X1,double Y1,double X2,double Y2)>();
        for (int i = 0; i < (elbow || points.Length == 2 ? points.Length-1 : points.Length); i++)
        {
            var a = points[i];
            var b = points[(i+1)%points.Length];
            var from = matrix.Shift(a.X,a.Y);
            var to = matrix.Shift(b.X,b.Y);
            edges.Add((from.E,from.F,to.E,to.F));
        }
        if (preset == "donut")
        {
            double w = Math.Sqrt(matrix.A*matrix.A+matrix.B*matrix.B), h = Math.Sqrt(matrix.C*matrix.C+matrix.D*matrix.D);
            if (w == 0 || h == 0) return;
            double thickness = Math.Clamp(Adjustment("adj",.25),0,.5)*Math.Min(w,h);
            var inner = matrix.Shift(thickness/w,thickness/h).Apply(new(1-2*thickness/w,0,0,1-2*thickness/h,0,0));
            for (int i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i+1)%points.Length];
                var from = inner.Shift(a.X,a.Y);
                var to = inner.Shift(b.X,b.Y);
                edges.Add((from.E,from.F,to.E,to.F));
            }
        }
        if (!elbow && points.Length > 2 && fill is int rgb)
        {
            var box = Bounds(matrix);
            shapes.Add(new(box.Left,box.Top,box.Right,box.Bottom,rgb,0,true)
            {
                Path = preset == "rect" && matrix.B == 0 && matrix.C == 0 ? null : new(Array.AsReadOnly(edges.ToArray()),preset=="donut")
            });
        }
        if (stroke is int ink)
        {
            if (preset == "cube")
            {
                var corner = matrix.Shift(.75,.25);
                foreach (var vertex in new[]{points[0],points[2],points[4]})
                {
                    var end = matrix.Shift(vertex.X,vertex.Y);
                    edges.Add((corner.E,corner.F,end.E,end.F));
                }
            }
            double width = Points(pen,"w");
            foreach (var edge in edges)
                shapes.Add(new(edge.X1,edge.Y1,edge.X2,edge.Y2,ink,width > 0 ? width : 1,false));
        }

        (double,double)[] Rounded(double fraction)
        {
            double w = Math.Sqrt(matrix.A*matrix.A+matrix.B*matrix.B), h = Math.Sqrt(matrix.C*matrix.C+matrix.D*matrix.D);
            if (w == 0 || h == 0) return [];
            double radius = Math.Min(w,h)*fraction, rx = radius/w, ry = radius/h;
            var curve = new (double,double)[36];
            for (int i = 0; i < curve.Length; i++)
            {
                int corner = i/9;
                double a = (corner+i%9/8d)*Math.PI/2;
                curve[i] = ((corner is 0 or 3 ? 1-rx : rx)+rx*Math.Cos(a),(corner < 2 ? 1-ry : ry)+ry*Math.Sin(a));
            }
            return curve;
        }

        static (double X,double Y)[] Polygon(int n,double rotation = 0,bool star = false)
        {
            var vertices = new (double X,double Y)[n];
            for (int i = 0; i < n; i++)
            {
                double angle = rotation+i*2*Math.PI/n;
                double r = star && i%2 == 1 ? .5 : 1;
                vertices[i] = (r*Math.Sin(angle),-r*Math.Cos(angle));
            }
            double l = vertices.Min(v=>v.X), t = vertices.Min(v=>v.Y);
            double w = vertices.Max(v=>v.X)-l, h = vertices.Max(v=>v.Y)-t;
            return vertices.Select(v=>((v.X-l)/w,(v.Y-t)/h)).ToArray();
        }

        static (double,double)[] Cloud()
        {
            var curve = new (double,double)[96];
            for (int i = 0; i < curve.Length; i++)
            {
                double angle = 2*Math.PI*i/curve.Length;
                double radius = .43+.07*Math.Abs(Math.Cos(5*angle));
                curve[i] = (.5+radius*Math.Cos(angle),.5+radius*Math.Sin(angle));
            }
            return curve;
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

    // DrawingML guides are evaluated in declaration order. Unknown operands,
    // forward references and non-finite arithmetic invalidate the path.
    private static Dictionary<string,double>? Guides(Part geometry,double w,double h,ref int budget)
    {
        if ((budget -= geometry.Children.Count) < 0) throw new InvalidDataException("Slide guide limit.");
        var values = new Dictionary<string,double>
        {
            ["l"]=0,["t"]=0,["w"]=w,["r"]=w,["h"]=h,["b"]=h,["hc"]=w/2,["vc"]=h/2,
            ["ss"]=Math.Min(w,h),["ls"]=Math.Max(w,h),["cd2"]=10800000,["cd4"]=5400000,["cd8"]=2700000,
            ["3cd4"]=16200000,["3cd8"]=8100000,["5cd8"]=13500000,["7cd8"]=18900000
        };
        foreach (int d in new[] {2,3,4,5,6,8,10,12,16,20,24,32})
        {
            values["wd"+d] = w/d;
            values["hd"+d] = h/d;
            values["ssd"+d] = Math.Min(w,h)/d;
        }
        foreach (var list in geometry.Children)
        {
            if (list.Name is not ("avLst" or "gdLst")) continue;
            foreach (var guide in list.Children)
            {
                string name = guide.Attr("name"), formula = guide.Attr("fmla");
                if (--budget < 0 || values.Count >= 1024) throw new InvalidDataException("Slide guide limit.");
                if (name.Length is 0 or > 128 || formula.Length > 512) return null;
                string[] parts = formula.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length is < 2 or > 4) return null;
                double Number(int i)
                {
                    if (i >= parts.Length) return 0;
                    return values.TryGetValue(parts[i],out double v) ? v :
                        long.TryParse(parts[i],out long n) ? n : double.NaN;
                }
                double a = Number(1), b = Number(2), c = Number(3);
                if (!double.IsFinite(a+b+c)) return null;
                double result = (parts[0],parts.Length) switch
                {
                    ("val",2) => a, ("abs",2) => Math.Abs(a), ("sqrt",2) => Math.Sqrt(a),
                    ("min",3) => Math.Min(a,b), ("max",3) => Math.Max(a,b),
                    ("+-",4) => a+b-c, ("*/",4) => a*b/c, ("+/",4) => (a+b)/c,
                    ("?:",4) => a > 0 ? b : c, ("pin",4) when a <= c => Math.Clamp(b,a,c),
                    ("mod",4) => Math.Sqrt(a*a+b*b+c*c),
                    ("sin",3) => a*Math.Sin(b*Math.PI/10800000),
                    ("cos",3) => a*Math.Cos(b*Math.PI/10800000),
                    ("tan",3) => a*Math.Tan(b*Math.PI/10800000),
                    ("at2",3) => Math.Atan2(b,a)*10800000/Math.PI,
                    ("cat2",4) => a*Math.Cos(Math.Atan2(c,b)), ("sat2",4) => a*Math.Sin(Math.Atan2(c,b)),
                    _ => double.NaN
                };
                if (!(Math.Abs(result) < 1e15)) return null;
                values[name] = result;
            }
        }
        return values;
    }

    // An open contour closes for filling only. Keep the synthetic closing
    // segment out of the outline and retain all contours for winding fills.
    private static List<(double X1,double Y1,double X2,double Y2,bool Stroke)>? Flatten(
        Part path,PdfMatrix matrix,Part geometry,Part? extent,ref int pathBudget)
    {
        string w = path.Attr("w"), h = path.Attr("h");
        if (!long.TryParse(w.Length == 0 ? extent?.Attr("cx") : w,out long width) ||
            !long.TryParse(h.Length == 0 ? extent?.Attr("cy") : h,out long height) ||
            width <= 0 || height <= 0 || path.Children.Count > 4096) return null;
        var guides = Guides(geometry,width,height,ref pathBudget);
        if (guides == null) return null;
        bool Coordinate(string token,out double value)
        {
            if (guides.TryGetValue(token,out value)) return true;
            bool valid = long.TryParse(token,out long number);
            value = number;
            return valid;
        }
        var segments = new List<(double,double,double,double,bool)>();
        (double X,double Y) current = default, start = default;
        bool active = false;
        void Line((double X,double Y) end,bool stroke = true)
        {
            if (end != current)
            {
                var a = matrix.Shift(current.X,current.Y);
                var b = matrix.Shift(end.X,end.Y);
                if (Math.Abs(b.E)+Math.Abs(b.F)+Math.Abs(a.E)+Math.Abs(a.F) > 1e9 || segments.Count >= 16384)
                    throw new InvalidDataException("Slide path exceeds bounds.");
                segments.Add((a.E,a.F,b.E,b.F,stroke));
            }
            current = end;
        }
        var points = new (double X,double Y)[3];
        foreach (var op in path.Children)
        {
            if (op.Name == "arcTo" && active)
            {
                if (!long.TryParse(op.Attr("wR"),out long rx) || !long.TryParse(op.Attr("hR"),out long ry) ||
                    !int.TryParse(op.Attr("stAng"),out int startAngle) || !int.TryParse(op.Attr("swAng"),out int sweep) ||
                    rx <= 0 || ry <= 0 || Math.Abs((long)sweep) > 21600000) return null;
                // DrawingML angles describe a ray from the ellipse center.
                // Convert to the ellipse parameter before sampling the arc.
                double Parameter(double angle)
                {
                    double radians = angle*Math.PI/10800000;
                    return Math.Atan2(rx*Math.Sin(radians),ry*Math.Cos(radians));
                }
                double begin = Parameter(startAngle);
                double delta = Parameter((double)startAngle+sweep)-begin;
                if (Math.Abs(sweep) == 21600000) delta = Math.Sign(sweep)*2*Math.PI;
                else if (sweep > 0 && delta < 0) delta += 2*Math.PI;
                else if (sweep < 0 && delta > 0) delta -= 2*Math.PI;
                double xRadius = (double)rx/width, yRadius = (double)ry/height;
                double cx = current.X-xRadius*Math.Cos(begin), cy = current.Y-yRadius*Math.Sin(begin);
                int steps = (int)Math.Ceiling(Math.Abs(delta)*32/Math.PI);
                for (int i = 1; i <= steps; i++)
                {
                    double t = begin+delta*i/steps;
                    Line((cx+xRadius*Math.Cos(t),cy+yRadius*Math.Sin(t)));
                }
                continue;
            }
            int count = op.Name switch
            {
                "moveTo" or "lnTo" => 1, "quadBezTo" => 2, "cubicBezTo" => 3, "close" => 0, _ => -1
            };
            if (op.Children.Count != count || !active && op.Name != "moveTo") return null;
            for (int i = 0; i < count; i++)
            {
                var point = op.Children[i];
                if (point.Name != "pt" || !Coordinate(point.Attr("x"),out double x) ||
                    !Coordinate(point.Attr("y"),out double y)) return null;
                points[i] = ((double)x/width,(double)y/height);
            }
            if (op.Name == "moveTo")
            {
                if (active) Line(start,false);
                start = current = points[0];
                active = true;
            }
            else if (count == 0) Line(start);
            else if (count == 1) Line(points[0]);
            else
            {
                var a = current;
                var b = points[0];
                var c = points[1];
                var d = points[2];
                for (int i = 1; i <= 24; i++)
                {
                    double t = i/24d, u = 1-t;
                    double Curve(double p,double q,double r,double s) => count == 2 ? u*u*p+2*u*t*q+t*t*r :
                        u*u*u*p+3*u*u*t*q+3*u*t*t*r+t*t*t*s;
                    Line((Curve(a.X,b.X,c.X,d.X),Curve(a.Y,b.Y,c.Y,d.Y)));
                }
            }
        }
        if (active) Line(start,false);
        return segments;
    }
}
