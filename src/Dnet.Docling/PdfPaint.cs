namespace Dnet.Docling;

internal sealed class PathBudget
{
    public int Edges = 250000;
}

// Shared by the page's content streams and nested Form XObjects. Reading order
// is computed later and must never determine which marks cover earlier ones.
internal sealed class PagePaint
{
    public readonly List<DocumentClip> Clips = [];
    public readonly List<DocumentTransparencyGroup> Groups = [];
    internal List<DocumentWord>? DisplayWords;
    internal int DisplayRuns;
    private int sequence;
    public DocumentPaint Next(PdfText.TextState state, bool stroke = false) =>
        new(++sequence, stroke ? state.StrokeAlpha : state.FillAlpha, state.Mode, state.Clip)
        { SoftMask = state.SoftMask, AlphaIsShape = state.AlphaIsShape };

    public void Intersect(ref PdfText.TextState state, DocumentPath region)
    {
        if (Clips.Count >= 50000) throw new InvalidDataException("Too many PDF clipping paths.");
        if (state.Clips.Count >= 32 || region.Segments.Count == 0)
        {
            region = new DocumentPath([], false);
            state.Clip = 0;
            state.Clips = [];
        }
        Clips.Add(new(region, state.Clip));
        state.Clip = Clips.Count;
        state.Clips = Array.AsReadOnly<DocumentPath>([.. state.Clips, region]);
    }
}

internal sealed partial class PdfText
{
    private readonly record struct Edge(double X,double Y,double X2,double Y2,bool FillOnly,bool Start,bool Close = false);
    private readonly List<Edge> path = [];
    private bool newContour = true;
    private (double X, double Y)? pen, startPoint;
    private bool rectangle, overflow;
    private bool? clip;
    private const int MaxShapes = 50000;

    private void Line((double X, double Y) to, bool fillOnly = false)
    {
        if (pen is { } p && (p != to || !fillOnly && state.Cap == 1) && !overflow)
        {
            if (path.Count == MaxShapes || pathBudget.Edges <= 0 || !double.IsFinite(p.X + p.Y + to.X + to.Y))
                overflow = true;
            else
            {
                pathBudget.Edges--;
                path.Add(new(p.X,p.Y,to.X,to.Y,fillOnly,newContour));
                newContour = false;
            }
        }
        pen = to;
    }

    private void CloseContour(bool fillOnly)
    {
        if (startPoint is { } start && !newContour)
        {
            if (pen != start) Line(start,fillOnly);
            if (!fillOnly && path.Count > 0) path[^1] = path[^1] with { Close = true };
        }
        newContour = true;
    }

