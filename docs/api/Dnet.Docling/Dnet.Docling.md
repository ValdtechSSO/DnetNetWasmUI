# Dnet.Docling

Assembly `Dnet.Docling`. [Index](../README.md)

## BlockKind

```csharp
public enum BlockKind
```

Structural roles recognized by the readers.

- `Caption = 7`: A figure or table caption.
- `Code = 3`: A fenced code block including its delimiters.
- `Footer = 11`: Repeated bottom margin text.
- `Footnote = 9`: A note associated with the body.
- `Formula = 8`: A displayed formula in source notation.
- `Header = 10`: Repeated top margin text.
- `Heading = 1`: A section title.
- `ListItem = 2`: A list item including its marker.
- `Paragraph = 0`: Body text.
- `Picture = 6`: A figure or image reference.
- `Quote = 5`: A quoted passage.
- `Table = 4`: A table whose first row supplies the column headings.

## BpeTokenizer

```csharp
public sealed class BpeTokenizer
```

Byte-pair encoder with a caller-provided list of UTF-8 merged strings, highest priority first.

- `public BpeTokenizer(IEnumerable<string> merges)`: Initializes a byte vocabulary and adds the given ordered merges. Empty merges count individual UTF-8 bytes.
- `public int Count(string text)`: Counts tokens without adding special tokens or normalizing the input.
- `public int CountCl100K(string text)`: Counts ordinary text using cl100k_base pre-tokenization. Load the matching ranks with FromRanks. Special token strings are treated as ordinary text.
- `public int CountO200K(string text)`: Counts ordinary text with o200k_base Unicode boundaries and caller-supplied o200k_base ranks.
- `public static BpeTokenizer FromRanks(TextReader input)`: Loads base64 byte tokens and integer merge ranks from tiktoken-style lines. The caller controls pre-tokenization and special tokens.

## ChunkOptions

```csharp
public sealed class ChunkOptions
```

Hybrid chunking settings. The default unit is a word.

- `public ChunkOptions()`
- `public int MaxUnits { get; init; }`: Upper bound in words or tokens including repeated table headers.
- `public int Overlap { get; init; }`: Number of whole words or tokens to carry forward inside a prose section.
- `public bool RepeatHeaders { get; init; }`: Repeat the column names on table continuations that can accommodate them.
- `public int ReservedUnits { get; init; }`: Capacity kept free for an external prompt or special tokens. Excluded from the chunk's Units.
- `public bool Sentences { get; init; }`: Prefer sentence endings when a section needs splitting.
- `public Func<string, int> TokenCounter { get; init; }`: Optional local function that counts model-specific tokens including pre-tokenization. Supply either this function or Tokenizer. A nonempty string must cost at least one unit.
- `public BpeTokenizer Tokenizer { get; init; }`: Optional byte-pair encoder. Its merge vocabulary determines the token counts.

## DoclingDocument

```csharp
public sealed class DoclingDocument
```

Ordered document blocks shared by all input formats.

