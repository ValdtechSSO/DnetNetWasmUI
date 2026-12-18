# Dnet.Pdf.Rendering

Assembly `Dnet.Pdf.Rendering`. [Index](../README.md)

## PdfPhotoOptimization

```csharp
public static class PdfPhotoOptimization
```

Optional image transcoding backed by the managed photographic codecs.

- `public static PdfImageOptimization OptimizePhotographs(this PdfDocument document, int maxDimension, int quality = 85, CancellationToken cancellation = null)`: Downsamples supported DeviceRGB JPEG and JPEG 2000 objects to smaller JPEG streams. Preserves independent soft-mask grids and skips color-key, embedded-alpha and custom decode cases. Lossy. Review fine detail and transparent edges before distribution.

## PdfPressDocument

```csharp
public sealed class PdfPressDocument
```

Authors new CMYK print artwork in PDF points. Only the controlled resources added through this API are included. Check the finished PDF/X-4 candidate with the print provider's preflight profile.

- `public PdfPressDocument()`: Starts a blank print job.
- `public int PageCount { get; }`: Number of pages already composed.
- `public void AddImage(int page, PdfBox box, int width, int height, ReadOnlySpan<byte> cmyk)`: Places tightly packed 8-bit CMYK samples already in the output color space.
- `public void AddPage(double width = 595, double height = 842)`: Appends a blank page. Supply its full media size including bleed.
- `public void FillPolygon(int page, IReadOnlyList<(double, double)> vertices, PdfCmyk color, string spot = null, double tint = 1, bool overprint = false, double opacity = 1)`: Fills a closed polygon with a nonzero winding rule. Coordinates start at the lower left.
- `public void FillRectangle(int page, PdfBox box, PdfCmyk color, string spot = null, double tint = 1, bool overprint = false, double opacity = 1)`: Fills a rectangle in process color or a named spot ink with the specified process equivalent.
- `public static PdfPressDocument FlowRichText(IReadOnlyList<byte[]> fonts, IEnumerable<PdfParagraph> paragraphs, PdfFlowOptions options = null)`: Starts a print job with selectable, embedded TrueType text in process colors.
- `public byte[] Save(string title, string condition, ReadOnlySpan<byte> cmykProfile, double bleed = 0)`: Embeds a validated output profile and sets a uniform trim inset without changing the working job.

## PdfPreview

```csharp
public sealed class PdfPreview
```

A fixed preview of an input PDF. Create another instance after saving edits.

