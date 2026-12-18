using System.Globalization;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Type 3 glyphs are content streams. Keep each paint operation separate so that
// overlapping colors and winding rules survive repeated placements. Never invoke arbitrary forms, images or fonts here.
internal sealed class PdfType3 : IPdfOutlines
{
    private readonly Dictionary<int,(DocumentGlyph.Point[] Points,DocumentGlyph.Layer[] Layers)> contours = [];
    private readonly PdfMatrix matrix;
    private readonly PdfTrueType.Budget budget;

    internal PdfType3(PdfMatrix matrix, PdfTrueType.Budget budget)
    {
        this.matrix = matrix;
        this.budget = budget;
    }

    internal void Add(int code, string program)
    {
        // A d0 program can select colors. A d1 program is a stencil painted with the caller's ink.
        var tokens = new PdfSyntax(program);
        string op;
        do { op = tokens.Next(); } while (op.Length > 0 && op[0] is '+' or '-' or '.' or >= '0' and <= '9');
        if (op is not ("d0" or "d1")) return;
        bool stencil = op == "d1";
        var shapes = new List<DocumentShape>();
        var paths = new PathBudget { Edges = budget.Points };
        var reader = new PdfText(PdfMatrix.Identity,0,_ => throw new NotSupportedException(),(_,_,_) => throw new NotSupportedException(),
            (_,_,_) => throw new NotSupportedException(),[],shapes,new() { Fill = -1, Stroke = -1 },paths,new(),
            (_,_,_) => throw new NotSupportedException(),v => PdfColorSpace.Device(v as string),0,
            (_,_,_,_,_) => throw new NotSupportedException());
        try { reader.Append(program); }
        finally { budget.Points = paths.Edges; }
        if (shapes.Count is 0 or > 256 || budget.Points <= 0) return;
        var points = new List<DocumentGlyph.Point>();
        var layers = new List<DocumentGlyph.Layer>();
        foreach (var s in shapes)
        {
            if (s.Paint?.Clip != 0 || s.HasGradient) return;
            int start = points.Count;
            if (!s.Filled)
            {
                double dx = s.X2-s.X1, dy = s.Y2-s.Y1;
                double length = Math.Sqrt(dx*dx+dy*dy);
                if (length == 0 || !double.IsFinite(length) || s.StrokeWidth <= 0) return;
                double u = -dy*s.StrokeWidth/(2*length), v = dx*s.StrokeWidth/(2*length);
                points.AddRange([new(s.X1+u,-s.Y1-v,true,false),new(s.X2+u,-s.Y2-v,true,false),
                    new(s.X2-u,-s.Y2+v,true,false),new(s.X1-u,-s.Y1+v,true,true)]);
                if ((budget.Points -= 3) < 0) return;
            }
            else if (s.Path == null)
                points.AddRange([new(s.X1,-s.Y1,true,false),new(s.X2,-s.Y1,true,false),
                    new(s.X2,-s.Y2,true,false),new(s.X1,-s.Y2,true,true)]);
            else
            {
                var edges = s.Path.Segments;
                for (int i = 0; i < edges.Count; i++)
                {
                    var edge = edges[i];
                    bool end = i+1 == edges.Count || edges[i+1].X1 != edge.X2 || edges[i+1].Y1 != edge.Y2;
                    points.Add(new(edge.X1,-edge.Y1,true,end));
                }
            }
            layers.Add(new(start,points.Count-start,stencil ? -1 : s.Rgb,s.Path?.EvenOdd == true));
        }
        contours[code] = (points.ToArray(),layers.ToArray());
    }

    public DocumentGlyph? Place(int code, ReadOnlySpan<char> text, PdfMatrix origin, double height, double size, double scale, int rgb)
    {
        if (!contours.TryGetValue(code,out var glyph) || !budget.Place(glyph.Layers.Length)) return null;
        var m = origin.Apply(new(size*scale,0,0,size,0,0)).Apply(matrix);
        return new(glyph.Points,new(m.A,-m.B,m.C,-m.D,m.E,height-m.F),rgb,glyph.Layers);
    }
}

internal sealed partial class PdfReader
{
    private PdfType3? Type3(Dict font)
    {
        if (Optional(font.Get("/CharProcs")) is not Dict programs) return null;
        var outlines = new PdfType3(PdfFont.FontMatrix(font,Optional),fontBudget);
        foreach (var (code,name) in PdfFont.Differences(font,Optional))
        {
            if (Optional(programs.Get(name)) is not Dict program || fontBudget.Bytes <= 0 || fontBudget.Points <= 0) continue;
            try
            {
                outlines.Add(code,Encoding.Latin1.GetString(ReadStream(program,ref fontBudget.Bytes).Span));
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidDataException) { }
        }
        return outlines;
    }
}

