# Dnet.Image.Typography

Measure and render styled bidirectional paragraphs on .NET 10 and NetWasm. The package depends only on Dnet.Image. It shares the core's embedded Roboto and rasterizer. Applications can supply additional fonts at runtime.

## Variable and colour fonts

```csharp
var face = FontFace.Load(bytes, new Dictionary<string, float> { ["wght"] = 650 }, palette: 0);
var style = new TextStyle(32, new Rgba(20, 20, 20, 255)) { Font = face };
var image = Paragraph.Layout(text, 480, style).Render();
```

Inspect `FontFace.Axes` and `PaletteCount` before selecting coordinates. The reader accepts TrueType fvar and gvar outlines, shared and private point sets, intermediate regions, avar v1 remapping and contour interpolation. Width changes use horizontal phantom points. HVAR, MVAR, CFF2 and variation-dependent layout substitutions are outside the implementation.

Colour glyphs use COLR v0 layers and a bounded subset of [COLR v1](https://learn.microsoft.com/en-us/typography/opentype/spec/colr) with CPAL palettes and foreground ink. The renderer supports glyph outlines, solid paints, linear, concentric radial and sweep gradients, layer lists, referenced colour glyphs, affine transforms, translation, scale, rotation and source-over composition. Both RGBA8 and RGBA16 use the same gradient colours with depth-specific outline coverage. A graph may contain up to 1,024 visits, 256 painted layers and 32 nested edges. Unsupported paint types can fail at render time. ClipList bounds, nested glyph clips, variable paint data, other composite operators, bitmap strikes and SVG glyphs are outside the subset. Unicode cmap format 14 non-default mappings can select variants.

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

Each `FontFace` keeps the coverage of recently drawn glyphs, up to 2 MiB, so text that repeats a glyph at the same size does not rasterize it again. The pixels are the same either way, and a face can still be shared between threads.

## Load a custom font

Both `FontFace.Load` overloads detect standalone TrueType, [WOFF](https://www.w3.org/TR/WOFF/) and [WOFF2](https://www.w3.org/TR/WOFF2/) by signature. The reader handles zlib, Brotli, transformed glyf/loca and hmtx tables. Supply TrueType outlines in a single face. Collections, CFF and CFF2 are unsupported. The input, decompressed table stream and reconstructed font each have a 64 MiB limit. Multiple buffers can coexist during loading. The reader consumes the glyph data for rendering and skips web metadata, private data and checksum validation.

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

## International text

```csharp
var style = new TextStyle(32, new Rgba(15, 23, 45, 255))
{
    Font = FontFace.Load(arabicFontBytes),
    Fallback = FontFace.Default
};
var layout = Paragraph.Layout("مرحبا (ABC) 42", 480, style, new ParagraphOptions
{
    Direction = TextDirection.Auto,
    Alignment = TextAlignment.Start
});
TextGlyph firstVisualGlyph = layout.GetGlyph(0);
var pixels = layout.Render();
```

Auto uses the first strong letter of each paragraph, defaulting to left-to-right. Wrapped lines retain that direction. Use `TextDirection.LeftToRight` or `TextDirection.RightToLeft` to override it. Start and End alignment follow the paragraph direction. Left and Right remain physical. Each line's Text is in logical order. GetGlyph exposes the visual stream with UTF-16 offsets into the original concatenated runs. A ligature spans its source characters. A synthetic ellipsis has index -1. Attached marks can overlap the range of their ligature.

Supply a TrueType font with suitable glyphs and tables. The embedded Roboto has no Arabic coverage or substitution tables. The renderer implements a subset of [Unicode bidirectional layout](https://www.unicode.org/reports/tr9/) for Latin, Hebrew and Arabic text. It handles European and Arabic-Indic digits, common mirrored pairs, directional marks and bounded directional isolates. Explicit embedding and override controls are hidden and do not change levels. Rare punctuation, other scripts and very deep nesting may produce different results from a full Unicode implementation.

For the default language system of the selected script, supported [GSUB](https://learn.microsoft.com/en-us/typography/opentype/spec/gsub) substitutions are single, ligature and extension lookups. The renderer selects contextual Arabic forms, respects ZWJ and ZWNJ, and applies supported ccmp, rlig, liga and clig substitutions. At most 16 adjacent elements are inspected per ligature. Set `StandardLigatures = false` to disable liga and clig. Required substitutions remain enabled. Arabic vowel marks can use GPOS mark-to-base and mark-to-ligature anchors. The first run of a text element supplies its style.

Set `TextStyle.SmallCaps` for smcp and `TextStyle.TabularFigures` for tnum. Both request single substitutions only and keep the original Unicode source cluster. GPOS mkmk supports mark-to-mark anchors for adjacent marks in a cluster. Contextual lookup programs, cursive positioning, full script-specific normalization, colour bitmap glyphs and hinting are outside this subset. Use precomposed accented characters when possible. Fonts relying on unsupported lookups can render differently.

## Layout rules

- The styled overloads wrap at spaces and hyphens by default. Long words can break between Unicode text elements. Choose `TextWrap.Character` to break at any text element or `TextWrap.None` to retain only explicit breaks. CR, LF and CRLF preserve blank lines. Tabs advance by four spaces.
- Font size is the pixel distance from ascender to descender, up to 4,096 pixels. The line box includes one eighth of each font size above and below, expanded to fit mixed sizes and baseline shifts. Positive shifts raise text. LineGap adds pixels between lines.
- LetterSpacing applies between text elements. WordSpacing changes the advance of ordinary spaces. Kerning uses adjacent glyph pairs of the same size and face. Underline and Strikethrough use the span colour.
- Alignment uses advances. Justification expands spaces in automatically wrapped lines. The final justified line of each paragraph aligns to the leading edge. Glyph overhangs at image edges are clipped.
- MaxLines defaults to zero for unlimited lines. Ellipsis replaces the trailing text of a truncated line with U+2026 when it fits. A single text element wider than the surface can be clipped.
- The original `Paragraph.Render(text, width, fontSize, colour, alignment, lineGap)` overload keeps explicit line breaks, Roboto, fixed line height and alignment by visible ink after clipping for the original alignment values. Start and End route through styled layout. Use a TextStyle for automatic wrapping.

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
