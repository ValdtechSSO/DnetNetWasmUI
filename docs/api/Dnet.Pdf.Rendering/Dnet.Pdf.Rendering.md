# Dnet.Pdf.Rendering

Assembly `Dnet.Pdf.Rendering`. [Index](../README.md)

## PdfAlignedDifference

```csharp
public sealed record PdfAlignedDifference
```

One aligned pair. A null index indicates an insertion or deletion. Difference.PageIndex is the row index in the comparison. Source indices start at zero.

- `public PdfAlignedDifference(int? BeforeIndex, int? AfterIndex, PdfPageDifference Difference)`: One aligned pair. A null index indicates an insertion or deletion. Difference.PageIndex is the row index in the comparison. Source indices start at zero.
- `public int? AfterIndex { get; init; }`
- `public int? BeforeIndex { get; init; }`
- `public PdfPageDifference Difference { get; init; }`

## PdfOcrRequest

```csharp
public sealed record PdfOcrRequest
```

Local OCR request with a zero-based page, language codes and a page PNG. The provider returns level-five Tesseract TSV words.

- `public PdfOcrRequest(int PageIndex, IReadOnlyList<string> Languages, ReadOnlyMemory<byte> Png)`: Local OCR request with a zero-based page, language codes and a page PNG. The provider returns level-five Tesseract TSV words.
- `public IReadOnlyList<string> Languages { get; init; }`
- `public int PageIndex { get; init; }`
- `public ReadOnlyMemory<byte> Png { get; init; }`

## PdfPageDifference

```csharp
public sealed record PdfPageDifference
```

One positional page comparison. Missing pages have null text. The optional PNG highlights changed pixels in red on a white background. Bounds refer to the top-left display raster.

- `public PdfPageDifference(int PageIndex, string BeforeText, string AfterText, bool StructureChanged, int Width, int Height, int ChangedPixels, PixelBox? Bounds, byte[] DifferencePng)`: One positional page comparison. Missing pages have null text. The optional PNG highlights changed pixels in red on a white background. Bounds refer to the top-left display raster.
- `public string AfterText { get; init; }`
- `public string BeforeText { get; init; }`
- `public PixelBox? Bounds { get; init; }`
- `public bool Changed { get; }`: Whether any of the three comparisons found a difference.
- `public int ChangedPixels { get; init; }`
- `public byte[] DifferencePng { get; init; }`
- `public int Height { get; init; }`
- `public int PageIndex { get; init; }`
- `public bool StructureChanged { get; init; }`
- `public bool TextChanged { get; }`: Whether recovered text differs, including an added or removed page.
- `public int Width { get; init; }`

## PdfPageView

```csharp
public sealed record PdfPageView
```

One independent rendering attempt. Null pixels mean the page was unavailable. Always display the notices alongside partial artwork.