- `public IReadOnlyList<DocumentBlock> Blocks { get; }`: Extracted content in source order.
- `public IReadOnlyList<DocumentBookmark> Bookmarks { get; }`: Source bookmarks in outline order, including entries without a local destination.
- `public IReadOnlyList<string> CompatibilityWarnings { get; }`: Detected preview substitutions, resource limits or unsupported features. An empty list does not imply full format conformance. Values survive extended JSON export.
- `public IReadOnlyList<DocumentFontAxis> FontAxes { get; }`: Variation axes discovered in embedded OpenType fonts. Excluded from JSON along with glyph outlines.
- `public IReadOnlyList<DocumentImage> Images { get; }`: Embedded resources in extraction order.
- `public IReadOnlyDictionary<string, string> Metadata { get; }`: Reader-provided metadata such as author, title and subject.
- `public string Name { get; }`: Source file name.
- `public IReadOnlyList<DocumentPage> Pages { get; }`: Physical pages where available.
- `public IReadOnlyList<PdfFormField> PdfFields { get; }`: Editable fields of the input PDF. Excludes password, read-only and signature fields.
- `public int PdfUpdateCount { get; }`: Number of incremental updates applied while reading this PDF snapshot.
- `public IReadOnlyList<DocumentStructureNode> Structure { get; }`: Source elements of a tagged PDF in depth-first order. Empty for untagged documents.
- `public IReadOnlyList<DocumentChunk> Chunk(int maxWords = 256, int overlapWords = 0)`: Splits each section or PDF page into windows of whitespace-delimited words. Titles are metadata outside the budget.
- `public IReadOnlyList<RetrievalChunk> Chunk(ChunkOptions options)`: Groups prose by heading and page, keeps fitting code and table blocks intact and budgets by words or BPE.
- `public IEnumerable<DocumentBlock> LogicalTables()`: Returns tables in reading order, joining adjacent fragments of a Word or tagged PDF table. The original page blocks and their paint order are unchanged.
- `public DoclingDocument MoveBlock(int index, int destination)`: Moves one block to a zero-based final position in a copy and recalculates heading parents.
- `public string ToDoclingMarkdown(bool embedImages = false)`: Uses Python Docling's Office heading conventions. Word sections start at level two, document titles stay at level one and Excel sheet labels are omitted. Other content follows ToMarkdown.
- `public string ToHtml(bool embedImages = false)`: Writes an HTML article. Literal markup is escaped and only local images can be embedded.
- `public string ToJson()`: Exports the supported DoclingDocument JSON structure without reflection.
- `public string ToJson(bool includeExtensions)`: Optionally retains Dnet metadata, bookmarks, image bytes, source labels and word boxes in a dnet extension.
- `public string ToMarkdown()`: Writes Markdown with ATX headings, blank lines between blocks and LF line endings.
- `public string ToMarkdown(bool embedImages)`: Optionally writes extracted pictures as data URLs.
- `public string ToPlainText()`: Exports readable text with tab-separated table cells.
- `public string ToTrustedCmarkGfmHtml()`: Exports trusted Markdown with cmark-gfm conventions for code, emphasis, tasks and autolinks. Raw HTML and arbitrary destinations require trusted input.
- `public string ToTrustedGfmHtml(bool filterTags = true, bool extendedAutolinks = true)`: Exports a Markdown input as a GFM HTML fragment. Only use with trusted sources. Preserves raw HTML, event attributes and image URLs. GFM tag filtering does not sanitize the result. Use ToHtml for untrusted documents.
- `public DoclingDocument WithTable(int index, IReadOnlyList<IReadOnlyList<string>> rows)`: Replaces all rows of a table, including its header, and rebuilds its Markdown representation.
- `public DoclingDocument WithText(int index, string text, int? headingLevel = null)`: Returns a copy with corrected text. Set headingLevel to zero for a paragraph or 1–6 for a heading. The original page and block bounds survive. Changed text loses stale word coordinates.
- `public void WriteJson(Stream destination, bool includeExtensions = false)`: Writes Docling JSON as UTF-8 in batches and leaves the stream open. Discard partial output on failure.

## DocumentBlock

```csharp
public sealed record DocumentBlock
```

One block in reading order. Heading levels and PDF page numbers start at one.

- `public DocumentBlock(BlockKind Kind, string Text, int HeadingLevel = 0, int? PageNumber = null)`: One block in reading order. Heading levels and PDF page numbers start at one.
- `public string AlternativeText { get; }`: Accessible description of the image.
- `public DocumentBox Box { get; }`: Position in page coordinates when provided by the reader.
- `public (int, int, int)? ContainingCell { get; }`: For nested Word tables, zero-based enclosing table ordinal, row and column in source order.
- `public int HeadingLevel { get; init; }`
- `public IReadOnlyList<DocumentPath> ImageClips { get; }`: PDF clipping paths intersected for this image placement. The extracted resource stays intact.
- `public int? ImageIndex { get; }`: Zero-based embedded resource index, when available.
- `public (double, double, double, double, double, double)? ImageTransform { get; }`: Maps normalized image coordinates u,v from the top left to page coordinates (A*u+C*v+E, B*u+D*v+F). Null uses the bounding box.
- `public bool IsBarChart { get; }`: True for tables containing cached series from an Office bar or column chart.
- `public BlockKind Kind { get; init; }`
- `public int? PageNumber { get; init; }`
- `public DocumentPaint? Paint { get; }`: Original PDF compositing state for an image or corrected text.
- `public int? ParentIndex { get; }`: Zero-based index of the enclosing heading, if any.
- `public IReadOnlyList<DocumentProvenance> Provenance { get; }`: Original source ranges imported from a Docling JSON prov array, in order.
- `public IReadOnlyList<IReadOnlyList<string>> Rows { get; }`: Table cells in source order, including the header row. Empty for other block kinds.
- `public string Source { get; }`: Source part, sheet or named section.
- `public DocumentStructureNode Structure { get; }`: Source structure element of this block, if identified. Inline spans share their enclosing block.
- `public string Text { get; init; }`
- `public (int, int)? WordTable { get; }`: Zero-based source Word table ordinal and number of repeated header rows in this physical fragment.
- `public IReadOnlyList<DocumentWord> Words { get; }`: Positioned text from PDF and Office pages. Office advances and line wrapping are approximate.
- `public (int, int, int, int) CellSpan(int row, int column)`: Returns the zero-based anchor and dimensions of a table cell, including covered positions.
- `public string ToCsv(char delimiter = ',')`: Exports a table as delimited text, quoting delimiters, newlines and double quotes.

## DocumentBookmark

```csharp
public sealed record DocumentBookmark
```

One outline entry in reading order. Levels and physical pages start at one. A null page indicates an unresolved or external destination. Optional offsets are relative to the top left of the visible, unrotated page.

