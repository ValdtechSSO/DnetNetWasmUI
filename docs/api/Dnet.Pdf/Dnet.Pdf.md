# Dnet.Pdf

Assembly `Dnet.Pdf`. [Index](../README.md)

## PdfBookmark

```csharp
public struct PdfBookmark : IEquatable<PdfBookmark>
```

A flat bookmark targeting a zero-based page in the current document.

- `public PdfBookmark(string Title, int PageIndex)`: A flat bookmark targeting a zero-based page in the current document.
- `public int PageIndex { get; init; }`
- `public string Title { get; init; }`

## PdfBox

```csharp
public struct PdfBox : IEquatable<PdfBox>
```

A rectangle in unrotated PDF user units, measured from the bottom left.

- `public PdfBox(double X, double Y, double Width, double Height)`: A rectangle in unrotated PDF user units, measured from the bottom left.
- `public double Height { get; init; }`
- `public double Width { get; init; }`
- `public double X { get; init; }`
- `public double Y { get; init; }`

## PdfCmsSigner

```csharp
public delegate byte[] PdfCmsSigner(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after)
```

Returns a detached DER CMS signature over the concatenation of the two supplied ranges.

## PdfDocument

```csharp
public sealed class PdfDocument
```

Single-owner editable PDF object graph. Page indices start at zero.

- `public PdfDocument()`: Starts an empty document. Add at least one page before writing.
- `public int CatalogId { get; }`: Root catalog object number.
- `public bool HasSignatures { get; }`: Whether the input contains recognized signatures. Signed inputs are read-only.
- `public int PageCount { get; }`: Number of pages in the working copy.
- `public int RevisionCount { get; }`: Source revisions, including the base revision. Zero for new documents.
- `public void AddImage(int index, PdfBox box, int width, int height, ReadOnlySpan<byte> rgb)`: Embeds tightly packed top-down RGB8 rows. Image bytes are compressed before returning.
- `public void AddNote(int index, PdfBox box, string message, string author = "")`: Adds a standard text note with an optional author.
- `public void AddPage(double width = 595, double height = 842, int? position = null)`: Inserts a blank page. Omit the position to append.
- `public void AddPageLink(int index, PdfBox box, int destination)`: Adds a direct internal navigation link. Both indices start at zero.
- `public void AddText(int index, string text, double x, double baseline, double fontSize = 12)`: Appends selectable Courier text on a baseline in unrotated PDF coordinates. Supports printable Latin-1.
- `public void AddTextField(int index, string name, PdfBox box, string value = "")`: Creates a top-level single-line AcroForm field with a printable Latin-1 value.
- `public int AnnotationCount(int index)`: Returns the annotation count, including widgets.
- `public void Append(PdfDocument source)`: Appends all pages, preserving shared resources and direct links within the selection.
- `public void Attach(string name, ReadOnlySpan<byte> content)`: Adds a file to a flat embedded-files name tree. Names must be unique printable ASCII basenames.
- `public void ClearPageContent(int index)`: Replaces all page drawing commands with a new blank canvas. Annotations and other resources remain.
- `public void CropPage(int index, PdfBox box)`: Changes the visible crop box. Content outside the crop remains in the file.
- `public void DuplicatePage(int index)`: Duplicates a page after its original. Pages with dependencies on other pages require a wider selection.
- `public PdfDocument Extract(params int[] indices)`: Creates a new document with the requested distinct pages, in order, without catalog metadata.
- `public byte[] FillFields(IReadOnlyDictionary<string, string> values)`: Fills supported unsigned fields by appending an incremental revision to a fresh copy. Previous values remain.
- `public void Highlight(int index, PdfBox box)`: Adds a yellow highlight spanning the supplied rectangle.
- `public IEnumerable<PdfFinding> Inspect()`: Observes selected archival, accessibility and geometry issues. This is not a PDF/A or PDF/UA validator.
- `public string[] Keys(int objectId)`: Lists the raw PDF keys of an indirect dictionary.
- `public void MovePage(int from, int to)`: Moves one page to a zero-based final position.
- `public static PdfDocument Open(ReadOnlySpan<byte> pdf)`: Parses an owned copy of a PDF, up to 128 MiB. Encrypted inputs require a separate reader.
- `public static PdfDocument Open(Stream source, int maxBytes = 134217728, CancellationToken cancellation = null)`: Reads a seekable input from the current position through its end into one owned buffer. Leaves the stream open. Rejects oversized files before allocating the buffer.
- `public PdfPageInfo Page(int index)`: Reads unrotated page boxes and clockwise rotation in degrees.
- `public byte[] ReadStream(int objectId)`: Returns the original encoded stream bytes as an independent copy.
- `public int? ReferenceId(int objectId, string key)`: Returns the target object number of an indirect dictionary entry, or null.
- `public void RemoveAnnotation(int index, int position)`: Removes a non-widget annotation. This does not erase historical data.
- `public void RemoveAttachmentIndex()`: Removes the embedded-files name tree. Other references and previous revisions may retain payloads.
- `public void RemovePage(int index)`: Removes one page. Dangling destinations block saving.
- `public int ReplaceText(int index, string before, string after)`: Replaces exact text-show operands of a WinAnsi Type 1 font in plain or Flate page streams. Leaves shared resources untouched. No reflow or removal of historical copies is implied.
- `public void RotatePage(int index, int degrees)`: Rotates one page clockwise by a multiple of 90 degrees.
- `public byte[] Save(PdfSaveMode mode = 0)`: Returns a complete PDF, leaving this working copy unchanged.
- `public void Save(Stream destination, PdfSaveMode mode = 0)`: Writes sequentially to a fresh destination and leaves it open. Discard partial output on failure.
- `public byte[] SaveEncrypted(string password, string ownerPassword)`: Writes a PDF 2.0 full copy with the AES-256 standard handler (R6). Requires platform crypto. Both passwords must be distinct printable ASCII strings of 1–127 characters. All user operations are allowed.
- `public void SetBookmarks(ReadOnlySpan<PdfBookmark> entries)`: Replaces all outlines with direct fit-page destinations. Empty input removes the outlines.
- `public void SetLanguage(string language)`: Sets the catalog language tag. Caller supplies an appropriate language for the content.
- `public void SetTitle(string title)`: Updates the document information dictionary without discarding other properties.
- `public byte[] Sign(PdfCmsSigner signer, int capacity = 16384)`: Signs a full copy with one invisible approval field. The caller supplies and validates the detached CMS. Requires an unsigned document without existing forms. This does not establish trust or PAdES conformance.
- `public static PdfDocument TaggedText(string title, string language, IEnumerable<IEnumerable<PdfTextLine>> content, double width = 595, double height = 842)`: Creates equally sized pages of headings and paragraphs with a structure tree, parent tree, language and basic XMP. Does not embed Courier or assert PDF/UA or PDF/A compliance.