- `public PdfPageView(RenderedPage Image, IReadOnlyList<PdfPreviewNotice> Notices)`: One independent rendering attempt. Null pixels mean the page was unavailable. Always display the notices alongside partial artwork.
- `public RenderedPage Image { get; init; }`
- `public IReadOnlyList<PdfPreviewNotice> Notices { get; init; }`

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
- `public IEnumerable<PdfAlignedDifference> CompareAlignedPages(PdfPreview other, double scale = 1, byte tolerance = 0, bool includeMap = false, CancellationToken cancellation = null)`: Aligns pages using exact nonempty text that occurs once on each side. Uses an ordered subset of those matches and pairs intervening pages by position. Repeated, moved or image-only pages can be ambiguous. Pixels and geometry are always compared.
- `public IEnumerable<PdfPageDifference> ComparePages(PdfPreview other, double scale = 1, byte tolerance = 0, bool includeMap = false, CancellationToken cancellation = null)`: Compares corresponding pages in order. The threshold is an inclusive per-channel tolerance. Pixels outside either page count as changed. Enumerate lazily to bound image memory.
- `public byte[] ExportDocx()`: Exports recovered paragraphs, tables and pictures as editable Word content with page breaks. Review reading order, clipped content and pagination before sharing.
- `public byte[] ExportPptx()`: Exports a slide per page with editable text boxes, native tables and raster pictures. Uses unrotated page coordinates. The largest page dimensions define the common slide canvas.
- `public byte[] ExportXlsx()`: Exports one worksheet per page. Recovered cells and text use literal strings, never formulas.
- `public IEnumerable<IReadOnlyList<PdfWordMatch>> FindPhrase(string phrase)`: Returns the word rectangles for each whole phrase on a single page in extracted order. Results are suggestions for review. Punctuation is significant and case is ignored.
- `public IEnumerable<PdfWordMatch> FindWords(string query)`: Suggests locations in the extracted text. Ignores case and returns whole word boxes for substring hits. Does not detect text in pixels or guarantee discovery of sensitive material.
- `public byte[] Flatten(double scale = 1, CancellationToken cancellation = null)`: Exports visible pages to an image-only PDF. All fields, annotations and text become pixels. The output reflects the managed preview, which can differ from other viewers.
- `public byte[] MaskedCopy(int index, ReadOnlySpan<PixelBox> masks, double scale = 1)`: Exports just one page as a new image-only PDF. Rectangles refer to the displayed raster at the given scale. No source PDF objects, text layer, annotations, revisions or document metadata are copied.
- `public byte[] MaskedDocument(IEnumerable<PdfWordMatch> reviewed, double scale = 1, int padding = 2, CancellationToken cancellation = null)`: Rasterizes every page and paints the reviewed rectangles black. Use matches from this snapshot. Inspect the output visually before sharing it. Only supplied regions are covered.
- `public static Task<PdfPreview> OpenProgressiveAsync(Stream source, Action<RenderedPage> firstPage, long? length = null, double scale = 1, int maxBytes = 134217728, CancellationToken cancellation = null)`: Reads an unencrypted PDF from the current stream position without seeking. Delivers a provisional page as soon as the first linearized section is available, before reading the remaining bytes. The final snapshot supersedes it. Leave the stream open and discard provisional output if cancellation, a short transfer or final parsing fails.
- `public byte[] PrintCopy(string title, string condition, ReadOnlySpan<byte> cmykProfile, double dpi = 144, double bleed = 0, CancellationToken cancellation = null)`: Exports a flattened PDF/X-4 candidate with a CMYK printer profile. The bleed inset is measured in points inside each existing page. No bleed pixels are invented. Verify with a print preflight tool. This operation discards text, spot colors, overprint instructions and structure.
- `public PdfDocument RebuildComposition(byte[] regular, byte[] bold = null, IReadOnlyDictionary<(int, int), string> replacements = null, CancellationToken cancellation = null)`: Reconstructs native marks in paint order, including vector paths, transparency groups, masks, images and positioned text. Use trusted input with permission to reuse embedded fonts. The reader may approximate curves or omit unsupported marks. Interactivity is discarded.
- `public PdfDocument RebuildLayout(byte[] regular, byte[] bold = null, IReadOnlyDictionary<(int, int), string> replacements = null, double backgroundScale = 1, CancellationToken cancellation = null)`: Recreates positioned words with embedded static TrueType faces. Replacement text fits the original word cell. Non-text artwork and artifacts are rendered underneath. Review overlapping content, glyph substitutions and reading order. Forms and signatures do not survive reconstruction.
- `public PdfDocument RebuildWithSourceFonts(byte[] regular, byte[] bold = null, IReadOnlyDictionary<(int, int), string> replacements = null, double backgroundScale = 1, CancellationToken cancellation = null)`: Rebuilds unchanged words with their original embedded static TrueType subsets, glyph IDs, positions and advances when available. Supply fallback faces for edits and unsupported fonts. Use only with trusted files whose fonts may be redistributed. Whole font streams can survive edits.
- `public Task<byte[]> RecognizeLocalAsync(IReadOnlyList<string> languages, IReadOnlyList<byte[]> fonts, Func<PdfOcrRequest, CancellationToken, Task<string>> recognize, double minConfidence = 30, Action<int, int> progress = null, CancellationToken cancellation = null)`: Runs a caller-supplied local TSV engine serially with Unicode fallback fonts. Reports completed pages and accepted words. Cancellation or failure discards partial output.
- `public Task<byte[]> RecognizeTesseractAsync(string executable, string modelDirectory, IReadOnlyList<string> languages, IReadOnlyList<byte[]> fonts, double minConfidence = 30, Action<int, int> progress = null, CancellationToken cancellation = null, int secondsPerPage = 60)`: Runs a caller-selected local Tesseract executable, one page at a time through pipes. The caller controls the trusted executable and local model directory. No temporary page files.
- `public PdfRedactionResult RedactWords(IEnumerable<PdfWordMatch> reviewed, byte[] regular, double paddingPoints = 1, double rasterScale = 2, CancellationToken cancellation = null)`: Removes reviewed whole words and intersecting words from a new, unsigned copy. Rebuilds simple paths and selectable text with a caller-provided font. Complex pages use masked pixels. Verify all regions visually. Does not discover other copies of the information.
- `public PdfDocument ReflowEditedLayout(byte[] regular, PdfFlowOptions options, IReadOnlyDictionary<int, string> paragraphs = null, IReadOnlyDictionary<(int, int, int), string> cells = null, byte[] bold = null)`: Reflows recovered paragraphs, tables and pictures as a new document. Edits use zero-based LayoutBlocks and cell coordinates. Small images beside text float on either or both sides regardless of paint order. Unmatched images stay in reading order. Forms, vector decorations and signatures are not copied.
- `public PdfDocument ReflowLayout(byte[] regular, byte[] bold = null, PdfFlowOptions options = null, IReadOnlyDictionary<int, string> replacements = null)`: Infers paragraphs from reading-order blocks and paginates them in a new layout. Tables become text and pictures are omitted by default. RecoverGraphics retains supported grids and rasters. Replacement keys are zero-based LayoutBlocks indices. Supply a second face for headings and bold text.
- `public RenderedPage Render(int index, double scale = 1, PageRegion? region = null)`: Renders a zero-based page, optionally limited to a rectangle in unrotated pixels.
- `public static RenderedPage RenderPage(Stream source, int index, double scale = 1, PageRegion? region = null, CancellationToken cancellation = null)`: Rasterizes only the requested zero-based page, without building a searchable snapshot. The seekable input starts at its current position and is restored on return. Limits are 1792 MiB of input and 128 MiB of physical reads. Unselected page contents are not validated.
- `public PdfDocument RewriteParagraph(IReadOnlyList<int> blocks, DocumentBox area, string text, byte[] regular, byte[] bold = null, double? fontSize = null, double lineSpacing = 1.2, CancellationToken cancellation = null)`: Replaces selected LayoutBlocks on one page as a single paragraph in a top-left, unrotated rectangle in points. Preserves surrounding composition and wraps at word boundaries. Fails on overflow or overlap with other text. Review graphics and reading order. Not redaction.
- `public bool SameStructure(PdfPreview other)`: Compares page count, outline destinations, field definitions and the recovered tag hierarchy. Use ComparePages for per-page geometry, text and pixels.
- `public static IEnumerable<IReadOnlyList<PdfWordMatch>> SearchPages(Stream source, string query, int firstPage = 0, int pageCount = 2147483647, CancellationToken cancellation = null)`: Searches up to pageCount pages from a zero-based start. A single term matches substrings, multiple terms match whole consecutive words on one page. Holds the stream position during enumeration and restores it on disposal. Uses the same input and physical read budgets as RenderPage.
- `public byte[] SearchableCopy(int index, PdfRecognizer recognize, double scale = 1, byte? threshold = null)`: Creates a new one-page PDF from the raster and a provider-supplied invisible search layer. Set a threshold for binary recognition input. Original page objects are discarded.
- `public byte[] SearchableDocument(PdfRecognizer recognize, double scale = 1, byte? threshold = null, CancellationToken cancellation = null)`: Runs a provider once per page and creates a raster copy with invisible text. Empty provider results preserve blank or unrecognized pages.
- `public byte[] SearchableMultilingualDocument(PdfRecognizer recognize, IReadOnlyList<byte[]> fonts, double scale = 1, byte? threshold = null, CancellationToken cancellation = null)`: Exports provider lines in logical order with bidirectional shaping and up to sixteen fallback TrueType fonts in preference order. Only faces used by the search layer are embedded.
- `public byte[] SearchableUnicodeDocument(PdfRecognizer recognize, byte[] trueType, double scale = 1, byte? threshold = null, CancellationToken cancellation = null)`: Creates a searchable raster PDF with a shared embeddable TrueType face for Unicode recognition results. Unsupported glyphs fail the export.
- `public RenderedPage Thumbnail(int index, int longSide = 160)`: Renders a proportional thumbnail with a long side of 16 to 1024 pixels. Page rotation is respected.
- `public static RenderedPage TryRenderFirstPage(ReadOnlySpan<byte> prefix, double scale = 1, long? fileLength = null)`: Renders the first page from a received prefix of a classic linearized document. Returns null for incomplete or unsupported inputs. This preview is provisional. Replace it with a fresh preview of the validated complete file when the transfer finishes.
- `public static void WritePagePng(Stream source, int index, Stream destination, double scale = 1, CancellationToken cancellation = null)`: Encodes one zero-based page directly to a writable PNG destination. Uses the same input constraints as RenderPage. Both streams remain open. Discard partial output on failure or cancellation.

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

