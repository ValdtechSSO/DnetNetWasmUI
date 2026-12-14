using System.Globalization;
using System.Text;
using Dnet.Image.Drawing;

namespace Dnet.Image.Vector;

/// <summary>A static SVG scene. Import supported shapes, add paths, export SVG or rasterize onto an RGBA8 surface.</summary>
public sealed partial class SvgDocument
{
    private readonly List<Shape> shapes = [];
    private readonly record struct Style(Rgba? Fill, Rgba? Stroke, double StrokeWidth, FillRule Rule,
        double FillOpacity = 1, double StrokeOpacity = 1);
    private sealed record Shape(string Data, DrawingPath Path, Style Style, Affine Matrix);
    private readonly record struct Affine(double A, double B, double C, double D, double E, double F)
    {
        public static Affine Identity => new(1, 0, 0, 1, 0, 0);
        public Affine Append(Affine m) => new(A*m.A+C*m.B, B*m.A+D*m.B, A*m.C+C*m.D, B*m.C+D*m.D,
            A*m.E+C*m.F+E, B*m.E+D*m.F+F);
    }

    private double left, top, viewWidth, viewHeight;
    private RgbaImage? background;

    /// <summary>Default output width in pixels.</summary>
    public int Width { get; }

    /// <summary>Default output height in pixels.</summary>
    public int Height { get; }

    /// <summary>Create an empty document with a transparent background.</summary>
    public SvgDocument(int width, int height)
    {
        CheckSize(width, height);
        Width = width;
        Height = height;
        viewWidth = width;
        viewHeight = height;
    }

    private static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 16_777_216)
            throw new ArgumentOutOfRangeException(nameof(width), "Expected a positive viewport of at most 16 megapixels.");
    }

    /// <summary>Snapshot an image as a PNG background. Subsequent paths remain vector geometry.</summary>
    public static SvgDocument FromImage(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new(image.Width, image.Height) { background = new RgbaImage(image.Pixels, image.Width, image.Height) };
    }

    /// <summary>Add SVG path data in viewBox coordinates. Pass null for no fill or no stroke.</summary>
    public void AddPath(string data, Rgba? fill, Rgba? stroke = null, double strokeWidth = 1, FillRule rule = FillRule.NonZero) =>
        Append(data, new Style(fill, stroke, strokeWidth, rule), Affine.Identity);

    private void Append(string data, Style style, Affine matrix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data);
        if (data.AsSpan().IndexOfAny('"', '<', '&') >= 0) throw new FormatException("Invalid path data.");
        if (!double.IsFinite(style.StrokeWidth) || style.StrokeWidth < 0)
            throw new ArgumentOutOfRangeException(nameof(style.StrokeWidth));
        if (style.Rule is not (FillRule.NonZero or FillRule.EvenOdd))
            throw new ArgumentOutOfRangeException(nameof(style.Rule));
        if (shapes.Count >= (background == null ? 9999 : 9998) || data.Length > 262144)
            throw new InvalidDataException("SVG path limit exceeded.");
        if (!double.IsFinite(matrix.A * matrix.D - matrix.B * matrix.C) || !double.IsFinite(matrix.E)
            || !double.IsFinite(matrix.F) || matrix.A * matrix.D == matrix.B * matrix.C)
            throw new InvalidDataException("Invalid SVG transform.");
        shapes.Add(new Shape(data, DrawingPath.ParseSvg(data), style, matrix));
    }

    /// <summary>Rasterize at the document's default size.</summary>
    public RgbaImage Render() => Render(Width, Height);

    /// <summary>Rasterize at a new resolution, centring the viewBox and preserving its aspect ratio.</summary>
    public RgbaImage Render(int width, int height)
    {
        CheckSize(width, height);
        // A 1:1 background copy also keeps hidden RGB under fully transparent pixels.
        bool copyBackground = background != null && width == Width && height == Height;
        var canvas = copyBackground ? new DrawingCanvas(background!) : new DrawingCanvas(width, height);
        double scale = Math.Min(width / viewWidth, height / viewHeight);
        canvas.Translate((width - viewWidth * scale) / 2, (height - viewHeight * scale) / 2);
        canvas.Scale(scale, scale);
        canvas.Translate(-left, -top);
        if (background != null && !copyBackground)
            canvas.FillRectangle(0, 0, Width, Height, DrawingBrush.Pattern(background));
        foreach (var shape in shapes)
        {
            canvas.Save();
            var m = shape.Matrix;
            canvas.Transform(m.A, m.B, m.C, m.D, m.E, m.F);
            var style = shape.Style;
            if (style.Fill is Rgba fill)
                canvas.FillPath(shape.Path, WithOpacity(fill, style.FillOpacity), style.Rule);
            if (style.Stroke is Rgba stroke && style.StrokeWidth > 0)
                canvas.DrawPath(shape.Path, style.StrokeWidth, WithOpacity(stroke, style.StrokeOpacity));
            canvas.Restore();
        }
        return canvas.Snapshot();
    }

    private static Rgba WithOpacity(Rgba colour, double opacity) =>
        colour with { Alpha = (byte)Math.Round(colour.Alpha * opacity) };

    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Serialize normalized SVG with independent paths, solid paints and an optional embedded PNG.</summary>
    public string ToSvg()
    {
        var svg = new StringBuilder();
        svg.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Width}\" height=\"{Height}\" " +
            $"viewBox=\"{N(left)} {N(top)} {N(viewWidth)} {N(viewHeight)}\">");
        if (background != null)
            svg.Append($"<image width=\"{Width}\" height=\"{Height}\" href=\"data:image/png;base64,")
                .Append(Convert.ToBase64String(background.GetBytes())).Append("\"/>");
        foreach (var shape in shapes)
        {
            var s = shape.Style;
            var m = shape.Matrix;
            // Only path grammar accepted by DrawingPath.ParseSvg reaches this attribute.
            svg.Append("<path d=\"").Append(shape.Data).Append('"');
            if (m != Affine.Identity)
                svg.Append($" transform=\"matrix({N(m.A)} {N(m.B)} {N(m.C)} {N(m.D)} {N(m.E)} {N(m.F)})\"");
            Paint(svg, "fill", s.Fill, s.FillOpacity);
            if (s.Rule == FillRule.EvenOdd) svg.Append(" fill-rule=\"evenodd\"");
            if (s.Stroke.HasValue)
            {
                Paint(svg, "stroke", s.Stroke, s.StrokeOpacity);
                svg.Append($" stroke-width=\"{N(s.StrokeWidth)}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"");
            }
            svg.Append("/>");
        }
        return svg.Append("</svg>").ToString();
    }

    private static void Paint(StringBuilder svg, string name, Rgba? paint, double opacity)
    {
        if (paint is not Rgba c) { svg.Append($" {name}=\"none\""); return; }
        svg.Append($" {name}=\"#{c.Red:x2}{c.Green:x2}{c.Blue:x2}\"");
        if (c.Alpha != 255 || opacity != 1) svg.Append($" {name}-opacity=\"{N(c.Alpha * opacity / 255)}\"");
    }
}