- `public DocumentBookmark(string Title, int Level, int? PageNumber, double? Left = null, double? Top = null)`: One outline entry in reading order. Levels and physical pages start at one. A null page indicates an unresolved or external destination. Optional offsets are relative to the top left of the visible, unrotated page.
- `public double? Left { get; init; }`
- `public int Level { get; init; }`
- `public int? PageNumber { get; init; }`
- `public string Title { get; init; }`
- `public double? Top { get; init; }`

## DocumentBox

```csharp
public sealed record DocumentBox
```

Estimated rectangle relative to the top left of a source page.

- `public DocumentBox(double Left, double Top, double Right, double Bottom)`: Estimated rectangle relative to the top left of a source page.
- `public double Bottom { get; init; }`
- `public double Left { get; init; }`
- `public double Right { get; init; }`
- `public double Top { get; init; }`

## DocumentChunk

```csharp
public sealed record DocumentChunk
```

One text window with the enclosing section titles and optional PDF page number.

- `public DocumentChunk(string Text, IReadOnlyList<string> Headings, int? PageNumber)`: One text window with the enclosing section titles and optional PDF page number.
- `public IReadOnlyList<string> Headings { get; init; }`
- `public int? PageNumber { get; init; }`
- `public string Text { get; init; }`

## DocumentClip

```csharp
public sealed record DocumentClip
```

One PDF path intersected with its parent clipping region.

- `public DocumentClip(DocumentPath Path, int Parent)`: One PDF path intersected with its parent clipping region.
- `public int Parent { get; init; }`
- `public DocumentPath Path { get; init; }`

## DocumentConverter

```csharp
public static class DocumentConverter
```

Converts in-memory documents locally. The file name selects the reader.