    private void Cubic((double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
    {
        if (pen is not { } a || overflow) return;
        // Bound chord error in page space using the second differences of the controls.
        static double Bend(double a, double b, double c, double d) =>
            Math.Max(Math.Abs(a-2*b+c), Math.Abs(b-2*c+d));
        double bend = Bend(a.X,b.X,c.X,d.X) + Bend(a.Y,b.Y,c.Y,d.Y);
        if (!double.IsFinite(bend)) { overflow = true; return; }
        int n = (int)Math.Clamp(Math.Ceiling(Math.Sqrt(bend * 12)), 1, 96);
        for (int i = 1; i < n; i++)
        {
            double t = (double)i / n, u = 1-t;
            double x = u*u*u*a.X + 3*u*u*t*b.X + 3*u*t*t*c.X + t*t*t*d.X;
            double y = u*u*u*a.Y + 3*u*u*t*b.Y + 3*u*t*t*c.Y + t*t*t*d.Y;
            Line((x,y));
        }
        Line(d);
    }

    private void Paint(string op)
    {
        if (wordStart >= 0 && op is "rg" or "RG" or "k" or "K" or "g" or "G" or "sc" or "SC" or "scn" or "SCN" or "cs" or "CS" or "w" or "ri")
            EndWord();
        double N(int back) => Number(args[^back]);
        int Color(int back) => (int)Math.Round(255 * Math.Clamp(N(back), 0, 1));
        (double X, double Y) Point(double x, double y) =>
            (x * matrix.A + y * matrix.C + matrix.E, pageHeight - x * matrix.B - y * matrix.D - matrix.F);
        switch (op)
        {
            case "d" when args.Count is >= 1 and <= 65:
                state.Dashes = args.Count == 1 ? null : args.Take(args.Count-1).Select(Number).ToArray();
                state.Phase = N(1);
                break;
            case "sh" when args.Count > 0 && shapes.Count < MaxShapes:
                if (gradient(args[^1],false,matrix,state.Intent,null) is { } shading)
                    shapes.Add(new(0,0,pageWidth,pageHeight,0,0,true) { Paint = painting.Next(state), Gradient = shading });
                break;
            case "scn" when state.Pattern && args.Count > 0:
                int? ink = null;
                if (state.FillSpace is { } basis && args.Count == basis.Components+1)
                    ink = basis.Components switch
                    {
                        1 => basis.Pack(Color(2),intent:state.Intent),
                        3 => basis.Pack(Color(4),Color(3),Color(2),intent:state.Intent),
                        4 => basis.Pack(Color(5),Color(4),Color(3),Color(2),state.Intent),
                        _ => null
                    };
                state.Gradient = gradient(args[^1],true,matrix,state.Intent,ink);
                break;
            case "ri" when args.Count > 0:
                state.SetIntent(args[^1]);
                break;
            case "cs" or "CS" when args.Count > 0:
                state.SetColor(op == "cs",colorSpace(args[^1]),0,k: args[^1] == "/DeviceCMYK" ? 255 : 0);
                if (op == "cs")
                {
                    var underlying = patternBase?.Invoke(args[^1]);
                    state.Pattern = args[^1] == "/Pattern" || underlying != null;
                    if (underlying != null) state.FillSpace = underlying;
                }
                break;
            case "rg" or "RG" or "g" or "G" or "k" or "K" or "sc" or "SC" or "scn" or "SCN":
                bool fill = op[0] is 'r' or 'g' or 'k' or 's';
                var space = op switch
                {
                    "rg" or "RG" => colorSpace("/DeviceRGB"), "g" or "G" => colorSpace("/DeviceGray"),
                    "k" or "K" => colorSpace("/DeviceCMYK"),
                    _ => fill ? state.FillSpace : state.StrokeSpace
                };
                if (space == null || args.Count < space.Components || args[^1].StartsWith('/')) break;
                switch (space.Components)
                {
                    case 1: state.SetColor(fill,space,Color(1)); break;
                    case 3: state.SetColor(fill,space,Color(3),Color(2),Color(1)); break;
                    case 4: state.SetColor(fill,space,Color(4),Color(3),Color(2),Color(1)); break;
                }
                break;
            case "J" when args.Count > 0 && N(1) is 0 or 1 or 2: state.Cap = (int)N(1); break;
            case "j" when args.Count > 0 && N(1) is 0 or 1 or 2: state.Join = (int)N(1); break;
            case "M" when args.Count > 0 && N(1) >= 1: state.MiterLimit = N(1); break;
            case "w" when args.Count > 0: state.Pen = Math.Abs(N(1)); break;
            case "m" when args.Count >= 2:
                CloseContour(true);
                pen = startPoint = Point(N(2), N(1));
                break;
            case "l" when args.Count >= 2: Line(Point(N(2), N(1))); break;
            case "h": CloseContour(false); break;
            case "c" when args.Count >= 6:
                Cubic(Point(N(6),N(5)), Point(N(4),N(3)), Point(N(2),N(1))); break;
            case "v" when args.Count >= 4 && pen.HasValue:
                Cubic(pen.Value, Point(N(4),N(3)), Point(N(2),N(1))); break;
            case "y" when args.Count >= 4:
                Cubic(Point(N(4),N(3)), Point(N(2),N(1)), Point(N(2),N(1))); break;
            case "re" when args.Count >= 4:
                CloseContour(true);
                var a = Point(N(4), N(3));
                rectangle = path.Count == 0 && (matrix.B == 0 && matrix.C == 0 || matrix.A == 0 && matrix.D == 0);
                pen = startPoint = a;
                Line(Point(N(4) + N(2), N(3)));
                Line(Point(N(4) + N(2), N(3) + N(1)));
                Line(Point(N(4), N(3) + N(1)));
                CloseContour(false);
                break;
            case "W" or "W*": clip = op == "W*"; break;
            case "s" or "S" or "f" or "f*" or "F" or "B" or "B*" or "b" or "b*" or "n":
                CloseContour(op is not ("s" or "b" or "b*"));
                if (!overflow && op != "n") CommitPath(op is not ("s" or "S"), op is not ("f" or "F" or "f*"), op.EndsWith('*'));
                if (clip is bool evenOdd)
                {
                    painting.Intersect(ref state, overflow ? new DocumentPath([], false) : ClosedPath(evenOdd));
                }
                path.Clear();
                pen = startPoint = null;
                clip = null;
                rectangle = overflow = false;
                break;
        }
    }

    private DocumentPath ClosedPath(bool evenOdd) =>
        new(Array.AsReadOnly(path.Select(s => (s.X, s.Y, s.X2, s.Y2)).ToArray()), evenOdd);

    private void CommitPath(bool fill, bool stroke, bool evenOdd)
    {
        if (path.Count == 0 || shapes.Count >= MaxShapes) return;
        if (fill && path.Count >= 3 && (!state.Pattern || state.Gradient != null))
        {
            var paint = painting.Next(state);
            if (state.Gradient is { } gradient)
                paint = paint with { Opacity = gradient.Opacity ?? paint.Opacity, BlendMode = gradient.Mode ?? paint.BlendMode };
            if (rectangle && path.Count == 4)
                shapes.Add(new(path[0].X, path[0].Y, path[2].X, path[2].Y, state.Fill, 0, true) { Paint = paint, Gradient = state.Gradient });
            else
                shapes.Add(new(path.Min(s => s.X), path.Min(s => s.Y), path.Max(s => s.X), path.Max(s => s.Y), state.Fill, 0, true)
                    { Path = ClosedPath(evenOdd), Paint = paint, Gradient = state.Gradient });
        }
        if (!stroke) return;
        double width = state.Pen * Math.Sqrt(matrix.A * matrix.A + matrix.B * matrix.B);
        if (!double.IsFinite(width)) return;
        var strokePaint = painting.Next(state,true);
        double radius = state.Pen/2;
        var style = new DocumentStroke(state.Cap,state.Join,state.MiterLimit,matrix.A*radius,-matrix.B*radius,
            matrix.C*radius,-matrix.D*radius,false,false);
        if (!double.IsFinite(style.A+style.B+style.C+style.D)) return;
        if (state.Dashes is { Length: > 0 } dashes && dashes.All(x => x >= 0) && dashes.Sum() > 0)
        {
            Dash(strokePaint,width,dashes,style);
            return;
        }
        foreach (var edge in path)
        {
            if (shapes.Count >= MaxShapes) break;
            if (edge.FillOnly) continue;
            var pen = edge.Start || edge.Close ? style with { StartsContour = edge.Start, ClosesContour = edge.Close } : style;
            shapes.Add(new(edge.X,edge.Y,edge.X2,edge.Y2,state.Stroke,width,false) { Paint = strokePaint, Stroke = pen });
        }
    }

    private void Dash(DocumentPaint paint,double width,double[] pattern,DocumentStroke style)
    {
        double determinant = matrix.A*matrix.D-matrix.B*matrix.C;
        if (determinant == 0) return;
        double cycle = pattern.Sum()*(pattern.Length%2+1);
        double remaining = 0;
        int index = 0, first = 0;
        bool start = true;
        foreach (var edge in path)
        {
            if (edge.FillOnly) continue;
            if (edge.Start)
            {
                first = shapes.Count;
                start = true;
                index = 0;
                remaining = pattern[0]-((state.Phase%cycle+cycle)%cycle);
            }
            double dx = edge.X2-edge.X, dy = edge.Y2-edge.Y;
            double a = (matrix.D*dx+matrix.C*dy)/determinant, b = (matrix.B*dx+matrix.A*dy)/determinant;
            double length = Math.Sqrt(a*a+b*b);
            if (!double.IsFinite(length)) return;
            double X(double t) => t == length ? edge.X2 : edge.X+dx*(t/length);
            double Y(double t) => t == length ? edge.Y2 : edge.Y+dy*(t/length);
            for (double from = 0; from < length;)
            {
                if (shapes.Count >= MaxShapes || --pathBudget.Edges < 0) return;
                if (remaining <= 0)
                {
                    // A zero-length painted interval with round caps is a dot.
                    if (remaining == 0 && pattern[index%pattern.Length] == 0 && index%2 == 0 && style.Cap == 1)
                        shapes.Add(new(X(from),Y(from),X(from),Y(from),state.Stroke,width,false)
                            { Paint = paint, Stroke = style with { StartsContour = true } });
                    remaining += pattern[++index%pattern.Length];
                    start = true;
                    continue;
                }
                double to = Math.Min(length,from+remaining);
                if (to <= from) return;
                if (index%2 == 0)
                {
                    shapes.Add(new(X(from),Y(from),X(to),Y(to),state.Stroke,width,false)
                        { Paint = paint, Stroke = start ? style with { StartsContour = true } : style });
                    start = false;
                }
                remaining -= to-from;
                from = to;
            }
            if (!edge.Close || shapes.Count == first) continue;
            var head = shapes[first];
            var tail = shapes[^1];
            if (head.X1 != tail.X2 || head.Y1 != tail.Y2) continue;
            // A dash that wraps around the seam of a closed subpath has
            // one join there. Put its two parts next to each other.
            int split = first+1;
            while (split < shapes.Count && shapes[split].Stroke?.StartsContour != true) split++;
            if (split == shapes.Count)
                shapes[^1] = tail with { Stroke = tail.Stroke! with { ClosesContour = true } };
            else
            {
                shapes[first] = head with { Stroke = style };
                shapes.Reverse(first,split-first);
                shapes.Reverse(split,shapes.Count-split);
                shapes.Reverse(first,shapes.Count-first);
            }
        }
    }
}
