using System.Globalization;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using J = System.Text.Json.JsonElement;

namespace Dnet.Image.Animation;

public sealed partial class LottieAnimation
{
    private readonly Dictionary<string,J> compositions = [];

    private static string Identifier(J node, string key) =>
        Require(node,key).GetString() ?? throw new FormatException("Missing composition identifier.");

    private J Composition(J layer) => compositions.TryGetValue(Identifier(layer,"refId"),out var asset)
        ? asset : throw new FormatException("Missing precomposition.");

    private ImageScene Compose(J list, int width, int height, double frame, ref long budget)
    {
        var target = new SceneRecorder(width,height);
        for (int i = list.GetArrayLength()-1; i >= 0; i--)
        {
            var layer = list[i];
            if (Hidden(layer) || frame < Read(layer,"ip",-1e9) || frame >= Read(layer,"op",1e9)) continue;
            var masks = Get(layer,"masksProperties");
            var ks = Get(layer,"ks");
            bool isolate = NonEmpty(masks) || Value(ks,"o",frame,0,100) < 100;
            var content = isolate ? new SceneRecorder(width,height) : target;
            content.Save();
            double opacity = Transform(content,ks,frame);
            if (opacity > 0)
            {
                switch (Read(layer,"ty"))
                {
                    case 0:
                        var asset = Composition(layer);
                        int w = (int)Read(asset,"w",Read(layer,"w",width)), h = (int)Read(asset,"h",Read(layer,"h",height));
                        double local = (frame-Read(layer,"st"))/Read(layer,"sr",1);
                        if (!double.IsFinite(local)) throw new FormatException("Invalid layer time.");
                        content.ClipPath(FormattableString.Invariant($"M0 0H{w}V{h}H0Z"));
                        content.DrawScene(Compose(Require(asset,"layers"),w,h,local,ref budget));
                        break;
                    case 1:
                        string hex = Identifier(layer,"sc");
                        if (hex.Length != 7 || hex[0] != '#') throw new FormatException("Expected RGB solid.");
                        byte Channel(int p) => byte.Parse(hex.AsSpan(p,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
                        content.FillRectangle(0,0,Read(layer,"sw"),Read(layer,"sh"),new Rgba(Channel(1),Channel(3),Channel(5),255));
                        break;
                    case 4: Group(content,Require(layer,"shapes"),frame,1); break;
                    case 5: Text(content,Require(layer,"t"),frame); break;
                }
            }
            content.Restore();
            if (isolate && opacity > 0)
            {
                int count = NonEmpty(masks) ? masks.GetArrayLength() : 0;
                budget -= (long)width*height*(count+1);
                if (budget < 0) throw new InvalidDataException("Animation layer pixel budget exceeded.");
                var pixels = content.Finish().Render().Pixels.ToArray();
                byte[]? coverage = null;
                for (int j = 0; j < count; j++)
                {
                    var mask = masks[j];
                    string mode = Identifier(mask,"mode");
                    if (mode == "n") continue;
                    if (Value(mask,"x",frame) != 0) throw new NotSupportedException("Mask expansion is unsupported.");
                    var recorder = new SceneRecorder(width,height);
                    Transform(recorder,ks,frame);
                    recorder.FillPath(Bezier(Require(mask,"pt"),frame),new Rgba(255,255,255,255));
                    var alpha = recorder.Finish().Render().Pixels;
                    bool invert = Get(mask,"inv").ValueKind == System.Text.Json.JsonValueKind.True;
                    double amount = Math.Clamp(Value(mask,"o",frame,0,100)/100,0,1);
                    if (coverage == null)
                    {
                        coverage = new byte[width*height];
                        if (mode != "a") Array.Fill(coverage,(byte)255);
                    }
                    for (int k = 0; k < coverage.Length; k++)
                    {
                        int a = alpha[4*k+3];
                        int m = (int)Math.Round((invert ? 255-a : a)*amount);
                        int old = coverage[k];
                        coverage[k] = (byte)(mode switch
                        {
                            "s" => (old*(255-m)+127)/255,
                            "i" => (old*m+127)/255,
                            _ => m+(old*(255-m)+127)/255
                        });
                    }
                }
                for (int k = 0; k < pixels.Length; k+=4)
                    pixels[k+3] = (byte)Math.Round(pixels[k+3]*opacity*(coverage?[k/4] ?? 255)/255);
                target.DrawImage(RgbaImage.TakeOwnership(pixels,width,height));
            }
        }
        return target.Finish();
    }

    private static void Text(SceneRecorder target, J text, double frame)
    {
        var (doc,_,_,_) = Sample(Require(text,"d"),frame,0);
        if (doc.ValueKind == System.Text.Json.JsonValueKind.Array && doc.GetArrayLength() == 1) doc = Require(doc[0],"s");
        string value = Identifier(doc,"t");
        if (value.Length > 8192) throw new InvalidDataException("Text layer is too long.");
        var rgb = Require(doc,"fc");
        var ink = new Rgba(Byte(Component(rgb,0)),Byte(Component(rgb,1)),Byte(Component(rgb,2)),255);
        float size = (float)Read(doc,"s");
        double align = Read(doc,"j") switch { 0 => 0, 1 => 1, 2 => .5, _ => throw new NotSupportedException("Unsupported justification.") };
        double y = 0;
        foreach (string line in value.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.Length != 0)
            {
                var layout = Paragraph.Layout(line,1048576,new TextStyle(size,ink) { OpenTypeKerning = true });
                target.DrawText(line,-align*layout.Lines[0].Width,y,size,ink);
            }
            y += Read(doc,"lh",size*1.2);
        }
    }

    private static ScenePaint Gradient(J item, double frame, double opacity)
    {
        var g = Require(item,"g");
        int count = Require(g,"p").GetInt32();
        var (from,to,t,_) = Sample(Require(g,"k"),frame,0);
        int n = from.GetArrayLength();
        if (count is < 2 or > 128 || n < count*4 || n > 768 || n%2 != 0 || to.GetArrayLength() != n)
            throw new FormatException("Invalid Lottie gradient.");
        // JsonElement array indexing scans variable-width values. Sample each track once.
        var values = new double[n];
        int cursor = 0;
        foreach (var value in from.EnumerateArray()) values[cursor++] = Number(value)*(1-t);
        cursor = 0;
        if (t != 0)
            foreach (var value in to.EnumerateArray()) values[cursor++] += Number(value)*t;
        double At(int i) => values[i];
        var positions = new SortedSet<double>();
        int alpha = count*4;
        for (int i = 0; i < n; i += i < alpha ? 4 : 2)
        {
            double pos = At(i);
            if (pos is < 0 or > 1 || i != 0 && i != alpha && pos <= At(i-(i < alpha ? 4 : 2)))
                throw new FormatException("Invalid gradient stop.");
            positions.Add(pos);
        }
        // Colour and opacity tracks can have different knot positions.
        double Interpolate(int first, int end, int stride, int channel, double pos)
        {
            if (first == end) return 1;
            int k = first;
            while (k+stride < end && At(k+stride) < pos) k += stride;
            if (pos <= At(k) || k+stride == end) return At(k+channel);
            double f = (pos-At(k))/(At(k+stride)-At(k));
            return At(k+channel)*(1-f)+At(k+stride+channel)*f;
        }
        var stops = new GradientStop[positions.Count];
        int index = 0;
        foreach (double pos in positions)
        {
            byte C(int channel) => Byte(Interpolate(0,alpha,4,channel,pos));
            stops[index++] = new(pos,new Rgba(C(1),C(2),C(3),Byte(opacity*Interpolate(alpha,n,2,1,pos))));
        }
        double x = Value(item,"s",frame), y = Value(item,"s",frame,1);
        double u = Value(item,"e",frame), v = Value(item,"e",frame,1);
        if (x == u && y == v) return stops[^1].Colour;
        return Read(item,"t",1) switch
        {
            1 => ScenePaint.Linear(x,y,u,v,stops),
            2 when Value(item,"h",frame) == 0 => ScenePaint.Radial(x,y,double.Hypot(u-x,v-y),stops),
            _ => throw new NotSupportedException("Expected a linear or centred radial gradient.")
        };
    }
}