## PdfPreviewNotice

```csharp
public sealed record PdfPreviewNotice
```

A bounded, content-free preview diagnostic. Page indices start at zero. A null page refers to the document. Object IDs refer to the current graph, except structural recovery notices, which use original IDs.

- `public PdfPreviewNotice(string Code, int? PageIndex, int? ObjectId)`: A bounded, content-free preview diagnostic. Page indices start at zero. A null page refers to the document. Object IDs refer to the current graph, except structural recovery notices, which use original IDs.
- `public string Code { get; init; }`
- `public int? ObjectId { get; init; }`
- `public int? PageIndex { get; init; }`

## PdfReadOnlyPreview

```csharp
public sealed class PdfReadOnlyPreview
```

Isolated, read-only rendering for unsigned, unencrypted, non-XFA inputs. No edit, extraction, signing or export operations. Never use partial artwork to validate redactions or determine whether the document is complete.

- `public PdfReadOnlyPreview(byte[] pdf, bool recoverStructure = false)`: Opens a private snapshot. Explicit structural recovery may reconstruct a single damaged classic revision in page-tree order, losing forms, annotations and metadata. No password, signature or permission checks are bypassed.
- `public IReadOnlyList<PdfPreviewNotice> Notices { get; }`: Document-wide notices, including structural losses. Also included in every page result.
- `public int PageCount { get; }`: Number of available pages in logical order, after any structural recovery.
- `public PdfPageView Render(int index, double scale = 1, CancellationToken cancellation = null)`: Builds only the requested page. Bad resources are reported once per code and object. Unsafe page boundaries produce a null image. Argument errors, cancellation and raster size limits propagate to the caller.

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

