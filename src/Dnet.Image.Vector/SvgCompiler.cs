using Dnet.Image.Drawing;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Affine = Dnet.Image.Scene.SceneTransform;

namespace Dnet.Image.Vector;

public sealed partial class SvgDocument
{
    private sealed record Style(string Fill = "black", string Stroke = "none", double Width = 1,
        double FillAlpha = 1, double StrokeAlpha = 1, string Rule = "nonzero", string Colour = "black",
        string Font = "Roboto", double Size = 16, string Anchor = "start", string Visibility = "visible", string Direction = "ltr")
    {
        internal Style Child(Node n) => new(n.Get("fill", Fill), n.Get("stroke", Stroke), n.Value("stroke-width", Width),
            Alpha(n, "fill-opacity", FillAlpha), Alpha(n, "stroke-opacity", StrokeAlpha), n.Get("fill-rule", Rule),
            n.Get("color", Colour), n.Get("font-family", Font), n.Value("font-size", Size), n.Get("text-anchor", Anchor),
            n.Get("visibility", Visibility), n.Get("direction", Direction));
    }

    private static double Ratio(string value) => value.EndsWith('%') ? Number(value[..^1]) / 100 : Number(value);
    private static double Alpha(Node n, string key, double fallback = 1)
    {
        double value = n.A.TryGetValue(key, out string? s) ? Ratio(s) : fallback;
        return value is >= 0 and <= 1 ? value : throw new FormatException("Invalid opacity.");
    }
    private static Rgba Fade(Rgba c, double opacity) => c with { Alpha = (byte)Math.Round(c.Alpha * opacity) };
    private static FillRule Rule(string s) => s switch
    {
        "evenodd" => FillRule.EvenOdd, "nonzero" => FillRule.NonZero, _ => throw new FormatException("Invalid winding rule.")
    };
    private static Affine Fit(double x, double y, double w, double h, double width, double height)
    {
        double scale = Math.Min(width / w, height / h);
        return new(scale, 0, 0, scale, (width - w * scale) / 2 - x * scale, (height - h * scale) / 2 - y * scale);
    }

    private sealed partial class Compiler(SvgDocument doc, int width, int height)
    {
        private int visits;
        private long layerPixels;
        private long imageBytes;
        private readonly HashSet<Node> active = [];

        internal ImageScene BuildScene()
        {
            var target = new SceneRecorder(width, height);
            var view = ViewBox(doc.root) ?? [0, 0, doc.Width, doc.Height];
            Visit(target, doc.root, new Style(), Fit(view[0], view[1], view[2], view[3], width, height));
            return target.Finish();
        }

        private Node Find(string id) => doc.ids.TryGetValue(id, out var item)
            ? item : throw new NotSupportedException("Unresolved SVG reference " + id);

        private Node Resource(string url, string kind)
        {
            var item = Find(Reference(url));
            if (item.Name != kind) throw new NotSupportedException("Expected " + kind + ".");
            return item;
        }

        private void Visit(SceneRecorder target, Node node, Style inherited, Affine parent, bool referenced = false)
        {
            if (++visits > 20000 || active.Count >= 48 || !active.Add(node))
                throw new InvalidDataException("Cyclic or excessive SVG expansion.");
            try
            {
                if (node.Name is "defs" or "title" or "desc" or "clipPath" or "mask" or "linearGradient" or
                    "radialGradient" or "filter" || node.Name == "symbol" && !referenced || node.Get("display") == "none") return;
                var m = parent.Append(node.Transform);
                var style = inherited.Child(node);
                if (style.Width < 0 || style.Size <= 0) throw new FormatException("Invalid style dimensions.");
                if (node.Get("stroke-linecap", "round") != "round" || node.Get("stroke-linejoin", "round") != "round")
                    throw new NotSupportedException("Only round strokes are supported.");
                var opacity = Alpha(node, "opacity");
                string mask = node.Get("mask", "none"), filter = node.Get("filter", "none"), clip = node.Get("clip-path", "none");
                var clipping = clip == "none" ? null : Resource(clip, "clipPath");
                if (clipping != null && clipping.Get("clipPathUnits", "userSpaceOnUse") != "userSpaceOnUse")
                    throw new NotSupportedException("Expected user-space clip coordinates.");
                bool simpleClip = clipping?.Children.Count == 1 && clipping.Children[0].Name is
                    "path" or "rect" or "ellipse" or "circle" or "polygon" or "polyline";
                bool isolate = mask != "none" || filter != "none" || opacity != 1 || clipping != null && !simpleClip;
                target.Save();
                if (simpleClip)
                {
                    var path = clipping!.Children[0];
                    var map = m.Append(clipping.Transform).Append(path.Transform);
                    target.Transform(map);
                    target.ClipPath(Geometry(path.Name, new(path.A)), Rule(path.Get("clip-rule", "nonzero")));
                    target.Transform(map.Inverse());
                }
                if (isolate)
                {
                    var layer = Layer();
                    Draw(layer, node, style, m);
                    var image = layer.Finish().Render();
                    if (filter != "none") image = Filter(image, Resource(filter, "filter"), m);
                    if (clipping != null && !simpleClip) image = Mask(image, clipping, m, true);
                    if (mask != "none") image = Mask(image, Resource(mask, "mask"), m, false);
                    if (opacity != 1) image = MultiplyAlpha(image, opacity);
                    target.DrawImage(image);
                }
                else Draw(target, node, style, m);
                target.Restore();
            }
            finally { active.Remove(node); }
        }

