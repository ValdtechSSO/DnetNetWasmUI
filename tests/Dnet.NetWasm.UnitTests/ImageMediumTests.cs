using System.Buffers.Binary;
using System.Text;
using Dnet.Image;
using Dnet.Image.Animation;
using Dnet.Image.ColorManagement;
using Dnet.Image.Pdf;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Dnet.Image.Vector;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageMediumTests
{
    private static byte[] Roboto() => File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Image/Roboto-Regular.ttf"));
    private static TextLayout Layout(byte[] font, string text) => Paragraph.Layout(text,320,
        new TextStyle(64,new Rgba(0,0,255,255)) { Font=FontFace.Load(font) });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Compressed_fonts_preserve_layout_and_coverage_and_reject_bad_lengths(bool version2)
    {
        var ttf = Roboto();
        byte[] packed = WebFontFixture.Wrap(ttf,version2);
        var original = Layout(ttf,"Café ffi");
        var decoded = Layout(packed,"Café ffi");
        Assert.Equal(original.GlyphCount,decoded.GlyphCount);
        Assert.Equal(original.Render16(),decoded.Render16());
        Assert.Throws<InvalidDataException>(() => FontFace.Load(packed.AsSpan(0,packed.Length-1)));
        packed[16] = 127;
        Assert.Throws<InvalidDataException>(() => FontFace.Load(packed));
        packed = WebFontFixture.Wrap(ttf,version2);
        if (version2) packed[53] = 128; // Non-canonical Base128.
        else packed[48] = 127; // Offset beyond the file.
        Assert.Throws<InvalidDataException>(() => FontFace.Load(packed));
    }

    [Fact]
    public void Colr_v1_shades_in_glyph_space_and_caps_recursion()
    {
        var source = Roboto();
        var layout = Layout(GraphicsFontFixture.Create(source,gradient:true),"😀");
        var pixels = layout.Render().Pixels.ToArray();
        var wide = layout.Render16();
        var opaque = Enumerable.Range(0,pixels.Length/4).Select(i => i*4).Where(i => pixels[i+3] == 255).ToArray();
        Assert.Contains(opaque,i => pixels[i] > 170 && pixels[i+2] < 85);
        Assert.Contains(opaque,i => pixels[i] < 85 && pixels[i+2] > 170);
        foreach (int i in opaque) Assert.Equal(pixels[i]*257,wide[i]);
        var cycle = Layout(GraphicsFontFixture.Create(source,gradient:true,cycle:true),"😀");
        Assert.Throws<InvalidDataException>(() => cycle.Render());
    }

    [Theory]
    [InlineData("smcp","a")]
    [InlineData("tnum","1")]
    public void Optional_single_substitutions_keep_the_original_cluster(string feature, string sample)
    {
        var bytes = Roboto();
        int from = Layout(bytes,sample).GetGlyph(0).GlyphId;
        int to = Layout(bytes,"A").GetGlyph(0).GlyphId;
        var sub = Lookup(bytes,"GSUB",feature,1);
        Set(sub,0,1,6,(ushort)(to-from),1,1,from);
        var style = new TextStyle(64,new Rgba(20,30,40,255)) { Font = FontFace.Load(bytes) };
        Assert.Equal(from,Paragraph.Layout(sample,120,style).GetGlyph(0).GlyphId);
        var shaped = Paragraph.Layout(sample,120,style with { SmallCaps=feature=="smcp", TabularFigures=feature=="tnum" });
        Assert.Equal(to,shaped.GetGlyph(0).GlyphId);
        Assert.Equal(1,shaped.GetGlyph(0).SourceLength);
    }

    [Fact]
    public void Stacked_mark_uses_the_previous_mark_anchor()
    {
        var bytes = Roboto();
        int id = Layout(bytes,"\u0301").GetGlyph(0).GlyphId;
        Assert.NotEqual(0,id);
        var sub = Lookup(bytes,"GPOS","mkmk",6);
        Set(sub,0,1,12,12,1,18,30, 1,1,id, 1,0,6,1,0,0, 1,4,1,0,300);
        var shaped = Layout(bytes,"a\u0301\u0301");
        Assert.Equal(3,shaped.GlyphCount);
        Assert.True(shaped.GetGlyph(2).Baseline < shaped.GetGlyph(1).Baseline);
        Assert.Equal(0,shaped.GetGlyph(2).Advance);
    }

    private static void Set(Span<byte> table,int offset,params int[] values)
    {
        foreach (int value in values)
        {
            BinaryPrimitives.WriteUInt16BigEndian(table[offset..],(ushort)value);
            offset += 2;
        }
    }

    // One Latin default language, feature and lookup in the existing Roboto directory.
    private static Span<byte> Lookup(byte[] font,string tag,string feature,int type)
    {
        int p = 12;
        while (Encoding.ASCII.GetString(font,p,4) != tag) p+=16;
        var span = font.AsSpan(BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(p+8)),
            BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(p+12)));
        span.Clear();
        Set(span,0,1,0,10,30,44, 1,0x6c61,0x746e,8,4,0,0,65535,1,0, 1);
        Encoding.ASCII.GetBytes(feature,span[32..]);
        Set(span,36,8,0,1,0, 1,4,type,0,1,8);
        return span[56..];
    }

    [Fact]
    public void Nested_svg_viewport_clips_and_dash_phase_restarts_for_each_contour()
    {
        var doc = SvgDocument.Parse("""
            <svg viewBox="0 0 32 16"><svg x="4" y="2" width="24" height="12" viewBox="0 0 12 6">
            <g stroke="red" stroke-width="1" stroke-dasharray="2 2" stroke-dashoffset="-1">
            <path fill="none" d="M0 1H16 M0 4H16" pathLength="32"/></g></svg></svg>
            """);
        var image = doc.Render();
        foreach (int y in new[] {4,10})
        {
            byte Alpha(int x) => image.Pixels[(32*y+x)*4+3];
            Assert.Equal(0,Alpha(5));
            Assert.Equal(255,Alpha(6));
            Assert.Equal(255,Alpha(9));
            Assert.Equal(0,Alpha(10));
            Assert.Equal(0,Alpha(31));
        }
        Assert.Equal(image.Pixels.ToArray(),SvgDocument.Parse(doc.ToSvg()).Render().Pixels.ToArray());
    }

    [Fact]
    public void Arc_length_skips_moves_and_includes_closing_edges()
    {
        var path = new PathMeasure("M0 0L3 4H0Z M15 0H25");
        Assert.Equal(22,path.Length);
        Assert.Equal(16,path.Sample(13).Position.X);
        Assert.Equal(.8,path.Sample(-2).Tangent.Y,7);
        Assert.Equal(25,path.Sample(1000).Position.X);
        var arc = new PathMeasure("M0 0A50 50 0 0 1 100 0");
        Assert.InRange(arc.Length,156.8,157.3);
        Assert.InRange(arc.Sample(arc.Length/2).Position.X,49.95,50.05);
    }

    [Theory]
    [InlineData("round",255)]
    [InlineData("square",255)]
    [InlineData("butt",0)]
    public void Dashes_respect_caps_and_odd_lists(string cap,int before)
    {
        var doc = SvgDocument.Parse($"""
            <svg width="48" height="10"><path d="M4 5H48" stroke="blue" stroke-width="4"
            stroke-linecap="{cap}" stroke-dasharray="6"/></svg>
            """).Render();
        Assert.Equal(before,doc.Pixels[(5*48+3)*4+3]);
        Assert.Equal(0,doc.Pixels[(5*48+13)*4+3]);
        Assert.Equal(255,doc.Pixels[(5*48+18)*4+3]);
    }

    [Fact]
    public void Invalid_or_excessive_dashes_fail_cleanly()
    {
        static SvgDocument Dash(string value) => SvgDocument.Parse($"""
            <svg width="10" height="10"><path stroke="red" d="M1 1L9 8" stroke-dasharray="{value}"/></svg>
            """);
        Assert.Throws<FormatException>(() => Dash("2 -1"));
        Assert.Throws<InvalidDataException>(() => Dash("0.00001 0.00001"));
    }

    [Theory]
    [InlineData("a",false,128,0)]
    [InlineData("s",false,127,255)]
    [InlineData("i",true,0,128)]
    public void Lottie_mask_uses_layer_space_and_opacity(string mode,bool inverted,int inside,int outside)
    {
        const string clip = """
            {"w":24,"h":10,"fr":10,"op":10,"layers":[{"ty":1,"sw":16,"sh":10,"sc":"#ffffff","ks":{"p":{"k":[4,0]}},
            "masksProperties":[{"mode":"MODE","inv":INV,"o":{"k":50},"pt":{"k":{"v":[[0,0],[6,0],[6,10],[0,10]],
            "i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]],"c":true}}}]}]}
            """;
        var anim = LottieAnimation.Parse(clip.Replace("MODE",mode).Replace("INV",inverted ? "true" : "false"));
        var image = anim.Frame(0).Render();
        Assert.Equal(inside,image.Pixels[(24*4+8)*4+3]);
        Assert.Equal(outside,image.Pixels[(24*4+13)*4+3]);
    }

    [Fact]
    public void Precomposition_samples_its_local_clock_and_animated_text_holds_between_keys()
    {
        var anim = LottieAnimation.Parse("""
            {"w":64,"h":40,"fr":10,"op":40,"layers":[{"ty":0,"refId":"title","st":4,"ip":4,"sr":2}],
            "assets":[{"id":"title","w":50,"h":40,"layers":[{"ty":5,"ks":{"p":{"k":[5,30]}},
            "t":{"d":{"k":[{"t":0,"s":{"t":"A","s":26,"fc":[1,0,0]}},{"t":5,"s":{"t":"B","s":26,"fc":[0,0,1]}}]}}}]}]}
            """);
        byte[] Pixels(double frame) => anim.Frame(frame).Render().Pixels.ToArray();
        Assert.All(Pixels(3),x => Assert.Equal(0,x));
        Assert.Equal(Pixels(4),Pixels(13.9));
        Assert.Contains((byte)255,Pixels(4).Where((_,i) => i%4 == 0));
        Assert.Contains((byte)255,Pixels(14).Where((_,i) => i%4 == 2));
        Assert.Equal(Pixels(14),Pixels(19));
    }

    [Fact]
    public void Lottie_radial_gradient_interpolates_independent_alpha_stops()
    {
        var anim = LottieAnimation.Parse("""
            {"w":32,"h":16,"fr":10,"op":10,"layers":[{"ty":4,"shapes":[{"ty":"rc","s":{"k":[32,16]},"p":{"k":[16,8]}},
            {"ty":"gf","t":2,"s":{"k":[8.5,8.5]},"e":{"k":[20.5,8.5]},"g":{"p":2,"k":{"k":[0,1,0,0,1,0,0,1,0,0,0.5,1,1,0]}}}]}]}
            """);
        var image = anim.Frame(1).Render();
        Assert.Equal(0,image.Pixels[(32*8+8)*4+3]);
        Assert.Equal(255,image.Pixels[(32*8+14)*4+3]);
        Assert.Equal(0,image.Pixels[(32*8+20)*4+3]);
    }

    [Fact]
    public void Lottie_precomposition_cycles_are_rejected_before_sampling() =>
        Assert.Throws<InvalidDataException>(() => LottieAnimation.Parse("""
            {"w":20,"h":10,"fr":20,"op":20,"layers":[{"ty":0,"refId":"a"}],
             "assets":[{"id":"a","layers":[{"ty":0,"refId":"a"}]}]}
            """));

    [Fact]
    public void Pdf_bookmarks_and_links_reference_real_pages_and_use_one_profile()
    {
        var doc = new PdfDocument();
        var bytes = IccProfile.Srgb.Bytes.ToArray();
        doc.SetRgbProfile(bytes);
        Array.Clear(bytes);
        var scene = new SceneRecorder(80,40);
        scene.FillRectangle(2,2,60,24,new Rgba(33,50,77,128));
        doc.AddPage(scene.Finish());
        doc.AddPage(scene.Finish().Render());
        doc.AddBookmark("Capítulo",0);
        doc.AddBookmark("Índice",1,1);
        doc.AddBookmark("Final",1);
        doc.AddPageLink(0,2,2,10,10,1);
        byte[] encoded = doc.Encode();
        string text = Encoding.Latin1.GetString(encoded);
        Assert.True(encoded.AsSpan().IndexOf(IccProfile.Srgb.Bytes) >= 0);
        Assert.Equal(1,text.Split("/N 3 /Alternate /DeviceRGB").Length-1);
        Assert.Contains("/DefaultRGB [/ICCBased",text);
        Assert.Contains("/ColorSpace /DeviceGray",text);
        Assert.Contains("/PageMode /UseOutlines",text);
        Assert.Contains("/Prev ",text);
        Assert.Contains("/Next ",text);
        Assert.Equal(3,text.Split("/Dest [4 0 R /Fit]").Length-1);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AddBookmark("Invalid",1,2));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AddPageLink(0,0,0,1,1,3));
        Assert.Throws<InvalidDataException>(() => doc.SetRgbProfile(bytes));
        doc.SetRgbProfile([]);
        Assert.DoesNotContain("/ICCBased",Encoding.Latin1.GetString(doc.Encode()));
    }
}
