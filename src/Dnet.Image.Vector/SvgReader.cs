using System.Globalization;
using System.Text;
using System.Xml;
using Affine = Dnet.Image.Scene.SceneTransform;

namespace Dnet.Image.Vector;

public sealed partial class SvgDocument
{
    private sealed class Node(string name)
    {
        internal readonly string Name = name;
        internal readonly Dictionary<string, string> A = new(StringComparer.Ordinal);
        internal readonly List<Node> Children = [];
        internal string Text = "", Tail = "";
        internal string Get(string key, string fallback = "") => A.TryGetValue(key, out string? v) ? v : fallback;
        internal double Value(string key, double fallback = 0) => A.TryGetValue(key, out var s)
            ? Number(s.EndsWith("px", StringComparison.Ordinal) ? s[..^2] : s) : fallback;
        internal Affine Transform => A.TryGetValue("transform", out var t) ? TransformList(Affine.Identity, t) : Affine.Identity;
    }

    private const string Png = "data:image/png;base64,";
    private const string Elements = "svg g path rect circle ellipse line polyline polygon image text tspan defs use symbol pattern " +
        "linearGradient radialGradient stop clipPath mask filter feGaussianBlur feOffset feColorMatrix feDropShadow feBlend feComposite feMerge feMergeNode feFlood style title desc";
    private const string Properties = "fill stroke stroke-width fill-opacity stroke-opacity fill-rule clip-rule " +
        "stroke-dasharray stroke-dashoffset stroke-linecap stroke-linejoin opacity color font-family font-size text-anchor direction stop-color stop-opacity " +
        "clip-path mask filter flood-color flood-opacity display visibility mask-type";
    private const string Attributes = "id class transform x y x1 y1 x2 y2 width height viewBox preserveAspectRatio version " +
        "pathLength d points cx cy r rx ry href offset gradientUnits gradientTransform clipPathUnits maskUnits maskContentUnits " +
        "filterUnits primitiveUnits stdDeviation dx dy type values in in2 result mode operator patternUnits patternContentUnits patternTransform";
    private static readonly HashSet<string> Names = new(Elements.Split(' '));
    private static readonly HashSet<string> Styles = new(Properties.Split(' '));
    private static readonly HashSet<string> Allowed = new((Attributes + " " + Properties).Split(' '));

    private static void CheckValue(string key, string v)
    {
        if (key == "href")
        {
            if (!(v.StartsWith('#') || v.StartsWith(Png, StringComparison.Ordinal)))
                throw new NotSupportedException("External resources are disabled.");
            return;
        }
        if (Styles.Contains(key) && v.Length > 4096) throw new InvalidDataException("SVG style value too long.");
        if (v.Length > 262144) throw new InvalidDataException("SVG attribute limit exceeded.");
        if (Styles.Contains(key) && (v.Contains('\\') || v.Contains("/*", StringComparison.Ordinal)
            || v.Contains("url", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("url(#", StringComparison.Ordinal)))
            throw new NotSupportedException("Only local SVG paint references are supported.");
        if (v.StartsWith("url(#", StringComparison.Ordinal)) Reference(v);
    }

    private static string Reference(string value)
    {
        if (!value.StartsWith("url(#", StringComparison.Ordinal) || !value.EndsWith(')') ||
            value.Length <= 6 || value[5..^1].Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')))
            throw new NotSupportedException("Expected a local SVG reference.");
        return value[5..^1];
    }

    private static Dictionary<string, string> Declarations(string css)
    {
        var result = new Dictionary<string, string>();
        foreach (var item in css.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int i = item.IndexOf(':');
            if (i < 1) throw new FormatException("Invalid CSS declaration.");
            string key = item[..i].Trim(), value = item[(i + 1)..].Trim();
            if (!Styles.Contains(key)) throw new NotSupportedException("Unsupported CSS property " + key);
            CheckValue(key, value);
            result[key] = value;
        }
        return result;
    }

    private sealed record Selector(string Element, string Id, List<string> Classes, int Specificity)
    {
        internal static Selector Parse(string text)
        {
            if (text.Length is 0 or > 256) throw new NotSupportedException("Invalid CSS selector.");
            string element = "", id = "";
            var classes = new List<string>();
            int i = 0;
            if (text[0] == '*') i++;
            while (i < text.Length)
            {
                char prefix = text[i];
                if (prefix is '.' or '#') i++;
                else if (i != 0) throw new NotSupportedException("CSS combinators are unsupported.");
                int start = i;
                while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '-' or '_')) i++;
                if (i == start) throw new NotSupportedException("Invalid CSS selector.");
                string token = text[start..i];
                if (prefix == '.') classes.Add(token);
                else if (prefix != '#') element = token;
                else if (id.Length == 0) id = token;
                else throw new NotSupportedException("Multiple IDs in one selector.");
            }
            return new(element, id, classes, (id.Length > 0 ? 1024 : 0) + classes.Count * 2 + (element.Length > 0 ? 1 : 0));
        }

        internal bool Matches(Node node, HashSet<string> classes)
        {
            if (Element.Length != 0 && node.Name != Element || Id.Length != 0 && node.Get("id") != Id) return false;
            foreach (var name in Classes)
                if (!classes.Contains(name)) return false;
            return true;
        }
    }