- `public static DoclingDocument Convert(byte[] bytes, string fileName)`: Reads a local document. The file extension determines the reader.
- `public static DoclingDocument Convert(byte[] bytes, string fileName, int maxBytes)`: Converts a document with an explicit input byte limit of up to 128 MiB.
- `public static Task<DoclingDocument> ConvertAsync(Stream input, string fileName, int maxBytes = 33554432, IProgress<long> progress = null, CancellationToken cancellationToken = null)`: Reads an input stream in bounded pieces. A progress callback reports bytes read before parsing. Eligible memory streams can be parsed directly when progress and cancellation are unused. Leaves the stream open. Decompression limits still apply.
- `public static DoclingDocument ConvertCertificatePdf(byte[] bytes, string fileName, Func<ReadOnlyMemory<byte>, byte[]> unwrap, int maxBytes = 33554432)`: Opens an Adobe.PubSec s5 AES-256 PDF. The local certificate provider unwraps each CMS envelope, returning null for an unmatched recipient or a new 24-byte seed and permissions buffer. Ownership of that buffer transfers to the reader, which clears it after use.
- `public static DoclingDocument ConvertPackage(Stream input, string fileName, int maxBytes = 33554432)`: Reads an Office, OpenDocument or EPUB archive directly from a seekable stream. The entire stream represents the archive. Restores its position and leaves it open.
- `public static DoclingDocument ConvertPackageWithFonts(Stream input, string fileName, IReadOnlyDictionary<string, byte[]> fonts, int maxBytes = 33554432)`: Measures Office preview text with local TrueType fonts keyed by face name. Uses the same seekable input and size limits as ConvertPackage. No fonts are installed.
- `public static DoclingDocument ConvertPdf(byte[] bytes, string fileName, IReadOnlyDictionary<(string, string), double> fontVariations, int maxBytes = 33554432)`: Reads a PDF with optional TrueType or CFF2 outline adjustments keyed by font name and four-character axis tag. Use the FontAxes on a first conversion to discover supported coordinates. Values are clamped to each axis range. Text positions and advances still come from the PDF.
- `public static DoclingDocument ConvertPdfWithEmbeddedEvidence(byte[] bytes, string fileName, IReadOnlyList<byte[]> trustedRoots, IReadOnlyList<byte[]> additionalEvidence = null, DateTimeOffset? verificationTime = null, int maxBytes = 33554432)`: Checks signatures and document timestamps with explicit DER roots, caller evidence and the PDF DSS. Embedded certificates may only serve as intermediates. A valid timestamp and embedded evidence alone do not establish PAdES-LT or PAdES-LTA conformance.
- `public static DoclingDocument ConvertPdfWithEvidence(byte[] bytes, string fileName, IReadOnlyList<byte[]> trustedRoots, IReadOnlyList<byte[]> revocationLists, DateTimeOffset? verificationTime = null, int maxBytes = 33554432)`: Checks PDF signer and timestamp paths with explicit DER roots and local DER CRLs or issuer-signed OCSP responses. Requires current, signed evidence for every non-root certificate to report a trusted path. Missing evidence produces an unknown revocation result. No downloads or OCSP lookups are performed.
- `public static DoclingDocument ConvertPdfWithFields(byte[] bytes, string fileName, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, byte[]> fonts, int maxBytes = 33554432)`: Rebuilds an editable PDF view with local TrueType fonts for regenerated field appearances. The supplied faces are used for rendering and are never embedded in an exported form.
- `public static DoclingDocument ConvertPdfWithFields(byte[] bytes, string fileName, IReadOnlyDictionary<string, string> values, int maxBytes = 33554432)`: Rebuilds an unencrypted PDF snapshot with values for editable fields, keyed by their full names. Use the export values in PdfFields for choices and buttons. The original bytes and signatures are not rewritten.
- `public static DoclingDocument ConvertPdfWithFonts(byte[] bytes, string fileName, IReadOnlyDictionary<string, byte[]> fonts, int maxBytes = 33554432)`: Uses caller-supplied TrueType fonts for missing PDF glyphs. Keys are face names. Embedded outlines take precedence, followed by exact names, family aliases, style and Unicode coverage. Supply at most 32 faces and 64 MiB total. No system font lookup or network access occurs.
- `public static DoclingDocument ConvertPdfWithTrust(byte[] bytes, string fileName, IReadOnlyList<byte[]> trustedRoots, DateTimeOffset? verificationTime = null, int maxBytes = 33554432)`: Checks verified PDF signers against caller-supplied DER root certificates on platforms with X509Chain support. The signature metadata entry ending in .chain reports the path result independently of .coverage and .integrity. Uses the supplied time or current UTC time. Timestamp paths use the signed time. Revocation and legal identity checks are excluded.
- `public static DoclingDocument ConvertProtectedPdf(byte[] bytes, string fileName, string password, int maxBytes = 33554432)`: Opens a PDF locally with the supplied user or owner password. Pass an empty string for a document with an empty user password. The document and exports do not retain the password.
- `public static Task<DoclingDocument> ConvertProtectedPdfAsync(Stream input, string fileName, string password, int maxBytes = 33554432, IProgress<long> progress = null, CancellationToken cancellationToken = null)`: Reads a password-protected PDF into a private, bounded buffer and leaves the input open. Progress and cancellation apply to input reads before local decryption and parsing.
- `public static IAsyncEnumerable<IReadOnlyList<string>> ReadDelimitedRowsAsync(TextReader reader, char delimiter = ',', int maxRowChars = 1048576, CancellationToken cancellationToken = null)`: Reads CSV or TSV incrementally with quoted fields, escaped quotes and normalized line endings. Bounds each row independently and leaves the caller's reader open.
- `public static IEnumerable<(DocumentPage, IReadOnlyList<DocumentBlock>, IReadOnlyList<DocumentImage>)> ReadPdfPages(Stream input, int maxBytes = 134217728, CancellationToken cancellationToken = null)`: Indexes a seekable PDF from the current position using a 32 KiB window. Decodes referenced streams on demand. Enumeration owns the stream position until disposal, then restores it and leaves the stream open. Protected files require a separate conversion.
- `public static IEnumerable<(DocumentPage, IReadOnlyList<DocumentBlock>, IReadOnlyList<DocumentImage>)> ReadPdfPages(byte[] bytes, int maxBytes = 33554432, CancellationToken cancellationToken = null)`: Indexes a digital PDF once, then decodes one page per iteration. Image indices are local to the returned page. Keep the input unchanged during enumeration. Repeated margin classification and document-wide metadata require full conversion.
- `public static IAsyncEnumerable<DocumentBlock> ReadTextBlocksAsync(TextReader reader, int maxParagraphChars = 1048576, CancellationToken cancellationToken = null)`: Streams plain-text paragraphs from a caller-owned reader without buffering the document. Newlines are normalized to LF. The limit applies to a single paragraph.
- `public static PdfArchiveReport ValidatePdfArchive(byte[] bytes, string signatureName, IReadOnlyList<byte[]> trustedRoots, DateTimeOffset? verificationTime = null, int maxBytes = 33554432, Func<PdfArchiveProof, bool> acceptProof = null)`: Checks an offline chain of PDF document timestamps over a named detached signature using only embedded evidence and caller-selected roots. Reports evidence separately from policy compliance. Uses a managed, restricted RSA chain builder with no platform trust store. The signature name is the field path without the signature prefix. The optional acceptProof policy can reject a verified CMS algorithm or timestamp policy at its proof horizon.
- `public static PdfArchiveReport ValidatePdfArchiveWithPolicy(byte[] bytes, string signatureName, PdfArchivePolicy policy, DateTimeOffset? verificationTime = null, int maxBytes = 33554432)`: Checks sealed revisions with role-specific historical roots and optional evidence freshness limits. The caller supplies trust history. This does not certify PAdES-LTA conformance.
- `public static byte[] WritePdfFields(byte[] bytes, IReadOnlyDictionary<string, string> values, int maxBytes = 33554432)`: Appends an incremental AcroForm or standalone bound XFA dataset revision to a copy of an unsigned, unencrypted PDF. The output retains all previous values. Use full field names and export values from PdfFields. This operation cannot redact data. Hybrid or unbound XFA, nonzero object generations and signed files are unsupported.

