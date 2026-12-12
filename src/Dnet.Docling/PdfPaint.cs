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
    private int sequence;
    public DocumentPaint Next(PdfText.TextState state, bool stroke = false) =>
        new(++sequence, stroke ? state.StrokeAlpha : state.FillAlpha, state.Mode, state.Clip)
        { SoftMask = state.SoftMask };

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
    private readonly List<(double X, double Y, double X2, double Y2, bool FillOnly)> path = [];
    private (double X, double Y)? pen, startPoint;
    private bool rectangle, overflow;
    private bool? clip;
    private const int MaxShapes = 50000;

    private void Line((double X, double Y) to, bool fillOnly = false)
    {
        if (pen is { } p && p != to && !overflow)
        {
            if (path.Count == MaxShapes || pathBudget.Edges <= 0 || !double.IsFinite(p.X + p.Y + to.X + to.Y))
                overflow = true;
            else
            {
                pathBudget.Edges--;
                path.Add((p.X, p.Y, to.X, to.Y, fillOnly));
            }
        }
        pen = to;
    }

    private void CloseContour(bool fillOnly)
    {
        if (startPoint is { } start) Line(start, fillOnly);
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
                if (gradient(args[^1],false,matrix,state.Intent) is { } shading)
                    shapes.Add(new(0,0,pageWidth,pageHeight,0,0,true) { Paint = painting.Next(state), Gradient = shading });
                break;
            case "scn" when state.Pattern && args.Count > 0:
                state.Gradient = gradient(args[^1],true,matrix,state.Intent);
                break;
            case "ri" when args.Count > 0:
                state.SetIntent(args[^1]);
                break;
            case "cs" or "CS" when args.Count > 0:
                state.SetColor(op == "cs",colorSpace(args[^1]),0,k: args[^1] == "/DeviceCMYK" ? 255 : 0);
                if (op == "cs") state.Pattern = args[^1] == "/Pattern";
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
                Line(a);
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
            if (rectangle && path.Count == 4)
                shapes.Add(new(path[0].X, path[0].Y, path[2].X, path[2].Y, state.Fill, 0, true) { Paint = paint, Gradient = state.Gradient });
            else
                shapes.Add(new(path.Min(s => s.X), path.Min(s => s.Y), path.Max(s => s.X), path.Max(s => s.Y), state.Fill, 0, true)
                    { Path = ClosedPath(evenOdd), Paint = paint, Gradient = state.Gradient });
        }
        if (!stroke) return;
        double width = state.Pen * Math.Sqrt(matrix.A * matrix.A + matrix.B * matrix.B);
        if (!double.IsFinite(width)) return;
        var strokePaint = painting.Next(state, true);
        if (state.Dashes is { Length: > 0 } dashes && dashes.All(x => x >= 0) && dashes.Sum() > 0)
        {
            Dash(strokePaint,width,dashes);
            return;
        }
        foreach (var (x, y, x2, y2, fillOnly) in path)
        {
            if (shapes.Count >= MaxShapes) break;
            if (!fillOnly) shapes.Add(new(x, y, x2, y2, state.Stroke, width, false) { Paint = strokePaint });
        }
    }

    private void Dash(DocumentPaint paint, double width, double[] pattern)
    {
        double determinant = matrix.A*matrix.D-matrix.B*matrix.C;
        if (determinant == 0) return;
        double cycle = pattern.Sum()*(pattern.Length%2+1);
        double remaining = 0;
        int index = 0;
        (double,double)? last = null;
        foreach (var (x,y,x2,y2,fillOnly) in path)
        {
            if (fillOnly) { last = null; continue; }
            if (last != (x,y))
            {
                index = 0;
                remaining = pattern[0]-((state.Phase%cycle+cycle)%cycle);
            }
            last = (x2,y2);
            double dx = x2-x, dy = y2-y;
            double a = (matrix.D*dx+matrix.C*dy)/determinant, b = (matrix.B*dx+matrix.A*dy)/determinant;
            double length = Math.Sqrt(a*a+b*b);
            if (!double.IsFinite(length)) return;
            for (double from = 0; from < length;)
            {
                if (shapes.Count >= MaxShapes || --pathBudget.Edges < 0) return;
                if (remaining <= 0) { remaining += pattern[++index%pattern.Length]; continue; }
                double to = Math.Min(length,from+remaining);
                if (to <= from) return;
                if (index%2 == 0)
                    shapes.Add(new(x+dx*(from/length),y+dy*(from/length),x+dx*(to/length),y+dy*(to/length),
                        state.Stroke,width,false) { Paint = paint });
                remaining -= to-from;
                from = to;
            }
        }
    }
}
