using System.Globalization;
using System.Text;
using System.Text.Json;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;
using J = Dnet.Image.Animation.LottieValue;

namespace Dnet.Image.Animation;

/// <summary>A bounded, seekable player for 2D Lottie layers. No scripts or external assets.</summary>
public sealed partial class LottieAnimation
{
    private readonly J layers;
    /// <summary>Canvas width in pixels.</summary>
    public int Width { get; }
    /// <summary>Canvas height in pixels.</summary>
    public int Height { get; }
    /// <summary>Frames per second.</summary>
    public double FrameRate { get; }
    /// <summary>Inclusive composition in point.</summary>
    public double Start { get; }
    /// <summary>Exclusive composition out point.</summary>
    public double End { get; }
    /// <summary>Duration in seconds.</summary>
    public double Duration => (End-Start)/FrameRate;

    private static J Get(J node, string key) => node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value)
        ? value : default;
    private static bool Missing(J value) => value.ValueKind == JsonValueKind.Undefined;
    private static J Require(J node, string key)
    {
        var value = Get(node,key);
        return Missing(value) ? throw new FormatException("Missing Lottie field " + key) : value;
    }
    private static double Number(J value)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var n) || !double.IsFinite(n) || Math.Abs(n) > 1e9)
            throw new FormatException("Invalid animation number.");
        return n;
    }
    private static double Read(J node, string key, double fallback = 0) => Missing(Get(node,key)) ? fallback : Number(Get(node,key));
    private static string Type(J node) => Get(node,"ty").GetString() ?? throw new FormatException("Missing shape type.");
    private static bool Hidden(J node) => Get(node,"hd").ValueKind == JsonValueKind.True;
    private static bool NonEmpty(J node) => !Missing(node) && (node.ValueKind != JsonValueKind.Array || node.GetArrayLength() > 0);
    private static void Check(J node)
    {
        if (!Missing(Get(node,"x")) && Get(node,"x").ValueKind == JsonValueKind.String)
            throw new NotSupportedException("Lottie expressions are disabled.");
    }

    private LottieAnimation(J root)
    {
        Width = Require(root,"w").GetInt32();
        Height = Require(root,"h").GetInt32();
        _ = new SceneRecorder(Width, Height);
        FrameRate = Read(root,"fr");
        Start = Read(root,"ip");
        End = Read(root,"op");
        if (FrameRate is < .001 or > 1000 || End <= Start || End-Start > 1000000)
            throw new FormatException("Invalid frame range.");
        layers = Require(root,"layers");
        if (layers.GetArrayLength() > 512) throw new InvalidDataException("Too many layers.");
        int budget = 10000;
        void Validate(J items, int depth)
        {
            if (depth > 24) throw new InvalidDataException("Group nesting exceeded.");
            foreach (var item in items.EnumerateArray())
            {
                if (--budget < 0) throw new InvalidDataException("Too many shapes.");
                if (Hidden(item)) continue;
                string type = Type(item);
                if (type == "gr") Validate(Require(item,"it"), depth+1);
                else if (type is not ("tr" or "rc" or "el" or "sh" or "fl" or "st" or "gf" or "gs"))
                    throw new NotSupportedException("Unsupported Lottie shape " + type);
            }
        }
        var assets = Get(root,"assets");
        if (!Missing(assets))
            foreach (var asset in assets.EnumerateArray())
            {
                if (Missing(Get(asset,"layers"))) continue;
                if (compositions.Count >= 512 || !compositions.TryAdd(Identifier(asset,"id"),asset))
                    throw new InvalidDataException("Duplicate or excessive precompositions.");
            }
        int layerBudget = 512;
        void ValidateLayers(J list, int depth)
        {
            if (depth > 12) throw new InvalidDataException("Cyclic or excessive precomposition nesting.");
            foreach (var layer in list.EnumerateArray())
            {
                if (--layerBudget < 0) throw new InvalidDataException("Too many expanded layers.");
                if (Hidden(layer)) continue;
                if (Read(layer,"ddd") != 0 || !Missing(Get(layer,"parent")) || Read(layer,"tt") != 0 ||
                    Read(layer,"bm") != 0 || Read(layer,"sr",1) <= 0 || !Missing(Get(layer,"tm")) ||
                    NonEmpty(Get(layer,"ef"))) throw new NotSupportedException("Unsupported Lottie layer feature.");
                var masks = Get(layer,"masksProperties");
                if (NonEmpty(masks))
                {
                    if (masks.GetArrayLength() > 32) throw new InvalidDataException("Too many layer masks.");
                    foreach (var mask in masks.EnumerateArray())
                        if (Get(mask,"mode").GetString() is not ("a" or "s" or "i" or "n"))
                            throw new NotSupportedException("Unsupported mask operation.");
                }
                switch (Read(layer,"ty",-1))
                {
                    case 0: ValidateLayers(Require(Composition(layer),"layers"),depth+1); break;
                    case 1: break;
                    case 4: Validate(Require(layer,"shapes"),0); break;
                    case 5:
                        if (NonEmpty(Get(Require(layer,"t"),"a"))) throw new NotSupportedException("Per-character animators are unsupported.");
                        break;
                    default: throw new NotSupportedException("Unsupported Lottie layer.");
                }
            }
        }
        ValidateLayers(layers,0);
    }

    /// <summary>Read a self-contained Lottie JSON composition of up to four million UTF-16 code units.</summary>
    public static LottieAnimation Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > 4_000_000) throw new InvalidDataException("Animation exceeds input budget.");
        using var document = JsonDocument.Parse(json);
        return new LottieAnimation(LottieValue.From(document.RootElement));
    }

    /// <summary>Sample elapsed seconds relative to the in point. Playback loops by default.</summary>
    public ImageScene AtTime(double seconds, bool loop = true)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        double offset = loop ? seconds % Duration : Math.Min(seconds,Duration);
        return Frame(Math.Min(Math.BitDecrement(End), Start + offset*FrameRate));
    }

    /// <summary>Sample an absolute fractional frame in the composition.</summary>
    public ImageScene Frame(double frame)
    {
        if (!double.IsFinite(frame) || frame < Start || frame >= End) throw new ArgumentOutOfRangeException(nameof(frame));
        long budget = 64L * 1024 * 1024;
        return Compose(layers, Width, Height, frame, ref budget);
    }

    private static byte Byte(double value) => (byte)Math.Round(Math.Clamp(value,0,1)*255);
    private static double Component(J value, int i)
    {
        if (value.ValueKind != JsonValueKind.Array) return Number(value);
        int n = value.GetArrayLength();
        if (n == 0) throw new FormatException("Empty animation value.");
        if (n != 1 && (uint)i >= n) throw new FormatException("Missing animation component.");
        return Number(value[n == 1 ? 0 : i]);
    }

    // Bodymovin may store the end value in the previous key or the start value in the next.
    private static (J From, J To, double T, double? Spatial) Sample(J property, double frame, int dimension)
    {
        Check(property);
        var keys = Require(property,"k");
        if (keys.ValueKind != JsonValueKind.Array || keys.GetArrayLength() == 0 || Missing(Get(keys[0],"t")))
            return (keys,keys,0,null);
        int n = keys.GetArrayLength(), lo = 0, hi = n;
        while (lo < hi)
        {
            int m = (lo+hi)/2;
            if (Read(keys[m],"t") <= frame) lo = m+1;
            else hi = m;
        }
        int index = Math.Max(0,lo-1);
        var a = keys[index];
        var from = Get(a,"s");
        if (Missing(from) && index != 0) from = Get(keys[index-1],"e");
        if (lo == 0 || lo == n || Read(a,"h") == 1) return (from,from,0,null);
        var b = keys[lo];
        var to = Get(b,"s");
        if (Missing(to)) to = Get(a,"e");
        double t = (frame-Read(a,"t"))/(Read(b,"t")-Read(a,"t"));
        var outgoing = Get(a,"o");
        var incoming = Get(a,"i");
        if (!Missing(outgoing) && !Missing(incoming))
        {
            double Control(J curve, string key) => Component(Require(curve,key),dimension);
            t = new Easing(Control(outgoing,"x"),Control(outgoing,"y"),Control(incoming,"x"),Control(incoming,"y")).Evaluate(t);
        }
        if (!Missing(Get(a,"to")) && !Missing(Get(a,"ti")) && dimension < 2)
        {
            // Bodymovin position tangents are relative to the endpoints. Sample arc length
            // so that the temporal curve controls distance rather than the cubic parameter.
            double Coordinate(double u, int axis)
            {
                double x = Component(from,axis), y = Component(to,axis);
                double l = x+Component(Require(a,"to"),axis), r = y+Component(Require(a,"ti"),axis);
                double v = 1-u;
                return v*v*v*x+3*v*v*u*l+3*v*u*u*r+u*u*u*y;
            }
            const int steps = 32;
            Span<double> distance = stackalloc double[steps+1];
            distance[0] = 0;
            double px = Coordinate(0,0), py = Coordinate(0,1);
            for (int i = 1; i <= steps; i++)
            {
                double u = (double)i/steps;
                double x = Coordinate(u,0), y = Coordinate(u,1);
                distance[i] = distance[i-1]+Math.Sqrt((x-px)*(x-px)+(y-py)*(y-py));
                px = x;
                py = y;
            }
            double target = distance[steps]*Math.Clamp(t,0,1);
            int k = 1;
            while (k < steps && distance[k] < target) k++;
            double length = distance[k]-distance[k-1];
            double fraction = length == 0 ? 0 : (target-distance[k-1])/length;
            return (from,to,t,Coordinate((k-1+fraction)/steps,dimension));
        }
        return (from,to,t,null);
    }

    private static double Value(J node, string key, double frame, int dimension = 0, double fallback = 0)
    {
        var property = Get(node,key);
        if (Missing(property)) return fallback;
        if (Get(property,"s").ValueKind == JsonValueKind.True) return Value(property,dimension == 0 ? "x" : "y",frame);
        var (from,to,t,spatial) = Sample(property,frame,dimension);
        if (spatial.HasValue) return spatial.Value;
        double start = Component(from,dimension);
        return t == 0 ? start : start+(Component(to,dimension)-start)*t;
    }

    private static double Transform(SceneRecorder target, J node, double frame)
    {
        double V(string key, int i = 0, double fallback = 0) => Value(node,key,frame,i,fallback);
        double x = V("s",0,100)/100, y = V("s",1,100)/100;
        if (x == 0 || y == 0) return 0;
        target.Translate(V("p"),V("p",1));
        target.Rotate(V("r"));
        target.Scale(x,y);
        target.Translate(-V("a"),-V("a",1));
        return Math.Clamp(V("o",0,100)/100,0,1);
    }

    private static void Group(SceneRecorder target, J items, double frame, double opacity)
    {
        target.Save();
        foreach (var item in items.EnumerateArray())
            if (!Hidden(item) && Type(item) == "tr") opacity *= Transform(target,item,frame);
        var paths = new StringBuilder();
        int painted = 0;
        foreach (var item in items.EnumerateArray())
        {
            if (opacity == 0 || Hidden(item)) continue;
            string type = Type(item);
            if (type == "gr") { Group(target,Require(item,"it"),frame,opacity); continue; }
            if (type == "tr") continue;
            if (type is "rc" or "el" or "sh")
            {
                if (painted != 0) { paths.Clear(); painted = 0; }
                paths.Append(Path(item,type,frame));
                if (paths.Length > 262144) throw new InvalidDataException("Shape path too large.");
                continue;
            }
            if (paths.Length == 0) continue;
            if (++painted > 16) throw new InvalidDataException("Too many paints on one path.");
            double alpha = opacity*Value(item,"o",frame,0,100)/100;
            byte Channel(int i) => Byte(Value(item,"c",frame,i));
            ScenePaint colour = type is "gf" or "gs" ? Gradient(item,frame,alpha)
                : ScenePaint.Solid(new Rgba(Channel(0),Channel(1),Channel(2),Byte(alpha)));
            if (type is "fl" or "gf") target.FillPath(paths.ToString(),colour,Read(item,"r") == 2 ? FillRule.EvenOdd : FillRule.NonZero);
            else
            {
                double width = Value(item,"w",frame);
                if (width > 0) target.DrawPath(paths.ToString(),width,colour);
            }
        }
        target.Restore();
    }

    private static string Path(J item, string type, double frame)
    {
        if (type != "sh")
        {
            double x = Value(item,"p",frame), y = Value(item,"p",frame,1);
            double w = Value(item,"s",frame)/2, h = Value(item,"s",frame,1)/2;
            if (w <= 0 || h <= 0) return "";
            if (type == "el") return FormattableString.Invariant($"M{x-w} {y}A{w} {h} 0 1 0 {x+w} {y}A{w} {h} 0 1 0 {x-w} {y}Z");
            double r = Math.Clamp(Value(item,"r",frame),0,Math.Min(w,h));
            return FormattableString.Invariant($"M{x-w+r} {y-h}H{x+w-r}A{r} {r} 0 0 1 {x+w} {y-h+r}V{y+h-r}A{r} {r} 0 0 1 {x+w-r} {y+h}H{x-w+r}A{r} {r} 0 0 1 {x-w} {y+h-r}V{y-h+r}A{r} {r} 0 0 1 {x-w+r} {y-h}Z");
        }
        return Bezier(Require(item,"ks"),frame);
    }

    private static string Bezier(J property, double frame)
    {
        var (a,b,t,_) = Sample(property,frame,0);
        if (a.ValueKind == JsonValueKind.Array) a = a[0];
        if (b.ValueKind == JsonValueKind.Array) b = b[0];
        var count = Require(a,"v").GetArrayLength();
        if (count is < 1 or > 4096 || count != Require(b,"v").GetArrayLength()) throw new FormatException("Invalid path topology.");
        foreach (var pathData in new[] { a,b })
            foreach (var key in new[] { "v","i","o" })
            {
                var coords = Require(pathData,key);
                if (coords.GetArrayLength() != count) throw new FormatException("Missing path tangents.");
                foreach (var pair in coords.EnumerateArray())
                    if (pair.GetArrayLength() < 2) throw new FormatException("Expected 2D coordinates.");
            }
        bool closed = Get(a,"c").ValueKind == JsonValueKind.True;
        double V(string key, int i, int axis)
        {
            double start = Number(Require(a,key)[i][axis]);
            return t == 0 ? start : start+(Number(Require(b,key)[i][axis])-start)*t;
        }
        var path = new StringBuilder();
        void Point(int i, string? tangent = null)
        {
            for (int axis = 0; axis < 2; axis++)
                path.Append((V("v",i,axis)+(tangent == null ? 0 : V(tangent,i,axis))).ToString("G15", CultureInfo.InvariantCulture)).Append(' ');
        }
        path.Append('M');
        Point(0);
        for (int i = 1; i < count+(closed ? 1 : 0); i++)
        {
            path.Append('C');
            Point(i-1,"o");
            Point(i%count,"i");
            Point(i%count);
        }
        if (closed) path.Append('Z');
        return path.ToString();
    }
}
