using System.Globalization;
using System.Text;
using System.Xml;
using Dnet.Image.Drawing;

namespace Dnet.Image.Vector;

public sealed partial class SvgDocument
{
    /// <summary>Read a bounded static SVG. External references, scripting, DTDs and unsupported elements are rejected.</summary>
    public static SvgDocument Parse(string svg)
    {
        ArgumentNullException.ThrowIfNull(svg);
        if (svg.Length > 128 * 1024 * 1024) throw new InvalidDataException("SVG exceeds the input limit.");
        using var reader = XmlReader.Create(new StringReader(svg), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true, IgnoreComments = true
        });
        var stack = new Stack<(Style Paint, Affine Matrix)>();
        stack.Push((new Style(new Rgba(0, 0, 0, 255), null, 1, FillRule.NonZero), Affine.Identity));
        SvgDocument? doc = null;
        int nodes = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.XmlDeclaration) continue;
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                if (reader.LocalName is "svg" or "g") stack.Pop();
                continue;
            }
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI is not ("" or "http://www.w3.org/2000/svg"))
                throw new NotSupportedException("Expected static SVG elements.");
            if (++nodes > 10000 || reader.Depth > 32 || reader.AttributeCount > 40)
                throw new InvalidDataException("SVG complexity limit exceeded.");
            if (stack.Count != reader.Depth + 1) throw new InvalidDataException("Only groups can contain shapes.");
            string name = reader.LocalName;
            var a = Attributes(reader);
            if (reader.Depth == 0)
            {
                if (name != "svg") throw new InvalidDataException("Expected an SVG root.");
                doc = Viewport(a);
            }
            else if (name == "svg") throw new NotSupportedException("Nested SVG viewports are not supported.");

            var (style, matrix) = stack.Peek();
            a.Remove("id");
            if (name == "image")
            {
                if (matrix != Affine.Identity) throw new NotSupportedException("Transformed backgrounds are unsupported.");
                doc!.ReadBackground(a, reader.Depth);
            }
            else
            {
                if (a.Remove("transform", out var transform)) matrix = TransformList(matrix, transform);
                style = ReadStyle(a, style, name);
                if (name is "g" or "svg")
                {
                    if (!reader.IsEmptyElement) stack.Push((style, matrix));
                }
                else doc!.Append(Geometry(name, a), style, matrix);
            }
            if (a.Count != 0) throw new NotSupportedException("Unsupported SVG attribute on " + name + ".");
        }
        return doc ?? throw new InvalidDataException("Expected an SVG document.");
    }

    private static Dictionary<string, string> Attributes(XmlReader reader)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/") continue;
            if (reader.NamespaceURI.Length != 0) throw new NotSupportedException("Namespaced attribute.");
            if (reader.Name != "href" && reader.Value.Length > 262144)
                throw new InvalidDataException("SVG attribute limit exceeded.");
            attributes.Add(reader.Name, reader.Value.Trim());
        }
        reader.MoveToElement();
        if (attributes.Remove("style", out var css))
        {
            foreach (string declaration in css.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int i = declaration.IndexOf(':');
                if (i < 1) throw new FormatException("Invalid SVG style.");
                string key = declaration[..i].Trim();
                if (key is not ("fill" or "stroke" or "stroke-width" or "fill-opacity" or "stroke-opacity"
                    or "fill-rule" or "stroke-linecap" or "stroke-linejoin" or "opacity"))
                    throw new NotSupportedException("Unsupported SVG style.");
                attributes[key] = declaration[(i + 1)..].Trim();
            }
        }
        return attributes;
    }

    private static SvgDocument Viewport(Dictionary<string, string> a)
    {
        var view = a.Remove("viewBox", out var box) ? Numbers(box) : null;
        if (view != null && (view.Length != 4 || view[2] <= 0 || view[3] <= 0))
            throw new FormatException("Invalid viewBox.");
        double width = Length(a, "width", view?[2] ?? 300), height = Length(a, "height", view?[3] ?? 150);
        if (width <= 0 || height <= 0) throw new FormatException("Invalid SVG size.");
        var doc = new SvgDocument(checked((int)Math.Ceiling(width)), checked((int)Math.Ceiling(height)));
        if (view != null) (doc.left, doc.top, doc.viewWidth, doc.viewHeight) = (view[0], view[1], view[2], view[3]);
        a.Remove("version");
        if (a.Remove("preserveAspectRatio", out string? ratio) && ratio is not ("xMidYMid" or "xMidYMid meet"))
            throw new NotSupportedException("Only xMidYMid meet is supported.");
        return doc;
    }

    private void ReadBackground(Dictionary<string, string> a, int depth)
    {
        const string prefix = "data:image/png;base64,";
        if (depth != 1 || background != null || shapes.Count != 0 || left != 0 || top != 0 ||
            viewWidth != Width || viewHeight != Height || Length(a, "width") != Width || Length(a, "height") != Height ||
            !a.Remove("href", out string? href) || !href.StartsWith(prefix, StringComparison.Ordinal))
            throw new NotSupportedException("Only an embedded PNG background matching the viewport is supported.");
        var decoded = ImageDocument.Load(Convert.FromBase64String(href[prefix.Length..]),
            new ImageDecodeLimits { MaxPixels = Width * Height, MaxFrames = 1 }, ImageFileFormat.Png);
        if (decoded.Width != Width || decoded.Height != Height) throw new InvalidDataException("PNG dimensions differ.");
        background = decoded[0].Image;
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

    private static Style ReadStyle(Dictionary<string, string> a, Style parent, string name)
    {
        var fill = a.Remove("fill", out var f) ? Colour(f) : parent.Fill;
        var stroke = a.Remove("stroke", out var s) ? Colour(s) : parent.Stroke;
        double width = Length(a, "stroke-width", parent.StrokeWidth);
        double fillAlpha = Length(a, "fill-opacity", parent.FillOpacity);
        double strokeAlpha = Length(a, "stroke-opacity", parent.StrokeOpacity);
        double opacity = Length(a, "opacity", 1);
        if (width < 0 || fillAlpha is < 0 or > 1 || strokeAlpha is < 0 or > 1 || opacity is < 0 or > 1)
            throw new FormatException("Invalid SVG paint bounds.");
        if (opacity != 1 && (name is "g" or "svg" || (fill.HasValue && stroke.HasValue)))
            throw new NotSupportedException("Group opacity needs an isolated compositing layer.");
        if (a.Remove("stroke-linecap", out var cap) && cap != "round" ||
            a.Remove("stroke-linejoin", out var join) && join != "round")
            throw new NotSupportedException("Only round strokes are supported.");
        var rule = a.Remove("fill-rule", out var r) ? r switch
        {
            "nonzero" => FillRule.NonZero, "evenodd" => FillRule.EvenOdd, _ => throw new FormatException("Unknown fill rule.")
        } : parent.Rule;
        return new Style(fill, stroke, width, rule, fillAlpha * opacity, strokeAlpha * opacity);
    }

    private static Rgba? Colour(string paint)
    {
        string value = paint.ToLowerInvariant();
        if (!value.StartsWith('#')) return value switch
        {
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
                case "matrix" when v.Length == 6:
                    matrix = matrix.Append(new(v[0], v[1], v[2], v[3], v[4], v[5]));
                    break;
                default: throw new NotSupportedException("Unsupported SVG transform.");
            }
        }
        return matrix;
    }
}