## PdfFinding

```csharp
public struct PdfFinding : IEquatable<PdfFinding>
```

A structural observation. PageIndex is zero-based or null for a document-wide finding.

- `public PdfFinding(string Code, int? PageIndex = null)`: A structural observation. PageIndex is zero-based or null for a document-wide finding.
- `public string Code { get; init; }`
- `public int? PageIndex { get; init; }`

## PdfPageInfo

```csharp
public struct PdfPageInfo : IEquatable<PdfPageInfo>
```

Effective geometry after inheriting page tree attributes.

- `public PdfPageInfo(int ObjectId, PdfBox MediaBox, PdfBox CropBox, int Rotation)`: Effective geometry after inheriting page tree attributes.
- `public PdfBox CropBox { get; init; }`
- `public PdfBox MediaBox { get; init; }`
- `public int ObjectId { get; init; }`
- `public int Rotation { get; init; }`

## PdfReport

```csharp
public sealed class PdfReport
```

Fixed-width Latin-1 report with automatic page breaks, table headers and page numbers.

- `public PdfReport(string title, double width = 595, double height = 842, double margin = 36)`: Creates a report with dimensions in points. The default is A4.
- `public PdfDocument Document { get; }`: Returns the current editable report, including page numbers.
- `public PdfReport Paragraph(string text)`: Wraps paragraphs, preferring spaces and splitting overlong words.
- `public PdfReport Table(string[] headers, IEnumerable<string[]> rows)`: Adds equal-width columns. Cells must fit on one line. Headers repeat across page breaks.

## PdfSaveMode

```csharp
public enum PdfSaveMode
```

Full copies omit unreachable objects. Incremental copies retain previous values.

- `Compact = 2`: Full save with lossless compression of unfiltered streams where it saves space.
- `Full = 0`: Serialize reachable objects to a new file.
- `Incremental = 1`: Append a revision to the original bytes. Never use to remove sensitive data.

## PdfTextLine

```csharp
public struct PdfTextLine : IEquatable<PdfTextLine>
```

One positioned line of Latin-1 text. Lines are supplied in reading order on each page.

- `public PdfTextLine(string Text, double X, double Baseline, double FontSize = 12, bool Heading = false)`: One positioned line of Latin-1 text. Lines are supplied in reading order on each page.
- `public double Baseline { get; init; }`
- `public double FontSize { get; init; }`
- `public bool Heading { get; init; }`
- `public string Text { get; init; }`
- `public double X { get; init; }`
