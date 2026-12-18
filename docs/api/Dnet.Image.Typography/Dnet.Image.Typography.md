# Dnet.Image.Typography

Assembly `Dnet.Image.Typography`. [Index](../README.md)

## FontAxis

```csharp
public struct FontAxis : IEquatable<FontAxis>
```

A TrueType design axis, expressed in unnormalized design units.

- `public FontAxis(string Tag, float Minimum, float Default, float Maximum)`: A TrueType design axis, expressed in unnormalized design units.
- `public float Default { get; init; }`
- `public float Maximum { get; init; }`
- `public float Minimum { get; init; }`
- `public string Tag { get; init; }`

## FontFace

```csharp
public sealed class FontFace
```

A reusable immutable font with horizontal metrics and TrueType outlines. Each face keeps up to 2 MiB of glyph coverage from recent text for later draws.

- `public ReadOnlySpan<FontAxis> Axes { get; }`: Available design axes in the font's axis order.
- `public static FontFace Default { get; }`: The regular Roboto face embedded in the Dnet.Image core.
- `public int PaletteCount { get; }`: Number of available colour palettes.
- `public static FontFace Load(ReadOnlySpan<byte> bytes)`: Copy a standalone TrueType, WOFF or WOFF2 face with TrueType outlines. Outline decoding is deferred until rendering.
- `public static FontFace Load(ReadOnlySpan<byte> bytes, IReadOnlyDictionary<string, float> variations, int palette = 0)`: Load a TrueType instance with design coordinates such as wght and a zero-based CPAL palette.
- `public bool Supports(int scalar)`: Check whether a Unicode scalar has its own mapping in this face.

## Paragraph

```csharp
public static class Paragraph
```

Measure and render multiline text on transparent backgrounds.

- `public static TextLayout Layout(ReadOnlySpan<TextRun> runs, int width, ParagraphOptions options = null)`: Measure mixed styles on shared baselines, preserving text elements across line breaks.
- `public static TextLayout Layout(string text, int width, TextStyle style, ParagraphOptions options = null)`: Measure a styled paragraph without allocating a pixel buffer.
- `public static RgbaImage Render(ReadOnlySpan<TextRun> runs, int width, ParagraphOptions options = null)`: Render a paragraph containing multiple styled spans.
- `public static RgbaImage Render(string text, int width, TextStyle style, ParagraphOptions options = null)`: Render a styled paragraph with automatic wrapping by default.
- `public static RgbaImage Render(string text, int width, float fontSize, Rgba colour, TextAlignment alignment = 0, int lineGap = 0)`: Render explicit line breaks at a fixed width. Lines are clipped to the width before ink alignment. Blank lines retain their height.

## ParagraphOptions

```csharp
public sealed record ParagraphOptions
```

Paragraph layout settings. Defaults to word wrapping with no line limit.

- `public ParagraphOptions()`
- `public TextAlignment Alignment { get; init; }`: Alignment of each line's typographic advance.
- `public TextDirection Direction { get; init; }`: Base paragraph direction. The default uses the first strong character.
- `public bool Ellipsis { get; init; }`: End a truncated line with an ellipsis if the marker fits.
- `public int LineGap { get; init; }`: Extra vertical pixels between lines.
- `public int MaxLines { get; init; }`: Maximum visible lines, or zero for unlimited lines.
- `public TextWrap Wrap { get; init; }`: Automatic wrapping strategy.

## TextAlignment

```csharp
public enum TextAlignment
```

Horizontal alignment of paragraph lines.

- `Center = 1`: Centre the ink horizontally.
- `End = 5`: Align with the trailing edge of the paragraph.
- `Justify = 3`: Distribute spare width over spaces in automatically wrapped lines.
- `Left = 0`: Align ink with the left edge.
- `Right = 2`: Align ink with the right edge.
- `Start = 4`: Align with the leading edge of the paragraph.

## TextDirection

```csharp
public enum TextDirection
```

Base reading direction for each hard-break-delimited paragraph.

- `Auto = 0`: Follow the first strong letter, defaulting to left-to-right.
- `LeftToRight = 1`: Left-to-right paragraph with embedded right-to-left runs.
- `RightToLeft = 2`: Right-to-left paragraph with embedded left-to-right runs.

## TextGlyph

```csharp
public struct TextGlyph : IEquatable<TextGlyph>
```

One positioned glyph in visual order. Source indices and lengths count UTF-16 code units. A synthetic ellipsis has index -1.