- `public PdfPreview(byte[] pdf, int capacity = 16777216)`: Reads an unencrypted snapshot. The raster cache and scratch space each have the given limit.
- `public IReadOnlyList<DocumentBlock> LayoutBlocks { get; }`: Recovered reading order, logical text, tables, word cells and source styles. Page numbers start at one. Use zero-based indices into this list and each block's Words for fixed edits.
- `public int PageCount { get; }`: Number of pages in this snapshot.
- `public byte[] ArchiveCopy(ReadOnlySpan<byte> srgb, double scale = 1, CancellationToken cancellation = null)`: Exports an image-only PDF/A-2b candidate using the supplied sRGB ICC profile. Validate the resulting file independently. All original text and structure are discarded.
- `public PdfPreview.OcrSession BeginMultilingualOcr(IReadOnlyList<byte[]> fonts, double scale = 2, int maxDimension = 2400)`: Starts a sequential TSV session with a preferred face and ordered fallback fonts.
- `public PdfPreview.OcrSession BeginOcr(double scale = 2, int maxDimension = 2400)`: Starts a sequential raster export that accepts word positions from Tesseract TSV. Discard the session on failure or cancellation. The source remains untouched.
- `public PdfPreview.OcrSession BeginUnicodeOcr(byte[] trueType, double scale = 2, int maxDimension = 2400)`: Starts a Unicode TSV export. The supplied embeddable TrueType face must cover all accepted words.
- `public byte[] ExportDocx()`: Exports recovered paragraphs, tables and pictures as editable Word content with page breaks. Review reading order, clipped content and pagination before sharing.
- `public byte[] ExportPptx()`: Exports a slide per page with editable text boxes, native tables and raster pictures. Uses unrotated page coordinates. The largest page dimensions define the common slide canvas.
- `public byte[] ExportXlsx()`: Exports one worksheet per page. Recovered cells and text use literal strings, never formulas.
- `public IEnumerable<IReadOnlyList<PdfWordMatch>> FindPhrase(string phrase)`: Returns the word rectangles for each whole phrase on a single page in extracted order. Results are suggestions for review. Punctuation is significant and case is ignored.
- `public IEnumerable<PdfWordMatch> FindWords(string query)`: Suggests locations in the extracted text. Ignores case and returns whole word boxes for substring hits. Does not detect text in pixels or guarantee discovery of sensitive material.
- `public byte[] Flatten(double scale = 1, CancellationToken cancellation = null)`: Exports visible pages to an image-only PDF. All fields, annotations and text become pixels. The output reflects the managed preview, which can differ from other viewers.
- `public byte[] MaskedCopy(int index, ReadOnlySpan<PixelBox> masks, double scale = 1)`: Exports just one page as a new image-only PDF. Rectangles refer to the displayed raster at the given scale. No source PDF objects, text layer, annotations, revisions or document metadata are copied.
- `public byte[] MaskedDocument(IEnumerable<PdfWordMatch> reviewed, double scale = 1, int padding = 2, CancellationToken cancellation = null)`: Rasterizes every page and paints the reviewed rectangles black. Use matches from this snapshot. Inspect the output visually before sharing it. Only supplied regions are covered.
- `public byte[] PrintCopy(string title, string condition, ReadOnlySpan<byte> cmykProfile, double dpi = 144, double bleed = 0, CancellationToken cancellation = null)`: Exports a flattened PDF/X-4 candidate with a CMYK printer profile. The bleed inset is measured in points inside each existing page. No bleed pixels are invented. Verify with a print preflight tool. This operation discards text, spot colors, overprint instructions and structure.
- `public PdfDocument RebuildComposition(byte[] regular, byte[] bold = null, IReadOnlyDictionary<(int, int), string> replacements = null, CancellationToken cancellation = null)`: Reconstructs native marks in paint order, including vector paths, transparency groups, masks, images and positioned text. Use trusted input with permission to reuse embedded fonts. The reader may approximate curves or omit unsupported marks. Interactivity is discarded.
- `public PdfDocument RebuildLayout(byte[] regular, byte[] bold = null, IReadOnlyDictionary<(int, int), string> replacements = null, double backgroundScale = 1, CancellationToken cancellation = null)`: Recreates positioned words with embedded static TrueType faces. Replacement text fits the original word cell. Non-text artwork and artifacts are rendered underneath. Review overlapping content, glyph substitutions and reading order. Forms and signatures do not survive reconstruction.
- `public PdfDocument RebuildWithSourceFonts(byte[] regular, byte[] bold = null, IReadOnlyDictionary<(int, int), string> replacements = null, double backgroundScale = 1, CancellationToken cancellation = null)`: Rebuilds unchanged words with their original embedded static TrueType subsets, glyph IDs, positions and advances when available. Supply fallback faces for edits and unsupported fonts. Use only with trusted files whose fonts may be redistributed. Whole font streams can survive edits.
- `public PdfRedactionResult RedactWords(IEnumerable<PdfWordMatch> reviewed, byte[] regular, double paddingPoints = 1, double rasterScale = 2, CancellationToken cancellation = null)`: Removes reviewed whole words and intersecting words from a new, unsigned copy. Rebuilds simple paths and selectable text with a caller-provided font. Complex pages use masked pixels. Verify all regions visually. Does not discover other copies of the information.
- `public PdfDocument ReflowLayout(byte[] regular, byte[] bold = null, PdfFlowOptions options = null, IReadOnlyDictionary<int, string> replacements = null)`: Infers paragraphs from reading-order blocks and paginates them in a new layout. Tables become text and pictures are omitted by default. RecoverGraphics retains supported grids and rasters. Replacement keys are zero-based LayoutBlocks indices. Supply a second face for headings and bold text.
- `public RenderedPage Render(int index, double scale = 1, PageRegion? region = null)`: Renders a zero-based page, optionally limited to a rectangle in unrotated pixels.
- `public PdfDocument RewriteParagraph(IReadOnlyList<int> blocks, DocumentBox area, string text, byte[] regular, byte[] bold = null, double? fontSize = null, double lineSpacing = 1.2, CancellationToken cancellation = null)`: Replaces selected LayoutBlocks on one page as a single paragraph in a top-left, unrotated rectangle in points. Preserves surrounding composition and wraps at word boundaries. Fails on overflow or overlap with other text. Review graphics and reading order. Not redaction.
- `public byte[] SearchableCopy(int index, PdfRecognizer recognize, double scale = 1, byte? threshold = null)`: Creates a new one-page PDF from the raster and a provider-supplied invisible search layer. Set a threshold for binary recognition input. Original page objects are discarded.
- `public byte[] SearchableDocument(PdfRecognizer recognize, double scale = 1, byte? threshold = null, CancellationToken cancellation = null)`: Runs a provider once per page and creates a raster copy with invisible text. Empty provider results preserve blank or unrecognized pages.
- `public byte[] SearchableMultilingualDocument(PdfRecognizer recognize, IReadOnlyList<byte[]> fonts, double scale = 1, byte? threshold = null, CancellationToken cancellation = null)`: Exports provider lines in logical order with bidirectional shaping and up to sixteen fallback TrueType fonts in preference order. Only faces used by the search layer are embedded.
- `public byte[] SearchableUnicodeDocument(PdfRecognizer recognize, byte[] trueType, double scale = 1, byte? threshold = null, CancellationToken cancellation = null)`: Creates a searchable raster PDF with a shared embeddable TrueType face for Unicode recognition results. Unsupported glyphs fail the export.
- `public RenderedPage Thumbnail(int index, int longSide = 160)`: Renders a proportional thumbnail with a long side of 16 to 1024 pixels. Page rotation is respected.

