using Dnet.Image;
using Dnet.Image.Animation;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;
using Dnet.Image.Vector;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageSceneTests
{
    private static readonly Rgba Red = new(255, 0, 0, 255);
    private static readonly Rgba Blue = new(0, 0, 255, 255);
    private static Rgba Pixel(RgbaImage image, int x, int y)
    {
        var p = image.Pixels[(4 * (y * image.Width + x))..];
        return new(p[0], p[1], p[2], p[3]);
    }

    private const string IsolatedSvg = "<svg width='24' height='16'><defs><mask id='m'><rect width='24' height='16' fill='#808080'/></mask>" +
        "<filter id='f'><feDropShadow dx='1' dy='1' stdDeviation='1'/></filter></defs><rect width='24' height='16' fill='red'/>" +
        "<g opacity='.5'><circle cx='8' cy='8' r='6' fill='blue'/></g><g mask='url(#m)' opacity='.9'><rect x='12' width='10' height='10' fill='lime'/></g>" +
        "<g filter='url(#f)'><rect x='3' y='10' width='8' height='4' fill='white'/></g></svg>";
    private const string IsolatedLottie = """
        {"fr":10,"ip":0,"op":20,"w":32,"h":32,"layers":[
          {"ty":4,"ks":{"o":{"k":50},"p":{"k":[16,16]}},
           "masksProperties":[{"mode":"a","o":{"k":100},"pt":{"k":{"c":true,"v":[[-6,-6],[6,-6],[6,6],[-6,6]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}}}],
           "shapes":[{"ty":"gr","it":[{"ty":"el","s":{"k":[20,20]}},{"ty":"fl","c":{"k":[1,0,0,1]}}]}]},
          {"ty":1,"sc":"#0000ff","sw":32,"sh":32}]}
        """;

    [Fact]
    public void A_render_belongs_to_its_caller_and_never_changes_the_scene_or_a_later_render()
    {
        var recorder = new SceneRecorder(16, 16);
        recorder.FillRectangle(0, 0, 16, 16, Blue);
        recorder.DrawImage(new RgbaImage([255, 0, 0, 255], 1, 1), 3, 3);
        var scene = recorder.Finish();
        var svg = SvgDocument.Parse(IsolatedSvg);
        var frame = LottieAnimation.Parse(IsolatedLottie).Frame(3);
        var stack = new SceneLayers(16, 16);
        stack.Add(new SceneLayer(scene) { Opacity = 128 });
        // Isolated SVG groups, Lottie layers and flattened stacks record the rasters they render.
        foreach (var render in new Func<RgbaImage>[] { scene.Render, svg.Render, () => svg.Render(48, 32), svg.ToScene().Render,
            frame.Render, () => stack.Finish().Render() })
        {
            var first = render();
            var expected = first.Pixels.ToArray();
            Assert.Contains(expected, v => v != 0);
            Channels.Invert(first);
            Assert.NotEqual(expected, first.Pixels.ToArray());
            Assert.Equal(expected, render().Pixels.ToArray());
        }
    }

    [Fact]
    public void An_unblurred_drop_shadow_keeps_the_colours_of_its_graphic()
    {
        // A zero deviation makes the shadow from the graphic itself, which is then drawn over it.
        var image = SvgDocument.Parse("<svg width='16' height='16'><defs><filter id='f'>" +
            "<feDropShadow dx='3' dy='3' stdDeviation='0' flood-color='black'/></filter></defs>" +
            "<g filter='url(#f)'><rect x='2' y='2' width='6' height='6' fill='lime'/></g></svg>").Render();
        Assert.Equal(new Rgba(0, 255, 0, 255), Pixel(image, 4, 4));
        Assert.Equal(new Rgba(0, 0, 0, 255), Pixel(image, 9, 9));
        Assert.Equal(default, Pixel(image, 13, 13));
    }

    [Fact]
    public void A_render_allocates_its_surface_once()
    {
        const int surface = 128 * 128 * 4;
        var recorder = new SceneRecorder(128, 128);
        recorder.FillRectangle(0, 0, 128, 128, Red);
        var scene = recorder.Finish();
        scene.Render();
        long before = GC.GetAllocatedBytesForCurrentThread();
        scene.Render();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        // A snapshot of the canvas would be a second surface.
        Assert.InRange(bytes, surface, surface * 3 / 2);

        // One isolated layer with a mask: the frame, the layer and the mask, but no copies of them.
        var animation = LottieAnimation.Parse(IsolatedLottie.Replace("\"w\":32,\"h\":32", "\"w\":128,\"h\":128"));
        animation.Frame(1).Render();
        before = GC.GetAllocatedBytesForCurrentThread();
        animation.Frame(2).Render();
        bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(bytes, 3 * surface, 4 * surface);
    }

    [Fact]
    public void Recording_is_a_snapshot_and_replay_preserves_canvas_state()
    {
        var image = new RgbaImage([255, 0, 0, 255], 1, 1);
        var r = new SceneRecorder(4, 4);
        r.DrawImage(image, 1, 1);
        var original = r.Finish();
        r.FillRectangle(0, 0, 4, 4, Blue);
        Channels.Invert(image);
        Assert.Equal(1, original.Count);
        Assert.Equal(Red, Pixel(original.Render(), 1, 1));
        Assert.Equal(Blue, Pixel(r.Finish().Render(), 1, 1));
        var target = new DrawingCanvas(12, 12);
        target.Translate(3, 5);
        original.Replay(target);
        target.FillRectangle(0, 0, 1, 1, DrawingBrush.Solid(Blue));
        Assert.Equal(Blue, Pixel(target.Snapshot(), 3, 5));
        Assert.Equal(Red, Pixel(target.Snapshot(), 4, 6));
        Assert.Equal(Red, Pixel(original.Render(12, 8), 4, 2));
        Assert.Throws<InvalidOperationException>(r.Restore);
        Assert.Throws<ArgumentException>(() => r.Scale(0, 1));
    }

    [Fact]
    public void Nested_clips_gradient_and_stroke_survive_SVG_interchange()
    {
        var r = new SceneRecorder(20, 12);
        GradientStop[] stops = [new(0, Red), new(1, Blue)];
        r.Save();
        r.ClipPath("M0 0H8V8H0Z");
        r.Translate(1, 2);
        r.FillRectangle(0, 0, 12, 10, ScenePaint.Linear(0, 0, 8, 0, stops));
        r.Restore();
        stops[0] = new(0, Blue);
        r.DrawPath("M1 10H16", 1, Blue);
        var outer = new SceneRecorder(24, 16);
        outer.Translate(3, 1);
        outer.ClipPath("M0 0H20V12H0Z");
        outer.DrawScene(r.Finish());
        var scene = outer.Finish();
        var rendered = scene.Render();
        Assert.True(Pixel(rendered, 4, 4).Red > 200);
        Assert.Equal(0, Pixel(rendered, 11, 4).Alpha);
        string svg = SvgDocument.FromScene(scene).ToSvg();
        Assert.Contains("linearGradient", svg);
        Assert.Contains("clipPath", svg);
        Assert.DoesNotContain("<image", svg);
        Assert.Equal(rendered.Pixels.ToArray(), SvgDocument.Parse(svg).Render().Pixels.ToArray());
    }

    [Fact]
    public void Css_specificity_inheritance_and_forward_symbol_references()
    {
        var svg = SvgDocument.Parse("""
            <svg viewBox="0 0 16 8">
              <use href="#s" width="8" height="8" color="blue"/>
              <use href="#s" x="8" width="8" height="8" color="red"/>
              <defs><symbol id="s" viewBox="0 0 2 2">
                <rect id="a" class="tile" width="2" height="2"/>
                <rect class="tile" width="1" height="1" style="fill: white"/>
              </symbol></defs>
              <style>#a {fill:currentColor} .tile {fill:green} rect {fill:black}</style>
            </svg>
            """);
        var image = svg.Render();
        Assert.Equal(Blue, Pixel(image, 6, 6));
        Assert.Equal(Red, Pixel(image, 14, 6));
        Assert.Equal(new Rgba(255, 255, 255, 255), Pixel(image, 10, 2));
        Assert.Equal(image.Pixels.ToArray(), SvgDocument.Parse(svg.ToSvg()).Render().Pixels.ToArray());
    }

    [Fact]
    public void Group_opacity_applies_once_and_masks_use_luminance_or_alpha()
    {
        var image = SvgDocument.Parse("""
            <svg width="8" height="8">
              <defs>
                <mask id="lum"><rect width="8" height="8" fill="#808080"/></mask>
                <mask id="alpha" mask-type="alpha"><rect width="4" height="8" fill="black"/></mask>
              </defs>
              <g opacity=".5" mask="url(#lum)">
                <rect width="8" height="8" fill="blue"/>
                <rect width="8" height="8" fill="red"/>
              </g>
              <rect width="8" height="8" fill="blue" mask="url(#alpha)"/>
            </svg>
            """).Render();
        Assert.Equal(Blue, Pixel(image, 1, 2));
        Assert.Equal(new Rgba(255, 0, 0, 64), Pixel(image, 6, 3));
    }

    [Fact]
    public void Radial_gradients_follow_the_object_bounds_and_use_transformed_coordinates()
    {
        var doc = SvgDocument.Parse("""
            <svg width="40" height="20">
              <defs><radialGradient id="a"><stop offset="0" stop-color="red"/><stop offset="1" stop-color="blue"/></radialGradient></defs>
              <rect width="40" height="20" rx="3" fill="url(#a)"/>
            </svg>
            """);
        var image = doc.Render();
        Assert.True(Pixel(image, 20, 10).Red > 230);
        Assert.True(Pixel(image, 20, 19).Blue > 230);
        Assert.True(Pixel(image, 39, 10).Blue > 230);
        Assert.Equal(0, Pixel(image, 0, 0).Alpha);
        var wide = DrawingCanvas.Create16(40, 20);
        doc.ToScene().Replay(wide);
        Assert.True(Pixel(wide.Snapshot(), 20, 10).Red > 230);
    }

    [Fact]
    public void Sequential_filters_work_on_isolated_layers()
    {
        var doc = SvgDocument.Parse("""
            <svg width="20" height="20">
              <filter id="f">
                <feGaussianBlur stdDeviation="1"/>
                <feColorMatrix values="0 0 1 0 0  0 1 0 0 0  1 0 0 0 0  0 0 0 1 0"/>
                <feOffset dx="2"/>
              </filter>
              <rect x="4" y="4" width="8" height="8" fill="red" filter="url(#f)"/>
            </svg>
            """);
        var image = doc.Render();
        Assert.Equal(Blue, Pixel(image, 9, 8));
        Assert.InRange(Pixel(image, 5, 8).Alpha, 1, 125);
        Assert.Equal(0, Pixel(image, 2, 8).Alpha);
    }

    [Fact]
    public void Text_uses_local_fonts_and_exports_escaped_text()
    {
        var doc = SvgDocument.Parse("""
            <svg width="120" height="48"><text font-family="sample" font-size="18" x="60" y="24"
              text-anchor="middle" fill="#F00">A &amp; B</text></svg>
            """);
        doc.RegisterFont("sample", Dnet.Image.Typography.FontFace.Default);
        Assert.Contains("A &amp; B", doc.ToSvg());
        var rendered = doc.Render();
        Assert.Contains((byte)255, rendered.Pixels.ToArray());
        Assert.Equal(rendered.Pixels.ToArray(), SvgDocument.Parse(doc.ToSvg()).Render().Pixels.ToArray());
    }

    [Theory]
    [InlineData(PathOperation.Union, 96)]
    [InlineData(PathOperation.Intersection, 32)]
    [InlineData(PathOperation.Difference, 32)]
    [InlineData(PathOperation.Xor, 64)]
    public void Boolean_path_fills_cover_the_expected_area(PathOperation operation, int count)
    {
        var d = PathBoolean.Combine("M0 0H8V8H0Z", "M4 0H12V8H4Z", operation);
        var scene = new SceneRecorder(12, 8);
        scene.FillPath(d, Red);
        var image = scene.Finish().Render();
        Assert.Equal(count, Enumerable.Range(0, 96).Count(i => image.Pixels[i*4+3] != 0));
    }

    [Theory]
    [InlineData("<use id='a' href='#a'/>")]
    [InlineData("<defs><g id='a'><use href='#b'/></g><g id='b'><use href='#a'/></g></defs><use href='#a'/>")]
    [InlineData("<g id='bad'/><g id='bad'/>")]
    public void Cycles_and_duplicate_ids_are_rejected(string children) =>
        Assert.Throws<InvalidDataException>(() => SvgDocument.Parse("<svg>" + children + "</svg>"));

    [Theory]
    [InlineData("<style>.x {fill: url(https://example.org/a)}</style>")]
    [InlineData("<defs><path id='p' onclick='fn()'/></defs>")]
    [InlineData("<style>@import 'external';</style>")]
    [InlineData("<image href='data:image/svg+xml;base64,YQ=='/>")]
    public void Unsafe_content_is_rejected_even_in_unused_definitions(string children) =>
        Assert.Throws<NotSupportedException>(() => SvgDocument.Parse("<svg>" + children + "</svg>"));
}