- `public TextGlyph(int GlyphId, int SourceIndex, int SourceLength, float X, float Baseline, float Advance)`: One positioned glyph in visual order. Source indices and lengths count UTF-16 code units. A synthetic ellipsis has index -1.
- `public float Advance { get; init; }`
- `public float Baseline { get; init; }`
- `public int GlyphId { get; init; }`
- `public int SourceIndex { get; init; }`
- `public int SourceLength { get; init; }`
- `public float X { get; init; }`

## TextLayout

```csharp
public sealed class TextLayout
```

A measured paragraph. Repeated renders produce independent RGBA images.

- `public int GlyphCount { get; }`: Number of positioned glyphs after substitution and bidirectional ordering.
- `public int Height { get; }`: Height of all visible lines including gaps.
- `public bool IsTruncated { get; }`: Whether a line limit or horizontal overflow hides content.
- `public ReadOnlySpan<TextLine> Lines { get; }`: Measured lines, in reading order.
- `public int Width { get; }`: Requested image width in pixels.
- `public void Draw16(Span<ushort> pixels, int width, int height, int x = 0, int y = 0)`: Composite this layout over an existing RGBA16 canvas with clipping and full-precision glyph coverage.
- `public TextGlyph GetGlyph(int index)`: Read a positioned glyph without exposing the internal storage.
- `public RgbaImage Render()`: Rasterize this layout on a new transparent surface, blending overlapping glyphs source-over.
- `public ushort[] Render16()`: Render into a new transparent interleaved RGBA16 buffer.

## TextLine

```csharp
public struct TextLine : IEquatable<TextLine>
```

Text and measured line box in image coordinates, including the absolute baseline.

- `public TextLine(string Text, float Left, int Top, float Width, int Height, int Baseline)`: Text and measured line box in image coordinates, including the absolute baseline.
- `public int Baseline { get; init; }`
- `public TextDirection Direction { get; init; }`: Resolved paragraph direction shared by its wrapped lines.
- `public int Height { get; init; }`
- `public float Left { get; init; }`
- `public string Text { get; init; }`
- `public int Top { get; init; }`
- `public float Width { get; init; }`

## TextRun

```csharp
public struct TextRun : IEquatable<TextRun>
```

A span of text with one style. Adjacent spans share line breaks and baselines.

- `public TextRun(string Text, TextStyle Style)`: A span of text with one style. Adjacent spans share line breaks and baselines.
- `public TextStyle Style { get; init; }`
- `public string Text { get; init; }`

## TextStyle

```csharp
public sealed record TextStyle
```

Style of one span of text. Dimensions are in pixels.

- `public TextStyle(float FontSize, Rgba Colour)`: Style of one span of text. Dimensions are in pixels.
- `public float BaselineShift { get; init; }`: Positive values raise the span relative to the common baseline.
- `public Rgba Colour { get; init; }`
- `public Rgba64? Colour16 { get; init; }`: Optional full-precision ink used by RGBA16 renderers instead of Colour.
- `public FontFace Fallback { get; init; }`: Optional secondary face for missing characters.
- `public FontFace Font { get; init; }`: Primary typeface. Defaults to the embedded Roboto.
- `public float FontSize { get; init; }`
- `public bool Kerning { get; init; }`: Apply horizontal pairs from the font's legacy kern table.
- `public float LetterSpacing { get; init; }`: Extra space between text elements, excluding line ends.
- `public bool OpenTypeKerning { get; init; }`: Use supported OpenType GPOS pair positioning in preference to the legacy kern table.
- `public bool SmallCaps { get; init; }`: Request small capitals through the font's smcp single substitutions.
- `public bool StandardLigatures { get; init; }`: Enable standard OpenType ligatures in supplied fonts. Required Arabic ligatures remain active.
- `public bool Strikethrough { get; init; }`: Draw a rule through the text.
- `public bool TabularFigures { get; init; }`: Request tabular figures through the font's tnum single substitutions.
- `public bool Underline { get; init; }`: Draw a rule below the baseline.
- `public float WordSpacing { get; init; }`: Extra advance for each regular space.

## TextWrap

```csharp
public enum TextWrap
```

Automatic line breaking for a paragraph. Explicit newlines are always preserved.

- `Character = 2`: Allow a break between any two text elements.
- `None = 0`: Clip long lines at the image edges.
- `Word = 1`: Prefer spaces and hyphens, breaking long words at text element boundaries.