        private void Draw(SceneRecorder target, Node n, Style style, Affine m)
        {
            if (n.Name is "g" or "svg" or "symbol")
            {
                foreach (var child in n.Children) Visit(target, child, style, m);
                return;
            }
            if (n.Name == "use")
            {
                string href = n.Get("href");
                if (!href.StartsWith('#')) throw new NotSupportedException("Expected a local use reference.");
                var item = Find(href[1..]);
                m = m.Append(Translate(n.Value("x"), n.Value("y")));
                if (item.Name == "symbol" && ViewBox(item) is double[] box)
                    m = m.Append(Fit(box[0], box[1], box[2], box[3], n.Value("width", box[2]), n.Value("height", box[3])));
                Visit(target, item, style, m, true);
                return;
            }
            if (style.Visibility == "hidden") return;
            target.Save();
            target.Transform(m);
            if (n.Name == "text") Text(target, n, style, m);
            else if (n.Name == "image")
            {
                string href = n.Get("href");
                if (!href.StartsWith(Png, StringComparison.Ordinal)) throw new NotSupportedException("Expected embedded PNG.");
                imageBytes += href.Length;
                if (imageBytes > 128 * 1024 * 1024) throw new InvalidDataException("Expanded image payload limit exceeded.");
                var image = ImageDocument.Load(Convert.FromBase64String(href[Png.Length..]),
                    new ImageDecodeLimits { MaxPixels = 16777216, MaxFrames = 1 }, ImageFileFormat.Png)[0].Image;
                double x = n.Value("x"), y = n.Value("y"), w = n.Value("width", image.Width), h = n.Value("height", image.Height);
                if (w <= 0 || h <= 0) throw new FormatException("Invalid image dimensions.");
                Reserve(image.Width, image.Height);
                if (active.Count == 2 && doc.root.Children[0] == n && m == Affine.Identity && width == doc.Width && height == doc.Height
                    && x == 0 && y == 0 && w == image.Width && h == image.Height && w == width && h == height &&
                    !n.A.ContainsKey("clip-path") && !n.A.ContainsKey("mask") && !n.A.ContainsKey("filter") && Alpha(n, "opacity") == 1
                    && !doc.root.A.ContainsKey("clip-path") && !doc.root.A.ContainsKey("mask") && !doc.root.A.ContainsKey("filter")
                    && Alpha(doc.root, "opacity") == 1) doc.original = image;
                target.Translate(x, y);
                target.Transform(Fit(0, 0, image.Width, image.Height, w, h));
                target.DrawImage(image);
            }
            else
            {
                var a = new Dictionary<string, string>(n.A);
                string data = Geometry(n.Name, a);
                if (Paint(style.Fill, style.Colour, style.FillAlpha, data) is { } fill) target.FillPath(data, fill, Rule(style.Rule));
                if (style.Width > 0 && Paint(style.Stroke, style.Colour, style.StrokeAlpha, data) is { } stroke)
                    target.DrawPath(data, style.Width, stroke);
            }
            target.Restore();
        }