## DocumentFontAxis

```csharp
public sealed record DocumentFontAxis
```

One adjustable TrueType or CFF2 axis, in the font's design units. Font uses the same name as DocumentTextStyle.

- `public DocumentFontAxis(string Font, string Tag, double Minimum, double DefaultValue, double Maximum)`: One adjustable TrueType or CFF2 axis, in the font's design units. Font uses the same name as DocumentTextStyle.
- `public double DefaultValue { get; init; }`
- `public string Font { get; init; }`
- `public double Maximum { get; init; }`
- `public double Minimum { get; init; }`
- `public string Tag { get; init; }`

## DocumentGlyph

```csharp
public struct DocumentGlyph
```

A positioned glyph from an embedded PDF font. Multiple placements share one outline.

- `public bool EvenOdd { get; }`: Whether to use even-odd filling for this outline instead of nonzero winding.
- `public int LayerCount { get; }`: Number of fills in drawing order. A conventional outline has one fill.
- `public int PointCount { get; }`: Number of points across all closed contours.
- `public int Rgb { get; }`: Foreground color as packed RGB.
- `public DocumentGlyph GetLayer(int index)`: Returns a single positioned fill, including its color and winding rule.
- `public (double, double, bool, bool) GetPoint(int index)`: Returns a point in unrotated page coordinates. Consecutive quadratic controls imply an on-curve midpoint. Each contour closes back to its first point.
- `public void Trace(Action<double, double, double, double> line, double tolerance = 0.03125)`: Traces closed contours as directed segments in unrotated page coordinates. The tolerance controls quadratic subdivision in page units, up to 64 segments per curve.

## DocumentImage

```csharp
public sealed class DocumentImage
```

An embedded, locally available image. No external URL is fetched.

- `public ReadOnlyMemory<byte> Bytes { get; }`: Encoded resource data.
- `public bool Interpolate { get; }`: Whether the PDF requests interpolation between image samples.
- `public bool InvertMask { get; }`: Whether the grayscale opacity samples are inverted.
- `public int? MatteRgb { get; }`: Optional packed RGB background preblended into PDF image samples. Remove this matte using the soft mask before compositing.
- `public string MediaType { get; }`: Image MIME type.
- `public string Name { get; }`: Original resource name, without a directory.
- `public DocumentImage SoftMask { get; }`: Optional grayscale opacity mask for the PDF image.
- `public DocumentImage DecodeJpeg2000()`: Decodes supported JP2 or J2C resources to PNG. Returns null for other formats or unsupported streams.
- `public string ToDataUrl()`: Returns a self-contained data URL.

## DocumentPage

```csharp
public sealed record DocumentPage
```

Page dimensions in source units. PDF coordinates are in points.

- `public DocumentPage(int Number, double Width, double Height)`: Page dimensions in source units. PDF coordinates are in points.
- `public IReadOnlyList<DocumentBlock> ArtifactPictures { get; }`: PDF artifact image placements retained for display outside the reading order.
- `public IReadOnlyList<DocumentWord> ArtifactWords { get; }`: Positioned display text outside the reading order, including PDF artifacts and Excel continuation pages.
- `public IReadOnlyList<DocumentClip> Clips { get; }`: Clipping paths in definition order. Clip indices start at one, with zero for the whole page.
- `public IReadOnlyList<DocumentTransparencyGroup> Groups { get; }`: Transparency groups ordered by their first painting operation.
- `public double Height { get; init; }`
- `public IReadOnlyList<DocumentBlock> MaskPictures { get; }`: Picture placements inside soft masks, excluded from reading order and chunks.
- `public IReadOnlyList<DocumentWord> MaskWords { get; }`: Text painted inside soft masks, excluded from reading order and chunks.
- `public int Number { get; init; }`
- `public int Rotation { get; }`: Clockwise display rotation in degrees. Source rectangles stay in unrotated page coordinates.
- `public IReadOnlyList<DocumentShape> Shapes { get; }`: Simple painted paths in page coordinates, in paint order.
- `public double Width { get; init; }`

## DocumentPaint

```csharp
public struct DocumentPaint : IEquatable<DocumentPaint>
```

Source painting sequence, opacity from zero to one, PDF blend mode and one-based page clip index.

- `public DocumentPaint(int Order, double Opacity, string BlendMode, int Clip)`: Source painting sequence, opacity from zero to one, PDF blend mode and one-based page clip index.
- `public bool AlphaIsShape { get; }`: PDF AIS. Constant alpha and the soft mask modify geometric coverage in knockout groups.
- `public string BlendMode { get; init; }`
- `public int Clip { get; init; }`
- `public double Opacity { get; init; }`
- `public int Order { get; init; }`
- `public int SoftMask { get; }`: Opening order of the applicable soft mask group on this page. Zero for no mask.

