using System.Text.Json;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Coordinates stay in shading space. Applying the inverse transform per
// sample preserves sheared ellipses and nonuniformly scaled linear ramps.
internal sealed partial record PdfGradient(PdfMatrix Inverse, double[] Coords, bool Before, bool After, byte[] Ramp)
{
    // Pattern graphics state is folded into DocumentPaint before serialization.
    internal double? Opacity { get; init; }
    internal string? Mode { get; init; }
    internal PdfSurface? Surface { get; init; }
    internal PdfTile? Tile { get; init; }

    internal int? Sample(double x, double y) => Sample(x,y,out _);

    internal int? Sample(double x,double y,out double opacity)
    {
        opacity = 1;
        double u = Inverse.A*x+Inverse.C*y+Inverse.E-Coords[0];
        double v = Inverse.B*x+Inverse.D*y+Inverse.F-Coords[1];
        if (Tile != null) return Tile.Sample(u,v,out opacity);
        if (Surface != null) return Surface.Sample(u,v);
        bool radial = Coords.Length == 6;
        int offset = radial ? 3 : 2;
        double dx = Coords[offset]-Coords[0], dy = Coords[offset+1]-Coords[1];
        double dot = u*dx+v*dy, length = dx*dx+dy*dy;
        double t;
        if (!radial) t = dot/length;
        else
        {
            // |p - t*d|² = (r0 + t*dr)². The later valid circle wins.
            double r = Coords[2], dr = Coords[5]-r;
            double a = length-dr*dr, b = dot+r*dr, c = u*u+v*v-r*r;
            if (Math.Abs(a) < 1e-12) t = c/(2*b);
            else
            {
                double disc = b*b-a*c;
                if (disc < 0) return null;
                double root = Math.Sqrt(disc)/Math.Abs(a);
                t = b/a+root;
                if (r+t*dr < 0 || !After && t > 1) t = b/a-root;
            }
            if (r+t*dr < -1e-9) return null;
        }
        if (!double.IsFinite(t) || !Before && t < 0 || !After && t > 1) return null;
        int i = 3*(int)Math.Round(Math.Clamp(t,0,1)*255);
        return (Ramp[i]<<16) | (Ramp[i+1]<<8) | Ramp[i+2];
    }

    internal void Write(Utf8JsonWriter w)
    {
        w.WriteStartArray();
        foreach (double n in new[] { Inverse.A,Inverse.B,Inverse.C,Inverse.D,Inverse.E,Inverse.F }) w.WriteNumberValue(n);
        w.WriteBooleanValue(Before);
        w.WriteBooleanValue(After);
        w.WriteBase64StringValue(Ramp);
        if (Tile != null) Tile.Write(w);
        else if (Surface != null) Surface.Write(w);
        else foreach (double n in Coords) w.WriteNumberValue(n);
        w.WriteEndArray();
    }

    internal static PdfGradient Read(JsonElement data,ref int edgeBudget)
    {
        if (data.GetArrayLength() is not (10 or 13 or 15)) throw new InvalidDataException("Invalid gradient.");
        double N(int i) => double.IsFinite(data[i].GetDouble()) ? data[i].GetDouble() : throw new InvalidDataException("Invalid coordinate.");
        var ramp = data[8].GetBytesFromBase64();
        if (data.GetArrayLength() == 10 && ramp.Length == 0)
        {
            var inverse = new PdfMatrix(N(0),N(1),N(2),N(3),N(4),N(5));
            if (data[9].ValueKind == JsonValueKind.Object)
                return new(inverse,[0,0],false,false,[]) { Tile = PdfTile.Read(data[9],ref edgeBudget) };
            return new(inverse,[0,0],false,false,[]) { Surface = PdfSurface.Read(data[9],ref edgeBudget) };
        }
        if (ramp.Length != 768) throw new InvalidDataException("Invalid gradient ramp.");
        return new(new(N(0),N(1),N(2),N(3),N(4),N(5)),Enumerable.Range(9,data.GetArrayLength()-9).Select(N).ToArray(),
            data[6].GetBoolean(),data[7].GetBoolean(),ramp);
    }
}

internal sealed partial class PdfReader
{
    private int gradientBudget = 2048;

