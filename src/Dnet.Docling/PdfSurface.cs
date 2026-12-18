using System.Text.Json;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Regular color tiles store rectangles. Lattices store triangle vertices.
// Both are evaluated in the pattern's own coordinate system after inverse mapping.
internal sealed class PdfSurface(double xStep, double yStep)
{
    internal readonly record struct Vertex(double X,double Y,int Color);
    private readonly List<(Vertex A,Vertex B,Vertex C)> pieces = [];
    internal int Count => pieces.Count;
    internal IReadOnlyList<(Vertex A,Vertex B,Vertex C)> Pieces => pieces;
    internal (double X,double Y) Step => (xStep,yStep);
    internal void Add(Vertex a,Vertex b,Vertex c = default) => pieces.Add((a,b,c));

    // Index larger surfaces once. A pixel then visits only triangles in its cell,
    // in reverse paint order, even where patches overlap.
    private const int Grid = 16;
    private List<int>?[]? cells;
    private double left,bottom,right,top;
    private int Column(double x) => Math.Clamp((int)(Grid*((x-left)/(right-left))),0,Grid-1);
    private int Row(double y) => Math.Clamp((int)(Grid*((y-bottom)/(top-bottom))),0,Grid-1);

    internal bool Index()
    {
        if (pieces.Count <= 32) return true;
        left = bottom = double.PositiveInfinity;
        right = top = double.NegativeInfinity;
        foreach (var (a,b,c) in pieces) { Include(a); Include(b); Include(c); }
        void Include(Vertex p)
        {
            left = Math.Min(left,p.X); bottom = Math.Min(bottom,p.Y);
            right = Math.Max(right,p.X); top = Math.Max(top,p.Y);
        }
        if (left == right || bottom == top || !double.IsFinite(right-left+top-bottom)) return false;
        cells = new List<int>?[Grid*Grid];
        int references = pieces.Count*32;
        for (int i = 0; i < pieces.Count; i++)
        {
            var (a,b,c) = pieces[i];
            int x0 = Column(Math.Min(a.X,Math.Min(b.X,c.X))), x1 = Column(Math.Max(a.X,Math.Max(b.X,c.X)));
            int y0 = Row(Math.Min(a.Y,Math.Min(b.Y,c.Y))), y1 = Row(Math.Max(a.Y,Math.Max(b.Y,c.Y)));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var cell = cells[y*Grid+x] ??= [];
                if (cell.Count >= 256 || --references < 0) return false;
                cell.Add(i);
            }
        }
        return true;
    }

    internal int? Sample(double x,double y)
    {
        if (xStep > 0)
        {
            x -= xStep*Math.Floor(x/xStep);
            y -= yStep*Math.Floor(y/yStep);
        }
        List<int>? candidates = null;
        if (cells != null)
        {
            if (x < left || x > right || y < bottom || y > top) return null;
            candidates = cells[Row(y)*Grid+Column(x)];
            if (candidates == null) return null;
        }
        for (int i = (candidates?.Count ?? pieces.Count)-1; i >= 0; i--)
        {
            var (a,b,c) = pieces[candidates == null ? i : candidates[i]];
            if (xStep > 0)
            {
                if (x >= a.X && x < b.X && y >= a.Y && y < b.Y) return a.Color;
                continue;
            }
            double det = (b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
            if (det == 0) continue;
            double v = ((x-a.X)*(c.Y-a.Y)-(y-a.Y)*(c.X-a.X))/det;
            double w = ((b.X-a.X)*(y-a.Y)-(b.Y-a.Y)*(x-a.X))/det;
            if (v < 0 || w < 0 || v+w > 1 || !double.IsFinite(v+w)) continue;
            int Channel(int shift) => (int)Math.Round(((a.Color>>shift)&255)*(1-v-w)+
                ((b.Color>>shift)&255)*v+((c.Color>>shift)&255)*w);
            return (Channel(16)<<16)|(Channel(8)<<8)|Channel(0);
        }
        return null;
    }

    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(xStep);
        writer.WriteNumberValue(yStep);
        foreach (var (a,b,c) in pieces) { Point(a); Point(b); Point(c); }
        writer.WriteEndArray();
        void Point(Vertex v)
        {
            writer.WriteNumberValue(v.X);
            writer.WriteNumberValue(v.Y);
            writer.WriteNumberValue(v.Color);
        }
    }

    internal static PdfSurface Read(JsonElement data,ref int budget)
    {
        int n = data.GetArrayLength();
        if (n is < 11 or > 18434 || (n-2)%9 != 0 || (budget -= (n-2)/9) < 0)
            throw new InvalidDataException("Invalid shading data.");
        var items = data.EnumerateArray();
        JsonElement Next() => items.MoveNext() ? items.Current : throw new InvalidDataException();
        double Number()
        {
            double v = Next().GetDouble();
            return double.IsFinite(v) ? v : throw new InvalidDataException();
        }
        Vertex Point() => new(Number(),Number(),Next().GetInt32()&0xffffff);
        double x = Number(), y = Number();
        if (x < 0 || y < 0 || (x == 0) != (y == 0) || x > 0 && n > 290) throw new InvalidDataException();
        var result = new PdfSurface(x,y);
        for (int i = 2; i < n; i += 9) result.Add(Point(),Point(),Point());
        if (!result.Index()) throw new InvalidDataException("Invalid mesh geometry.");
        return result;
    }
}