## PdfViewportPage

```csharp
public sealed record PdfViewportPage
```

One rendered page in a virtual viewport. Page indices start at zero.

- `public PdfViewportPage(int Index, bool Visible, RenderedPage Image)`: One rendered page in a virtual viewport. Page indices start at zero.
- `public RenderedPage Image { get; init; }`
- `public int Index { get; init; }`
- `public bool Visible { get; init; }`

## PdfVirtualViewer

```csharp
public sealed class PdfVirtualViewer
```

Indexes an unsigned PDF once and builds display artwork only for requested pages. Single-threaded. The byte limit covers cached RGBA buffers, excluding the source, scratch and caller references.

- `public PdfVirtualViewer(byte[] pdf, int capacity = 16777216)`: Creates a viewer with a bounded least-recently-used cache. Zero disables caching.
- `public long CacheHits { get; }`: Successful cache lookups since construction.
- `public int CachedBytes { get; }`: Bytes held by the cached page rasters.
- `public int CachedPages { get; }`: Number of cached page and scale combinations.
- `public int PageCount { get; }`: Total number of pages in the source.
- `public long RenderCount { get; }`: Successful rasterizations since construction.
- `public void ClearCache()`: Drops cached rasters without invalidating previously returned images.
- `public RenderedPage Render(int index, double scale = 1, CancellationToken cancellation = null)`: Renders one zero-based page at the specified pixels per point.
- `public IEnumerable<IReadOnlyList<PdfWordMatch>> Search(string query, int firstPage = 0, int? pageCount = null, CancellationToken cancellation = null)`: Searches a page range in reading order without populating the raster cache. Each hit contains the displayed word rectangles for one occurrence.
- `public IEnumerable<PdfViewportPage> Viewport(int first, int count, double scale = 1, int overscan = 1, CancellationToken cancellation = null)`: Yields visible pages first, then alternating neighbors on both sides. Stop enumerating to avoid speculative work after a scroll. Up to 64 visible pages and 16 neighbors per side.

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