    private static void Cascade(List<Node> nodes)
    {
        var rules = new List<(Selector Selector, Dictionary<string, string> Values)>();
        foreach (var node in nodes)
        {
            if (node.Name != "style") continue;
            if (node.Text.Contains('@')) throw new NotSupportedException("CSS at-rules are disabled.");
            foreach (string rule in node.Text.Split('}', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                int i = rule.IndexOf('{');
                if (i < 1) throw new FormatException("Expected a CSS selector.");
                var values = Declarations(rule[(i + 1)..]);
                foreach (string selector in rule[..i].Split(',', StringSplitOptions.TrimEntries))
                {
                    if (rules.Count >= 256) throw new InvalidDataException("Too many CSS rules.");
                    rules.Add((Selector.Parse(selector), values));
                }
            }
        }
        var ordered = rules.OrderBy(rule => rule.Selector.Specificity).ToArray();
        foreach (var node in nodes)
        {
            node.Children.RemoveAll(n => n.Name == "style");
            if (node.Get("class").Length > 4096) throw new InvalidDataException("Class list too long.");
            if (ordered.Length != 0)
            {
                var classes = new HashSet<string>(node.Get("class").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                foreach (var (selector, values) in ordered)
                    if (selector.Matches(node, classes)) foreach (var kv in values) node.A[kv.Key] = kv.Value;
            }
            if (node.A.Remove("style", out var style))
                foreach (var kv in Declarations(style)) node.A[kv.Key] = kv.Value;
        }
    }

    /// <summary>Read bounded, static SVG. DTDs, scripts and external resources are disabled.</summary>
    public static SvgDocument Parse(string svg)
    {
        ArgumentNullException.ThrowIfNull(svg);
        if (svg.Length > 128 * 1024 * 1024) throw new InvalidDataException("SVG exceeds the input limit.");
        using var reader = XmlReader.Create(new StringReader(svg), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = false, IgnoreComments = true
        });
        var nodes = new List<Node>();
        var stack = new Stack<Node>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.XmlDeclaration) continue;
            if (reader.NodeType == XmlNodeType.EndElement) { stack.Pop(); continue; }
            if (reader.NodeType == XmlNodeType.Whitespace && (stack.Count == 0 || stack.Peek().Name is not ("text" or "tspan"))) continue;
            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace && stack.Count > 0 &&
                stack.Peek().Name is "text" or "tspan" or "style" or "title" or "desc")
            {
                if (stack.Peek().Text.Length + reader.Value.Length > 65536) throw new InvalidDataException("Text limit exceeded.");
                var parent = stack.Peek();
                if (parent.Children.Count == 0) parent.Text += reader.Value;
                else
                {
                    var child = parent.Children[^1];
                    if (child.Tail.Length + reader.Value.Length > 65536) throw new InvalidDataException("Text limit exceeded.");
                    child.Tail += reader.Value;
                }
                continue;
            }
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI is not ("" or "http://www.w3.org/2000/svg")
                || !Names.Contains(reader.LocalName)) throw new NotSupportedException("Unsupported SVG element " + reader.Name);
            if (nodes.Count >= 10000 || reader.Depth > 32 || reader.AttributeCount > 40)
                throw new InvalidDataException("SVG complexity limit exceeded.");
            var node = new Node(reader.LocalName);
            if (stack.Count > 0)
            {
                string parent = stack.Peek().Name;
                if (parent is "text" or "tspan" ? node.Name != "tspan" :
                    parent is not ("svg" or "g" or "defs" or "symbol" or "mask" or "clipPath" or "pattern" or
                    "linearGradient" or "radialGradient" or "filter" or "feMerge") || node.Name == "tspan")
                    throw new NotSupportedException("Invalid SVG nesting.");
                stack.Peek().Children.Add(node);
            }
            nodes.Add(node);
            while (reader.MoveToNextAttribute())
            {
                if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/") continue;
                string key = reader.LocalName;
                if (reader.NamespaceURI.Length != 0 && !(key == "href" && reader.NamespaceURI == "http://www.w3.org/1999/xlink")
                    || key != "style" && !Allowed.Contains(key)) throw new NotSupportedException("Unsupported attribute " + reader.Name);
                string v = reader.Value.Trim();
                CheckValue(key, v);
                node.A.Add(key, v);
            }
            reader.MoveToElement();
            if (node.A.ContainsKey("href") && node.Name is not ("image" or "use"))
                throw new NotSupportedException("Only image and use nodes accept href.");
            if (!reader.IsEmptyElement) stack.Push(node);
        }
        if (nodes.Count == 0 || nodes[0].Name != "svg") throw new InvalidDataException("Expected SVG root.");
        Cascade(nodes);
        var root = nodes[0];
        double[]? view = ViewBox(root);
        double width = root.Value("width", view?[2] ?? 300), height = root.Value("height", view?[3] ?? 150);
        if (width <= 0 || height <= 0) throw new FormatException("Invalid SVG size.");
        var doc = new SvgDocument(checked((int)Math.Ceiling(width)), checked((int)Math.Ceiling(height))) { root = root };
        foreach (var node in nodes)
            if (node.A.TryGetValue("id", out var id) && !doc.ids.TryAdd(id, node))
                throw new InvalidDataException("Duplicate SVG id.");
        foreach (var n in nodes)
            foreach (var pair in n.A)
                if (Styles.Contains(pair.Key) && pair.Value.StartsWith("url(#", StringComparison.Ordinal)
                    && !doc.ids.ContainsKey(Reference(pair.Value)))
                    throw new NotSupportedException("Unresolved paint or layer reference.");
        doc.ToScene();
        return doc;
    }

    private static double[]? ViewBox(Node n)
    {
        if (!n.A.TryGetValue("viewBox", out var box)) return null;
        var view = Numbers(box);
        if (view.Length != 4 || view[2] <= 0 || view[3] <= 0) throw new FormatException("Invalid viewBox.");
        return view;
    }

    private static double Number(string s)
    {
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) || !double.IsFinite(n))
            throw new FormatException("Expected a finite SVG number.");
        return n;
    }

    private static double[] Numbers(string text)
    {
        string[] values = text.Split([' ', ',', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        if (values.Length > 65536) throw new InvalidDataException("Too many coordinates.");
        return Array.ConvertAll(values, Number);
    }

    private static double Length(Dictionary<string, string> a, string key, double fallback = 0)
    {
        if (!a.Remove(key, out var s)) return fallback;
        return Number(s.EndsWith("px", StringComparison.Ordinal) ? s[..^2] : s);
    }

    private static Rgba? Colour(string paint)
    {
        string value = paint.ToLowerInvariant();
        if (value.StartsWith("rgb(", StringComparison.Ordinal) && value.EndsWith(')'))
        {
            var c = Numbers(value[4..^1]);
            if (c.Length != 3) throw new FormatException("Expected three RGB components.");
            return new(checked((byte)c[0]), checked((byte)c[1]), checked((byte)c[2]), 255);
        }
        if (!value.StartsWith('#')) return value switch
        {
            "orange" => new(255, 165, 0, 255), "purple" => new(128, 0, 128, 255), "lime" => new(0, 255, 0, 255),
            "gray" or "grey" => new(128, 128, 128, 255), "cyan" or "aqua" => new(0, 255, 255, 255),
            "magenta" or "fuchsia" => new(255, 0, 255, 255), "navy" => new(0, 0, 128, 255),
            "none" => null, "transparent" => new(0, 0, 0, 0), "black" => new(0, 0, 0, 255),
            "white" => new(255, 255, 255, 255), "red" => new(255, 0, 0, 255), "green" => new(0, 128, 0, 255),
            "blue" => new(0, 0, 255, 255), "yellow" => new(255, 255, 0, 255),
            _ => throw new NotSupportedException("Use hexadecimal SVG colours or a supported named colour.")
        };
        if (value.Length is not (4 or 5 or 7 or 9)) throw new FormatException("Invalid hex colour.");
        int size = value.Length <= 5 ? 1 : 2;
        byte Component(int index) => (byte)(byte.Parse(value.AsSpan(1 + index * size, size),
            NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture) * (size == 1 ? 17 : 1));
        return new(Component(0), Component(1), Component(2), value.Length == 1 + size * 4 ? Component(3) : (byte)255);
    }

    private static string Geometry(string name, Dictionary<string, string> a)
    {
        double V(string key) => Length(a, key);
        switch (name)
        {
            case "path" when a.Remove("d", out var data): return data;
            case "rect":
                double x = V("x"), y = V("y"), w = V("width"), h = V("height");
                if (w <= 0 || h <= 0) throw new FormatException("Expected positive rectangle dimensions.");
                double rx0 = Length(a, "rx", -1), ry0 = Length(a, "ry", rx0);
                if (rx0 < 0) rx0 = ry0;
                if (rx0 > 0 && ry0 > 0)
                {
                    rx0 = Math.Min(rx0, w / 2);
                    ry0 = Math.Min(ry0, h / 2);
                    string turn = $"a{N(rx0)} {N(ry0)} 0 0 1 ";
                    return $"M{N(x + rx0)} {N(y)}h{N(w - 2*rx0)}{turn}{N(rx0)} {N(ry0)}" +
                        $"v{N(h - 2*ry0)}{turn}{N(-rx0)} {N(ry0)}h{N(2*rx0 - w)}{turn}{N(-rx0)} {N(-ry0)}" +
                        $"v{N(2*ry0 - h)}{turn}{N(rx0)} {N(-ry0)}Z";
                }
                return $"M{N(x)} {N(y)}h{N(w)}v{N(h)}h{N(-w)}Z";
            case "line": return $"M{N(V("x1"))} {N(V("y1"))}L{N(V("x2"))} {N(V("y2"))}";
            case "ellipse":
            case "circle":
                double cx = V("cx"), cy = V("cy"), rx = V(name == "circle" ? "r" : "rx");
                double ry = name == "circle" ? rx : V("ry");
                if (rx <= 0 || ry <= 0) throw new FormatException("Expected positive radii.");
                string arc = $"A{N(rx)} {N(ry)} 0 1 0 ";
                return $"M{N(cx - rx)} {N(cy)}{arc}{N(cx + rx)} {N(cy)}{arc}{N(cx - rx)} {N(cy)}Z";
            case "polygon":
            case "polyline":
                if (!a.Remove("points", out var points)) throw new FormatException("Expected points.");
                double[] p = Numbers(points);
                if (p.Length < 4 || p.Length % 2 != 0) throw new FormatException("Expected coordinate pairs.");
                var result = new StringBuilder("M");
                foreach (double n in p) result.Append(N(n)).Append(' ');
                return (name == "polygon" ? result.Append('Z') : result).ToString();
            default: throw new NotSupportedException("Unsupported SVG element: " + name);
        }
    }

    private static Affine Translate(double x, double y) => new(1, 0, 0, 1, x, y);

    private static Affine TransformList(Affine matrix, string text)
    {
        if (!text.EndsWith(')')) throw new FormatException("Invalid SVG transform.");
        foreach (var command in text.Split(')', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int i = command.IndexOf('(');
            if (i < 1) throw new FormatException("Invalid SVG transform.");
            string name = command[..i].Trim(' ', ',');
            double[] v = Numbers(command[(i + 1)..]);
            switch (name)
            {
                case "translate" when v.Length is 1 or 2:
                    matrix = matrix.Append(Translate(v[0], v.Length == 2 ? v[1] : 0));
                    break;
                case "scale" when v.Length is 1 or 2:
                    matrix = matrix.Append(new(v[0], 0, 0, v[^1], 0, 0));
                    break;
                case "rotate" when v.Length is 1 or 3:
                    double angle = v[0] * Math.PI / 180, c = Math.Cos(angle), s = Math.Sin(angle);
                    double x = v.Length == 3 ? v[1] : 0, y = v.Length == 3 ? v[2] : 0;
                    matrix = matrix.Append(Translate(x, y)).Append(new(c, s, -s, c, 0, 0)).Append(Translate(-x, -y));
                    break;
                case "skewX" when v.Length == 1:
                    matrix = matrix.Append(new(1, 0, Math.Tan(v[0] * Math.PI / 180), 1, 0, 0));
                    break;
                case "skewY" when v.Length == 1:
                    matrix = matrix.Append(new(1, Math.Tan(v[0] * Math.PI / 180), 0, 1, 0, 0));
                    break;
                case "matrix" when v.Length == 6:
                    matrix = matrix.Append(new(v[0], v[1], v[2], v[3], v[4], v[5]));
                    break;
                default: throw new NotSupportedException("Unsupported SVG transform.");
            }
        }
        return matrix;
    }
}
