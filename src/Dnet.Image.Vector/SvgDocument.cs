using System.Globalization;
using System.Text;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;
using Dnet.Image.Typography;

namespace Dnet.Image.Vector;

/// <summary>Import and export static SVG or compile it to a reusable drawing scene.</summary>
public sealed partial class SvgDocument
{
    private Node root = new("svg");
    private readonly Dictionary<string, Node> ids = [];
    private readonly Dictionary<string, FontFace> fonts = new(StringComparer.OrdinalIgnoreCase);
    private ImageScene? cached;
    private RgbaImage? original;

    /// <summary>Default output width in pixels.</summary>
    public int Width { get; }
    /// <summary>Default output height in pixels.</summary>
    public int Height { get; }

    /// <summary>Create an empty document with a transparent background.</summary>
    public SvgDocument(int width, int height)
    {
        SceneRecorder.CheckSize(width, height);
        Width = width;
        Height = height;
        root.A["width"] = N(width);
        root.A["height"] = N(height);
        root.A["viewBox"] = $"0 0 {N(width)} {N(height)}";
    }

    /// <summary>Register a local TrueType face by CSS family name for subsequent text rendering.</summary>
    public void RegisterFont(string family, FontFace font)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(family);
        ArgumentNullException.ThrowIfNull(font);
        fonts[family] = font;
        cached = null;
    }

    /// <summary>Snapshot an image as a PNG background.</summary>
    public static SvgDocument FromImage(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var doc = new SvgDocument(image.Width, image.Height);
        doc.original = new RgbaImage(image.Pixels, image.Width, image.Height);
        doc.root.Children.Add(ImageNode(doc.original));
        return doc;
    }

    private static Node ImageNode(RgbaImage image) => new("image")
    {
        A = { ["width"] = N(image.Width), ["height"] = N(image.Height),
            ["href"] = Png + Convert.ToBase64String(image.GetBytes()) }
    };

    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Matrix(SceneTransform m) =>
        $"matrix({N(m.A)} {N(m.B)} {N(m.C)} {N(m.D)} {N(m.E)} {N(m.F)})";

    private static void ColourAttribute(Node node, string key, Rgba? c)
    {
        if (c is not Rgba value) { node.A[key] = "none"; return; }
        node.A[key] = $"#{value.Red:x2}{value.Green:x2}{value.Blue:x2}";
        if (value.Alpha != 255) node.A[key == "stop-color" ? "stop-opacity" : key + "-opacity"] = N(value.Alpha / 255d);
    }

    /// <summary>Add SVG path data in viewBox coordinates. Pass null for no fill or no stroke.</summary>
    public void AddPath(string data, Rgba? fill, Rgba? stroke = null, double strokeWidth = 1, FillRule rule = FillRule.NonZero)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data);
        if (!double.IsFinite(strokeWidth) || strokeWidth < 0) throw new ArgumentOutOfRangeException(nameof(strokeWidth));
        if (rule is not (FillRule.NonZero or FillRule.EvenOdd)) throw new ArgumentOutOfRangeException(nameof(rule));
        if (root.Children.Count >= 9999 || data.Length > 262144) throw new InvalidDataException("SVG path limit exceeded.");
        DrawingPath.ParseSvg(data);
        var path = PathNode(data, strokeWidth, rule);
        ColourAttribute(path, "fill", fill);
        ColourAttribute(path, "stroke", stroke);
        root.Children.Add(path);
        cached = null;
    }

    private static Node PathNode(string data, double stroke, FillRule rule) => new("path")
    {
        A = { ["d"] = data, ["fill"] = "none", ["stroke-width"] = N(stroke),
            ["stroke-linecap"] = "round", ["stroke-linejoin"] = "round",
            ["fill-rule"] = rule == FillRule.NonZero ? "nonzero" : "evenodd" }
    };

    /// <summary>Export recorded geometry, clips, gradients and embedded images as SVG primitives.</summary>
    public static SvgDocument FromScene(ImageScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var doc = new SvgDocument(scene.Width, scene.Height);
        var defs = new Node("defs");
        doc.root.Children.Add(defs);
        string Define(Node node)
        {
            string id = "s" + defs.Children.Count;
            node.A["id"] = id;
            doc.ids.Add(id, node);
            defs.Children.Add(node);
            return "url(#" + id + ")";
        }
        foreach (var cmd in scene.Commands)
        {
            var parent = doc.root;
            foreach (var clip in cmd.Clips)
            {
                var shape = new Node("path") { A = { ["d"] = clip.Data, ["transform"] = Matrix(clip.Matrix),
                    ["clip-rule"] = clip.Rule == FillRule.NonZero ? "nonzero" : "evenodd" } };
                var group = new Node("g");
                group.A["clip-path"] = Define(new Node("clipPath") { Children = { shape } });
                parent.Children.Add(group);
                parent = group;
            }
            var g = cmd.Geometry;
            if (cmd.Label is { } label)
            {
                var text = new Node("text") { Text = label.Text };
                text.A["font-family"] = label.Family;
                if (label.Layout.Lines[0].Direction == TextDirection.RightToLeft)
                {
                    text.A["direction"] = "rtl";
                    text.A["text-anchor"] = "end";
                }
                text.A["font-size"] = N(label.Style.FontSize);
                text.A["y"] = N(label.Layout.Lines[0].Baseline);
                text.A["transform"] = Matrix(g.Matrix);
                ColourAttribute(text, "fill", label.Style.Colour);
                parent.Children.Add(text);
                doc.fonts[label.Family] = label.Style.Font;
                continue;
            }
            var node = cmd.Raster != null ? ImageNode(cmd.Raster) : PathNode(g.Data, cmd.Stroke, g.Rule);
            node.A["transform"] = Matrix(g.Matrix);
            parent.Children.Add(node);
            if (cmd.Paint is not ScenePaint paint) continue;
            string key = cmd.Stroke > 0 ? "stroke" : "fill";
            if (paint.Type == ScenePaint.Kind.Solid) ColourAttribute(node, key, paint.Stops[0].Colour);
            else
            {
                var grad = paint.Type == ScenePaint.Kind.Linear
                    ? new Node("linearGradient") { A = { ["x1"] = N(paint.X), ["y1"] = N(paint.Y),
                        ["x2"] = N(paint.U), ["y2"] = N(paint.V) } }
                    : new Node("radialGradient") { A = { ["cx"] = N(paint.X), ["cy"] = N(paint.Y), ["r"] = N(paint.U) } };
                grad.A["gradientUnits"] = "userSpaceOnUse";
                grad.A["gradientTransform"] = Matrix(paint.Matrix);
                foreach (var stop in paint.Stops)
                {
                    var item = new Node("stop") { A = { ["offset"] = N(stop.Offset) } };
                    ColourAttribute(item, "stop-color", stop.Colour);
                    grad.Children.Add(item);
                }
                node.A[key] = Define(grad);
            }
        }
        doc.cached = scene;
        return doc;
    }

    /// <summary>Compile to an immutable scene at the document size. Isolated effects become raster layers.</summary>
    public ImageScene ToScene() => cached ??= new Compiler(this, Width, Height).BuildScene();

    /// <summary>Rasterize at the document's default size.</summary>
    public RgbaImage Render() => Render(Width, Height);

    /// <summary>Rasterize at a new resolution, centring the viewBox and preserving its aspect ratio.</summary>
    public RgbaImage Render(int width, int height)
    {
        SceneRecorder.CheckSize(width, height);
        if (width != Width || height != Height) return new Compiler(this, width, height).BuildScene().Render();
        var scene = ToScene();
        if (original == null || scene.Count == 0) return scene.Render();
        var canvas = new DrawingCanvas(original);
        new ImageScene(width, height, scene.Commands[1..]).Replay(canvas);
        return canvas.Snapshot();
    }

    /// <summary>Serialize a standalone SVG with resolved CSS and local definitions.</summary>
    public string ToSvg()
    {
        static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        var svg = new StringBuilder();
        void Write(Node n)
        {
            svg.Append('<').Append(n.Name);
            if (n == root) svg.Append(" xmlns=\"http://www.w3.org/2000/svg\"");
            foreach (var kv in n.A) svg.Append(' ').Append(kv.Key).Append("=\"").Append(Escape(kv.Value)).Append('"');
            if (n.Children.Count == 0 && n.Text.Length == 0) { svg.Append("/>"); return; }
            svg.Append('>').Append(Escape(n.Text));
            foreach (var child in n.Children) { Write(child); svg.Append(Escape(child.Tail)); }
            svg.Append("</").Append(n.Name).Append('>');
        }
        Write(root);
        return svg.ToString();
    }
}