## DocumentPath

```csharp
public sealed record DocumentPath
```

A closed set of directed edges in unrotated page coordinates. Uses nonzero winding unless EvenOdd is set.

- `public DocumentPath(IReadOnlyList<(double, double, double, double)> Segments, bool EvenOdd)`: A closed set of directed edges in unrotated page coordinates. Uses nonzero winding unless EvenOdd is set.
- `public bool EvenOdd { get; init; }`
- `public IReadOnlyList<(double, double, double, double)> Segments { get; init; }`

## DocumentProvenance

```csharp
public sealed record DocumentProvenance
```

One source rectangle with its page and half-open character range in Docling JSON.

- `public DocumentProvenance(int PageNumber, DocumentBox Box, int Start, int End)`: One source rectangle with its page and half-open character range in Docling JSON.
- `public DocumentBox Box { get; init; }`
- `public int End { get; init; }`
- `public int PageNumber { get; init; }`
- `public int Start { get; init; }`

## DocumentShape

```csharp
public sealed record DocumentShape
```

A fill or stroked segment, with packed RGB color and stroke width in points.

- `public DocumentShape(double X1, double Y1, double X2, double Y2, int Rgb, double StrokeWidth, bool Filled)`: A fill or stroked segment, with packed RGB color and stroke width in points.
- `public bool Filled { get; init; }`
- `public bool HasGradient { get; }`: Whether this shape has an axial or radial color ramp.
- `public DocumentPaint? Paint { get; }`: Original PDF compositing state.
- `public DocumentPath Path { get; }`: For nonrectangular fills the four coordinates bound this flattened path.
- `public int Rgb { get; init; }`
- `public DocumentStroke Stroke { get; }`: Original PDF pen and contour boundaries, when available. Segments with the same paint order form one stroke.
- `public double StrokeWidth { get; init; }`
- `public double X1 { get; init; }`
- `public double X2 { get; init; }`
- `public double Y1 { get; init; }`
- `public double Y2 { get; init; }`
- `public int? ColorAt(double x, double y)`: Samples the paint at a page coordinate before clipping. Null means outside the gradient.

## DocumentStroke

```csharp
public sealed record DocumentStroke
```

PDF stroke geometry in page coordinates. Cap is 0 for butt, 1 for round, 2 for projecting square. Join is 0 for miter, 1 for round, 2 for bevel. The vectors (A,B) and (C,D) are the transformed pen radii. Zero radii denote a device hairline. StartsContour and ClosesContour mark subpath boundaries.

- `public DocumentStroke(int Cap, int Join, double MiterLimit, double A, double B, double C, double D, bool StartsContour, bool ClosesContour)`: PDF stroke geometry in page coordinates. Cap is 0 for butt, 1 for round, 2 for projecting square. Join is 0 for miter, 1 for round, 2 for bevel. The vectors (A,B) and (C,D) are the transformed pen radii. Zero radii denote a device hairline. StartsContour and ClosesContour mark subpath boundaries.
- `public double A { get; init; }`
- `public double B { get; init; }`
- `public double C { get; init; }`
- `public int Cap { get; init; }`
- `public bool ClosesContour { get; init; }`
- `public double D { get; init; }`
- `public int Join { get; init; }`
- `public double MiterLimit { get; init; }`
- `public bool StartsContour { get; init; }`

## DocumentStructureNode

```csharp
public sealed class DocumentStructureNode
```

A source structure element in a tagged PDF. The parent chain is independent of inferred headings.

- `public string AlternativeText { get; }`: Accessible description supplied by the author.
- `public int Index { get; }`: Zero-based index in the document's source structure, in depth-first order.
- `public string Language { get; }`: Language declared directly on this element, if present.
- `public DocumentStructureNode Parent { get; }`: Containing source element, or null for a top-level element.
- `public string Role { get; }`: Resolved structure type without the PDF name prefix, such as Sect, H2 or P.
- `public string Title { get; }`: Optional title supplied by the PDF author.

## DocumentTextCell

```csharp
public sealed record DocumentTextCell
```

One vertical PDF character code with its own horizontal and vertical axes.

- `public DocumentTextCell(string Text, DocumentTextTransform Transform)`: One vertical PDF character code with its own horizontal and vertical axes.
- `public string Text { get; init; }`
- `public DocumentTextTransform Transform { get; init; }`

## DocumentTextStyle

```csharp
public sealed record DocumentTextStyle
```

Font name, effective size in points and packed foreground RGB value at the start of a word.

- `public DocumentTextStyle(string Font, double Size, int Rgb)`: Font name, effective size in points and packed foreground RGB value at the start of a word.
- `public string Font { get; init; }`
- `public int Rgb { get; init; }`
- `public double Size { get; init; }`