    private PdfGradient? Gradient(Dict? scope, string name, bool pattern, PdfMatrix matrix, double height, PdfIntent intent,int? ink)
    {
        if (gradientBudget-- <= 0 ||
            Resolve(scope?.Get(pattern ? "/Pattern" : "/Shading")) is not Dict names ||
            Resolve(names.Get(name)) is not Dict dict) return null;
        double Num(object? item) => PdfText.Number(Resolve(item) as string);
        if (pattern)
        {
            if (Resolve(dict.Get("/Matrix")) is List<object> { Count: 6 } m)
                matrix = matrix.Apply(new(Num(m[0]),Num(m[1]),Num(m[2]),Num(m[3]),Num(m[4]),Num(m[5])));
        }
        double det = matrix.A*matrix.D-matrix.B*matrix.C;
        if (det == 0 || !double.IsFinite(det)) return null;
        var inv = new PdfMatrix(matrix.D/det,-matrix.B/det,matrix.C/det,-matrix.A/det,
            (-matrix.E*matrix.D-(height-matrix.F)*matrix.C)/det,
            (matrix.B*matrix.E+(height-matrix.F)*matrix.A)/det);
        if (pattern)
        {
            if (dict.Get("/PatternType") is "1") return Tile(dict,inv,ink);
            if (dict.Get("/PatternType") is not "2" || Resolve(dict.Get("/Shading")) is not Dict shading) return null;
            var gradient = Shading(scope,shading,inv,intent);
            if (gradient == null || Resolve(dict.Get("/ExtGState")) is not Dict settings) return gradient;
            return gradient with
            {
                Opacity = Resolve(settings.Get("/ca")) is string alpha ? Math.Clamp(Num(alpha),0,1) : null,
                Mode = Resolve(settings.Get("/BM")) is string mode && SupportedMode(mode) ? mode[1..] : null
            };
        }
        return Shading(scope,dict,inv,intent);
    }

