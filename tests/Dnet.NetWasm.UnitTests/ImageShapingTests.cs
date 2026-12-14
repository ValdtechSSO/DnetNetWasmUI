using System.Buffers.Binary;
using System.Text;
using Dnet.Image;
using Dnet.Image.Pdf;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Dnet.Image.Vector;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageShapingTests
{
    private static readonly TextStyle Style = new(24, new Rgba(15, 23, 45, 255));
    private static byte[] Roboto() => File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),
        "src/Dnet.Image/Roboto-Regular.ttf"));
    private static TextLayout Layout(string text, TextStyle? style = null, TextDirection direction = TextDirection.Auto) =>
        Paragraph.Layout(text, 512, style ?? Style, new ParagraphOptions { Direction = direction });

    private static int[] Sources(TextLayout layout) =>
        Enumerable.Range(0, layout.GlyphCount).Select(i => layout.GetGlyph(i).SourceIndex).ToArray();

    [Theory]
    [InlineData("ABC אבג 12", "ABC 12 גבא")]
    [InlineData("مرحبا 12.34", "12.34 ابحرم")]
    [InlineData("ب ١٢٣ د", "د ١٢٣ ب")]
    [InlineData("אב (ABC) 42", "42 )ABC( בא")]
    [InlineData("ABC (אב) 42", "ABC (בא) 42")]
    [InlineData("א\u2066abc 12\u2069ב", "בabc 12א")]
    [InlineData("A\u2067אב 12\u2069B", "A12 באB")]
    public void Reorders_visual_clusters_and_preserves_logical_text(string logical, string visual)
    {
        var layout = Layout(logical);
        Assert.Equal(logical, layout.Lines[0].Text);
        Assert.Equal(visual, new string(Sources(layout).Select(i => logical[i]).ToArray()));
    }

    [Fact]
    public void Mirrored_brackets_use_opposite_outlines_without_changing_their_source()
    {
        var layout = Layout("(אב)");
        Assert.Equal([3, 2, 1, 0], Sources(layout));
        Assert.Equal(Layout("(").GetGlyph(0).GlyphId, layout.GetGlyph(0).GlyphId);
        Assert.Equal(Layout(")").GetGlyph(0).GlyphId, layout.GetGlyph(3).GlyphId);
        Assert.Equal([6, 5, 4, 3, 0, 1, 2], Sources(Layout("ABC אבג", direction: TextDirection.RightToLeft)));
    }

    [Fact]
    public void Paragraph_direction_resets_per_break_and_relative_alignment_follows_it()
    {
        var options = new ParagraphOptions { Alignment = TextAlignment.Start };
        var layout = Paragraph.Layout("אבג\nABC", 200, Style, options);
        Assert.Equal(TextDirection.RightToLeft, layout.Lines[0].Direction);
        Assert.Equal(200 - layout.Lines[0].Width, layout.Lines[0].Left);
        Assert.Equal(TextDirection.LeftToRight, layout.Lines[1].Direction);
        Assert.Equal(0, layout.Lines[1].Left);
        var end = Paragraph.Layout("אבג", 200, Style, options with { Alignment = TextAlignment.End });
        Assert.Equal(0, end.Lines[0].Left);
        Assert.Throws<ArgumentOutOfRangeException>(() => Layout("x", direction: (TextDirection)42));
    }

    [Fact]
    public void Rtl_ellipsis_is_on_the_left_and_wrap_keeps_the_paragraph_direction()
    {
        var result = Paragraph.Layout("אבג 1234567", 70, Style,
            new ParagraphOptions { MaxLines = 1, Ellipsis = true, Alignment = TextAlignment.Start });
        Assert.True(result.IsTruncated);
        Assert.EndsWith("…", result.Lines[0].Text);
        Assert.Equal(-1, result.GetGlyph(0).SourceIndex);
        Assert.Equal(0, result.GetGlyph(0).SourceLength);
        var lines = Paragraph.Layout("אבג ABC", 60, Style).Lines;
        Assert.Equal("ABC", lines[^1].Text);
        Assert.Equal(TextDirection.RightToLeft, lines[^1].Direction);
    }

    [Fact]
    public void Ligatures_preserve_indices_across_wrapping_styles_and_explicit_opt_out()
    {
        var style = Style with { Font = FontFace.Load(Roboto()) };
        var layout = Layout("office", style);
        Assert.Equal([0, 1, 4, 5], Sources(layout));
        Assert.Equal(3, layout.GetGlyph(1).SourceLength);
        Assert.Equal(446, layout.GetGlyph(1).GlyphId);
        Assert.Equal(6, Layout("office", style with { StandardLigatures = false }).GlyphCount);
        Assert.Equal(2, Paragraph.Layout([new("f", style), new("i", style with { Underline = true })], 100).GlyphCount);
        Assert.Equal("ffi", Paragraph.Layout("ffix", 1, style).Lines[0].Text);
        Assert.Equal(2, Layout("😀").GetGlyph(0).SourceLength);
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.GetGlyph(layout.GlyphCount));
        Assert.Contains((byte)255, layout.Render().Pixels.ToArray());
        Assert.Contains(ushort.MaxValue, layout.Render16());
    }

    [Fact]
    public void Invalid_GSUB_offset_cannot_read_outside_the_table()
    {
        byte[] bytes = Roboto();
        int record = 12;
        while (!bytes.AsSpan(record, 4).SequenceEqual("GSUB"u8)) record += 16;
        int offset = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(record + 8));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset + 4), ushort.MaxValue);
        var style = Style with { Font = FontFace.Load(bytes) };
        Assert.Throws<InvalidDataException>(() => Layout("fi", style));
    }

    [Fact]
    public void Direction_and_logical_ligature_text_survive_scene_svg_and_pdf()
    {
        var face = FontFace.Load(Roboto());
        var recorder = new SceneRecorder(260, 100);
        recorder.DrawText("office", 30, 52, 32, Style.Colour, face, "Test", TextDirection.RightToLeft);
        var scene = recorder.Finish();
        string svg = SvgDocument.FromScene(scene).ToSvg();
        Assert.Contains("direction=\"rtl\"", svg);
        Assert.Contains("text-anchor=\"end\"", svg);
        var parsed = SvgDocument.Parse(svg);
        parsed.RegisterFont("Test", face);
        Assert.Equal(scene.Render().Pixels.ToArray(), parsed.Render().Pixels.ToArray());
        var doc = new PdfDocument();
        doc.AddPage(parsed.ToScene());
        string data = Encoding.ASCII.GetString(doc.Encode());
        Assert.Contains("/ActualText <FEFF006F00660066006900630065>", data);
        Assert.Contains("<006600660069>", data);
    }
}
