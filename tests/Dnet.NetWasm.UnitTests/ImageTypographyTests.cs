using System.Buffers.Binary;
using Dnet.Image;
using Dnet.Image.Typography;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageTypographyTests
{
    private static readonly TextStyle Style = new(24, new Rgba(25, 50, 80, 255));
    private static byte[] Roboto() => File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),
        "src/Dnet.Image/Roboto-Regular.ttf"));
    private static float Width(string text, TextStyle? style = null) =>
        Paragraph.Layout(text, 4096, style ?? Style).Lines[0].Width;

    [Fact]
    public void Font_is_independent_of_caller_bytes_and_handles_compound_glyphs()
    {
        var bytes = Roboto();
        var font = FontFace.Load(bytes);
        Array.Clear(bytes);
        Assert.True(font.Supports('é'));
        Assert.True(font.Supports('ñ'));
        Assert.False(font.Supports(-1));
        Assert.False(font.Supports(0xD800));
        Assert.False(font.Supports(0x110000));
        const string text = "Áé ñΩ ü";
        var loaded = Style with { Font = font };
        Assert.Equal(Width(text), Width(text, loaded));
        var actual = Paragraph.Render(text, 200, loaded);
        var expected = Paragraph.Render(text, 200, Style);
        Assert.Contains((byte)255, actual.Pixels.ToArray());
        Assert.Equal(expected.Pixels.ToArray(), actual.Pixels.ToArray());
    }

    [Fact]
    public void Format_four_and_twelve_measure_the_same_basic_multilingual_text()
    {
        var bytes = Roboto();
        // Keep only the two format 4 cmap records in the pinned Roboto fixture.
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(7002), 2);
        var face = FontFace.Load(bytes);
        Assert.True(face.Supports('Ω'));
        Assert.False(face.Supports(0x1F600));
        Assert.Equal(Width("Café Ω Ж"), Width("Café Ω Ж", Style with { Font = face }));
    }

    [Fact]
    public void Fallback_replaces_missing_mappings()
    {
        var bytes = Roboto();
        // Disable all groups in the fixture's format 12 map.
        bytes.AsSpan(8674 + 12, 4).Clear();
        var missing = FontFace.Load(bytes);
        Assert.False(missing.Supports('W'));
        var style = Style with { Font = missing, Fallback = FontFace.Default };
        Assert.Equal(Width("WWW"), Width("WWW", style));
        Assert.Equal(Paragraph.Render("WWW", 120, Style).Pixels.ToArray(),
            Paragraph.Render("WWW", 120, style).Pixels.ToArray());
    }

    [Fact]
    public void Horizontal_pair_kerning_is_optional_and_resets_at_line_breaks()
    {
        var bytes = Roboto();
        // Replace the unused GDEF table in a private copy with one legacy A/V pair.
        int record = 12;
        while (!bytes.AsSpan(record, 4).SequenceEqual("GDEF"u8)) record += 16;
        "kern"u8.CopyTo(bytes.AsSpan(record));
        int pos = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(record + 8));
        int Glyph(char c)
        {
            for (int p = 8674 + 16; ; p += 12)
            {
                int first = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p));
                if (c >= first && c <= BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p + 4)))
                    return BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p + 8)) + c - first;
            }
        }
        foreach (int value in new[] { 0, 1, 0, 20, 1, 1, 6, 0, 0, Glyph('A'), Glyph('V'), -100 })
        {
            BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(pos), (short)value);
            pos += 2;
        }
        var style = Style with { Font = FontFace.Load(bytes) };
        Assert.Equal(Width("AV") - 1, Width("AV", style), 3);
        Assert.Equal(Width("AV"), Width("AV", style with { Kerning = false }));
        Assert.Equal(Width("V"), Paragraph.Layout("A\nV", 100, style).Lines[1].Width);
    }

    [Fact]
    public void Invalid_fonts_and_recursive_composites_fail_predictably()
    {
        Assert.Throws<InvalidDataException>(() => FontFace.Load([]));
        Assert.Throws<NotSupportedException>(() => FontFace.Load("OTTO"u8));
        var bytes = Roboto();
        Assert.Throws<InvalidDataException>(() => FontFace.Load(bytes.AsSpan(0, 1024)));
        var invalid = Roboto();
        invalid[12540] = 255;
        Assert.Throws<InvalidDataException>(() => FontFace.Load(invalid));
        // Change each composite's first child to itself.
        for (int id = 0; id < 1294; id++)
        {
            int p = 15132 + 2 * BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(12540 + id * 2));
            if (BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(p)) < 0)
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(p + 12), (ushort)id);
        }
        var face = FontFace.Load(bytes);
        Assert.Throws<InvalidDataException>(() => Paragraph.Render("éñÁ", 200, Style with { Font = face }));
    }

    [Fact]
    public void Word_wrap_uses_metrics_preserves_hard_breaks_and_handles_long_words()
    {
        int width = (int)Math.Ceiling(Width("aaaa"));
        var layout = Paragraph.Layout("aaaa   aaa\r\n\naaaaaa\r", width, Style,
            new ParagraphOptions { LineGap = 5 });
        var lines = layout.Lines.ToArray();
        Assert.Equal(new[] { "aaaa", "aaa", "", "aaaa", "aa", "" }, lines.Select(line => line.Text));
        Assert.All(lines, line => Assert.InRange(line.Width, 0, width));
        Assert.Equal(lines.Sum(line => line.Height) + 25, layout.Height);
        Assert.Equal(lines[0].Height + 5, lines[1].Top);
        Assert.False(layout.IsTruncated);
        Assert.Equal(layout.Height, layout.Render().Height);
    }

    [Theory]
    [InlineData("e\u0301")]
    [InlineData("😀")]
    [InlineData("👩‍💻")]
    public void Character_wrap_never_splits_a_text_element_even_when_one_is_too_wide(string element)
    {
        var result = Paragraph.Layout(element + "x", 1, Style, new ParagraphOptions { Wrap = TextWrap.Character });
        Assert.Equal(2, result.Lines.Length);
        Assert.Equal(element, result.Lines[0].Text);
        Assert.Equal("x", result.Lines[1].Text);
        Assert.True(result.IsTruncated);
    }

    [Fact]
    public void Explicit_break_across_runs_is_one_line_break()
    {
        var layout = Paragraph.Layout([new("A\r", Style), new("\nB", Style with { FontSize = 36 })], 120);
        Assert.Equal(2, layout.Lines.Length);
        Assert.Equal("B", layout.Lines[1].Text);
        Assert.True(layout.Lines[1].Height > layout.Lines[0].Height);
    }

    [Fact]
    public void Letter_and_word_spacing_affect_measurement_and_wrap()
    {
        var spaced = Style with { LetterSpacing = 2.5f, WordSpacing = 4 };
        Assert.Equal(Width("a b") + 9, Width("a b", spaced), 3);
        Assert.Equal(Width("a"), Width("a", spaced));
        int width = (int)Math.Ceiling(Width("a b"));
        Assert.Equal(1, Paragraph.Layout("a b", width, Style).Lines.Length);
        Assert.Equal(2, Paragraph.Layout("a b", width, spaced).Lines.Length);
    }

    [Fact]
    public void Justification_only_expands_wrapped_lines_and_alignment_uses_advance()
    {
        int width = (int)Math.Ceiling(Width("one two") + 3);
        var lines = Paragraph.Layout("one two six", width, Style,
            new ParagraphOptions { Alignment = TextAlignment.Justify }).Lines;
        Assert.Equal("one two", lines[0].Text);
        Assert.Equal(width, lines[0].Width);
        Assert.Equal(Width("six"), lines[1].Width);
        float left = width - Width("A");
        Assert.Equal(left, Paragraph.Layout("A", width, Style,
            new ParagraphOptions { Alignment = TextAlignment.Right }).Lines[0].Left);
        Assert.Equal(left / 2, Paragraph.Layout("A", width, Style,
            new ParagraphOptions { Alignment = TextAlignment.Center }).Lines[0].Left);
    }

    [Fact]
    public void Line_limit_and_no_wrap_fit_the_ellipsis_or_omit_it_if_too_wide()
    {
        var options = new ParagraphOptions { MaxLines = 1, Ellipsis = true };
        int width = (int)Math.Ceiling(Width("abc…"));
        var result = Paragraph.Layout("abcdefg abc", width, Style, options);
        Assert.True(result.IsTruncated);
        Assert.Equal(1, result.Lines.Length);
        Assert.Equal("abc…", result.Lines[0].Text);
        Assert.InRange(result.Lines[0].Width, 0, width);
        Assert.Equal("abc…", Paragraph.Layout("abcdefg", width, Style,
            options with { Wrap = TextWrap.None }).Lines[0].Text);
        Assert.Equal("", Paragraph.Layout("abc", 1, Style, options).Lines[0].Text);
        Assert.False(Paragraph.Layout("abc", width, Style, options).IsTruncated);
    }

    [Fact]
    public void Shared_baselines_decorations_and_rendered_images_are_independent()
    {
        var red = Style with { Colour = new Rgba(255, 0, 0, 128), Underline = true, Strikethrough = true };
        var layout = Paragraph.Layout([new("   ", red), new("A", Style with { BaselineShift = 12 })], 200);
        var image = layout.Render();
        var line = layout.Lines[0];
        Assert.True(line.Baseline > Paragraph.Layout("A", 200, Style).Lines[0].Baseline);
        foreach (int y in new[] { line.Baseline + 2, line.Baseline - 7 })
            Assert.Equal(new byte[] { 255, 0, 0, 128 }, image.Pixels.Slice(4 * (y * 200 + 1), 4).ToArray());
        var before = image.Pixels.ToArray();
        Channels.Invert(image);
        Assert.Equal(before, layout.Render().Pixels.ToArray());
    }

    [Fact]
    public void Empty_layout_and_invalid_options_are_handled_before_rasterization()
    {
        var empty = Paragraph.Layout("", 100, Style);
        Assert.Equal(1, empty.Lines.Length);
        Assert.True(empty.Height > 0);
        Assert.All(empty.Render().Pixels.ToArray(), b => Assert.Equal(0, b));
        Assert.Throws<ArgumentException>(() => Paragraph.Layout([], 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => Paragraph.Layout("x", 0, Style));
        Assert.Throws<ArgumentOutOfRangeException>(() => Paragraph.Layout("x", 5, Style with { LetterSpacing = float.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Paragraph.Layout("x", 5, Style, new ParagraphOptions { MaxLines = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Paragraph.Layout("x", 5, Style, new ParagraphOptions { Wrap = (TextWrap)42 }));
    }

    [Fact]
    public void Glyph_coverage_kept_by_a_face_never_changes_a_later_render()
    {
        const string text = "Sphinx of black quartz, judge my vow 0123456789";
        static TextLayout Layout(FontFace face, float size) =>
            Paragraph.Layout(text, 2048, Style with { FontSize = size, Font = face });
        var used = FontFace.Load(Roboto());
        // More sizes than a face keeps, at both depths, so early masks are dropped and drawn again.
        for (int size = 8; size < 120; size += 2)
        {
            Layout(used, size).Render();
            Layout(used, size).Render16();
        }
        foreach (float size in (float[])[8, 24, 24.5f, 118])
        {
            Assert.True(Layout(FontFace.Load(Roboto()), size).Render16().AsSpan().SequenceEqual(Layout(used, size).Render16()));
            Assert.True(Layout(FontFace.Load(Roboto()), size).Render().Pixels.SequenceEqual(Layout(used, size).Render().Pixels));
        }
    }

    // Straight-alpha source over, written out in full: the blend's shortcuts must return the same samples.
    private static void ReferenceOver(Rgba64 ink, ushort alpha, Span<ushort> pixel)
    {
        if (alpha == 0) return;
        long source = alpha * 65535L, dest = (long)pixel[3] * (65535 - alpha), total = source + dest;
        pixel[0] = (ushort)((ink.Red * source + pixel[0] * dest + total / 2) / total);
        pixel[1] = (ushort)((ink.Green * source + pixel[1] * dest + total / 2) / total);
        pixel[2] = (ushort)((ink.Blue * source + pixel[2] * dest + total / 2) / total);
        pixel[3] = (ushort)((total + 32767) / 65535);
    }

    [Fact]
    public void Sixteen_bit_blend_shortcuts_equal_the_general_formula()
    {
        ushort[] edges = [0, 1, 2, 128, 255, 257, 32767, 32768, 65534, 65535];
        var random = new Random(20261217);
        ushort[] actual = new ushort[4], expected = new ushort[4];
        void Check(ushort alpha, ushort covered, ushort ink, ushort under)
        {
            var colour = new Rgba64(ink, (ushort)(65535 - ink), (ushort)(ink ^ 0x5555));
            actual[0] = expected[0] = under;
            actual[1] = expected[1] = (ushort)(under ^ 0xAAAA);
            actual[2] = expected[2] = (ushort)(65535 - under);
            actual[3] = expected[3] = covered;
            colour.Over(actual, 0, alpha);
            ReferenceOver(colour, alpha, expected);
            Assert.True(actual.AsSpan().SequenceEqual(expected), $"alpha {alpha}, destination alpha {covered}, ink {ink}, under {under}");
        }
        foreach (ushort alpha in edges) foreach (ushort covered in edges) foreach (ushort ink in edges) foreach (ushort under in edges)
            Check(alpha, covered, ink, under);
        // Transparent, opaque and partly covered destinations each take a different path.
        for (int i = 0; i < 200_000; i++)
        {
            ushort alpha = (ushort)random.Next(65536), ink = (ushort)random.Next(65536), under = (ushort)random.Next(65536);
            Check(alpha, 0, ink, under);
            Check(alpha, 65535, ink, under);
            Check(65535, (ushort)random.Next(65536), ink, under);
            Check(alpha, (ushort)random.Next(65536), ink, under);
        }
    }

    [Theory]
    [InlineData(255, 65535)]
    [InlineData(255, 40000)]
    [InlineData(128, 65535)]
    [InlineData(128, 40000)]
    [InlineData(128, 0)]
    public void Text_over_a_canvas_equals_the_general_blend_at_any_offset(byte inkAlpha, ushort backdropAlpha)
    {
        // One glyph, so no pixel is painted twice and its transparent render is the blend's source.
        var layout = Paragraph.Layout("g", 40, Style with { FontSize = 48, Colour = new Rgba(200, 30, 30, inkAlpha) });
        int width = layout.Width, height = layout.Height;
        var source = layout.Render16();
        Assert.Contains(source, v => v != 0);
        foreach (var (dx, dy) in new[] { (0, 0), (-9, -11), (6, 13), (width - 14, 4) })
        {
            var canvas = new ushort[width * height * 4];
            for (int i = 0; i < canvas.Length; i += 4)
            {
                canvas[i] = (ushort)(i * 7);
                canvas[i + 1] = (ushort)(i * 13);
                canvas[i + 2] = (ushort)(i * 29);
                canvas[i + 3] = backdropAlpha;
            }
            var expected = canvas.ToArray();
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int sx = x - dx, sy = y - dy;
                if ((uint)sx >= width || (uint)sy >= height) continue;
                int from = (sy * width + sx) * 4;
                ReferenceOver(new Rgba64(source[from], source[from + 1], source[from + 2]), source[from + 3],
                    expected.AsSpan((y * width + x) * 4, 4));
            }
            layout.Draw16(canvas, width, height, dx, dy);
            Assert.True(expected.AsSpan().SequenceEqual(canvas), $"offset {dx},{dy}");
        }
    }

    [Fact]
    public void Repeated_draws_reuse_glyph_coverage()
    {
        var layout = Paragraph.Layout("ABCDEFGHIJKLMNOPQRSTUVWXYZ abcdefghijklmnopqrstuvwxyz", 4096,
            Style with { FontSize = 64, Font = FontFace.Load(Roboto()) });
        var canvas = new ushort[layout.Width * layout.Height * 4];
        layout.Draw16(canvas, layout.Width, layout.Height);
        var first = canvas.ToArray();
        Array.Clear(canvas);
        long before = GC.GetAllocatedBytesForCurrentThread();
        layout.Draw16(canvas, layout.Width, layout.Height);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(first.AsSpan().SequenceEqual(canvas));
        // Without kept coverage the second draw allocates 369 KiB for its 52 masks.
        Assert.InRange(bytes, 0, 4096);
    }

    [Fact]
    public void A_face_shared_by_concurrent_renders_gives_the_sequential_pixels()
    {
        static byte[] Render(FontFace face, int i) => Paragraph.Layout($"Render {i}: pack my box with five dozen liquor jugs", 1024,
            Style with { FontSize = 14 + i, Font = face }).Render().Pixels.ToArray();
        var reference = FontFace.Load(Roboto());
        var expected = new byte[8][];
        for (int i = 0; i < expected.Length; i++) expected[i] = Render(reference, i);
        var shared = FontFace.Load(Roboto());
        int different = 0;
        Parallel.For(0, 160, new ParallelOptions { MaxDegreeOfParallelism = 8 }, k =>
        {
            if (!Render(shared, k % 8).AsSpan().SequenceEqual(expected[k % 8])) Interlocked.Increment(ref different);
        });
        Assert.Equal(0, different);
    }
}
