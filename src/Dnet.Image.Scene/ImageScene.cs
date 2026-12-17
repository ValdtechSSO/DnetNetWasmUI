using System.Globalization;
using Dnet.Image.Drawing;
using Dnet.Image.Typography;

namespace Dnet.Image.Scene;

internal sealed record Geometry(string Data, DrawingPath Path, SceneTransform Matrix, FillRule Rule)
{
    internal IEnumerable<List<DrawingPoint>> Contours => Path.Contours;
}

internal sealed record SceneLabel(string Text, string Family, TextStyle Style, TextLayout Layout);
internal sealed record Command(Geometry Geometry, ScenePaint? Paint, double Stroke, RgbaImage? Raster, Geometry[] Clips,
    SceneLabel? Label = null)
{
    internal RgbaImage? Image => Raster ?? Label?.Layout.Render();
}

/// <summary>Immutable drawing snapshot. Replay it repeatedly without retaining the recorder or a destination.</summary>
public sealed partial class ImageScene
{
    internal readonly Command[] Commands;
    internal ImageScene(int width, int height, Command[] commands) => (Width, Height, Commands) = (width, height, commands);

    /// <summary>Logical width.</summary>
    public int Width { get; }
    /// <summary>Logical height.</summary>
    public int Height { get; }
    /// <summary>Number of drawing operations, excluding state changes.</summary>
    public int Count => Commands.Length;

    /// <summary>Replay on top of a canvas, preserving its original transformation and clip.</summary>
    public void Replay(DrawingCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        foreach (var cmd in Commands)
        {
            canvas.Save();
            try
            {
                var current = SceneTransform.Identity;
                foreach (var clip in cmd.Clips)
                {
                    current.Inverse().Append(clip.Matrix).Apply(canvas);
                    current = clip.Matrix;
                    canvas.ClipPath(clip.Path, clip.Rule);
                }
                var g = cmd.Geometry;
                current.Inverse().Append(g.Matrix).Apply(canvas);
                if (cmd.Image is { } image) canvas.FillPath(g.Path, DrawingBrush.SceneImage(image));
                else if (cmd.Stroke > 0) canvas.DrawPath(g.Path, cmd.Stroke, cmd.Paint!.Brush);
                else canvas.FillPath(g.Path, cmd.Paint!.Brush, g.Rule);
            }
            finally { canvas.Restore(); }
        }
    }

    /// <summary>Rasterize into an independent transparent RGBA8 surface at the recorded size.</summary>
    public RgbaImage Render() => Render(Width, Height);

    /// <summary>Rasterize into a new viewport with centred aspect fit.</summary>
    public RgbaImage Render(int width, int height) =>
        RgbaImage.TakeOwnership(RenderPixels(width, height), width, height);

    // The canvas exists only for this render, so its pixel array is the result: no snapshot is copied.
    internal byte[] RenderPixels() => RenderPixels(Width, Height);

    internal byte[] RenderPixels(int width, int height)
    {
        SceneRecorder.CheckSize(width, height);
        var canvas = new DrawingCanvas(width, height);
        double scale = Math.Min((double)width / Width, (double)height / Height);
        canvas.Translate((width - Width * scale) / 2, (height - Height * scale) / 2);
        canvas.Scale(scale, scale);
        Replay(canvas);
        return canvas.ReleasePixels();
    }
}

/// <summary>Record paths, images, nested scenes and graphics state. Finish produces an independent snapshot.</summary>
public sealed class SceneRecorder
{
    private readonly List<Command> commands = [];
    private long points;
    private readonly Stack<(SceneTransform, Geometry[])> stack = new();
    private SceneTransform matrix = SceneTransform.Identity;
    private Geometry[] clips = [];

    /// <summary>Logical width.</summary>
    public int Width { get; }
    /// <summary>Logical height.</summary>
    public int Height { get; }

    /// <summary>Start a recording at the specified logical size.</summary>
    public SceneRecorder(int width, int height)
    {
        CheckSize(width, height);
        (Width, Height) = (width, height);
    }

