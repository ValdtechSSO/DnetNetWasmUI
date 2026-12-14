using System.Text;
using Dnet.Image;
using Dnet.Image.Drawing;
using Dnet.Image.Pdf;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Dnet.Image.Vector;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageGraphicsTests
{
    private static readonly Rgba Red = new(255, 0, 0, 255);
    private static readonly Rgba Blue = new(0, 0, 255, 255);

    private static Rgba Pixel(RgbaImage image, int x, int y)
    {
        var p = image.Pixels[(4 * (y * image.Width + x))..];
        return new(p[0], p[1], p[2], p[3]);
    }

    private static ImageScene Square(int side, Rgba colour)
    {
        var r = new SceneRecorder(side, side);
        r.FillRectangle(-1, -1, side + 2, side + 2, colour);
        return r.Finish();
    }

    [Fact]
    public void Incremental_redraw_clears_old_ink_clips_layers_and_matches_complete_replay()
    {
        var stack = new SceneLayers(24, 20);
        stack.Add(new(Square(24, Blue)));
        stack.Add(new(Square(8, Red), -3, 10));
        var original = stack.Render();
        Assert.Equal(Red, Pixel(original, 4, 17));
        Assert.Equal(Blue, Pixel(original, 5, 17));
        Assert.Equal(default, stack.Update());
        stack[1] = stack[1] with { X = 3, Y = 13 };
        Assert.Equal(new SceneRegion(0, 10, 11, 10), stack.Update());
        Assert.Equal(Blue, Pixel(stack.Render(), 1, 12));
        Assert.Equal(Red, Pixel(original, 1, 12));
        Assert.Equal(stack.Finish().Render().Pixels.ToArray(), stack.Pixels.ToArray());
        stack[1] = stack[1] with { Visible = false };
        Assert.Equal(new SceneRegion(3, 13, 8, 7), stack.Update());
        Assert.Equal(Blue, Pixel(stack.Render(), 4, 17));
        stack[1] = stack[1] with { Visible = true };
        stack.Move(1, 0);
        Assert.Equal(Blue, Pixel(stack.Render(), 4, 17));
        stack.RemoveAt(1);
        Assert.Equal(Red, Pixel(stack.Render(), 4, 17));
        Assert.Equal(default, Pixel(stack.Render(), 0, 0));
        stack.Invalidate(new(int.MaxValue, 0, int.MaxValue, 44));
        Assert.Equal(default, stack.Update());
    }

    [Fact]
    public void Archive_roundtrips_geometry_clips_paints_text_rasters_and_transforms()
    {
        var recorder = new SceneRecorder(180, 95);
        recorder.Translate(3, 4);
        recorder.ClipPath("M0 0H175V90H0Z", FillRule.EvenOdd);
        recorder.Rotate(2);
        recorder.FillEllipse(34, 30, 25, 16, ScenePaint.Radial(30, 30, 25,
            new GradientStop(0, Red), new GradientStop(1, Blue)).Transform(new(1, 0, 0, 1, 4, 0)));
        recorder.DrawPath("M0 0L45 80", 2, Blue);
        recorder.DrawImage(new RgbaImage([1, 2, 3, 255], 1, 1), 0, 0);
        var font = FontFace.Load(File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "src/Dnet.Image/Roboto-Regular.ttf")));
        recorder.DrawText("office", 51, 60, 30, Red, font, "Example");
        var scene = recorder.Finish();
        byte[] bytes = scene.Serialize();
        Assert.Throws<InvalidDataException>(() => ImageScene.Deserialize(bytes));
        var copy = ImageScene.Deserialize(bytes, family => family == "Example" ? font : null);
        Assert.Equal(scene.Render().Pixels.ToArray(), copy.Render().Pixels.ToArray());
        Assert.Equal(bytes, copy.Serialize());
        Assert.Throws<InvalidDataException>(() => ImageScene.Deserialize(bytes.AsSpan(0, bytes.Length - 1), _ => font));
        Assert.Throws<InvalidDataException>(() => ImageScene.Deserialize([.. bytes, 42], _ => font));
        bytes[3]++;
        Assert.Throws<InvalidDataException>(() => ImageScene.Deserialize(bytes));
    }

    [Fact]
    public void Compound_specificity_and_source_order_work_with_inline_override()
    {
        var image = SvgDocument.Parse("""
            <svg width="12" height="4">
              <style>
                rect.a.b {fill:blue} .a.b {fill:red} rect#box.a {fill:green}
                #box {fill:red} rect.a.b {fill:#0000ff}
              </style>
              <rect class="b a" width="4" height="4"/>
              <rect id="box" class="a b" x="4" width="4" height="4"/>
              <rect class="a b" x="8" width="4" height="4" style="fill:red"/>
            </svg>
            """).Render();
        Assert.Equal(Blue, Pixel(image, 0, 0));
        Assert.Equal(new Rgba(0, 128, 0, 255), Pixel(image, 5, 0));
        Assert.Equal(Red, Pixel(image, 9, 0));
    }

    [Fact]
    public void Spans_keep_nested_styles_absolute_positions_and_parent_tails()
    {
        var doc = SvgDocument.Parse("""
            <svg width="212" height="60">
              <style>tspan.hot { fill: red }</style>
              <text x="2" y="34" fill="blue" font-size="24">A<tspan class="hot" x="42">B<tspan dx="5">C</tspan>D</tspan>E</text>
            </svg>
            """);
        var scene = doc.ToScene();
        Assert.Equal(5, scene.Count);
        var image = doc.Render();
        Assert.Equal(image.Pixels.ToArray(), SvgDocument.Parse(doc.ToSvg()).Render().Pixels.ToArray());
        string svg = SvgDocument.FromScene(scene).ToSvg();
        Assert.Contains(">D</text>", svg);
        Assert.Contains(">E</text>", svg);
        Assert.Contains(Enumerable.Range(0, 42 * 60), i => Pixel(image, i % 42, i / 42) == Blue);
        Assert.Contains(Enumerable.Range(0, 42 * 60), i => Pixel(image, 42 + i % 42, i / 42) == Red);
    }

    [Fact]
    public void Repeated_vector_pattern_and_binary_mask_stay_vector_in_pdf()
    {
        var doc = SvgDocument.Parse("""
            <svg width="16" height="8">
              <defs>
                <pattern id="p" width="25%" height="50%" patternTransform="translate(1 0)">
                  <rect width="2" height="4" fill="red"/>
                </pattern>
                <mask id="m"><rect width="11" height="8" fill="white"/></mask>
              </defs>
              <rect width="16" height="8" fill="url(#p)" mask="url(#m)"/>
            </svg>
            """);
        var image = doc.Render();
        for (int x = 0; x < 16; x++)
            Assert.Equal(x < 11 && x % 4 is 1 or 2 ? Red : default, Pixel(image, x, 6));
        var pdf = new PdfDocument();
        pdf.AddPage(doc.ToScene());
        Assert.DoesNotContain("/Subtype /Image", Encoding.ASCII.GetString(pdf.Encode()));
        Assert.Equal(image.Pixels.ToArray(), ImageScene.Deserialize(doc.ToScene().Serialize()).Render().Pixels.ToArray());
    }

    [Fact]
    public void Named_filter_results_support_fan_out_alpha_composite_blend_and_merge()
    {
        var image = SvgDocument.Parse("""
            <svg width="12" height="6">
              <filter id="f">
                <feFlood flood-color="blue" result="blue"/>
                <feComposite in="blue" in2="SourceAlpha" operator="in" result="shape"/>
                <feOffset in="shape" dx="4" result="offset"/>
                <feBlend in="SourceGraphic" in2="shape" mode="screen" result="mix"/>
                <feMerge><feMergeNode in="offset"/><feMergeNode in="mix"/></feMerge>
              </filter>
              <rect width="4" height="4" fill="red" filter="url(#f)"/>
            </svg>
            """).Render();
        Assert.Equal(new Rgba(255, 0, 255, 255), Pixel(image, 2, 2));
        Assert.Equal(Blue, Pixel(image, 6, 2));
        Assert.Equal(default, Pixel(image, 10, 2));
    }

    [Theory]
    [InlineData("<filter id='f'><feBlend in='later'/></filter><rect width='1' height='1' filter='url(#f)'/>")]
    [InlineData("<pattern id='p' width='.00001' height='.00001'/><rect width='10' height='10' fill='url(#p)'/>")]
    [InlineData("<pattern id='p' width='1' height='1'><rect width='1' height='1' fill='url(#p)'/></pattern><rect width='10' height='10' fill='url(#p)'/>")]
    public void Unknown_graph_inputs_and_excessive_or_recursive_patterns_fail(string content) =>
        Assert.Throws<InvalidDataException>(() => SvgDocument.Parse("<svg>" + content + "</svg>"));
}
