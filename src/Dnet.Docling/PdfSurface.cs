using System.Text.Json;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Regular color tiles store rectangles. Lattices store triangle vertices.
// Both are evaluated in the pattern's own coordinate system after inverse mapping.
internal sealed class PdfSurface(double xStep, double yStep)
{
    internal readonly record struct Vertex(double X,double Y,int Color);
    private readonly List<(Vertex A,Vertex B,Vertex C)> pieces = [];
    internal void Add(Vertex a,Vertex b,Vertex c = default) => pieces.Add((a,b,c));

    internal int? Sample(double x,double y)
    {
        if (xStep > 0)
        {
            x -= xStep*Math.Floor(x/xStep);
            y -= yStep*Math.Floor(y/yStep);
        }
        for (int i = pieces.Count-1; i >= 0; i--)
        {
            var (a,b,c) = pieces[i];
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

    internal static PdfSurface Read(JsonElement data)
    {
        int n = data.GetArrayLength();
        double N(int i) => double.IsFinite(data[i].GetDouble()) ? data[i].GetDouble() : throw new InvalidDataException();
        Vertex Point(int i) => new(N(i),N(i+1),data[i+2].GetInt32()&0xffffff);
        if (n is < 11 or > 290 || (n-2)%9 != 0 || N(0) < 0 || N(1) < 0 || (N(0) == 0) != (N(1) == 0))
            throw new InvalidDataException("Invalid shading data.");
        var result = new PdfSurface(N(0),N(1));
        for (int i = 2; i < n; i += 9) result.Add(Point(i),Point(i+3),Point(i+6));
        return result;
    }
}

internal sealed partial class PdfReader
{
    private PdfGradient? Tile(Dict dict,PdfMatrix inverse)
    {
        double x = PdfText.Number(dict.Get("/XStep") as string), y = PdfText.Number(dict.Get("/YStep") as string);
        if (dict.Get("/PaintType") is not "1" || dict.Offset == 0 || x <= 0 || y <= 0 ||
            Bounds(dict.Get("/BBox")) is not { Left: 0, Bottom: 0 } bounds || bounds.Right > x || bounds.Top > y) return null;
        var shapes = new List<DocumentShape>();
        var parser = new PdfText(PdfMatrix.Identity,0,_ => throw new NotSupportedException(),(_,_,_) => throw new NotSupportedException(),
            (_,_,_) => throw new NotSupportedException(),[],shapes,new(),pathBudget,new(),(_,_,_) => throw new NotSupportedException(),
            value => PdfColorSpace.Device(value as string),0,(_,_,_,_) => null);
        try { parser.Append(StreamText(dict)); }
        catch (NotSupportedException) { return null; }
        if (shapes.Count is 0 or > 32) return null;
        var tile = new PdfSurface(x,y);
        foreach (var s in shapes)
        {
            if (!s.Filled || s.Path != null || s.Paint?.Clip != 0) return null;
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