    private PdfGradient? Shading(Dict? scope,Dict dict,PdfMatrix inv,PdfIntent intent)
    {
        double Num(object? item) => PdfText.Number(Resolve(item) as string);
        if (ColorSpace(dict.Get("/ColorSpace"),Resolve(scope?.Get("/ColorSpace")) as Dict) is not { } space) return null;
        if (dict.Get("/ShadingType") is "5") return Lattice(dict,inv,space,intent);
        if (dict.Get("/ShadingType") is "4" or "6" or "7") return Mesh(dict,inv,space,intent);
        if (Resolve(dict.Get("/Coords")) is not List<object> coords ||
            !((dict.Get("/ShadingType") is "2" && coords.Count == 4) || (dict.Get("/ShadingType") is "3" && coords.Count == 6))) return null;
        var definition = Resolve(dict.Get("/Function"));
        if (definition is List<object> array)
        {
            if (array.Count != space.Components) return null;
            var channels = new Func<double,double>[array.Count];
            try
            {
                for (int c = 0; c < channels.Length; c++) channels[c] = ReadFunction(Dictionary(array[c]),0);
                return BuildRamp(position =>
                {
                    int Channel(int c) => c < channels.Length ?
                        (int)Math.Round(Math.Clamp(channels[c](position),0,1)*255) : 0;
                    return space.Pack(Channel(0),Channel(1),Channel(2),Channel(3),intent);
                });
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return null; }
        }
        if (definition is not Dict fn) return null;
        if (fn.Get("/FunctionType") is "0" && fn.Offset > 0)
        {
            // Type 0 stores the output channels interleaved at each input.
            // Interpolate in the source space before applying its ICC transform.
            int components = space.Components;
            if (Resolve(fn.Get("/Size")) is not List<object> { Count: 1 } size ||
                !int.TryParse(Resolve(size[0]) as string,out int length) || length is < 1 or > 65536 ||
                !int.TryParse(Resolve(fn.Get("/BitsPerSample")) as string,out int bits) ||
                bits is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32) || Resolve(fn.Get("/Order")) is not (null or "1") ||
                Resolve(fn.Get("/Domain")) is not List<object> { Count: 2 } domain ||
                Resolve(fn.Get("/Range")) is not List<object> ranges || ranges.Count != 2*components) return null;
            var limits = ranges.Select(Num).ToArray();
            var decode = (Resolve(fn.Get("/Decode")) as List<object> ?? ranges).Select(Num).ToArray();
            var encoding = (Resolve(fn.Get("/Encode")) as List<object>)?.Select(Num).ToArray() ?? [0,length-1];
            double min = Num(domain[0]), max = Num(domain[1]);
            if (decode.Length != limits.Length || encoding.Length != 2 || !(max > min)) return null;
            for (int i = 0; i < limits.Length; i += 2)
                if (limits[i] > limits[i+1]) return null;
            var data = ReadStream(fn,ref functionBytes);
            if (data.Length < (length*components*bits+7)/8) return null;
            return BuildRamp(position =>
            {
                double u = (Math.Clamp(position,min,max)-min)/(max-min);
                double offset = Math.Clamp(encoding[0]+u*(encoding[1]-encoding[0]),0,length-1);
                int lo = (int)offset, hi = Math.Min(lo+1,length-1);
                int Channel(int c)
                {
                    if (c >= components) return 0;
                    double a = Sample(data.Span,lo*components+c,bits), b = Sample(data.Span,hi*components+c,bits);
                    double t = a+(b-a)*(offset-lo);
                    double v = decode[2*c]+t*(decode[2*c+1]-decode[2*c]);
                    return (int)Math.Round(255*Math.Clamp(Math.Clamp(v,limits[2*c],limits[2*c+1]),0,1));
                }
                return space.Pack(Channel(0),Channel(1),Channel(2),Channel(3),intent);
            });
        }
        var functions = new List<(double[] A,double[] B,double Power)>();
        double[] bounds = [], encode = [0,1];
        if (fn.Get("/FunctionType") is "3")
        {
            if (Resolve(fn.Get("/Functions")) is not List<object> { Count: > 0 and <= 64 } children ||
                Resolve(fn.Get("/Bounds")) is not List<object> stops || stops.Count != children.Count-1 ||
                Resolve(fn.Get("/Encode")) is not List<object> ranges || ranges.Count != 2*children.Count) return null;
            bounds = stops.Select(Num).ToArray();
            encode = ranges.Select(Num).ToArray();
            for (int i = 0; i < bounds.Length; i++)
                if (bounds[i] <= (i == 0 ? 0 : bounds[i-1]) || bounds[i] >= 1) return null;
            foreach (var child in children)
                if (Resolve(child) is not Dict part || !Add(part)) return null;
        }
        else if (!Add(fn)) return null;
        bool Add(Dict part)
        {
            if (part.Get("/FunctionType") is not "2") return false;
            var start = Resolve(part.Get("/C0")) as List<object> ?? ["0"];
            var end = Resolve(part.Get("/C1")) as List<object> ?? ["1"];
            double exponent = Num(part.Get("/N"));
            if (exponent <= 0 || start.Count != space.Components || end.Count != start.Count) return false;
            functions.Add((start.Select(Num).ToArray(),end.Select(Num).ToArray(),exponent));
            return true;
        }
        return BuildRamp(position =>
        {
            int k = 0;
            while (k < bounds.Length && position >= bounds[k]) k++;
            double left = k == 0 ? 0 : bounds[k-1], right = k == bounds.Length ? 1 : bounds[k];
            var (a,b,exponent) = functions[k];
            double t = Math.Pow(Math.Clamp(encode[2*k]+(encode[2*k+1]-encode[2*k])*(position-left)/(right-left),0,1),exponent);
            int Channel(int c) => c < a.Length ? (int)Math.Round(Math.Clamp(a[c]+(b[c]-a[c])*t,0,1)*255) : 0;
            return space.Pack(Channel(0),Channel(1),Channel(2),Channel(3),intent);
        });

        PdfGradient? BuildRamp(Func<double,int> sample)
        {
            double min = 0, max = 1;
            if (Resolve(dict.Get("/Domain")) is List<object> { Count: 2 } domain)
                (min,max) = (Num(domain[0]),Num(domain[1]));
            if (min < 0 || max > 1) return null;
            var ramp = new byte[768];
            for (int i = 0; i < 256; i++)
            {
                double position = min+(max-min)*i/255;
                int rgb = sample(position);
                ramp[i*3] = (byte)(rgb>>16);
                ramp[i*3+1] = (byte)(rgb>>8);
                ramp[i*3+2] = (byte)rgb;
            }
            var ext = Resolve(dict.Get("/Extend")) as List<object>;
            return new(inv,coords.Select(Num).ToArray(),ext is ["true",_],ext is [_,"true"],ramp);
        }
    }
}