## PdfPreview.OcrSession

```csharp
public sealed class PdfPreview.OcrSession
```

One-page-at-a-time bridge for asynchronous OCR providers. Coordinates refer to the supplied PNG.

- `public int Completed { get; }`: Number of pages successfully processed.
- `public int Words { get; }`: Number of accepted words across all pages.
- `public int AcceptTsv(string tsv, double minConfidence = 30)`: Adds printable words (Latin-1 by default) from level 5 TSV rows. Filters uncertain words and reports their absence through the accepted word count. Empty pages remain in the output.
- `public byte[] Finish()`: Writes the new image PDF with invisible searchable text after processing every page.
- `public byte[] NextPng()`: Renders the next page. Call AcceptTsv before requesting another page.

## PdfRecognizer

```csharp
public delegate IReadOnlyList<RecognizedLine> PdfRecognizer(ReadOnlySpan<byte> pixels, int width, int height)
```

Optional local OCR provider. Pixels are top-down gray8 and are borrowed only during this call.

## PdfRedactionResult

```csharp
public sealed record PdfRedactionResult
```

A new standalone PDF and the zero-based pages that required rasterization.

- `public PdfRedactionResult(byte[] Content, IReadOnlyList<int> RasterizedPages)`: A new standalone PDF and the zero-based pages that required rasterization.
- `public byte[] Content { get; init; }`
- `public IReadOnlyList<int> RasterizedPages { get; init; }`

## PdfTemplateRecognizer

```csharp
public sealed class PdfTemplateRecognizer
```

Local recognition for high-contrast, separated glyphs in a known typeface. Train with individual gray8 examples. Rows and glyphs must be separated by white space. Unknown or ambiguous glyphs are returned as question marks.

- `public PdfTemplateRecognizer(byte threshold = 127)`: Local recognition for high-contrast, separated glyphs in a known typeface. Train with individual gray8 examples. Rows and glyphs must be separated by white space. Unknown or ambiguous glyphs are returned as question marks.
- `public void Learn(char character, ReadOnlySpan<byte> pixels, int width, int height)`: Sets a single printable Latin-1 template. The original pixel buffer is never retained.
- `public IReadOnlyList<RecognizedLine> Recognize(ReadOnlySpan<byte> pixels, int width, int height)`: Recognizes rows in a top-down gray8 image. Can be passed directly to SearchableDocument.

## PdfViewer

```csharp
public sealed class PdfViewer
```

Reusable viewer state for a PDF snapshot. Page indices start at zero.

- `public PdfViewer(byte[] pdf, int capacity = 16777216)`: Creates a viewer with a bounded render cache.
- `public int PageIndex { get; }`: Last successfully rendered page index.
- `public PdfPreview Preview { get; }`: Read-only snapshot for search, regional rendering and export.
- `public double Scale { get; }`: Last successfully rendered scale in pixels per point.
- `public int FindNextPage(string query, int? after = null)`: Finds the next page matching a word, wrapping to the first page. Returns -1 if absent.
- `public RenderedPage Navigate(int index, double scale = 1)`: Renders a page and commits navigation only after successful rendering.

## PdfWordMatch

```csharp
public struct PdfWordMatch : IEquatable<PdfWordMatch>
```

A word located on a zero-based page. Bounds are fractions of the rotated display from the top left.

- `public PdfWordMatch(int PageIndex, string Text, double Left, double Top, double Right, double Bottom)`: A word located on a zero-based page. Bounds are fractions of the rotated display from the top left.
- `public double Bottom { get; init; }`
- `public double Left { get; init; }`
- `public int PageIndex { get; init; }`
- `public double Right { get; init; }`
- `public string Text { get; init; }`
- `public double Top { get; init; }`
- `public PixelBox Bounds(int width, int height, int padding = 0)`: Rounds outwards to rendered pixels, optionally adding padding on each side.

## PixelBox

```csharp
public struct PixelBox : IEquatable<PixelBox>
```

Top-left pixel rectangle on the rendered, rotated page.

- `public PixelBox(int X, int Y, int Width, int Height)`: Top-left pixel rectangle on the rendered, rotated page.
- `public int Height { get; init; }`
- `public int Width { get; init; }`
- `public int X { get; init; }`
- `public int Y { get; init; }`

## RecognizedLine

```csharp
public struct RecognizedLine : IEquatable<RecognizedLine>
```

Recognized text at a top-left pixel rectangle. Use a Unicode export for text outside Latin-1.

- `public RecognizedLine(string Text, PixelBox Bounds)`: Recognized text at a top-left pixel rectangle. Use a Unicode export for text outside Latin-1.
- `public PixelBox Bounds { get; init; }`
- `public string Text { get; init; }`
