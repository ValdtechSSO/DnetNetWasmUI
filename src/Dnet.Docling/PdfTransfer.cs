using System.Globalization;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private readonly Dictionary<Dict, ReadOnlyMemory<byte>> transfers = [];
    private int functionBytes = 1024 * 1024, functionNodes = 4096;

    // Evaluate a one-input, one-output function at the renderer's sample precision.
    // Unknown or malformed functions leave the underlying mask intact.
    private ReadOnlyMemory<byte> MaskTransfer(object? token)
    {
        if (token is null or "/Identity") return default;
        Dict? function = null;
        try
        {
            function = Dictionary(token);
            if (transfers.TryGetValue(function, out var table)) return table;
            if (transfers.Count >= 512 || functionNodes <= 0) return default;
            var evaluate = ReadFunction(function, 0);
            var samples = new byte[256];
            for (int i = 0; i < samples.Length; i++)
            {
                double y = evaluate(i / 255d);
                samples[i] = (byte)Math.Round(255 * Math.Clamp(y,0,1), MidpointRounding.AwayFromZero);
            }
            return transfers[function] = samples;
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            if (function != null) transfers[function] = default;
            return default;
        }
    }

    private static InvalidDataException BadFunction() => new("Invalid mask transfer function.");

    private Func<double,double> ReadFunction(Dict dict, int depth)
    {
        if (depth > 8 || --functionNodes < 0) throw BadFunction();
        double Number(object? item) =>
            Resolve(item) is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
            && double.IsFinite(n) ? n : throw BadFunction();
        double[] Values(string key, int count, double[]? fallback = null)
        {
            if (Resolve(dict.Get(key)) is not List<object> list) return fallback ?? throw BadFunction();
            if (list.Count != count) throw BadFunction();
            var result = new double[count];
            for (int i = 0; i < count; i++) result[i] = Number(list[i]);
            return result;
        }
        var domain = Values("/Domain",2);
        var range = Values("/Range",2,[0,1]);
        if (domain[1] <= domain[0] || range[0] > range[1]) throw BadFunction();
        Func<double,double> apply;
        switch (Resolve(dict.Get("/FunctionType")))
        {
            case "0":
                double length = Values("/Size",1)[0], bits = Number(dict.Get("/BitsPerSample"));
                var order = Resolve(dict.Get("/Order"));
                if (length is < 1 or > 65536 || (int)length != length || bits is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32)
                    || order is not (null or "1" or "3")) throw BadFunction();
                var encode = Values("/Encode",2,[0,length-1]);
                var decode = Values("/Decode",2,range);
                var stream = ReadStream(dict,ref functionBytes);
                if (stream.Length < ((int)length*(int)bits+7)/8) throw BadFunction();
                apply = x =>
                {
                    double t = (x-domain[0])/(domain[1]-domain[0]);
                    double pos = Math.Clamp(encode[0]+t*(encode[1]-encode[0]),0,length-1);
                    if (!double.IsFinite(pos)) throw BadFunction();
                    double value = InterpolateSample(stream.Span,(int)length,(int)bits,1,0,pos,order is "3");
                    return decode[0]+value*(decode[1]-decode[0]);
                };
                break;
            case "2":
                double exponent = Number(dict.Get("/N"));
                double from = Values("/C0",1,[0])[0], to = Values("/C1",1,[1])[0];
                apply = x => from + Math.Pow(x,exponent)*(to-from);
                break;
            case "3":
                if (Resolve(dict.Get("/Functions")) is not List<object> parts || parts.Count is < 1 or > 64) throw BadFunction();
                var bounds = Values("/Bounds",parts.Count-1);
                var mapping = Values("/Encode",2*parts.Count);
                var functions = new Func<double,double>[parts.Count];
                for (int i = 0; i < parts.Count; i++)
                {
                    if (i < bounds.Length && (bounds[i] <= (i == 0 ? domain[0] : bounds[i-1]) || bounds[i] >= domain[1]))
                        throw BadFunction();
                    functions[i] = ReadFunction(Dictionary(parts[i]),depth+1);
                }
                apply = x =>
                {
                    int i = 0;
                    while (i < bounds.Length && x >= bounds[i]) i++;
                    double low = i == 0 ? domain[0] : bounds[i-1];
                    double high = i == bounds.Length ? domain[1] : bounds[i];
                    return functions[i](mapping[2*i]+(x-low)/(high-low)*(mapping[2*i+1]-mapping[2*i]));
                };
                break;
            case "4":
                var body = ReadStream(dict,ref functionBytes);
                if (body.Length > 1024) throw BadFunction();
                var code = Encoding.ASCII.GetString(body.Span).Trim();
                if (code.Length < 2 || code[0] != '{' || code[^1] != '}') throw BadFunction();
                var tokens = code[1..^1].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length > 64) throw BadFunction();
                apply = x => Arithmetic(tokens,x);
                break;
            default: throw BadFunction();
        }
        return input =>
        {
            double value = apply(Math.Clamp(input,domain[0],domain[1]));
            return double.IsFinite(value) ? Math.Clamp(value,range[0],range[1]) : throw BadFunction();
        };
    }

    // One-dimensional Type 0 functions. Use four adjacent knots for
    // cubic interpolation with repeated endpoints. Decode and clip afterwards.
    private static double InterpolateSample(ReadOnlySpan<byte> data,int length,int bits,int stride,int channel,double offset,bool cubic)
    {
        int i = (int)offset;
        double t = offset-i;
        double a = Sample(data,i*stride+channel,bits);
        double b = Sample(data,Math.Min(i+1,length-1)*stride+channel,bits);
        if (!cubic || length < 3) return a+(b-a)*t;
        double left = Sample(data,Math.Max(i-1,0)*stride+channel,bits);
        double right = Sample(data,Math.Min(i+2,length-1)*stride+channel,bits);
        return a+.5*t*(b-left+t*(2*left-5*a+4*b-right+t*(3*(a-b)+right-left)));
    }

    private static double Sample(ReadOnlySpan<byte> data, int index, int bits)
    {
        uint sample = 0;
        for (int bit = index*bits; bit < (index+1)*bits; bit++)
            sample = (sample << 1) | (uint)((data[bit/8] >> (7-bit%8)) & 1);
        return sample/(double)((1L << bits)-1);
    }

    // Only a fixed set of arithmetic operators. No procedures, loops or names.
    private static double Arithmetic(string[] tokens, double x)
    {
        Span<double> stack = stackalloc double[32];
        int n = 1;
        stack[0] = x;
        foreach (string op in tokens)
        {
            switch (op)
            {
                case "dup" when n is > 0 and < 32: stack[n] = stack[n-1]; n++; break;
                case "exch" when n >= 2: (stack[n-2],stack[n-1]) = (stack[n-1],stack[n-2]); break;
                case "pop" when n > 0: n--; break;
                case "neg" when n > 0: stack[n-1] = -stack[n-1]; break;
                case "abs" when n > 0: stack[n-1] = Math.Abs(stack[n-1]); break;
                case "sqrt" when n > 0: stack[n-1] = Math.Sqrt(stack[n-1]); break;
                case "add" or "sub" or "mul" or "div" or "exp" when n >= 2:
                    double b = stack[--n], a = stack[n-1];
                    stack[n-1] = op switch { "add" => a+b, "sub" => a-b, "mul" => a*b, "div" => a/b, _ => Math.Pow(a,b) };
                    break;
                default:
                    if (n == 32 || !double.TryParse(op,NumberStyles.Float,CultureInfo.InvariantCulture,out double value))
                        throw BadFunction();
                    stack[n++] = value;
                    break;
            }
            if (n > 0 && !double.IsFinite(stack[n-1])) throw BadFunction();
        }
        return n == 1 ? stack[0] : throw BadFunction();
    }
}