    internal static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 16777216)
            throw new ArgumentOutOfRangeException(nameof(width), "Expected a positive viewport of at most 16 megapixels.");
    }

    /// <summary>Push the current affine map and clipping paths.</summary>
    public void Save() => stack.Push((matrix, clips));

    /// <summary>Pop the most recently saved state.</summary>
    public void Restore() => (matrix, clips) = stack.Pop();

    /// <summary>Postmultiply the current transformation.</summary>
    public void Transform(SceneTransform transform)
    {
        var next = matrix.Append(transform);
        next.Inverse();
        matrix = next;
    }

    internal void SetMatrix(SceneTransform transform)
    {
        transform.Inverse();
        matrix = transform;
    }

    /// <summary>Translate in user units.</summary>
    public void Translate(double x, double y) => Transform(new(1, 0, 0, 1, x, y));

    /// <summary>Scale both axes by nonzero factors.</summary>
    public void Scale(double x, double y) => Transform(new(x, 0, 0, y, 0, 0));

    /// <summary>Rotate clockwise in degrees around the current origin.</summary>
    public void Rotate(double degrees)
    {
        double angle = degrees % 360 * (Math.PI / 180), c = Math.Cos(angle), s = Math.Sin(angle);
        Transform(new(c, s, -s, c, 0, 0));
    }

    private Geometry Parse(string data, FillRule rule)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(data);
        if (data.Length > 262144) throw new ArgumentException("Path exceeds the character limit.", nameof(data));
        if (rule is not (FillRule.EvenOdd or FillRule.NonZero)) throw new ArgumentOutOfRangeException(nameof(rule));
        var path = DrawingPath.ParseSvg(data);
        long total = points;
        foreach (var contour in path.Contours) total += contour.Count;
        if (total > 2097152) throw new InvalidDataException("Scene geometry exceeds the point limit.");
        points = total;
        return new(data, path, matrix, rule);
    }

    /// <summary>Intersect with an SVG path under the current transformation.</summary>
    public void ClipPath(string data, FillRule rule = FillRule.NonZero)
    {
        if (clips.Length >= 32) throw new InvalidOperationException("At most 32 nested clips.");
        clips = [.. clips, Parse(data, rule)];
    }

    /// <summary>Fill an SVG path with a solid colour or gradient.</summary>
    public void FillPath(string data, ScenePaint paint, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(paint);
        commands.Add(new(Parse(data, rule), paint, 0, null, clips));
    }

    /// <summary>Stroke an SVG path with round joins and caps.</summary>
    public void DrawPath(string data, double width, ScenePaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (!double.IsFinite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        commands.Add(new(Parse(data, FillRule.NonZero), paint, width, null, clips));
    }

    private static string Rectangle(double x, double y, double w, double h)
    {
        if (!(w > 0 && h > 0)) throw new ArgumentOutOfRangeException(nameof(w));
        return string.Create(CultureInfo.InvariantCulture, $"M{x} {y}h{w}v{h}h{-w}Z");
    }

    /// <summary>Fill a rectangle.</summary>
    public void FillRectangle(double x, double y, double width, double height, ScenePaint paint) =>
        FillPath(Rectangle(x, y, width, height), paint);

    /// <summary>Fill an ellipse with positive radii.</summary>
    public void FillEllipse(double x, double y, double rx, double ry, ScenePaint paint)
    {
        if (!(rx > 0 && ry > 0)) throw new ArgumentOutOfRangeException(nameof(rx));
        FillPath(string.Create(CultureInfo.InvariantCulture,
            $"M{x-rx} {y}A{rx} {ry} 0 1 0 {x+rx} {y}A{rx} {ry} 0 1 0 {x-rx} {y}Z"), paint);
    }

    /// <summary>Record a single line of selectable text at a baseline in user units. The family name is used in SVG export.</summary>
    public void DrawText(string text, double x, double baseline, float fontSize, Rgba colour,
        FontFace? font = null, string family = "Roboto", TextDirection direction = TextDirection.Auto)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(family);
        if (text.Length == 0) return;
        if (text.Length > 8192 || text.AsSpan().IndexOfAny('\r', '\n', '\t') >= 0)
            throw new ArgumentException("Expected a single line of up to 8192 characters.", nameof(text));
        var style = new TextStyle(fontSize, colour) { Font = font ?? FontFace.Default, OpenTypeKerning = true };
        var options = new ParagraphOptions { Direction = direction, Wrap = TextWrap.None, MaxLines = 1 };
        var measured = Paragraph.Layout(text, 1048576, style, options);
        int width = checked((int)Math.Ceiling(measured.Lines[0].Width + fontSize));
        CheckSize(width, measured.Height);
        var layout = Paragraph.Layout(text, width, style, options);
        Save();
        try
        {
            Translate(x, baseline - layout.Lines[0].Baseline);
            commands.Add(new(Parse(Rectangle(0, 0, width, layout.Height), FillRule.NonZero), null, 0, null, clips,
                new SceneLabel(text, family, style, layout)));
        }
        finally { Restore(); }
    }

    /// <summary>Record an independent copy of a raster image.</summary>
    public void DrawImage(RgbaImage image, double x = 0, double y = 0)
    {
        ArgumentNullException.ThrowIfNull(image);
        DrawOwnedImage(new RgbaImage(image.Pixels, image.Width, image.Height), x, y);
    }

    // Records the image itself. Only for an image that nothing else can reach or change afterwards.
    internal void DrawOwnedImage(RgbaImage image, double x = 0, double y = 0)
    {
        Save();
        try
        {
            Translate(x, y);
            commands.Add(new(Parse(Rectangle(0, 0, image.Width, image.Height), FillRule.NonZero), null, 0, image, clips));
        }
        finally { Restore(); }
    }

    /// <summary>Embed a scene under the current transform and clip, reusing its immutable geometry.</summary>
    public void DrawScene(ImageScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Geometry Map(Geometry g)
        {
            var combined = matrix.Append(g.Matrix);
            combined.Inverse();
            return g with { Matrix = combined };
        }
        foreach (var cmd in scene.Commands)
        {
            if (clips.Length + cmd.Clips.Length > 32) throw new InvalidOperationException("At most 32 nested clips.");
            commands.Add(cmd with { Geometry = Map(cmd.Geometry), Clips = [.. clips, .. cmd.Clips.Select(Map)] });
        }
    }

    /// <summary>Freeze all commands recorded so far. The recorder can continue recording.</summary>
    public ImageScene Finish() => new(Width, Height, commands.ToArray());
}
