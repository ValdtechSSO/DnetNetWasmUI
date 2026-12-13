using Dnet.Image;
using Dnet.Image.Drawing;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageDrawingTests
{
    private static readonly Rgba Red = new(255, 0, 0, 255);
    private static readonly Rgba Blue = new(0, 0, 255, 255);

    private static Rgba Pixel(DrawingCanvas canvas, int x, int y)
    {
        var p = canvas.Snapshot().Pixels.Slice(4 * (y * canvas.Width + x), 4);
        return new Rgba(p[0], p[1], p[2], p[3]);
    }

    [Fact]
    public void Shapes_cover_interiors_and_antialias_edges()
    {
        var canvas = new DrawingCanvas(12, 12);
        canvas.FillRoundedRectangle(0, 0, 12, 8, 20, Red);
        Assert.Equal(default, Pixel(canvas, 0, 0));
        Assert.Equal(Red, Pixel(canvas, 4, 0));
        Assert.InRange(Pixel(canvas, 1, 0).Alpha, (byte)1, (byte)254);
        canvas.FillEllipse(6, 8, 4, 2, Blue);
        Assert.Equal(Blue, Pixel(canvas, 3, 8));
        Assert.Equal(default, Pixel(canvas, 6, 10));
        canvas.FillPolygon([new(-1, 10), new(6, 10), new(6, 20)], Red);
        Assert.Equal(Red, Pixel(canvas, 4, 11));
        Assert.Equal(default, Pixel(canvas, 6, 11));
    }

    [Fact]
    public void Winding_distinguishes_holes_and_fill_implicitly_closes()
    {
        var canvas = new DrawingCanvas(6, 6);
        var path = DrawingPath.ParseSvg("M-2-2H8V8H-2 M1,1 5,1 5,5 1,5");
        canvas.FillPath(path, Blue, FillRule.NonZero);
        canvas.FillPath(path, Red, FillRule.EvenOdd);
        Assert.Equal(Blue, Pixel(canvas, 3, 3));
        Assert.Equal(Red, Pixel(canvas, 0, 5));
        canvas.FillPath(DrawingPath.ParseSvg("M0 0h6v6H0z M1 1v4h4V1z"), Red);
        Assert.Equal(Blue, Pixel(canvas, 3, 3));
    }

    [Theory]
    [InlineData("m1 4 q2-4 4 0 t4 0", "M1 4 Q3 0 5 4 Q7 8 9 4")]
    [InlineData("M1 4c1-4 3-4 4 0s3 4 4 0", "M1 4 C2 0 4 0 5 4 C6 8 8 8 9 4")]
    [InlineData("M.1e1,+4 5.0.5l4 4", "M1 4 L5 .5 L9 4.5")]
    [InlineData("M1 4a4,2 30 019 0", "M1 4 A4 2 30 0 1 10 4")]
    [InlineData("M1 4h8V2z m0 1 4 2", "M1 4L9 4 9 2 1 4 M1 5L5 7")]
    [InlineData("M1 4a0 4 0 0 1 8 0", "M1 4L9 4")]
    public void Compact_svg_paths_match_expanded_commands(string compact, string expanded)
    {
        byte[] Stroke(string data)
        {
            var c = new DrawingCanvas(12, 10);
            c.DrawPath(DrawingPath.ParseSvg(data), 1.5, Blue);
            return c.Snapshot().Pixels.ToArray();
        }
        var expected = Stroke(expanded);
        Assert.Contains((byte)255, expected);
        Assert.Equal(expected, Stroke(compact));
    }

    [Theory]
    [InlineData("L0 0")]
    [InlineData("M0,0z1 2")]
    [InlineData("M0 0 L1")]
    [InlineData("M0 0,")]
    [InlineData("M0,,1")]
    [InlineData("M0 1 P2 3")]
    [InlineData("M0 0A2 2 0 2 0 4 0")]
    [InlineData("M1e- 4")]
    [InlineData("M1e999 4")]
    [InlineData("M. .")]
    [InlineData("<svg/>")]
    public void Malformed_svg_is_rejected(string data) =>
        Assert.Throws<FormatException>(() => DrawingPath.ParseSvg(data));

    [Fact]
    public void Arc_sweep_selects_the_correct_semicircle_and_stroke_joins_blend_once()
    {
        var canvas = new DrawingCanvas(10, 10);
        canvas.FillPath(DrawingPath.ParseSvg("M1 5A1 1 0 0 1 9 5Z"), Red);
        Assert.Equal(Red, Pixel(canvas, 5, 2));
        Assert.Equal(default, Pixel(canvas, 5, 7));
        canvas.DrawPath(new DrawingPath().MoveTo(1, 7).LineTo(5, 7).LineTo(5, 9), 3,
            Blue with { Alpha = 128 });
        Assert.Equal(128, Pixel(canvas, 5, 7).Alpha);
        Assert.Equal(128, Pixel(canvas, 0, 7).Alpha);
    }

    [Fact]
    public void Gradients_interpolate_premultiplied_colours_and_copy_stops()
    {
        var canvas = new DrawingCanvas(5, 2);
        GradientStop[] stops = [new(0, Red), new(.5, Blue), new(1, Red with { Alpha = 0 })];
        var brush = DrawingBrush.Linear(.5, 0, 4.5, 0, stops);
        stops[0] = new(0, Blue);
        canvas.FillRectangle(0, 0, 5, 1, brush);
        Assert.Equal(Red, Pixel(canvas, 0, 0));
        Assert.Equal(new Rgba(128, 0, 128, 255), Pixel(canvas, 1, 0));
        Assert.Equal(Blue, Pixel(canvas, 2, 0));
        Assert.Equal(Blue with { Alpha = 128 }, Pixel(canvas, 3, 0));
        Assert.Equal(default, Pixel(canvas, 4, 0));
        canvas.FillRectangle(0, 1, 5, 1, DrawingBrush.Radial(2.5, 1.5, 1, new(0, Blue), new(1, Red)));
        Assert.Equal(Red, Pixel(canvas, 0, 1));
        Assert.Equal(Blue, Pixel(canvas, 2, 1));
    }

    [Fact]
    public void Pattern_wraps_in_user_space_and_owns_its_pixels()
    {
        var image = new RgbaImage([255,0,0,255, 0,0,255,255], 2, 1);
        var pattern = DrawingBrush.Pattern(image, 1);
        Channels.Invert(image);
        var canvas = new DrawingCanvas(6, 2);
        canvas.Scale(2, 2);
        canvas.FillRectangle(0, 0, 3, 1, pattern);
        Assert.Equal(Blue, Pixel(canvas, 1, 0));
        Assert.Equal(Red, Pixel(canvas, 2, 1));
        Assert.Equal(Blue, Pixel(canvas, 5, 1));
    }

    [Fact]
    public void Clip_is_frozen_in_device_space_and_save_restore_preserves_previous_clip()
    {
        var canvas = new DrawingCanvas(4, 1);
        canvas.Translate(1, 0);
        canvas.ClipPath(DrawingPath.ParseSvg("M0 0h2v1H0z"));
        canvas.Save();
        canvas.ResetTransform();
        canvas.ClipMask(new RgbaImage([0,0,0,255, 1,2,3,128, 0,0,0,0, 0,0,0,255], 4, 1));
        canvas.FillRectangle(0, 0, 4, 1, Red);
        Assert.Equal(Red with { Alpha = 128 }, Pixel(canvas, 1, 0));
        Assert.Equal(default, Pixel(canvas, 2, 0));
        canvas.Restore();
        canvas.DrawLine(1, .5, 4, .5, 1, Blue);
        Assert.Equal(Blue, Pixel(canvas, 2, 0));
        Assert.Equal(default, Pixel(canvas, 3, 0));
        canvas.ResetClip();
        canvas.FillCircle(2.5, .5, 1, Red);
        Assert.Equal(Red, Pixel(canvas, 3, 0));
        Assert.Throws<InvalidOperationException>(canvas.Restore);
    }

    [Fact]
    public void Transformed_images_obey_rotation_reflection_and_clips()
    {
        var canvas = new DrawingCanvas(3, 3);
        var image = new RgbaImage([255,0,0,255, 0,0,255,255], 2, 1);
        canvas.Translate(2, 0);
        canvas.Rotate(90);
        canvas.DrawImage(image, 0, 0);
        Assert.Equal(Red, Pixel(canvas, 1, 0));
        Assert.Equal(Blue, Pixel(canvas, 1, 1));
        canvas.ResetTransform();
        canvas.ClipPath(DrawingPath.ParseSvg("M0 2H1V3H0Z"));
        canvas.Transform(-1, 0, 0, 1, 2, 2);
        canvas.DrawImage(image, 0, 0);
        Assert.Equal(Blue, Pixel(canvas, 0, 2));
        Assert.Equal(default, Pixel(canvas, 1, 2));
    }

    [Fact]
    public void Layer_opacity_combines_with_mask_and_self_copy_uses_original_pixels()
    {
        var layer = new DrawingCanvas(2, 1);
        layer.FillRectangle(0, 0, 2, 1, Red);
        var canvas = new DrawingCanvas(3, 1);
        var mask = new RgbaImage([0,0,0,128, 0,0,0,255], 2, 1);
        canvas.DrawLayer(layer, opacity: .5, mask: mask);
        Assert.Equal(Red with { Alpha = 64 }, Pixel(canvas, 0, 0));
        canvas.DrawLayer(canvas, 1);
        Assert.Equal(Red with { Alpha = 128 }, Pixel(canvas, 2, 0));
        Assert.Equal(Red, Pixel(layer, 1, 0));
    }

    [Fact]
    public void Shadow_blurs_only_alpha_and_extends_outside_the_source()
    {
        var canvas = new DrawingCanvas(5, 5);
        var image = new RgbaImage([255,0,0,255], 1, 1);
        canvas.DrawShadow(image, 2, 2, 1, Blue);
        Assert.Equal(default, Pixel(canvas, 0, 2));
        Assert.Equal(Blue with { Alpha = 28 }, Pixel(canvas, 1, 1));
        Assert.Equal(Blue with { Alpha = 28 }, Pixel(canvas, 3, 3));
        canvas.DrawShadow(image, 2, 2, 0, Red);
        Assert.Equal(Red, Pixel(canvas, 2, 2));
    }

    [Fact]
    public void Invalid_parameters_fail_before_drawing()
    {
        var canvas = new DrawingCanvas(2, 2);
        Assert.Throws<ArgumentException>(() => canvas.Scale(0, 1));
        Assert.Throws<ArgumentException>(() => canvas.Rotate(double.NaN));
        Assert.Throws<ArgumentException>(() => DrawingBrush.Linear(1, 1, 1, 1, new(0, Red), new(1, Blue)));
        Assert.Throws<ArgumentException>(() => DrawingBrush.Radial(0, 0, 1, new(.5, Red), new(.5, Blue)));
        Assert.Throws<ArgumentException>(() => canvas.ClipMask(new DrawingCanvas(1, 2).Snapshot()));
        Assert.Throws<ArgumentOutOfRangeException>(() => canvas.DrawLayer(canvas, opacity: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => canvas.DrawPath(new DrawingPath(), 0, Red));
        Assert.Throws<ArgumentOutOfRangeException>(() => canvas.FillRoundedRectangle(0, 0, 1, 1, -1, Red));
        Assert.Throws<InvalidOperationException>(() => new DrawingPath().LineTo(0, 0));
        Assert.All(canvas.Snapshot().Pixels.ToArray(), b => Assert.Equal(0, b));
    }
}