internal sealed partial class PdfReader
{
    private PdfGradient? Tile(Dict dict,PdfMatrix inverse,int? ink)
    {
        double x = Math.Abs(PdfText.Number(Resolve(dict.Get("/XStep")) as string));
        double y = Math.Abs(PdfText.Number(Resolve(dict.Get("/YStep")) as string));
        bool stencil = dict.Get("/PaintType") is "2";
        if ((stencil ? ink == null : dict.Get("/PaintType") is not "1") || dict.Offset == 0 || x <= 0 || y <= 0 ||
            Bounds(dict.Get("/BBox")) is not { } bounds) return null;
        var shapes = new List<DocumentShape>();
        var painting = new PagePaint();
        var resources = Optional(dict.Get("/Resources")) as Dict;
        var states = Optional(resources?.Get("/ExtGState")) as Dict;
        PdfText.TextState Graphics(string key,PdfMatrix _,PdfText.TextState state)
        {
            if (Optional(states?.Get(key)) is not Dict gs || Optional(gs.Get("/BM")) is not (null or "/Normal") ||
                Optional(gs.Get("/SMask")) is not (null or "/None")) throw new NotSupportedException();
            if (Optional(gs.Get("/ca")) is string fill) state.FillAlpha = Math.Clamp(PdfText.Number(fill),0,1);
            if (Optional(gs.Get("/CA")) is string stroke) state.StrokeAlpha = Math.Clamp(PdfText.Number(stroke),0,1);
            return state;
        }
        var parser = new PdfText(PdfMatrix.Identity,0,_ => throw new NotSupportedException(),(_,_,_) => throw new NotSupportedException(),
            (_,_,_) => throw new NotSupportedException(),[],shapes,new(),pathBudget,painting,Graphics,
            value => PdfColorSpace.Device(value as string),0,(_,_,_,_,_) => null);
        try { parser.Append(StreamText(dict)); }
        catch (NotSupportedException) { return null; }
        if (shapes.Count == 0) return null;
        if (stencil)
            for (int i = 0; i < shapes.Count; i++) shapes[i] = shapes[i] with { Rgb = ink!.Value };
        if (bounds.Right-bounds.Left > x || bounds.Top-bounds.Bottom > y ||
            bounds.Left != 0 || bounds.Bottom != 0 || shapes.Count > 32 ||
            shapes.Any(s => !s.Filled || s.Path != null || s.Paint?.Clip != 0 || s.Paint?.Opacity != 1))
        {
            var cell = new PdfTile(x,y,bounds.Left,bounds.Bottom,bounds.Right,bounds.Top,shapes,painting.Clips);
            return cell.Valid() ? new(inverse,[0,0],false,false,[]) { Tile = cell } : null;
        }
        var tile = new PdfSurface(x,y);
        foreach (var s in shapes)
        {
            tile.Add(new(Math.Max(0,Math.Min(s.X1,s.X2)),Math.Max(0,-Math.Max(s.Y1,s.Y2)),s.Rgb),
                new(Math.Min(bounds.Right,Math.Max(s.X1,s.X2)),Math.Min(bounds.Top,-Math.Min(s.Y1,s.Y2)),0));
        }
        return new(inverse,[0,0],false,false,[]) { Surface = tile };
    }

    private PdfGradient? Lattice(Dict dict,PdfMatrix inverse,PdfColorSpace space,PdfIntent intent)
    {
        if (dict.Offset == 0 || dict.ContainsKey("/Function") || dict.Get("/BitsPerComponent") is not "8" ||
            dict.Get("/BitsPerCoordinate") is not ("8" or "16") ||
            !int.TryParse(dict.Get("/VerticesPerRow") as string,out int columns) || columns is < 2 or > 17 ||
            Resolve(dict.Get("/Decode")) is not List<object> ranges || ranges.Count != 4+2*space.Components) return null;
        var limits = ranges.Select(n => PdfText.Number(Resolve(n) as string)).ToArray();
        int size = dict.Get("/BitsPerCoordinate") is "8" ? 1 : 2;
        var data = StreamData(dict);
        int stride = 2*size+space.Components, rows = data.Length/stride/columns;
        if (rows < 2 || (rows-1)*(columns-1) > 16 || rows*columns*stride != data.Length) return null;
        int pos = 0;
        double Decode(int i,int length)
        {
            int value = data.Span[pos++];
            if (length == 2) value = value*256+data.Span[pos++];
            return limits[i]+(limits[i+1]-limits[i])*value/(length == 2 ? 65535 : 255);
        }
        int Channel(int i) => i >= space.Components ? 0 : (int)Math.Round(Math.Clamp(Decode(4+i*2,1),0,1)*255);
        var mesh = new PdfSurface(0,0);
        var points = new PdfSurface.Vertex[rows*columns];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = new(Decode(0,size),Decode(2,size),space.Pack(Channel(0),Channel(1),Channel(2),Channel(3),intent));
            if (i < columns || i%columns == 0) continue;
            mesh.Add(points[i-columns-1],points[i-columns],points[i-1]);
            mesh.Add(points[i-columns],points[i-1],points[i]);
        }
        return new(inverse,[0,0],false,false,[]) { Surface = mesh };
    }
}