## DocumentTextTransform

```csharp
public sealed record DocumentTextTransform
```

Oriented PDF word cell for fallback rendering. The top left is (E,F), the baseline direction spans (A,B) and the downward direction spans (C,D), in unrotated page coordinates.

- `public DocumentTextTransform(double A, double B, double C, double D, double E, double F)`: Oriented PDF word cell for fallback rendering. The top left is (E,F), the baseline direction spans (A,B) and the downward direction spans (C,D), in unrotated page coordinates.
- `public double A { get; init; }`
- `public double B { get; init; }`
- `public double C { get; init; }`
- `public double D { get; init; }`
- `public double E { get; init; }`
- `public double F { get; init; }`

## DocumentTransparencyGroup

```csharp
public sealed record DocumentTransparencyGroup
```

Composites the marks between Paint.Order and EndOrder as one PDF form. Isolated groups start with a transparent backdrop.

- `public DocumentTransparencyGroup(DocumentPaint Paint, int EndOrder, bool Isolated)`: Composites the marks between Paint.Order and EndOrder as one PDF form. Isolated groups start with a transparent backdrop.
- `public int BackdropRgb { get; }`: RGB backdrop used for luminosity outside the mask's marks.
- `public int EndOrder { get; init; }`
- `public bool Isolated { get; init; }`
- `public bool Knockout { get; }`: Each object replaces earlier objects in its footprint, even at partial opacity.
- `public string MaskMode { get; }`: Alpha or Luminosity for groups that define a soft mask. Null for visible groups.
- `public ReadOnlyMemory<byte> MaskTransfer { get; }`: Maps the 256 possible alpha or luminosity samples to opacity. Empty uses the identity mapping.
- `public DocumentPaint Paint { get; init; }`

## DocumentWord

```csharp
public sealed record DocumentWord
```

One word with an estimated page rectangle.

- `public DocumentWord(string Text, DocumentBox Box)`: One word with an estimated page rectangle.
- `public DocumentBox Box { get; init; }`
- `public IReadOnlyList<DocumentGlyph> Glyphs { get; }`: Positioned TrueType or CFF outlines from the original PDF. Empty when a word needs fallback rendering. Font programs and outlines are omitted from JSON exports.
- `public DocumentPaint? Paint { get; }`: Original PDF compositing state for the word.
- `public int RenderingMode { get; }`: PDF text rendering mode from 0 to 7. Bit 2 adds the glyphs to the clip at the end of the text object.
- `public (int, double, double)? Stroke { get; }`: Stroke color, width in page units and opacity for outlined PDF text.
- `public DocumentTextStyle Style { get; }`: Source typography when available.
- `public string Text { get; init; }`
- `public DocumentTextTransform TextTransform { get; }`: Optional orientation for rotated, reflected or sheared horizontal PDF writing. Box remains axis-aligned.
- `public IReadOnlyList<DocumentTextCell> VerticalCells { get; }`: Per-code placements for vertical writing, including custom W2 origins and spacing.

## PdfArchiveAnchor

```csharp
public sealed record PdfArchiveAnchor
```

DER root accepted for the selected roles from From (inclusive) to Until (exclusive) at the authenticated signature or timestamp time. Multiple windows for one root are allowed.

- `public PdfArchiveAnchor(byte[] Certificate, DateTimeOffset From, DateTimeOffset Until, bool Signatures = true, bool Timestamps = true)`: DER root accepted for the selected roles from From (inclusive) to Until (exclusive) at the authenticated signature or timestamp time. Multiple windows for one root are allowed.
- `public byte[] Certificate { get; init; }`
- `public DateTimeOffset From { get; init; }`
- `public bool Signatures { get; init; }`
- `public bool Timestamps { get; init; }`
- `public DateTimeOffset Until { get; init; }`

## PdfArchivePolicy

```csharp
public sealed record PdfArchivePolicy
```

Offline archive trust settings. MaxEvidenceAge limits the age of positive CRL and OCSP thisUpdate values at each evidence check. The signed validity interval is always required.

- `public PdfArchivePolicy(IReadOnlyList<PdfArchiveAnchor> Anchors, TimeSpan? MaxEvidenceAge = null, Func<PdfArchiveProof, bool> AcceptProof = null)`: Offline archive trust settings. MaxEvidenceAge limits the age of positive CRL and OCSP thisUpdate values at each evidence check. The signed validity interval is always required.
- `public Func<PdfArchiveProof, bool> AcceptProof { get; init; }`
- `public IReadOnlyList<PdfArchiveAnchor> Anchors { get; init; }`
- `public TimeSpan? MaxEvidenceAge { get; init; }`

## PdfArchiveProof

```csharp
public sealed record PdfArchiveProof
```

One verified CMS object. Kind is signature, signature-timestamp or document-timestamp. SecureThrough is the time of the next authenticated proof, or the verification time for the last seal. Digest names follow HashAlgorithmName. TimestampPolicy is the signed policy OID of an RFC 3161 token.