        private void Text(SceneRecorder target, Node n, Style style, Affine m)
        {
            if (style.Stroke != "none") throw new NotSupportedException("Text strokes are unsupported.");
            if (n.Text.Length == 0 || Colour(style.Fill == "currentColor" ? style.Colour : style.Fill) is not Rgba colour) return;
            double scale = Math.Clamp(Math.Sqrt(m.A * m.A + m.B * m.B), 0.125, 16);
            float size = (float)(style.Size * scale);
            if (size > 1024 || n.Text.Length > 8192) throw new InvalidDataException("Text exceeds the layout limits.");
            string name = style.Font.Split(',')[0].Trim(' ', '\'', '"');
            var font = doc.fonts.TryGetValue(name, out var face) ? face : FontFace.Default;
            var textStyle = new TextStyle(size, Fade(colour, style.FillAlpha)) { Font = font, OpenTypeKerning = true };
            var direction = style.Direction switch
            {
                "ltr" => TextDirection.LeftToRight,
                "rtl" => TextDirection.RightToLeft,
                "auto" => TextDirection.Auto,
                _ => throw new NotSupportedException("Text direction.")
            };
            var options = new ParagraphOptions { Direction = direction, Wrap = TextWrap.None, MaxLines = 1 };
            string text = string.Join(" ", n.Text.Split([' ', '\n', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries));
            if (text.Length == 0) return;
            var layout = Paragraph.Layout(text, 1048576, textStyle, options);
            var line = layout.Lines[0];
            int w = checked((int)Math.Ceiling(line.Width + size));
            Reserve(w, layout.Height);
            double offset = style.Anchor switch
            {
                "start" => line.Direction == TextDirection.RightToLeft ? line.Width : 0,
                "middle" => line.Width / 2,
                "end" => line.Direction == TextDirection.RightToLeft ? 0 : line.Width,
                _ => throw new NotSupportedException("Text anchor.")
            };
            target.Translate(n.Value("x") + n.Value("dx") - offset / scale, n.Value("y") + n.Value("dy") - line.Baseline / scale);
            target.Scale(1 / scale, 1 / scale);
            target.DrawText(text, 0, line.Baseline, size, textStyle.Colour, font, name, direction);
        }

        private ScenePaint? Paint(string value, string current, double alpha, string data)
        {
            if (!value.StartsWith("url(", StringComparison.Ordinal))
                return Colour(value == "currentColor" ? current : value) is Rgba c ? ScenePaint.Solid(Fade(c, alpha)) : null;
            var g = Find(Reference(value));
            if (g.Name is not ("linearGradient" or "radialGradient")) throw new NotSupportedException("Expected a gradient.");
            var stops = new List<GradientStop>();
            foreach (var stop in g.Children)
            {
                if (stop.Name != "stop" || stops.Count >= 256) throw new InvalidDataException("Invalid gradient stop.");
                var colour = Colour(stop.Get("stop-color", "black")) ?? default;
                stops.Add(new(Ratio(stop.Get("offset", "0")), Fade(colour, alpha * Alpha(stop, "stop-opacity"))));
            }
            if (stops.Count == 1) return ScenePaint.Solid(stops[0].Colour);
            bool boxed = g.Get("gradientUnits", "objectBoundingBox") switch
            {
                "objectBoundingBox" => true, "userSpaceOnUse" => false, _ => throw new NotSupportedException("Gradient units.")
            };
            var map = Affine.Identity;
            if (boxed)
            {
                double x = double.PositiveInfinity, y = x, right = double.NegativeInfinity, bottom = right;
                foreach (var contour in DrawingPath.ParseSvg(data).Contours)
                    foreach (var p in contour)
                    {
                        x = Math.Min(p.X, x); y = Math.Min(p.Y, y);
                        right = Math.Max(p.X, right); bottom = Math.Max(p.Y, bottom);
                    }
                if (right <= x || bottom <= y) return null;
                map = new(right - x, 0, 0, bottom - y, x, y);
            }
            if (g.A.TryGetValue("gradientTransform", out var transform)) map = TransformList(map, transform);
            var box = ViewBox(doc.root);
            double Length(string key, string fallback, double extent)
            {
                string s = g.Get(key, fallback);
                return Ratio(s) * (!boxed && s.EndsWith('%') ? extent : 1);
            }
            double w = box?[2] ?? doc.Width, h = box?[3] ?? doc.Height;
            var paint = g.Name == "linearGradient"
                ? ScenePaint.Linear(Length("x1", "0", w), Length("y1", "0", h),
                    Length("x2", "100%", w), Length("y2", "0", h), stops.ToArray())
                : ScenePaint.Radial(Length("cx", "50%", w), Length("cy", "50%", h),
                    Length("r", "50%", Math.Sqrt((w * w + h * h) / 2)), stops.ToArray());
            return paint.Transform(map);
        }
    }
}