internal sealed partial class PdfFont
{
    internal static PdfMatrix FontMatrix(Dict font, Func<object?,object?> resolve)
    {
        double N(object v) => PdfText.Number(resolve(v) as string);
        return resolve(font.Get("/FontMatrix")) is List<object> { Count: 6 } m
            ? new(N(m[0]),N(m[1]),N(m[2]),N(m[3]),N(m[4]),N(m[5])) : new(.001,0,0,.001,0,0);
    }

    internal static Dictionary<int,string> Differences(Dict font, Func<object?,object?> resolve)
    {
        var names = new Dictionary<int,string>();
        if (resolve(font.Get("/Encoding")) is Dict enc && resolve(enc.Get("/Differences")) is List<object> list)
        {
            int code = 0;
            foreach (var item in list)
            {
                if (item is string name && name.StartsWith('/'))
                {
                    if (code is >= 0 and < 256) names[code++] = name;
                }
                else if (!int.TryParse(item as string,out code)) break;
            }
        }
        return names;
    }

    private static string? GlyphName(string name)
    {
        if (name.Length == 2) return name[1..];
        if (name.Length == 8 && name.StartsWith("/uni",StringComparison.Ordinal) &&
            int.TryParse(name.AsSpan(4),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int code) &&
            !char.IsSurrogate((char)code)) return ((char)code).ToString();
        return name switch
        {
            "/space" => " ", "/hyphen" => "-", "/period" => ".", "/comma" => ",", "/colon" => ":",
            "/fi" => "fi", "/fl" => "fl", "/bullet" => "•", "/emdash" => "—", "/endash" => "–",
            "/Ntilde" => "Ñ", "/ntilde" => "ñ", "/Euro" => "€", "/aacute" => "á", "/eacute" => "é",
            "/iacute" => "í", "/oacute" => "ó", "/uacute" => "ú", _ => null
        };
    }

    internal bool Vertical { get; private set; }
    private double verticalAdvance = -1, verticalOrigin = .88;
    private readonly List<(int First,int Last,(double Advance,double X,double Y) Value)> verticalMetrics = [];

    private void ReadVertical(Dict cid, Func<object?,object?> resolve)
    {
        Vertical = true;
        double N(object v) => PdfText.Number(resolve(v) as string)/1000;
        if (resolve(cid.Get("/DW2")) is List<object> { Count: 2 } defaults)
            (verticalOrigin,verticalAdvance) = (N(defaults[0]),N(defaults[1]));
        if (resolve(cid.Get("/W2")) is not List<object> entries) return;
        bool unordered=false;
        void Add(int first,int last,List<object> values,int at)
        {
            if (first < 0 || last < first || last > 65535 || at+2 >= values.Count ||
                verticalMetrics.Count >= 65536) throw new InvalidDataException("Invalid W2.");
            if (verticalMetrics.Count>0 && first<=verticalMetrics[^1].Last) unordered=true;
            verticalMetrics.Add((first,last,(N(values[at]),N(values[at+1]),N(values[at+2]))));
        }
        for (int i = 0; i < entries.Count;)
        {
            if (!int.TryParse(entries[i++] as string,out int first) || i == entries.Count) throw new InvalidDataException("Invalid W2.");
            if (resolve(entries[i++]) is List<object> widths)
            {
                for (int j = 0; j < widths.Count; j += 3,first++) Add(first,first,widths,j);
            }
            else
            {
                if (!int.TryParse(entries[i-1] as string,out int last)) throw new InvalidDataException("Invalid W2.");
                Add(first,last,entries,i);
                i += 3;
            }
        }
        if (unordered) SortMetrics(verticalMetrics);
    }

    internal (double Advance,double X,double Y) VerticalMetrics(int code)
    {
        int lo = 0, hi = verticalMetrics.Count;
        while (lo < hi)
        {
            int i = (lo+hi)/2;
            var metric = verticalMetrics[i];
            if (code < metric.First) hi = i;
            else if (code > metric.Last) lo = i+1;
            else return metric.Value;
        }
        return (verticalAdvance,GlyphWidth(code)/2,verticalOrigin);
    }
}