- `public PdfArchiveProof(string SignatureName, string Kind, DateTimeOffset SecureThrough, string Digest, int RsaBits, string ImprintDigest, string TimestampPolicy)`: One verified CMS object. Kind is signature, signature-timestamp or document-timestamp. SecureThrough is the time of the next authenticated proof, or the verification time for the last seal. Digest names follow HashAlgorithmName. TimestampPolicy is the signed policy OID of an RFC 3161 token.
- `public string CertificateDigest { get; }`: ESS certificate identifier digest. Policies can exclude legacy SHA1 identifiers independently of SHA-2 signatures and imprints.
- `public string Digest { get; init; }`
- `public string ImprintDigest { get; init; }`
- `public string Kind { get; init; }`
- `public int RsaBits { get; init; }`
- `public DateTimeOffset SecureThrough { get; init; }`
- `public string SignatureAlgorithm { get; }`: CMS signature scheme verified for this proof, RSASSA-PKCS1-v1_5 or RSASSA-PSS.
- `public string SignatureName { get; init; }`
- `public string TimestampPolicy { get; init; }`

## PdfArchiveReport

```csharp
public sealed record PdfArchiveReport
```

Offline PDF evidence report. Status is evidence-verified, failed or indeterminate. Stamps are the candidate renewal sequence in file order. A successful evidence check does not establish regulatory compliance, document permissions or a qualified signer identity.

- `public PdfArchiveReport(string Status, string Reason, string SignatureName, IReadOnlyList<PdfArchiveStamp> Stamps)`: Offline PDF evidence report. Status is evidence-verified, failed or indeterminate. Stamps are the candidate renewal sequence in file order. A successful evidence check does not establish regulatory compliance, document permissions or a qualified signer identity.
- `public IReadOnlyList<PdfArchiveProof> Proofs { get; }`: Ordered signer and timestamp proofs after all embedded evidence checks succeed.
- `public string Reason { get; init; }`
- `public string SignatureName { get; init; }`
- `public IReadOnlyList<PdfArchiveStamp> Stamps { get; init; }`
- `public string Status { get; init; }`

## PdfArchiveStamp

```csharp
public sealed record PdfArchiveStamp
```

A document timestamp and the exclusive end of the revision it covers.

- `public PdfArchiveStamp(string Name, int CoveredEnd, DateTimeOffset Time)`: A document timestamp and the exclusive end of the revision it covers.
- `public int CoveredEnd { get; init; }`
- `public string Name { get; init; }`
- `public DateTimeOffset Time { get; init; }`

## PdfFormField

```csharp
public sealed record PdfFormField
```

One editable PDF field. Kind is text, multiline, choice, combo, checkbox or radio. Options map export values to display labels. A zero maximum length means no PDF limit was specified.

- `public PdfFormField(string Name, string Kind, string Value, int MaxLength, IReadOnlyDictionary<string, string> Options)`: One editable PDF field. Kind is text, multiline, choice, combo, checkbox or radio. Options map export values to display labels. A zero maximum length means no PDF limit was specified.
- `public string Kind { get; init; }`
- `public int MaxLength { get; init; }`
- `public string Name { get; init; }`
- `public IReadOnlyDictionary<string, string> Options { get; init; }`
- `public string Value { get; init; }`

## PdfPasswordRequiredException

```csharp
public sealed class PdfPasswordRequiredException : UnauthorizedAccessException
```

Raised when a PDF needs a supplied password. Use ConvertProtectedPdf or ConvertProtectedPdfAsync to retry the document after asking for its password.

- `public int Revision { get; }`: Standard security handler revision. Revisions 2 to 4 use PDFDocEncoding and 5 to 6 use UTF-8.

## RetrievalChunk

```csharp
public sealed record RetrievalChunk
```

One retrieval window and its inclusive, zero-based source range.

- `public RetrievalChunk(string Id, string Text, int Units, IReadOnlyList<string> Headings, string Document, int FirstBlock, int LastBlock, int? PageNumber, DocumentBox Box, string Source)`: One retrieval window and its inclusive, zero-based source range.
- `public DocumentBox Box { get; init; }`
- `public string Document { get; init; }`
- `public int FirstBlock { get; init; }`
- `public IReadOnlyList<string> Headings { get; init; }`
- `public string Id { get; init; }`
- `public int LastBlock { get; init; }`
- `public int? PageNumber { get; init; }`
- `public string Source { get; init; }`
- `public string Text { get; init; }`
- `public int Units { get; init; }`

## RetrievalExport

```csharp
public static class RetrievalExport
```

Writes retrieval records directly to a caller-owned UTF-8 stream.

- `public static void WriteJsonLines(Stream destination, IEnumerable<RetrievalChunk> chunks, CancellationToken cancellationToken = null)`: Writes one JSON object per line, including source, headings, page, bounds, counts and block range.
