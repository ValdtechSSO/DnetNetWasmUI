# Dnet.Image.Typography

Measure and render styled, left-to-right paragraphs on .NET 10 and NetWasm. The package depends only on Dnet.Image. It shares the core's embedded Roboto and rasterizer. Applications can supply additional fonts at runtime.

## Measure before rendering

```csharp
using Dnet.Image;
using Dnet.Image.Typography;

var body = new TextStyle(24, new Rgba(19, 53, 56, 255))
{
    LetterSpacing = 0.25f,
    WordSpacing = 1
};
var accent = body with { Colour = new Rgba(185, 66, 40, 255), Underline = true };
TextRun[] runs = [
    new("Morning light", accent),
    new(" spills over the ridge and through the pines.", body),
    new(" 01", accent with { FontSize = 14, BaselineShift = 8, Underline = false })
];
var layout = Paragraph.Layout(runs, 320, new ParagraphOptions
{
    Alignment = TextAlignment.Justify,
    LineGap = 4,
    MaxLines = 3,
    Ellipsis = true
});

int height = layout.Height;
bool clipped = layout.IsTruncated;
TextLine first = layout.Lines[0];
RgbaImage caption = layout.Render();
byte[] png = caption.GetBytes();
```

Layout measures advances and line boxes without allocating an image. Each line exposes its text, left edge, top, width, height and absolute baseline. All measurements are in pixels. Calling Render repeatedly returns independent transparent RGBA images. Use the optional Drawing package's DrawImage to place the result on a photo.

## Load a custom font

```csharp
static RgbaImage Caption(ReadOnlySpan<byte> ttf)
{
    var face = FontFace.Load(ttf);
    var style = new TextStyle(32, new Rgba(0, 0, 0, 255))
    {
        Font = face,
        Fallback = FontFace.Default
    };
    return Paragraph.Render("Café de montaña", 480, style);
}
```

Pass bytes from a file, an asset or the browser. The face owns a copy. Load it once and reuse it across paragraphs. A missing character uses the optional fallback face when available, then glyph zero of the primary face. Use `face.Supports(scalar)` to check a mapping. The application supplies any required font licences.

The reader accepts standalone TrueType fonts up to 64 MiB with [glyf outlines](https://learn.microsoft.com/en-us/typography/opentype/spec/glyf), [Unicode cmap format 4 or 12](https://learn.microsoft.com/en-us/typography/opentype/spec/cmap) and horizontal metrics. It supports the first horizontal [kern format 0](https://learn.microsoft.com/en-us/typography/opentype/spec/kern) pair table. The packed Roboto face uses advances only. Glyphs are decoded on demand, so a malformed outline may fail at render time. Composite depth is limited to 16, with up to 1,024 component visits and 65,536 points per glyph. Glyph bitmaps are limited to 16,384 pixels per side and 16,777,216 pixels total.

This is a left-to-right renderer. CFF, font collections, WOFF, variation selection, colour glyphs, hinting, general OpenType GSUB/GPOS shaping and bidirectional reordering are outside its scope. Use precomposed accented characters when possible. Text element boundaries protect combining sequences during wrapping. The first run of a text element supplies its style.

## Layout rules

- The styled overloads wrap at spaces and hyphens by default. Long words can break between Unicode text elements. Choose `TextWrap.Character` to break at any text element or `TextWrap.None` to retain only explicit breaks. CR, LF and CRLF preserve blank lines. Tabs advance by four spaces.
- Font size is the pixel distance from ascender to descender, up to 4,096 pixels. The line box includes one eighth of each font size above and below, expanded to fit mixed sizes and baseline shifts. Positive shifts raise text. LineGap adds pixels between lines.
- LetterSpacing applies between text elements. WordSpacing changes the advance of ordinary spaces. Kerning uses adjacent glyph pairs of the same size and face. Underline and Strikethrough use the span colour.
- Alignment uses advances. Justification expands spaces in automatically wrapped lines. The final line of each paragraph stays left aligned. Glyph overhangs at image edges are clipped.
- MaxLines defaults to zero for unlimited lines. Ellipsis replaces the trailing text of a truncated line with U+2026 when it fits. A single text element wider than the surface can be clipped.
- The original `Paragraph.Render(text, width, fontSize, colour, alignment, lineGap)` overload keeps explicit line breaks, Roboto, fixed line height and alignment by visible ink after clipping. Use a TextStyle for automatic wrapping.

## High-precision text and OpenType pairs

```csharp
var label = new TextStyle(36, new Rgba(255, 255, 255, 255))
{
    Font = FontFace.Load(fontBytes),
    OpenTypeKerning = true,
    Colour16 = new Rgba64(63145, 62101, 45679, 59213)
};
var measured = Paragraph.Layout("AVATAR", 360, label);
ushort[] transparent = measured.Render16();
var background = new ushort[640 * 120 * 4];
measured.Draw16(background, 640, 120, 24, 10);
```

The renderer integrates glyph coverage directly at 16 bits and composites into straight RGBA16. `Colour16` overrides the eight-bit span colour for high-precision output. Omit it to expand the eight-bit ink. Layout, wrapping, fallback, baselines and decorations are shared. Negative drawing offsets clip to the surface.

For supplied TrueType fonts, set `OpenTypeKerning` to opt into horizontal GPOS kerning. This reads the default language systems of the DFLT and Latin scripts, pair and class positioning (PairPos formats 1 and 2) and extension lookups with a first-glyph X advance and no second record. Pairs without a supported adjustment fall back to legacy kerning. Both adjacent styles must enable the feature. Setting `Kerning = false` disables both paths. The compact embedded Roboto keeps its original advances and size.
