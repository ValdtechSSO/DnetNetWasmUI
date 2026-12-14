using System.Buffers.Binary;
using System.Text;
using Dnet.Image;
using Dnet.Image.Drawing;
using Dnet.Image.Pdf;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Dnet.Image.Vector;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImagePdfTests
{
    private static readonly Rgba Ink = new(0, 0, 20, 255);
    private static byte[] Roboto() => File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),
        "src/Dnet.Image/Roboto-Regular.ttf"));
    private static string Inspect(PdfDocument doc) => Encoding.Latin1.GetString(doc.Encode());

    [Fact]
    public void Text_survives_scene_SVG_and_PDF_without_a_bitmap()
    {
        var recorder = new SceneRecorder(300, 120);
        recorder.DrawText("Café & España", 12, 45, 28, Ink);
        var scene = recorder.Finish();
        string svg = SvgDocument.FromScene(scene).ToSvg();
        Assert.Contains("<text", svg);
        Assert.Contains("Café &amp; España", svg);
        Assert.DoesNotContain("<image", svg);
        var copy = SvgDocument.Parse(svg).ToScene();
        Assert.Equal(scene.Render().Pixels.ToArray(), copy.Render().Pixels.ToArray());
        var doc = new PdfDocument();
        doc.AddPage(scene);
        doc.AddPage(copy, PdfPageSize.Letter);
        string pdf = Inspect(doc);
        Assert.DoesNotContain("/Subtype /Image", pdf);
        Assert.Contains("/ToUnicode", pdf);
        Assert.Contains("<00E9>", pdf);
        Assert.Contains("<00F1>", pdf);
        Assert.Contains(" TJ", pdf);
        Assert.Equal(1, pdf.Split("/Subtype /Type3").Length - 1);
    }

    [Fact]
    public void Gradients_clips_and_shapes_remain_vectors()
    {
        var recorder = new SceneRecorder(120, 80);
        recorder.ClipPath("M0 0H120V80H0Z M15 15H20V20H15Z", FillRule.EvenOdd);
        recorder.FillEllipse(40, 35, 20, 30, ScenePaint.Radial(40, 35, 30,
            new GradientStop(0, Ink), new GradientStop(.75, new Rgba(255, 0, 0, 0))));
        recorder.DrawPath("M0 0L42 18", 4, ScenePaint.Linear(0, 0, 42, 0,
            new GradientStop(0, Ink), new GradientStop(1, new Rgba(255, 200, 190, 255))));
        var doc = new PdfDocument();
        doc.AddPage(recorder.Finish(), new PdfPageSize(260, 180, 10));
        string pdf = Inspect(doc);
        Assert.Contains("W* n", pdf);
        Assert.Contains("/ShadingType 2", pdf);
        Assert.Contains("/ShadingType 3", pdf);
        Assert.Contains("/FunctionType 3", pdf);
        Assert.Contains("/SMask << /S /Luminosity", pdf);
        Assert.Contains("2 0 0 -2 10 170 cm", pdf);
        Assert.DoesNotContain("/Subtype /Image", pdf);
    }

    [Fact]
    public void Mixed_documents_keep_page_order_links_and_Unicode_metadata()
    {
        var doc = new PdfDocument { Title = "a(b)\\ñ", Author = "José", Keywords = "a,b" };
        var r = new SceneRecorder(100, 40);
        r.DrawImage(new RgbaImage([255, 0, 0, 128], 1, 1));
        doc.AddPage(r.Finish());
        doc.AddPage(new RgbaImage([1, 2, 3, 255], 1, 1));
        doc.AddLink(0, 5, 6, 20, 8, "https://example.org/a?x=(foo)");
        string pdf = Inspect(doc);
        Assert.Contains("/Count 2", pdf);
        Assert.Contains("/Title <FEFF0061002800620029005C00F1>", pdf);
        Assert.Contains("/Rect [5 26 25 34]", pdf);
        Assert.Contains("/SMask ", pdf);
        Assert.Contains("/Subtype /Link", pdf);
        Assert.DoesNotContain("x=(foo)", pdf);
        Assert.Equal(doc.Encode(), doc.Encode());
        Assert.Throws<ArgumentException>(() => doc.AddLink(0, 0, 0, 1, 1, "javascript:alert(1)"));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AddLink(4, 0, 0, 1, 1, "http://example.org/"));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AddLink(0, 99, 0, 2, 2, "https://example.org/"));
    }

    [Fact]
    public void Glyph_subsets_roll_over_and_external_fonts_use_their_own_resources()
    {
        var face = FontFace.Load(Roboto());
        string text = string.Concat(Enumerable.Range(33, 1500).Where(face.Supports).Take(300).Select(char.ConvertFromUtf32));
        Assert.Equal(300, text.Length);
        var r = new SceneRecorder(3000, 120);
        r.DrawText(text, 0, 50, 12, Ink, face);
        r.DrawText("Hola", 0, 95, 14, Ink);
        var doc = new PdfDocument();
        doc.AddPage(r.Finish());
        var pdf = Inspect(doc);
        Assert.Equal(3, pdf.Split("/Subtype /Type3").Length - 1);
        Assert.Contains("/LastChar 255", pdf);
        Assert.Contains("/LastChar 45", pdf);
        Assert.DoesNotContain("/Subtype /Image", pdf);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(256)]
    [InlineData(512)]
    public void Restricted_font_embedding_fails_without_disabling_raster_output(int flags)
    {
        byte[] bytes = Roboto();
        int i = 12;
        while (!bytes.AsSpan(i, 4).SequenceEqual("OS/2"u8)) i += 16;
        int offset = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(i+8));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset+8), (ushort)flags);
        var r = new SceneRecorder(100, 30);
        r.DrawText("Café", 0, 20, 14, Ink, FontFace.Load(bytes));
        var scene = r.Finish();
        var reference = new SceneRecorder(100, 30);
        reference.DrawText("Café", 0, 20, 14, Ink, FontFace.Load(Roboto()));
        var pixels = scene.Render().Pixels.ToArray();
        Assert.True(pixels.Where((_, i) => i % 4 == 3).Sum(b => (int)b) > 5000);
        Assert.Equal(reference.Finish().Render().Pixels.ToArray(), pixels);
        var doc = new PdfDocument();
        doc.AddPage(scene);
        Assert.Throws<NotSupportedException>(() => doc.Encode());
    }
}
