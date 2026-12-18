using Dnet.Image;
using Dnet.Image.Animation;
using Dnet.Image.Typography;
using Dnet.Image.Scene;
using Dnet.Image.Drawing;
using Dnet.Image.Vector;

namespace Dnet.NetWasm.UnitTests;

public class ImageNextTests
{
    [Fact]
    public void Variable_colour_glyphs_render_the_requested_axis_and_palette_at_both_depths()
    {
        var bytes = GraphicsFontFixture.Create(File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),
            "src/Dnet.Image/Roboto-Regular.ttf")));
        var original = FontFace.Load(bytes);
        Assert.Equal(2, original.PaletteCount);
        Assert.Equal(new FontAxis("wght",100,400,900), original.Axes[0]);
        Assert.True(original.Supports(0x1F600));
        var heavier = FontFace.Load(bytes, new Dictionary<string,float>{{"wght",900}});
        var green = FontFace.Load(bytes, new Dictionary<string,float>{{"wght",900}},1);
        TextLayout Render(FontFace face) => Paragraph.Layout("😀",96,new TextStyle(72,new Rgba(0,0,255,255)){Font=face});
        var red = Render(heavier).Render().Pixels.ToArray();
        Assert.NotEqual(Render(original).Render().Pixels.ToArray(),red);
        Assert.Contains((byte)255, red.Where((_,i) => i%4 == 0));
        Assert.DoesNotContain(red.Where((_,i) => i%4 == 2), x => x != 0);
        Assert.Contains(ushort.MaxValue,Render(green).Render16().Where((_,i) => i%4 == 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => FontFace.Load(bytes,new Dictionary<string,float>{{"wght",901}}));
        Assert.Throws<ArgumentOutOfRangeException>(() => FontFace.Load(bytes,new Dictionary<string,float>(),2));
    }

    [Fact]
    public void Animation_tracks_hold_interpolate_loop_and_keep_layer_order()
    {
        var scene = new SceneRecorder(4,4);
        scene.FillRectangle(0,0,4,4,new Rgba(255,0,0,255));
        var track = new SceneTimeline(40,8);
        track.Add(scene.Finish(),new(0,0,1),new(10,20,1,Easing: new Easing(Hold:true, X1:0,Y1:0,X2:1,Y2:1)),new(20,30,1));
        Assert.Equal(255,track.Frame(5).Render().Pixels[4*(40+10)]);
        Assert.Equal(255,track.Frame(15).Render().Pixels[4*(40+20)]);
        Assert.Equal(.5, new Easing(.42,0,.58,1).Evaluate(.5),6);
        Assert.Throws<ArgumentException>(() => track.Add(scene.Finish(),new(1,1,1),new(1,0,0)));

        var animation = LottieAnimation.Parse("""
            {"fr":10,"ip":0,"op":20,"w":40,"h":10,"layers":[
              {"ty":4,"ks":{"p":{"k":[{"t":0,"s":[5,5]},{"t":10,"s":[25,5]}]}},
               "shapes":[{"ty":"gr","it":[{"ty":"el","s":{"k":[8,8]}},{"ty":"fl","c":{"k":[1,0,0,1]}}]}]},
              {"ty":1,"sc":"#0000ff","sw":40,"sh":10}]}
            """);
        var middle = animation.AtTime(.5).Render();
        Assert.Equal(255, middle.Pixels[4*(40*5+15)]);
        Assert.Equal(255, middle.Pixels[2]);
        Assert.Equal(middle.Pixels.ToArray(),animation.AtTime(2.5).Render().Pixels.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => animation.Frame(20));
        Assert.Throws<NotSupportedException>(() => LottieAnimation.Parse(
            """{"w":8,"h":8,"fr":30,"op":5,"layers":[{"ty":2,"refId":"outside"}]}"""));
    }

    [Theory]
    [InlineData(PathOperation.Intersection, false, true, false)]
    [InlineData(PathOperation.Union, true, true, true)]
    [InlineData(PathOperation.Difference, true, false, false)]
    [InlineData(PathOperation.Xor, true, false, true)]
    public void Curved_intersections_return_closed_boundaries(PathOperation op, bool left, bool middle, bool right)
    {
        var path = PathBoolean.CombineContours("M0 10Q10 -10 20 10L20 20H0Z", "M10 0H30V16H10Z", op);
        Assert.Contains("C", path);
        var image = SvgDocument.Parse($"<svg width='32' height='22'><path d='{path}'/></svg>").Render();
        bool Ink(int x) => image.Pixels[4 * (11 * 32 + x) + 3] == 255;
        Assert.Equal((left, middle, right), (Ink(4), Ink(13), Ink(22)));
    }

    [Fact]
    public void A_parsed_composition_keeps_the_reading_rules_of_its_json()
    {
        static string Solid(string head, string layer = "\"sc\":\"#ff0000\"") =>
            "{\"fr\":30,\"ip\":0,\"op\":10," + head + ",\"layers\":[{\"ty\":1," + layer + ",\"sw\":8,\"sh\":8}]}";
        static string Ellipse(string size, string colour = "[1,0,0,1]") =>
            "{\"fr\":30,\"ip\":0,\"op\":10,\"w\":16,\"h\":16,\"layers\":[{\"ty\":4,\"ks\":{\"p\":{\"k\":[8,8]}},\"shapes\":[" +
            "{\"ty\":\"el\",\"s\":{\"k\":" + size + "}},{\"ty\":\"fl\",\"c\":{\"k\":" + colour + "}}]}]}";
        // The last of two members with one name wins, also when the name is written with an escape.
        Assert.Equal(16, LottieAnimation.Parse(Solid("\"w\":8,\"w\":16,\"h\":8")).Width);
        Assert.Equal(24, LottieAnimation.Parse(Solid("\"w\":8,\"\\u0077\":24,\"h\":8")).Width);
        var green = LottieAnimation.Parse(Solid("\"w\":8,\"h\":8", "\"sc\":\"#ff0000\",\"sc\":\"#00ff00\"")).Frame(0).Render();
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, green.Pixels[..4].ToArray());
        // A size must be spelled as an integer, while animated values accept any spelling of a number.
        Assert.Throws<FormatException>(() => LottieAnimation.Parse(Solid("\"w\":8.0,\"h\":8")));
        Assert.Throws<FormatException>(() => LottieAnimation.Parse(Solid("\"w\":8e0,\"h\":8")));
        var plain = LottieAnimation.Parse(Ellipse("[12,6]")).Frame(0).Render().Pixels.ToArray();
        Assert.Contains((byte)255, plain);
        foreach (string size in new[] { "[12.0,6]", "[1.2e1,6.0]", "[12,6,null]", "[12,6,\"z\"]" })
            Assert.Equal(plain, LottieAnimation.Parse(Ellipse(size)).Frame(0).Render().Pixels.ToArray());
        // A value is checked when a frame reads it, not when the composition is parsed.
        foreach (string colour in new[] { "[1,0,\"x\",1]", "[1,null,0,1]", "[1,0,1e999,1]", "[1,0]", "{}" })
            Assert.Throws<FormatException>(() => LottieAnimation.Parse(Ellipse("[12,6]", colour)).Frame(0));
        Assert.Throws<FormatException>(() => LottieAnimation.Parse(Ellipse("[\"a\",6]")).Frame(0));
        // Text that cannot be decoded fails only if it is used.
        Assert.Equal(8, LottieAnimation.Parse(Solid("\"w\":8,\"h\":8,\"nm\":\"\\ud800\"")).Width);
        var broken = LottieAnimation.Parse(Solid("\"w\":8,\"h\":8", "\"sc\":\"\\ud800\""));
        Assert.Throws<InvalidOperationException>(() => broken.Frame(0));
    }

    [Fact]
    public void Spatial_control_points_and_morphs_are_sampled_at_fractional_frames()
    {
        var clip = LottieAnimation.Parse("""
            {"fr":20,"ip":0,"op":10,"w":48,"h":32,"layers":[
             {"ty":4,"ks":{"p":{"k":[{"t":0,"s":[5,4],"to":[0,20],"ti":[0,20]},{"t":9,"s":[35,4]}]}},
              "shapes":[{"ty":"sh","ks":{"k":[
                {"t":0,"s":[{"c":true,"v":[[0,0],[4,0],[0,4]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}]},
                {"t":9,"s":[{"c":true,"v":[[0,0],[16,0],[0,16]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}]}]}},
                {"ty":"fl","c":{"k":[1,0,0]}}]}]}
            """);
        var image = clip.Frame(4.5).Render();
        Assert.Equal(255,image.Pixels[4*(20*48+25)]);
        Assert.Equal(0,image.Pixels[4*(20*48+31)]);
        Assert.Equal(0,image.Pixels[4*(5*48+21)]);
        Assert.Throws<FormatException>(() => LottieAnimation.Parse("{}"));
        Assert.Throws<ArgumentOutOfRangeException>(() => clip.AtTime(double.NaN));
    }

    [Fact]
    public void Curved_cuts_keep_the_hole_and_curved_crossings_close()
    {
        const string circle = "M0 10A10 10 0 1 1 20 10A10 10 0 1 1 0 10Z";
        var cut = PathBoolean.CombineContours(circle, "M7 7H13V13H7Z", PathOperation.Difference);
        var lens = PathBoolean.CombineContours(circle, "M6 10A10 10 0 1 1 26 10A10 10 0 1 1 6 10Z", PathOperation.Intersection);
        var doc = new SvgDocument(28,20);
        doc.AddPath(cut,new Rgba(255,0,0,255));
        Assert.Equal(0,doc.Render().Pixels[(10*28+10)*4+3]);
        Assert.Contains("C",lens);
        doc.AddPath(lens,new Rgba(0,255,0,255));
        var pixels = doc.Render().Pixels;
        Assert.Equal(255,pixels[(10*28+10)*4+1]);
        Assert.Equal(255,pixels[(10*28+3)*4]);
        Assert.Equal(0,pixels[(10*28+23)*4+3]);
    }

    [Fact]
    public void Shared_edges_disappear_and_viewports_can_stretch()
    {
        string path = PathBoolean.CombineContours("M0 0H5V10H0Z","M5 0H10V10H5Z",PathOperation.Union);
        Assert.Equal(1, path.Count(c => c == 'M'));
        var doc = SvgDocument.Parse($"<svg width='20' height='10' viewBox='0 0 10 10' preserveAspectRatio='none'><path d='{path}' fill='red' stroke='blue'/></svg>");
        var image = doc.Render();
        Assert.Equal(255, image.Pixels[4 * 110]);
        Assert.Equal(255, image.Pixels[4 * 102]);
    }
}
