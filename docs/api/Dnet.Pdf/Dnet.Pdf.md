# Dnet.Pdf

Assembly `Dnet.Pdf`. [Index](../README.md)

## PdfAccessibleElement

```csharp
public sealed record PdfAccessibleElement
```

One PDF 2.0 structure element. Supply ordered children for grouping roles, a line for text, an RGB image and bounds for Figure, or a checkbox name and bounds for Form. Use human-readable labels.

- `public PdfAccessibleElement(string Role, params PdfAccessibleElement[] Children)`: One PDF 2.0 structure element. Supply ordered children for grouping roles, a line for text, an RGB image and bounds for Figure, or a checkbox name and bounds for Form. Use human-readable labels.
- `public PdfBox Bounds { get; init; }`: Page rectangle for a figure or checkbox.
- `public string CheckBox { get; init; }`: Unique field name for a checkbox.
- `public bool Checked { get; init; }`: Initial checkbox value.
- `public PdfAccessibleElement[] Children { get; init; }`
- `public int Columns { get; init; }`: Column span of a table cell.
- `public PdfFlowImage Image { get; init; }`: Figure image. Bounds determine the displayed size.
- `public string Label { get; init; }`: Alternative text for a figure or accessible label for a checkbox.
- `public PdfTextLine? Line { get; init; }`: Positioned text for H1–H6, P, Lbl, LBody, TH or TD.
- `public string Numbering { get; init; }`: List marker style for labeled lists. Supply Decimal, Disc, Circle, Square, UpperRoman, LowerRoman, UpperAlpha or LowerAlpha to match the visible labels.
- `public string Role { get; init; }`
- `public bool RowHeader { get; init; }`: Use row scope for a TH instead of column scope.
- `public int Rows { get; init; }`: Row span of a table cell.

## PdfAcroFormScriptJob

```csharp
public sealed class PdfAcroFormScriptJob
```

Single-owner transaction for supported AcroForm field actions. Requests include the form's scalar values. The host must authorize the script, field and event before running it.

- `public string Pending { get; }`: JSON for the next field action, or null after completion or failure.
- `public PdfDocument Result { get; }`: Independent full rewrite with processed field actions removed. Other document actions may remain. Unavailable after rejection or before the last response.
- `public void Accept(string value, bool accepted = true)`: Supplies a scalar event.value. Passing false for event.rc rejects the entire edit.

## PdfAcrobatCommand

```csharp
public sealed record PdfAcrobatCommand
```

One untrusted proposal and its originating script. Page indices are zero-based and inclusive. Name is a suggested leaf name, never a path. Print has an empty name.

- `public PdfAcrobatCommand(PdfAcrobatEvent Activity, string Target, string Source, PdfAcrobatOperation Operation, string Name, int FirstPage, int LastPage)`: One untrusted proposal and its originating script. Page indices are zero-based and inclusive. Name is a suggested leaf name, never a path. Print has an empty name.
- `public PdfAcrobatEvent Activity { get; init; }`
- `public string Field { get; init; }`: Qualified widget name for field events.
- `public int FirstPage { get; init; }`
- `public int LastPage { get; init; }`
- `public string Name { get; init; }`
- `public PdfAcrobatOperation Operation { get; init; }`
- `public int Page { get; init; }`: Originating page context for an explicit event sequence.
- `public string Source { get; init; }`
- `public string Target { get; init; }`

## PdfAcrobatEvent

```csharp
public enum PdfAcrobatEvent
```

Document lifecycle event selected explicitly by the application.

- `Blur = 13`: Widget loses focus.
- `DidPrint = 4`: After printing.
- `DidSave = 2`: After saving.
- `Focus = 12`: Widget receives focus.
- `MouseDown = 10`: Pointer presses a widget.
- `MouseEnter = 8`: Pointer enters a widget.
- `MouseExit = 9`: Pointer leaves a widget.
- `MouseUp = 11`: Pointer releases a widget.
- `Open = 0`: Named document scripts followed by the open action.
- `PageClose = 7`: A page leaves the view.
- `PageOpen = 6`: A page becomes visible.
- `WillClose = 5`: Before closing.
- `WillPrint = 3`: Before printing.
- `WillSave = 1`: Before saving.

## PdfAcrobatJob

```csharp
public sealed class PdfAcrobatJob
```

Single-owner document automation transaction. Worker responses are proposals only. A rejected response, denied operation or failed execution ends the transaction.

- `public string Pending { get; }`: Request for evaluateAcrobat or evaluateAcrobatSequence in browser/xfa-worker.mjs. Null after the last script or failure.
- `public IReadOnlyList<PdfAcrobatCommand> Proposals { get; }`: Untrusted output proposals after all actions have completed. Review the entire batch before authorizing any exports. Only Execute creates output bytes.
- `public void Accept(string response)`: Validates an untrusted JSON array of proposed operations for the current script.
- `public IReadOnlyList<PdfAcrobatOutput> Execute(Func<PdfAcrobatCommand, bool> authorize, CancellationToken cancellation = null)`: Checks every command before generating any outputs. Returns the complete batch once. No file, network, printer or viewer access is granted to the script.

## PdfAcrobatOperation

```csharp
public enum PdfAcrobatOperation
```

Operations that the application can authorize individually.

- `ExportXfdf = 3`: Export scalar form data.
- `ExtractPages = 2`: Prepare a static PDF with visible appearances.
- `Print = 1`: Prepare a static PDF of the requested pages with printable appearances.
- `SaveAs = 0`: Save the interactive snapshot without catalog script triggers.

## PdfAcrobatOutput

```csharp
public sealed record PdfAcrobatOutput
```

In-memory output for a command approved by the host. The host chooses the final destination.

- `public PdfAcrobatOutput(PdfAcrobatCommand Command, ReadOnlyMemory<byte> Content)`: In-memory output for a command approved by the host. The host chooses the final destination.
- `public PdfAcrobatCommand Command { get; init; }`
- `public ReadOnlyMemory<byte> Content { get; init; }`

## PdfAcrobatTrigger

```csharp
public struct PdfAcrobatTrigger : IEquatable<PdfAcrobatTrigger>
```

One explicit host event. Page and annotation are zero-based. Annotation is the index in the page Annots array. Use -1 for an event without a widget.

- `public PdfAcrobatTrigger(PdfAcrobatEvent Activity, int Page = 0, int Annotation = -1)`: One explicit host event. Page and annotation are zero-based. Annotation is the index in the page Annots array. Use -1 for an event without a widget.
- `public PdfAcrobatEvent Activity { get; init; }`
- `public int Annotation { get; init; }`
- `public int Page { get; init; }`

## PdfAlignment

```csharp
public enum PdfAlignment
```

Horizontal alignment within a paragraph's bounding box.

- `Center = 1`: Center each line.
- `Justify = 3`: Distribute word spacing on wrapped lines.
- `Left = 0`: Align with the left edge.
- `Right = 2`: Align with the right edge.

## PdfArchiveMaintenance

```csharp
public sealed record PdfArchiveMaintenance
```

Verified bytes and evidence for the entire requested sequence. Renewed indicates whether the host supplied fresh evidence and a document timestamp during this operation.

- `public PdfArchiveMaintenance(byte[] Document, IReadOnlyList<PdfArchiveReport> Approvals, bool Renewed)`: Verified bytes and evidence for the entire requested sequence. Renewed indicates whether the host supplied fresh evidence and a document timestamp during this operation.
- `public IReadOnlyList<PdfArchiveReport> Approvals { get; init; }`
- `public byte[] Document { get; init; }`
- `public bool Renewed { get; init; }`

## PdfArtworkPlacement

```csharp
public struct PdfArtworkPlacement : IEquatable<PdfArtworkPlacement>
```

A zero-based source page fitted into a rectangle on a sheet. The origin is at bottom left.

- `public PdfArtworkPlacement(int Page, PdfBox Area)`: A zero-based source page fitted into a rectangle on a sheet. The origin is at bottom left.
- `public PdfBox Area { get; init; }`
- `public int Page { get; init; }`

## PdfArtworkSheet

```csharp
public sealed record PdfArtworkSheet
```

One output sheet in points. Placements paint in list order.

- `public PdfArtworkSheet(double Width, double Height, IReadOnlyList<PdfArtworkPlacement> Placements)`: One output sheet in points. Placements paint in list order.
- `public double Height { get; init; }`
- `public IReadOnlyList<PdfArtworkPlacement> Placements { get; init; }`
- `public double Width { get; init; }`

## PdfAttachment

```csharp
public struct PdfAttachment : IEquatable<PdfAttachment>
```

An entry in the embedded-files name tree. Key identifies the entry. FileName is untrusted display text.

- `public PdfAttachment(string Key, string FileName, string Description, int EncodedBytes)`: An entry in the embedded-files name tree. Key identifies the entry. FileName is untrusted display text.
- `public string Description { get; init; }`
- `public int EncodedBytes { get; init; }`
- `public string FileName { get; init; }`
- `public string Key { get; init; }`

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

## PdfBusinessStyle

```csharp
public sealed record PdfBusinessStyle
```

Captions, number punctuation, document language and page dimensions in points. Use a record copy to override individual labels or change paper size.

- `public PdfBusinessStyle(string Language = "en", string Invoice = "Invoice", string Description = "Description", string Quantity = "Quantity", string UnitPrice = "Unit price", string Amount = "Amount", string Subtotal = "Subtotal", string Tax = "Tax", string Total = "Total", string Signed = "Signed", char DecimalSeparator = '.', double Width = 595, double Height = 842)`: Captions, number punctuation, document language and page dimensions in points. Use a record copy to override individual labels or change paper size.
- `public string Amount { get; init; }`
- `public char DecimalSeparator { get; init; }`
- `public string Description { get; init; }`
- `public double Height { get; init; }`
- `public string Invoice { get; init; }`
- `public string Language { get; init; }`
- `public string Quantity { get; init; }`
- `public string Signed { get; init; }`
- `public static PdfBusinessStyle Spanish { get; }`: Spanish captions and decimal comma.
- `public string Subtotal { get; init; }`
- `public string Tax { get; init; }`
- `public string Total { get; init; }`
- `public string UnitPrice { get; init; }`
- `public double Width { get; init; }`

## PdfBusinessTemplates

```csharp
public sealed class PdfBusinessTemplates
```

Reusable templates with a shared organization and static TrueType faces. Each call returns an independent, editable document.

- `public PdfBusinessTemplates(string organization, IReadOnlyList<byte[]> fonts, PdfFlowImage logo = null)`: Copies branding assets for reuse across documents. The optional logo appears in flow layouts.
- `public PdfBusinessStyle Style { get; init; }`: English captions and A4 by default. Page dimensions must be between 360 and 1440 points.
- `public PdfDocument Contract(string title, IReadOnlyList<string> clauses, IReadOnlyDictionary<string, string> values)`: Expands named {{fields}} once in numbered clauses and adds two signature lines. Unknown fields and unmatched delimiters are errors.
- `public PdfDocument Form(string title, IReadOnlyList<PdfFormItem> fields, IReadOnlyDictionary<string, string> values)`: Creates an AcroForm with fourteen fields per A4 page and thirteen per US Letter page. Uses printable Latin-1 text. Missing values default to blank, unchecked or the first choice.
- `public PdfDocument Invoice(string number, string customer, IReadOnlyList<PdfInvoiceLine> lines, string currency = "EUR", decimal taxRate)`: Creates a two-decimal invoice. Tax is a fraction of the sum of rounded lines. Half cents round away from zero. Currency is an uppercase three-letter label.
- `public PdfDocument Report(string title, string summary, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<double> weights = null)`: Creates a paginated report with summary and a repeating table header.

## PdfCmsSigner

```csharp
public delegate byte[] PdfCmsSigner(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after)
```

Returns a detached DER CMS signature over the concatenation of the two supplied ranges.

## PdfCmyk

```csharp
public struct PdfCmyk : IEquatable<PdfCmyk>
```

Process ink fractions from zero to one.

- `public PdfCmyk(double Cyan, double Magenta, double Yellow, double Black)`: Process ink fractions from zero to one.
- `public double Black { get; init; }`
- `public double Cyan { get; init; }`
- `public double Magenta { get; init; }`
- `public double Yellow { get; init; }`

## PdfCollaboration

```csharp
public sealed class PdfCollaboration
```

Single in-memory authority for one shared PDF. Keep this object on the trusted side. Authenticate users before connecting them. The log may contain earlier text.

- `public PdfCollaboration(ReadOnlySpan<byte> pdf, int maxBytes = 67108864, int maxChanges = 4096)`: Starts at revision zero. The file size limit applies separately to every saved PDF.
- `public int PageCount { get; }`: Page count is stable across all supported review operations.
- `public PdfCollaboration.Client Connect(string author, PdfReviewRole role)`: Issues a revocable handle. Never expose this factory to untrusted clients.
- `public byte[] ExportCheckpoint()`: Captures the PDF and ordered review log at one revision. Includes prior text. No connections, roles or retry keys are saved. Protect the checkpoint separately.
- `public static PdfCollaboration FromCheckpoint(byte[] checkpoint, int maxBytes = 67108864, int maxChanges = 4096)`: Resumes a trusted host checkpoint. Verifies discussion order against the saved PDF notes. Authenticate the checkpoint and reconnect participants with freshly assigned roles.

## PdfCollaboration.Client

```csharp
public sealed class PdfCollaboration.Client : IDisposable
```

One participant. A retry key is scoped to the lifetime of this connection.

- `public PdfReviewRevision Commit(int expectedRevision, string requestId, PdfReviewChange change)`: Publishes exactly once for a given request and expected revision. A stale revision fails. Read again and reconcile before submitting a different request.
- `public void Dispose()`: Revokes this connection, including reads and retries.
- `public PdfReviewSnapshot Read()`: Reads an independent copy of the current file and log.

## PdfComposition

```csharp
public sealed class PdfComposition
```

Fluent content description for a single paginated document. Each component runs once.

- `public PdfComposition Component(Action<PdfComposition> section)`: Composes a reusable section in the current flow.
- `public PdfComposition ForEach<T>(IEnumerable<T> records, Action<PdfComposition, T> section)`: Composes each data record in order.
- `public PdfComposition Heading(string text, double size = 20, int font = 0)`: Adds a heading kept with the following lines when possible.
- `public PdfComposition Image(PdfFlowImage image)`: Adds a picture on its own line.
- `public PdfComposition PageBreak()`: Starts the next block on a fresh page. Adjacent breaks collapse.
- `public PdfComposition Paragraph(PdfParagraph block)`: Adds rich runs, including optional floats or grid geometry.
- `public PdfComposition Row(IReadOnlyList<string> columns, IReadOnlyList<double> weights = null, double size = 12, int font = 0)`: Adds a row of text columns with optional relative widths.
- `public PdfComposition Table(PdfFlowTable table)`: Adds a grid, including optional spans and repeating header rows.
- `public PdfComposition Text(string text, double size = 12, int font = 0, PdfAlignment alignment = 0)`: Adds a paragraph with a single text style.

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
- `public static byte[] AccessibleContent2(string title, string language, IEnumerable<IEnumerable<PdfAccessibleElement>> pages, ReadOnlySpan<byte> trueType, double width = 595, double height = 842)`: Creates a PDF/UA-2 candidate with per-page structure in reading order. Positions and table semantics come from the caller. Validate the output independently before publishing it.
- `public static byte[] AccessibleText(string title, string language, IEnumerable<IEnumerable<PdfTextLine>> content, ReadOnlySpan<byte> trueType, double width = 595, double height = 842)`: Creates a PDF/UA-1 candidate with an embedded TrueType face. Use pre-positioned left-to-right text without complex shaping. Verify reading order, language, headings and accessibility independently.
- `public static byte[] AccessibleText2(string title, string language, IEnumerable<IEnumerable<PdfTextLine>> content, ReadOnlySpan<byte> trueType, double width = 595, double height = 842)`: Creates a PDF 2.0 candidate for PDF/UA-2 with a standard structure namespace, embedded TrueType text, H1 headings and paragraphs. Validate independently and review reading order.
- `public void AddCheckBox(int index, string name, PdfBox box, bool selected = false)`: Adds a checkbox with Off and Yes states and explicit vector appearances.
- `public void AddChoiceField(int index, string name, PdfBox box, IReadOnlyList<string> options, int selected = 0)`: Adds a noneditable drop-down with distinct printable Latin-1 labels.
- `public void AddImage(int index, PdfBox box, int width, int height, ReadOnlySpan<byte> rgb)`: Embeds tightly packed top-down RGB8 rows. Image bytes are compressed before returning.
- `public void AddImageStamp(int index, PdfBox box, int width, int height, ReadOnlySpan<byte> rgb, string caption)`: Embeds a custom stamp with its own RGB8 image and printable normal appearance.
- `public void AddInk(int index, ReadOnlySpan<PdfVertex> stroke, int rgb, double width = 2)`: Adds a continuous freehand stroke with round ends. Color is 0xRRGGBB.
- `public void AddNote(int index, PdfBox box, string message, string author = "")`: Adds a standard text note with an optional author.
- `public void AddPage(double width = 595, double height = 842, int? position = null)`: Inserts a blank page. Omit the position to append.
- `public void AddPageLink(int index, PdfBox box, int destination)`: Adds a direct internal navigation link. Both indices start at zero.
- `public int AddParagraph(int index, PdfBox box, string text, double size = 12, PdfAlignment alignment = 0, int rgb = 0, bool bold = false)`: Places a wrapped Latin-1 paragraph in a rectangle. Throws before painting if it does not fit. Returns the number of lines. RGB is a packed 24-bit color.
- `public void AddPolygon(int index, ReadOnlySpan<PdfVertex> vertices, int rgb, double width = 2)`: Adds a closed polygon outline using the supplied vertices in perimeter order.
- `public void AddQuadHighlight(int index, ReadOnlySpan<PdfVertex> corners, int rgb)`: Highlights a convex quadrilateral. Supply the four corners in perimeter order, starting at the upper left and proceeding along the upper edge of the text.
- `public void AddRectangle(int index, PdfBox bounds, int rgb)`: Draws a solid editable rectangle in 0xRRGGBB.
- `public void AddText(int index, string text, double x, double baseline, double fontSize = 12)`: Appends selectable Courier text on a baseline in unrotated PDF coordinates. Supports printable Latin-1.
- `public void AddTextField(int index, string name, PdfBox box, string value = "")`: Creates a top-level single-line AcroForm field with a printable Latin-1 value.
- `public void AddTextMarkup(int index, PdfMarkupKind kind, ReadOnlySpan<PdfBox> lines, int rgb, double? opacity = null)`: Adds one annotation with a normal appearance and a quad per line. Color is 0xRRGGBB. Opacity defaults to 35% for highlights and 100% for strokes.
- `public int AnnotationCount(int index)`: Returns the annotation count, including widgets.
- `public void Append(PdfDocument source)`: Appends all pages, preserving shared resources and direct links within the selection.
- `public static byte[] AppendCadesSignature(ReadOnlySpan<byte> original, string name, DateTimeOffset claimedTime, PdfCmsSigner signer, int capacity = 32768)`: Appends a CAdES approval with a claimed UTC signing time. The caller supplies detached DER CMS with a certificate binding and without a CMS signingTime attribute.
- `public static byte[] AppendSignature(ReadOnlySpan<byte> original, string name, PdfCmsSigner signer, int capacity = 16384)`: Appends an approval signature to an uncertified PDF with no form or flat, unlocked fields. Preserves the exact source prefix. The caller must verify existing signatures and the returned CMS.
- `public static byte[] AppendTimestamp(ReadOnlySpan<byte> original, string name, PdfCmsSigner timestamp, int capacity = 16384)`: Appends a document timestamp. The callback must return an RFC 3161 DER timestamp token for the concatenated ranges. Neither trust nor long-term validation is established by this operation.
- `public static byte[] AppendTimestampedSignature(ReadOnlySpan<byte> original, string name, DateTimeOffset claimedTime, PdfCmsSigner signer, PdfCmsSigner timestamp, int capacity = 32768)`: Appends a CAdES approval with an embedded signature timestamp. The second callback receives the raw signature value as its first span and an empty second span. It returns a DER RFC 3161 token or successful TimeStampResp. Requires single-signer DER CMS without pre-existing unsigned attributes. Verify the resulting evidence.
- `public static byte[] AppendVerifiedSignature(ReadOnlySpan<byte> original, string name, PdfCmsSigner signer, string expectedCertificateSha256, IReadOnlyList<byte[]> trustedRoots, IReadOnlyList<byte[]> evidence, PdfSignatureAppearance appearance = null, int capacity = 16384)`: Appends a detached approval, optionally visible. Returns only if the new signature covers the result, matches the expected SHA-256 leaf fingerprint and passes offline trust and revocation checks. Review any earlier revisions independently.
- `public void Attach(string name, ReadOnlySpan<byte> content)`: Adds a file to a flat embedded-files name tree. Names must be unique printable ASCII basenames.
- `public IReadOnlyList<PdfAttachment> Attachments()`: Lists up to 1000 embedded files without decoding their contents or opening external paths.
- `public PdfAcroFormScriptJob BeginAcroFormScripts(IReadOnlyDictionary<string, string> values = null, byte[] trueType = null)`: Prepares field JavaScript for a trusted external host on a private unsigned AcroForm snapshot. Supports text edits, commit-time keystrokes, validation, ordered calculations and display formatting. Only the application can authorize execution of the pending requests.
- `public PdfAcrobatJob BeginAcrobatAutomation(PdfAcrobatEvent activity)`: Collects the requested document actions on a private unsigned snapshot. Neither opening a document nor starting a job executes JavaScript. Only use with individually reviewed scripts.
- `public PdfAcrobatJob BeginAcrobatSequence(IReadOnlyList<PdfAcrobatTrigger> events, IReadOnlyList<string> readableFields = null)`: Prepares one ordered batch for evaluateAcrobatSequence. The approved scripts share definitions for this sequence only. Include Open first to load named scripts. The application explicitly chooses which scalar field values can enter the worker. No fields are read by default.
- `public static PdfXfaScriptJob BeginXdpScripts(ReadOnlySpan<byte> xdp, IReadOnlyDictionary<string, string> values = null, byte[] trueType = null)`: Starts a single XDP calculation batch with an external JavaScript host. No document code is run automatically. Only authorize scripts from trusted sources.
- `public static PdfXfaScriptJob BeginXfaPacketScripts(ReadOnlySpan<byte> template, ReadOnlySpan<byte> datasets, IReadOnlyDictionary<string, string> values = null, byte[] trueType = null)`: Combines separate template and datasets XML packets and starts a reviewed script batch. Each invocation binds a fresh set of row instances.
- `public PdfXfaScriptJob BeginXfaScripts(IReadOnlyDictionary<string, string> values = null, byte[] trueType = null)`: Starts an external JavaScript calculation batch from an unsigned XFA snapshot. The caller owns script authorization, isolation and execution limits.
- `public void ChangeVisual(int index, PdfVisualItem selection, PdfBox bounds, string text = null)`: Moves or resizes one selected object, optionally changing the line of text. The height determines Courier size and the new text determines width. Shared streams are left intact.
- `public void ClearPageContent(int index)`: Replaces all page drawing commands with a new blank canvas. Annotations and other resources remain.
- `public static PdfDocument Compose(IReadOnlyList<byte[]> fonts, Action<PdfComposition> content, PdfFlowOptions options = null)`: Builds a paginated document from a content callback, static TrueType faces and optional page settings.
- `public PdfDocument ComposeSheets(IReadOnlyList<PdfArtworkSheet> sheets, bool includeAppearances = true, CancellationToken cancellation = null)`: Imposes source artwork on new sheets without rasterization. Fits the rotated crop proportionally and centers it. Repeated placements share a Form XObject.
- `public PdfXfaImport ConvertXfa(IReadOnlyDictionary<string, string> values = null)`: Reflows dynamic XFA with optional values keyed by indexed paths. Returns an independent AcroForm document. Formula results become read-only values. No formula runs in the output.
- `public PdfDocument CopyForViewing(IReadOnlyList<int> indices = null, CancellationToken cancellation = null)`: Copies page artwork for display, keeping passive markup for the viewer to render at its current rotation and zoom. Widget appearances become static. Omits action triggers, navigation and form interaction. Use only with trusted files. This is not a sanitizer.
- `public static byte[] CreateArchiveTimestampRequest(ReadOnlySpan<byte> original, string timestampName, PdfDssEvidence evidence, int capacity = 32768)`: Creates a DER RFC 3161 SHA-256 request for a new document seal. Use the same input, name, evidence order and capacity with SealArchive and return the TSA's DER token or successful TimeStampResp from its callback. No placeholder PDF leaves this method.
- `public void CropPage(int index, PdfBox box)`: Changes the visible crop box. Content outside the crop remains in the file.
- `public void DuplicatePage(int index)`: Duplicates a page after its original. Pages with dependencies on other pages require a wider selection.
- `public static void EditLarge(Stream source, Stream destination, Action<PdfDocument> edit, CancellationToken cancellation = null)`: Edits a complete seekable document and writes a full copy, up to 1792 MiB each. Keep the source stable and do not retain the borrowed editor after the callback. Use a distinct empty destination and discard partial output on failure. Restores the input position. The normal limits on decoded streams, added data, pages and object counts still apply.
- `public static void EditLarge(Stream source, Stream destination, Action<PdfDocument> edit, PdfSaveMode mode, CancellationToken cancellation = null)`: Streams a full, number-preserving, reference-preserving or incremental copy. Incremental mode retains the source including older values and requires a final startxref. Source and destination must be distinct. Discard partial output on any failure.
- `public string ExportReviewXfdf()`: Exports page notes, reply relationships and multi-line text marks to an XFDF annots packet.
- `public string ExportXfdf()`: Exports editable scalar fields in XFDF. Password fields and external file references are omitted.
- `public PdfDocument Extract(params int[] indices)`: Creates a new document with the requested distinct pages, in order, without catalog metadata.
- `public static PdfDocument ExtractPages(Stream source, int[] indices, CancellationToken cancellation = null)`: Extracts distinct pages from a seekable PDF of up to 1792 MiB starting at its current position. Indexes objects through a 32 KiB window. Index reads and selected streams each have a 128 MiB budget. Leaves the stream open and restores its position. The result is independent of the source.
- `public byte[] FillFields(IReadOnlyDictionary<string, string> values)`: Fills supported unsigned fields by appending an incremental revision to a fresh copy. Previous values remain.
- `public byte[] FillHybrid(IReadOnlyDictionary<string, string> bindings, IReadOnlyDictionary<string, string> values, byte[] trueType = null)`: Updates an unsigned hybrid form using a caller-reviewed map from unique AcroForm field names to exact indexed XFA template paths. Values are keyed by AcroForm name. Requires complete one-to-one mapping, compatible types and consistent existing values.
- `public byte[] FillXfdf(string xml)`: Returns a filled copy from a flat scalar XFDF field list. The incremental revision retains earlier values.
- `public static int FirstPageByteCount(ReadOnlySpan<byte> prefix, long? fileLength = null)`: Returns the byte count needed for a tentative first-page preview, or zero when unknown. Supply the first 1024 bytes. The declared file length is checked when provided.
- `public static PdfDocument FlowRichText(IReadOnlyList<byte[]> fonts, IEnumerable<PdfParagraph> paragraphs, PdfFlowOptions options = null)`: Creates a paginated, selectable document. Fallback tries the supplied static TrueType faces in order for each uncovered grapheme. Spaces collapse and explicit line breaks are retained.
- `public static PdfDocument FlowText(string text, ReadOnlySpan<byte> trueType, double size = 12, double width = 595, double height = 842, double margin = 36, PdfAlignment alignment = 0)`: Wraps left-to-right and right-to-left paragraphs across new pages using one embedded TrueType face. Applies Docling's bidirectional ordering, contextual forms, ligatures and kerning. Preserves logical line text with ActualText. Whitespace between words is collapsed. Unsupported clusters are rejected.
- `public static PdfDocument FromHtml(string html, IReadOnlyList<byte[]> fonts, PdfFlowOptions options = null, IReadOnlyDictionary<string, int> fontFamilies = null, IReadOnlyDictionary<string, PdfFlowImage> images = null)`: Typesets balanced HTML fragments with local CSS, static TrueType faces and optional RGB images. Map CSS families (or @font-face URLs) to font indices. Supply images by exact src. No scripts, external stylesheets or network requests. See README for the supported subset.
- `public void Highlight(int index, PdfBox box)`: Adds a yellow highlight spanning the supplied rectangle.
- `public static PdfXfaImport ImportXdp(ReadOnlySpan<byte> xdp, IReadOnlyDictionary<string, string> values = null)`: Converts a UTF-8 XDP template and datasets to static AcroForm fields. Supports the bounded Docling layout and calculation subset. Scripts and unbound data are discarded.
- `public IEnumerable<PdfFinding> Inspect()`: Observes selected archival, accessibility and geometry issues. This is not a PDF/A or PDF/UA validator.
- `public IReadOnlyList<PdfFinding> InspectPrint()`: Checks selected structural requirements of the CMYK print output produced by this library. Inspect the reopened file. Unsupported resources are reported. This does not certify PDF/X conformance, interpret arbitrary content operators or measure ink coverage or effective resolution.
- `public IReadOnlyList<PdfFinding> InspectProfile(PdfOutputProfile profile)`: Checks a reopened file against the library's output conventions for the requested profile. Findings identify defects or constructs requiring further review. An empty list does not certify conformance.
- `public string[] Keys(int objectId)`: Lists the raw PDF keys of an indirect dictionary.
- `public static PdfArchiveMaintenance MaintainArchive(ReadOnlySpan<byte> pdf, IReadOnlyList<string> approvals, PdfArchivePolicy policy, TimeSpan interval, string nextSeal, Func<IReadOnlyList<PdfArchiveReport>, PdfDssEvidence> refresh, PdfCmsSigner timestamp)`: Revalidates the complete sequence. Once the latest seal reaches the requested age, obtains evidence from the trusted host and appends exactly one seal. Run periodically on the last accepted copy. The host sets a renewal interval shorter than evidence validity.
- `public PdfDocument MergeDossiers(PdfDocument source, string fieldPrefix = "imported", CancellationToken cancellation = null)`: Combines the MergeWith page graphs and restores local outline hierarchies, displayed labels and embedded file payloads. Labels become literal prefixes. Duplicate attachment names fail the whole merge.
- `public PdfDocument MergeWith(PdfDocument source, string fieldPrefix = "imported", CancellationToken cancellation = null)`: Combines two complete unsigned page graphs in a new document. Incoming AcroForm fields are grouped under fieldPrefix. Supports font resources, default-on layer configurations and nested tagged trees with compatible custom maps. As with Extract, document metadata and name trees are omitted.
- `public void MovePage(int from, int to)`: Moves one page to a zero-based final position.
- `public IEnumerable<PdfNote> Notes(int index)`: Reads text notes and resolves reply targets. ASCII and UTF-16BE are supported.
- `public static PdfDocument Open(ReadOnlySpan<byte> pdf)`: Parses an owned copy of a PDF, up to 128 MiB. Use OpenEncrypted for password-protected input.
- `public static PdfDocument Open(ReadOnlySpan<byte> pdf, int maxBytes)`: Parses an owned copy with an explicit input budget up to 1792 MiB. A budget above 128 MiB applies to ordinary Save too. Use EditLarge to avoid the input copy.
- `public static PdfDocument Open(Stream source, int maxBytes = 134217728, CancellationToken cancellation = null)`: Reads a seekable input from the current position through its end into one owned buffer. Leaves the stream open. Defaults to 128 MiB. Explicit limits up to 1792 MiB also raise the output limit for ordinary Save. Prefer EditLarge for bounded memory.
- `public static PdfDocument OpenEncrypted(ReadOnlySpan<byte> pdf, string password)`: Opens an unsigned Standard-handler PDF (R2–R6) using platform cryptography. Requires the owner password or unrestricted user permissions. Returns a new unencrypted base revision. Use SaveEncrypted to protect the result, including after any edits.
- `public static PdfDocument OpenForRecipient(ReadOnlySpan<byte> pdf, Func<ReadOnlyMemory<byte>, byte[]> unwrap)`: Opens an unsigned Adobe.PubSec s5 AES-256 document as an unencrypted editable copy. Requires unrestricted recipient permissions. Supply a trusted local CMS provider that returns null for unrelated envelopes or a fresh 24-byte decrypted payload. The payload is cleared after use. Never authorize key access based on information from the PDF itself.
- `public static PdfDocument OpenWithRecipientKey(ReadOnlySpan<byte> pdf, X509Certificate2 certificate, RSA privateKey)`: Opens an unrestricted Adobe.PubSec s5 copy with a caller-selected RSA key, including a non-exportable provider key. Requires RSA-OAEP SHA-256 support. The caller owns both objects and authorizes any hardware or PIN interaction.
- `public static PdfDocument OpenWithRecipientPfx(ReadOnlySpan<byte> pdf, ReadOnlySpan<byte> pfx, ReadOnlySpan<char> password)`: Opens an unrestricted recipient copy using a single-key, password-protected PKCS#12 bundle. The caller retains ownership of the input and password.
- `public static PdfXfaSession OpenXdpSession(ReadOnlySpan<byte> template, ReadOnlySpan<byte> datasets, PdfXfaOptions options = null)`: Combines separate template and datasets XML packets. Reuse the template with new datasets to add or remove repeating rows without carrying edits into unrelated records.
- `public static PdfXfaSession OpenXdpSession(ReadOnlySpan<byte> xdp, PdfXfaOptions options = null)`: Starts a recalculating session from an XDP packet with a private copy of the input.
- `public PdfXfaSession OpenXfaSession(PdfXfaOptions options = null)`: Starts a recalculating session from this document's current unsigned snapshot.
- `public PdfImageOptimization OptimizeImages(int maxDimension, CancellationToken cancellation = null)`: Creates a lossy copy by averaging sample blocks of large, simple 8-bit RGB and gray images. Preserves the drawing matrix and skips masked, unsupported or already smaller images. maxDimension is a pixel ceiling on the long side. Only smaller encoded streams replace the originals.
- `public PdfPageInfo Page(int index)`: Reads unrotated page boxes and clockwise rotation in degrees.
- `public IReadOnlyList<string> PageLabels()`: Returns the display label of every page in physical order. Without a label tree, returns 1, 2, …
- `public byte[] ReadAttachment(string key, int maxBytes = 16777216)`: Returns the decoded bytes for one embedded-file key. The caller chooses any output location. The decode budget is at most 16 MiB and includes intermediate filter results.
- `public PdfLocalizedProperties ReadLocalizedProperties()`: Reads language alternatives and ordered authors from XMP with an Info fallback. Language keys are case-insensitive. Ambiguous duplicate entries are rejected.
- `public IReadOnlyList<PdfOutlineItem> ReadOutline()`: Reads bookmarks in depth-first order, including closed branches. Supports explicit and named local destinations and local GoTo actions. Does not execute actions or preserve zoom settings.
- `public PdfProperties ReadProperties()`: Reads title, author, subject, keywords and creator from Info with a fallback to XMP. For XMP alternatives prefers x-default. For an author sequence reads the first entry.
- `public byte[] ReadStream(int objectId)`: Returns the original encoded stream bytes as an independent copy.
- `public PdfDocument RebuildArtwork(IReadOnlyList<int> indices = null, bool includeAppearances = true, CancellationToken cancellation = null)`: Builds independent pages from native artwork, preserving source paint operators, fonts, color resources and page geometry. Optionally paints normal annotation appearances, generating missing AcroForm widget appearances where supported. Use trusted files. Discards interactivity and structure. Does not redact or sanitize content.
- `public static byte[] RebuildIndex(ReadOnlySpan<byte> pdf)`: Rebuilds a classic cross-reference table from a single unsigned revision with intact objects and trailer. Accepts a missing final EOF marker. Refuses ambiguous revisions and preserves object numbers.
- `public static byte[] RecoverMissingTrailer(ReadOnlySpan<byte> pdf)`: Recovers an unsigned classic PDF cut off after its last complete object, without a trailer. Requires a unique catalog, direct stream lengths and no previous revision. Writes only the reachable graph. Review the result manually. Trailer metadata and identifiers cannot be recovered.
- `public int? ReferenceId(int objectId, string key)`: Returns the target object number of an indirect dictionary entry, or null.
- `public void RemoveAnnotation(int index, int position)`: Removes a non-widget annotation. This does not erase historical data.
- `public bool RemoveAttachment(string key)`: Removes one entry and flattens the remaining embedded-files name tree. Other references and previous revisions can retain the file. Returns false if the key does not exist.
- `public void RemoveAttachmentIndex()`: Removes the embedded-files name tree. Other references and previous revisions may retain payloads.
- `public void RemovePage(int index)`: Removes one page. Dangling destinations block saving.
- `public void RemoveVisual(int index, PdfVisualItem selection)`: Removes the selected paint operation. Unused resources and prior revisions may remain. This operation is unsuitable for redaction.
- `public int ReplaceOccurrences(int index, string before, string after)`: Replaces all non-overlapping Latin-1 occurrences within WinAnsi Tj and quote strings or across adjacent Tj and TJ operators in the same stream and text object. Retains kerning numbers. No layout adjustment or redaction is performed.
- `public int ReplaceText(int index, string before, string after)`: Replaces exact text-show operands of a WinAnsi Type 1 font in plain or Flate page streams. Leaves shared resources untouched. No reflow or removal of historical copies is implied.
- `public void ReplyToNote(int index, int position, string message, string author)`: Adds a threaded reply to a text annotation on the same page.
- `public static IReadOnlyList<PdfSignatureReview> ReviewRecipientSignatures(ReadOnlySpan<byte> pdf, X509Certificate2 certificate, RSA privateKey, IReadOnlyList<byte[]> trustedRoots = null, IReadOnlyList<byte[]> evidence = null, DateTimeOffset? verificationTime = null)`: Reviews detached signatures over original ciphertext without saving a decrypted document. Requires extraction permission. Without explicit trust roots only integrity and coverage are checked.
- `public static IReadOnlyList<PdfSignatureReview> ReviewSignatures(byte[] pdf, IReadOnlyList<byte[]> trustedRoots, IReadOnlyList<byte[]> evidence = null, DateTimeOffset? verificationTime = null)`: Checks named signatures and document timestamps against explicit DER roots, the embedded DSS and optional additional CRLs or OCSP responses. No network lookups. Requires platform X509 support.
- `public void RotatePage(int index, int degrees)`: Rotates one page clockwise by a multiple of 90 degrees.
- `public static PdfPageRecovery SalvageDamagedPages(ReadOnlySpan<byte> pdf, bool allowPhysicalOrder = false)`: Opt-in partial salvage with inferred stream lengths, Flate checks and first-visit page order. Subject to the same losses as SalvagePages. Inspect inferred boundaries and all omissions before use.
- `public static PdfPageRecovery SalvagePages(ReadOnlySpan<byte> pdf, bool allowPhysicalOrder = false)`: Last-resort reconstruction of page content and resources from one damaged classic revision. Discards annotations, forms, tags, catalog features and metadata. Never use as a sanitizer or for redaction. With no usable page order, allowPhysicalOrder must be explicitly enabled to include orphan page objects.
- `public byte[] Save(PdfSaveMode mode = 0)`: Returns a complete PDF, leaving this working copy unchanged.
- `public void Save(Stream destination, PdfSaveMode mode = 0)`: Writes sequentially to a fresh destination and leaves it open. Discard partial output on failure.
- `public byte[] SaveEncrypted(string password, string ownerPassword)`: Writes a PDF 2.0 full copy with the AES-256 standard handler (R6). Requires platform crypto. Both passwords must be distinct printable ASCII strings of 1–127 characters. All user operations are allowed.
- `public byte[] SaveEncrypted(string password, string ownerPassword, PdfPermissions permissions)`: Writes AES-256 R6 output with viewer permissions for the user password. Restrictions rely on the reader. The owner password always has full control.
- `public byte[] SaveForCertificates(IReadOnlyList<X509Certificate2> recipients, PdfPermissions permissions = 3388)`: Writes an Adobe.PubSec s5 PDF with AES-256 and one RSA-OAEP SHA-256 CMS envelope per recipient. The caller authenticates the recipient certificates before use. Requires platform crypto. Restricted recipients cannot change encryption in a compliant viewer. No private key is requested.
- `public byte[] SaveForCertificates(IReadOnlyList<X509Certificate2> recipients, PdfPermissions permissions, bool useKeyIdentifier)`: Optionally addresses the recipient by its certificate Subject Key Identifier extension.
- `public byte[] SaveLinearized()`: Writes a web-optimized full copy with first-page and shared-object hints. Requires an unsigned document. Keeps tags, layers and vacant signature widgets. Preserves form packets without executing them. Supports nested fit-page bookmarks and page labels.
- `public static byte[] SealArchive(ReadOnlySpan<byte> original, string signatureName, string timestampName, PdfDssEvidence evidence, PdfCmsSigner timestamp, PdfArchivePolicy policy, out PdfArchiveReport report, int capacity = 32768)`: Extends the DSS and adds a nonvisual RFC 3161 document timestamp covering it in the same revision. Requires a signature timestamp. Returns only if all seals and the named signature verify under the supplied offline policy. This is an evidence check, not a regulatory or qualified-signature determination.
- `public void SetBookmarks(ReadOnlySpan<PdfBookmark> entries)`: Replaces all outlines with direct fit-page destinations. Empty input removes the outlines.
- `public void SetLanguage(string language)`: Sets the catalog language tag. Caller supplies an appropriate language for the content.
- `public void SetLocalizedProperties(PdfLocalizedProperties properties)`: Replaces XMP title and subject alternatives and authors. Preserves unrelated metadata. Each nonempty alternative list must include x-default. Up to 256 entries per property.
- `public void SetOutline(ReadOnlySpan<PdfOutlineItem> entries)`: Replaces the outline with a hierarchy of fit-page destinations. Empty input removes it. Depth may increase by one at a time. Closed branches keep their descendants.
- `public void SetPageLabels(ReadOnlySpan<PdfLabelRange> ranges)`: Sets logical page numbers after assembling pages. The first range starts at index zero. Empty input removes custom labels so pages can be assembled again.
- `public void SetProperties(PdfProperties properties, bool updateXmp = true)`: Replaces five Info properties and, by default, their XMP equivalents. Keeps unrelated properties. Replaces all language alternatives and author entries of the selected properties.
- `public void SetTitle(string title)`: Updates the document information dictionary without discarding other properties.
- `public byte[] Sign(PdfCmsSigner signer, int capacity = 16384)`: Signs a full copy with one invisible approval field. The caller supplies and validates the detached CMS. Requires an unsigned document without existing forms. This does not establish trust or PAdES conformance.
- `public byte[] SignForCertificates(IReadOnlyList<X509Certificate2> recipients, PdfCmsSigner signer, PdfPermissions permissions = 3388, bool useKeyIdentifier = false, int capacity = 16384)`: Writes an encrypted copy and signs the ciphertext with a detached CMS supplied by the host. Requires an unsigned document. Check the returned signature and the identity of each recipient independently.
- `public static byte[] TaggedArchive(string title, string language, IEnumerable<IEnumerable<PdfTextLine>> content, ReadOnlySpan<byte> trueType, ReadOnlySpan<byte> srgb, double width = 595, double height = 842)`: Creates a tagged PDF/A-2a candidate with selectable text and an embedded TrueType face. Supply a font licensed for embedding and an sRGB profile. Validate the output independently.
- `public static PdfDocument TaggedText(string title, string language, IEnumerable<IEnumerable<PdfTextLine>> content, double width = 595, double height = 842)`: Creates equally sized pages of headings and paragraphs with a structure tree, parent tree, language and basic XMP. Does not embed Courier or assert PDF/UA or PDF/A compliance.
- `public static IReadOnlyList<PdfArchiveReport> ValidateArchiveApprovals(ReadOnlySpan<byte> pdf, IReadOnlyList<string> approvals, PdfArchivePolicy policy, DateTimeOffset? verificationTime = null)`: Verifies every listed approval in signing order against the same snapshot. Requires all approvals before the first seal. Subsequent approvals must be invisible. Require every status to be evidence-verified. Does not determine regulatory compliance.
- `public static PdfPadesLtaResult ValidatePadesLta(ReadOnlySpan<byte> pdf, string signatureName, PdfArchivePolicy policy, Func<ReadOnlyMemory<byte>, string> trustedValidator, DateTimeOffset? verificationTime = null)`: Checks sealed revisions and a trusted validator's ETSI TS 119 102-2 v1.4.1 XML for the same PDF. The callback must run a trusted archival validator on the exact bytes and validate its report schema. Never use XML supplied by the PDF or an untrusted caller. Supports one approval, a signature timestamp and one or more document timestamps.
- `public static PdfProfileResult ValidateProfile(ReadOnlySpan<byte> pdf, PdfOutputProfile profile, PdfProfileValidator validate)`: Combines structural inspection and a mandatory independent validator. The application supplies a trusted host, independent of the PDF. Incomplete, contradictory or wrong-profile evidence throws.
- `public IReadOnlyList<PdfVisualItem> VisualItems(int index)`: Finds isolated Courier lines, image placements and solid rectangles on the current page. Content with unsupported operators is left alone. Text bounds approximate a Courier em box.
- `public PdfDocument WithClippedFormText(byte[] trueType, CancellationToken cancellation = null)`: Regenerates interactive field appearances using selectable text as a clipping path. This avoids separate form and page font smoothing in PDFium. Viewer edits can replace the generated appearance. Regeneration can replace custom artwork and formatted labels. Supply a licensed embeddable TrueType face so every renderer has the required outlines.
- `public PdfDocument WithFormAppearances(byte[] trueType = null, bool regenerate = false, CancellationToken cancellation = null)`: Returns an independent interactive AcroForm with normal appearances for page widgets. Existing usable appearances are preserved unless regenerate is set. Supply an embeddable TrueType font for Unicode. Does not execute scripts, change field values or preserve signatures.
- `public PdfDocument WithPageMarks(PdfPageMarks marks, int firstPage = 0, int? pageCount = null, CancellationToken cancellation = null)`: Creates an independent copy with page marks on a consecutive range. Indices start at zero. Honors the crop box and rotation. Marks use standard Courier and are removable page content.
- `public PdfDocument WithReviewXfdf(string xml)`: Creates a new copy with XFDF text notes, same-page replies and multi-line text marks. No actions, appearances or file references are imported. Unsupported annotations are rejected.
- `public PdfDocument WithUnicodePageMarks(PdfPageMarks marks, ReadOnlySpan<byte> trueType, int firstPage = 0, int? pageCount = null, CancellationToken cancellation = null)`: Marks a range using a single embeddable TrueType face for both watermark and Bates labels. Supports left-to-right text without complex shaping. The caller supplies the font and embedding rights.

## PdfDssEvidence

```csharp
public sealed record PdfDssEvidence
```

DER certificates, certificate revocation lists and OCSP responses supplied by the caller. These are candidate evidence. Only policy anchors are trusted.

- `public PdfDssEvidence(IReadOnlyList<byte[]> Certificates, IReadOnlyList<byte[]> Crls, IReadOnlyList<byte[]> Ocsp)`: DER certificates, certificate revocation lists and OCSP responses supplied by the caller. These are candidate evidence. Only policy anchors are trusted.
- `public IReadOnlyList<byte[]> Certificates { get; init; }`
- `public IReadOnlyList<byte[]> Crls { get; init; }`
- `public IReadOnlyList<byte[]> Ocsp { get; init; }`

## PdfFinding

```csharp
public struct PdfFinding : IEquatable<PdfFinding>
```

A structural observation. PageIndex is zero-based or null for a document-wide finding.

- `public PdfFinding(string Code, int? PageIndex = null)`: A structural observation. PageIndex is zero-based or null for a document-wide finding.
- `public string Code { get; init; }`
- `public int? PageIndex { get; init; }`

## PdfFlowImage

```csharp
public sealed record PdfFlowImage
```

Top-down packed RGB8 image with a display width in points, optional right alignment and text gutter.

- `public PdfFlowImage(int Width, int Height, byte[] Rgb, double DisplayWidth, bool Right = false, double Gap = 6)`: Top-down packed RGB8 image with a display width in points, optional right alignment and text gutter.
- `public double DisplayWidth { get; init; }`
- `public double Gap { get; init; }`
- `public int Height { get; init; }`
- `public byte[] Rgb { get; init; }`
- `public bool Right { get; init; }`
- `public int Width { get; init; }`

## PdfFlowOptions

```csharp
public sealed record PdfFlowOptions
```

Page and column dimensions in points. Columns fill from left to right.

- `public PdfFlowOptions(double Width = 595, double Height = 842, double Margin = 36, int Columns = 1, double Gutter = 12)`: Page and column dimensions in points. Columns fill from left to right.
- `public int Columns { get; init; }`
- `public PdfTextRun Footer { get; init; }`: Single line centered in the bottom margin. Supports {page} and {pages}.
- `public double Gutter { get; init; }`
- `public PdfTextRun Header { get; init; }`: Single line centered in the top margin. Supports {page} and {pages}.
- `public double Height { get; init; }`
- `public double Margin { get; init; }`
- `public bool PreservePageBreaks { get; init; }`: When reflowing existing text, start a new page at each source page boundary.
- `public bool RecoverGraphics { get; init; }`: When recovering a document, paginate rectangular tables and decoded pictures as flow blocks.
- `public double Width { get; init; }`

## PdfFlowTable

```csharp
public sealed record PdfFlowTable
```

Rectangular text cells in reading order. Width defaults to equal columns.

- `public PdfFlowTable(IReadOnlyList<IReadOnlyList<string>> Rows, double Size = 10, int FontIndex = 0, bool RepeatHeader = true)`: Rectangular text cells in reading order. Width defaults to equal columns.
- `public IReadOnlyList<PdfAlignment> Alignments { get; init; }`: Optional alignment per column. A merged cell uses the alignment of its first column.
- `public bool Borderless { get; init; }`: Suppresses the cell outlines while retaining column layout and padding.
- `public IReadOnlyList<double> ColumnWeights { get; init; }`: Positive relative widths, one per column.
- `public int FontIndex { get; init; }`
- `public int HeaderRows { get; init; }`: Number of leading rows kept together and repeated when RepeatHeader is enabled.
- `public bool RepeatHeader { get; init; }`
- `public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; }`
- `public double Size { get; init; }`
- `public IReadOnlyList<(int, int, int, int)> Spans { get; init; }`: Zero-based top-left anchors and extents. Covered cells must contain empty strings.

## PdfFormItem

```csharp
public sealed record PdfFormItem
```

Reusable single-line field. Checkbox values are true or false. Choices use exact labels.

- `public PdfFormItem(string Name, string Label, bool CheckBox = false, IReadOnlyList<string> Choices = null)`: Reusable single-line field. Checkbox values are true or false. Choices use exact labels.
- `public bool CheckBox { get; init; }`
- `public IReadOnlyList<string> Choices { get; init; }`
- `public string Label { get; init; }`
- `public string Name { get; init; }`

## PdfHistory

```csharp
public sealed class PdfHistory
```

Bounded, in-memory history of complete PDF snapshots. Old snapshots may contain removed data. Discard history after sensitive edits. Checkpoints require trusted storage. No thread synchronization.

- `public PdfHistory(ReadOnlySpan<byte> pdf, int maxVersions = 16, int maxBytes = 67108864)`: Starts with an independent copy of the input. The byte limit includes the current version.
- `public bool CanRedo { get; }`: Whether a later version is retained.
- `public bool CanUndo { get; }`: Whether an earlier version is retained.
- `public PdfVersion Current { get; }`: Current version metadata.
- `public int RetainedBytes { get; }`: Total bytes in retained PDF snapshots.
- `public IReadOnlyList<PdfVersion> Versions { get; }`: Retained versions, oldest first, including redo targets.
- `public PdfVersion Commit(string label, Action<PdfDocument> edit)`: Applies an edit to a private working copy. Failure leaves the timeline unchanged. Committing a new edit discards redo targets and evicts the oldest snapshots as necessary.
- `public byte[] ExportCheckpoint()`: Exports the full retained timeline including redo targets and potentially removed content. The 128 MiB checkpoint is neither encrypted nor authenticated. Protect it separately.
- `public static PdfHistory FromCheckpoint(byte[] checkpoint, int maxVersions = 16, int maxBytes = 67108864)`: Restores an independently authenticated checkpoint. The host supplies fresh retention limits. Each PDF is opened before the history is returned. The input array is not retained.
- `public PdfVersion Redo()`: Moves to the next version.
- `public PdfVersion Restore(long id)`: Selects a retained version while preserving the timeline until the next edit.
- `public byte[] Save()`: Returns a copy of the current file.
- `public PdfVersion Undo()`: Moves to the preceding version.

## PdfImageOptimization

```csharp
public sealed record PdfImageOptimization
```

Compact output and counts of unique image objects. Skipped includes images already within the limit.

- `public PdfImageOptimization(byte[] Bytes, int Resized, int Skipped)`: Compact output and counts of unique image objects. Skipped includes images already within the limit.
- `public byte[] Bytes { get; init; }`
- `public int Resized { get; init; }`
- `public int Skipped { get; init; }`

## PdfInvoiceLine

```csharp
public sealed record PdfInvoiceLine
```

One invoice line. Quantities must be positive and prices nonnegative.

- `public PdfInvoiceLine(string Description, decimal Quantity, decimal UnitPrice)`: One invoice line. Quantities must be positive and prices nonnegative.
- `public string Description { get; init; }`
- `public decimal Quantity { get; init; }`
- `public decimal UnitPrice { get; init; }`

## PdfLabelRange

```csharp
public struct PdfLabelRange : IEquatable<PdfLabelRange>
```

Numbering from the zero-based PageIndex until the next range or the end of the document.

- `public PdfLabelRange(int PageIndex, PdfLabelStyle Style = 0, string Prefix = "", int Start = 1)`: Numbering from the zero-based PageIndex until the next range or the end of the document.
- `public int PageIndex { get; init; }`
- `public string Prefix { get; init; }`
- `public int Start { get; init; }`
- `public PdfLabelStyle Style { get; init; }`

## PdfLabelStyle

```csharp
public enum PdfLabelStyle
```

Number format for the logical page label displayed by a viewer.

- `Decimal = 0`: Arabic numerals.
- `LettersLower = 4`: a through z, then aa through zz.
- `LettersUpper = 3`: A through Z, then AA through ZZ.
- `PrefixOnly = 5`: Display only the prefix.
- `RomanLower = 2`: Lowercase Roman numerals.
- `RomanUpper = 1`: Uppercase Roman numerals.

## PdfLocalizedProperties

```csharp
public sealed record PdfLocalizedProperties
```

Localized XMP alternatives and a creator sequence. Use x-default for the Info title and subject. The first author supplies the Info author. Empty collections remove values.

- `public PdfLocalizedProperties(IReadOnlyDictionary<string, string> Titles, IReadOnlyDictionary<string, string> Subjects, IReadOnlyList<string> Authors)`: Localized XMP alternatives and a creator sequence. Use x-default for the Info title and subject. The first author supplies the Info author. Empty collections remove values.
- `public IReadOnlyList<string> Authors { get; init; }`
- `public IReadOnlyDictionary<string, string> Subjects { get; init; }`
- `public IReadOnlyDictionary<string, string> Titles { get; init; }`

## PdfMarkupKind

```csharp
public enum PdfMarkupKind
```

Text review marks with one or more horizontal line rectangles.

- `Highlight = 0`: Fill the selected areas.
- `StrikeOut = 2`: Draw a line through the middle.
- `Underline = 1`: Draw a line near the lower edge.

## PdfNote

```csharp
public struct PdfNote : IEquatable<PdfNote>
```

A text note with its zero-based position in the page annotation array.

- `public PdfNote(int Position, string Author, string Message, int? ReplyTo)`: A text note with its zero-based position in the page annotation array.
- `public string Author { get; init; }`
- `public string Message { get; init; }`
- `public int Position { get; init; }`
- `public int? ReplyTo { get; init; }`

## PdfOutlineItem

```csharp
public struct PdfOutlineItem : IEquatable<PdfOutlineItem>
```

One bookmark in reading order. Depth zero denotes a top-level entry. PageIndex is zero-based.

- `public PdfOutlineItem(string Title, int PageIndex, int Depth = 0, bool Expanded = true)`: One bookmark in reading order. Depth zero denotes a top-level entry. PageIndex is zero-based.
- `public int Depth { get; init; }`
- `public bool Expanded { get; init; }`
- `public int PageIndex { get; init; }`
- `public string Title { get; init; }`

## PdfOutputProfile

```csharp
public enum PdfOutputProfile
```

Candidate output profiles supported by the structural inspector.

- `Accessible1 = 2`: Tagged PDF/UA-1 text.
- `Accessible2 = 4`: Tagged PDF 2.0 text for PDF/UA-2.
- `Archive2A = 1`: Tagged PDF/A-2a with an RGB output intent.
- `Archive2B = 0`: Raster PDF/A-2b with an RGB output intent.
- `PrintX4 = 3`: CMYK PDF/X-4.

## PdfPadesLtaResult

```csharp
public sealed record PdfPadesLtaResult
```

Combined technical checks for one PAdES approval. ReportSha256 covers the UTF-8 XML returned by the trusted provider. A pass establishes neither qualified status nor certification.

- `public PdfPadesLtaResult(string PdfSha256, PdfArchiveReport Archive, string ReportSha256, string Issue)`: Combined technical checks for one PAdES approval. ReportSha256 covers the UTF-8 XML returned by the trusted provider. A pass establishes neither qualified status nor certification.
- `public PdfArchiveReport Archive { get; init; }`
- `public string Issue { get; init; }`
- `public bool Passed { get; }`: Both the managed archive policy and independent LTA checks succeeded for every proof.
- `public string PdfSha256 { get; init; }`
- `public string ReportSha256 { get; init; }`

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

## PdfPageMarks

```csharp
public sealed record PdfPageMarks
```

Page overlays. Set BatesStart to enable consecutive numbers in the lower right. Set Watermark for a diagonal translucent caption. Distances are in display points.

- `public PdfPageMarks(string Watermark = null, double Opacity = 0.18, int? BatesStart = null, string BatesPrefix = "", int Digits = 6, double Margin = 14, double NumberSize = 10)`: Page overlays. Set BatesStart to enable consecutive numbers in the lower right. Set Watermark for a diagonal translucent caption. Distances are in display points.
- `public string BatesPrefix { get; init; }`
- `public int? BatesStart { get; init; }`
- `public int Digits { get; init; }`
- `public double Margin { get; init; }`
- `public double NumberSize { get; init; }`
- `public double Opacity { get; init; }`
- `public string Watermark { get; init; }`

## PdfPageRecovery

```csharp
public sealed record PdfPageRecovery
```

Partial recovery of page artwork. Object IDs refer to the input. Omitted pages include unreachable leaves and missing kids. Physical order may expose abandoned pages. Review before sharing.

- `public PdfPageRecovery(byte[] Bytes, IReadOnlyList<int> RecoveredObjectIds, IReadOnlyList<int> OmittedObjectIds, bool UsedPhysicalOrder, int? TruncatedStreamId)`: Partial recovery of page artwork. Object IDs refer to the input. Omitted pages include unreachable leaves and missing kids. Physical order may expose abandoned pages. Review before sharing.
- `public byte[] Bytes { get; init; }`
- `public IReadOnlyList<int> CorruptStreamIds { get; init; }`: Flate streams rejected during recovery. Dependent pages are omitted.
- `public IReadOnlyList<int> OmittedObjectIds { get; init; }`
- `public IReadOnlyList<int> RecoveredObjectIds { get; init; }`
- `public IReadOnlyList<int> RepairedLengthIds { get; init; }`: Streams whose lengths were inferred from delimiters.
- `public int SkippedPageLinks { get; init; }`: Repeated, cyclic or malformed page links ignored in damaged mode.
- `public int? TruncatedStreamId { get; init; }`
- `public bool UsedPhysicalOrder { get; init; }`

## PdfParagraph

```csharp
public sealed record PdfParagraph
```

Runs in logical order. MinimumLines controls widows and orphans when a split is unavoidable.

- `public PdfParagraph(IReadOnlyList<PdfTextRun> Runs, PdfAlignment Alignment = 0, double SpaceAfter = 0, bool KeepWithNext = false, int MinimumLines = 2)`: Runs in logical order. MinimumLines controls widows and orphans when a split is unavoidable.
- `public PdfAlignment Alignment { get; init; }`
- `public bool KeepWithNext { get; init; }`
- `public int MinimumLines { get; init; }`
- `public PdfFlowImage OppositePicture { get; init; }`: Optional second picture on the opposite edge. Text clears each picture independently.
- `public bool PageBreakBefore { get; init; }`: Starts a new page before this paragraph, except at the beginning of the document.
- `public PdfFlowImage Picture { get; init; }`: Optional RGB picture. With text, floats along the selected column edge until the text clears it.
- `public IReadOnlyList<PdfTextRun> Runs { get; init; }`
- `public double SpaceAfter { get; init; }`
- `public PdfFlowTable Table { get; init; }`: Optional table instead of runs. Rows stay together and the first row can repeat.

## PdfPermissions

```csharp
public enum PdfPermissions
```

Advisory user permissions. Assistive access is always allowed.

- `All = 3388`: All operations.
- `Annotate = 32`: Comment and fill forms.
- `Assemble = 1024`: Assemble pages.
- `Copy = 16`: Extract text and graphics.
- `Fill = 256`: Fill existing form fields.
- `Modify = 8`: Modify page content.
- `Print = 4`: Low resolution printing.
- `PrintHighQuality = 2052`: Print at full resolution.
- `View = 0`: View only.

## PdfProfileResult

```csharp
public sealed record PdfProfileResult
```

Combined automated preflight on an exact input snapshot. ExternalIssues contains failed rule IDs. Passing does not establish semantic accessibility, print suitability or legal certification.

- `public PdfProfileResult(PdfOutputProfile Profile, string Sha256, string Engine, IReadOnlyList<PdfFinding> InternalFindings, IReadOnlyList<string> ExternalIssues)`: Combined automated preflight on an exact input snapshot. ExternalIssues contains failed rule IDs. Passing does not establish semantic accessibility, print suitability or legal certification.
- `public string Engine { get; init; }`
- `public IReadOnlyList<string> ExternalIssues { get; init; }`
- `public IReadOnlyList<PdfFinding> InternalFindings { get; init; }`
- `public bool Passed { get; }`: Both the editor's profile checks and the external machine checks passed.
- `public PdfOutputProfile Profile { get; init; }`
- `public string Sha256 { get; init; }`

## PdfProfileValidator

```csharp
public delegate string PdfProfileValidator(ReadOnlyMemory<byte> snapshot, PdfOutputProfile profile)
```

A trusted host runs the specified profile on the supplied bytes, without repairing or converting them. Return a single-job veraPDF XML report for archival and accessibility profiles, or Kura check JSON for X-4.

## PdfProperties

```csharp
public sealed record PdfProperties
```

Common document properties. Author represents one author. A null value removes the corresponding property.

- `public PdfProperties(string Title = null, string Author = null, string Subject = null, string Keywords = null, string Creator = null)`: Common document properties. Author represents one author. A null value removes the corresponding property.
- `public string Author { get; init; }`
- `public string Creator { get; init; }`
- `public string Keywords { get; init; }`
- `public string Subject { get; init; }`
- `public string Title { get; init; }`

## PdfReport

```csharp
public sealed class PdfReport
```

Fixed-width Latin-1 report with automatic page breaks, table headers and page numbers.

- `public PdfReport(string title, double width = 595, double height = 842, double margin = 36)`: Creates a report with dimensions in points. The default is A4.
- `public PdfDocument Document { get; }`: Returns the current editable report, including page numbers.
- `public PdfReport FlowTable(string[] headers, int[] weights, IEnumerable<string[]> rows)`: Creates weighted columns, wraps each cell and repeats headings on continuation pages.
- `public PdfReport Paragraph(string text)`: Wraps paragraphs, preferring spaces and splitting overlong words.
- `public PdfReport Table(string[] headers, IEnumerable<string[]> rows)`: Adds equal-width columns. Cells must fit on one line. Headers repeat across page breaks.

## PdfReviewAction

```csharp
public enum PdfReviewAction
```

Operations that preserve page and existing annotation indices.

- `AddText = 5`: Place text at the lower left of the supplied area.
- `Comment = 0`: Start a new thread.
- `Reopen = 3`: Resume a closed thread.
- `ReplaceText = 4`: Replace occurrences of Before with Text.
- `Reply = 1`: Reply to an open thread.
- `Resolve = 2`: Close an open thread.
- `Rotate = 6`: Rotate clockwise by a quarter turn.

## PdfReviewChange

```csharp
public sealed record PdfReviewChange
```

One change on a zero-based page. Thread is the revision that started a discussion. Optional comment and text coordinates are in unrotated PDF user space.

- `public PdfReviewChange(PdfReviewAction Action, int Page, string Text = "", int Thread = 0, string Before = "", PdfBox? Area = null)`: One change on a zero-based page. Thread is the revision that started a discussion. Optional comment and text coordinates are in unrotated PDF user space.
- `public PdfReviewAction Action { get; init; }`
- `public PdfBox? Area { get; init; }`
- `public string Before { get; init; }`
- `public int Page { get; init; }`
- `public string Text { get; init; }`
- `public int Thread { get; init; }`

## PdfReviewRevision

```csharp
public sealed record PdfReviewRevision
```

Accepted change, with identity assigned at connection time.

- `public PdfReviewRevision(int Number, string Author, PdfReviewChange Change)`: Accepted change, with identity assigned at connection time.
- `public string Author { get; init; }`
- `public PdfReviewChange Change { get; init; }`
- `public int Number { get; init; }`

## PdfReviewRole

```csharp
public enum PdfReviewRole
```

Permissions assigned by the trusted host for one connection.

- `Editor = 2`: Also edit content and close or reopen discussions.
- `Reviewer = 1`: Also start and reply to discussions.
- `Viewer = 0`: Read the current file and review log.

## PdfReviewSnapshot

```csharp
public sealed record PdfReviewSnapshot
```

Isolated PDF and ordered log at the same revision.

- `public PdfReviewSnapshot(byte[] Bytes, IReadOnlyList<PdfReviewRevision> Revisions)`: Isolated PDF and ordered log at the same revision.
- `public byte[] Bytes { get; init; }`
- `public int Revision { get; }`: Expected revision for the next change.
- `public IReadOnlyList<PdfReviewRevision> Revisions { get; init; }`

## PdfSaveMode

```csharp
public enum PdfSaveMode
```

Full copies omit unreachable objects. Incremental copies retain previous values.

- `Compact = 2`: Full save with lossless compression of unfiltered streams where it saves space.
- `Full = 0`: Serialize reachable objects to a new file.
- `Incremental = 1`: Append a revision to the original bytes. Never use to remove sensitive data.
- `PreserveNumbers = 3`: Rewrite with source object numbers, free entries for gaps and normalized generation zero.
- `PreserveReferences = 4`: Rewrite with source object numbers and the generations of retained objects.

## PdfSignatureAppearance

```csharp
public sealed record PdfSignatureAppearance
```

Printable, caller-supplied caption in an unrotated page rectangle. The caption is artwork and is never used to establish the signing identity.

- `public PdfSignatureAppearance(int PageIndex, PdfBox Area, string Caption)`: Printable, caller-supplied caption in an unrotated page rectangle. The caption is artwork and is never used to establish the signing identity.
- `public PdfBox Area { get; init; }`
- `public string Caption { get; init; }`
- `public int PageIndex { get; init; }`

## PdfSignatureReview

```csharp
public sealed record PdfSignatureReview
```

Offline results for a named signature or document timestamp. Coverage refers to the supplied bytes. A partial signature may authenticate an earlier revision only.

- `public PdfSignatureReview(string Name, string Coverage, int CoveredEnd, string Integrity, string CertificateSha256, string Chain, string Revocation, string Timestamp, string TimestampChain, string TimestampRevocation, string CoveredByTimestamp)`: Offline results for a named signature or document timestamp. Coverage refers to the supplied bytes. A partial signature may authenticate an earlier revision only.
- `public string CertificateSha256 { get; init; }`
- `public string Chain { get; init; }`
- `public string Coverage { get; init; }`
- `public string CoveredByTimestamp { get; init; }`
- `public int CoveredEnd { get; init; }`
- `public string Integrity { get; init; }`
- `public string Name { get; init; }`
- `public string Revocation { get; init; }`
- `public string Timestamp { get; init; }`
- `public string TimestampCertificateSha256 { get; init; }`: SHA-256 of the certificate for the embedded signature timestamp, when available.
- `public string TimestampChain { get; init; }`
- `public string TimestampRevocation { get; init; }`
- `public bool TrustedWholeFile { get; }`: Whether this signature covers the entire file with a verified digest, a trusted signer path and positive revocation evidence. Does not assess qualified identity or PAdES level.
- `public bool MatchesTrustPolicy(string signerSha256, string timestampSha256 = null)`: Requires a trusted whole-file signature by a pinned signer. Supplying a timestamp pin also requires a verified signature timestamp, trusted TSA path and positive revocation evidence.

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

## PdfTextRun

```csharp
public sealed record PdfTextRun
```

Styled text with a preferred zero-based face, point size and optional process color. The default is black.

- `public PdfTextRun(string Text, int FontIndex = 0, double Size = 12, PdfCmyk? Color = null)`: Styled text with a preferred zero-based face, point size and optional process color. The default is black.
- `public PdfCmyk? Color { get; init; }`
- `public int FontIndex { get; init; }`
- `public double Size { get; init; }`
- `public string Text { get; init; }`

## PdfVersion

```csharp
public sealed record PdfVersion
```

Retained edit snapshot. Identifiers are local to one history and never reused.

- `public PdfVersion(long Id, string Label, int PageCount, int Bytes)`: Retained edit snapshot. Identifiers are local to one history and never reused.
- `public int Bytes { get; init; }`
- `public long Id { get; init; }`
- `public string Label { get; init; }`
- `public int PageCount { get; init; }`

## PdfVertex

```csharp
public struct PdfVertex : IEquatable<PdfVertex>
```

A vertex in unrotated PDF page coordinates.

- `public PdfVertex(double X, double Y)`: A vertex in unrotated PDF page coordinates.
- `public double X { get; init; }`
- `public double Y { get; init; }`

## PdfVisualItem

```csharp
public sealed record PdfVisualItem
```

One isolated paint operation in unrotated PDF points. Text indicates a Courier line, FillRgb a solid rectangle and both null an image. Refresh the selection after each edit.

- `public PdfVisualItem(int Slot, PdfBox Bounds, string Text, int? FillRgb)`: One isolated paint operation in unrotated PDF points. Text indicates a Courier line, FillRgb a solid rectangle and both null an image. Refresh the selection after each edit.
- `public PdfBox Bounds { get; init; }`
- `public int? FillRgb { get; init; }`
- `public int Slot { get; init; }`
- `public string Text { get; init; }`

## PdfXfaImport

```csharp
public sealed record PdfXfaImport
```

A static form and the mapping from indexed XFA paths to flat AcroForm field names.

- `public PdfXfaImport(PdfDocument Document, IReadOnlyDictionary<string, string> FieldNames)`: A static form and the mapping from indexed XFA paths to flat AcroForm field names.
- `public PdfDocument Document { get; init; }`
- `public IReadOnlyDictionary<string, string> FieldNames { get; init; }`
- `public IReadOnlyDictionary<string, (string, int, int)> Fragments { get; }`: Split widgets keyed by flat field name. Start and Length address the LF-normalized XFA value.

## PdfXfaOptions

```csharp
public sealed record PdfXfaOptions
```

Optional embeddable static TrueType face for Unicode widget appearances and captions.

- `public PdfXfaOptions(byte[] TrueType = null)`: Optional embeddable static TrueType face for Unicode widget appearances and captions.
- `public IReadOnlyDictionary<string, Func<string, Func<string, string>, string>> Calculations { get; init; }`: Optional trusted calculation handlers, keyed by complete JavaScript source with ordinal matching. Each receives its indexed field name and a synchronous reader for indexed dependencies. Return a scalar. Handlers must be pure and bounded. The source itself is never executed by the host.
- `public bool EditableFragments { get; init; }`: Expose each multiline continuation as a separate editable widget in the static view. Use ApplyFragments to merge edits back into a single dynamic value.
- `public byte[] TrueType { get; init; }`

## PdfXfaScriptJob

```csharp
public sealed class PdfXfaScriptJob
```

Single-owner bridge to an asynchronous host. A request exposes the form's field values. Each response resumes the managed dependency resolver from the same immutable input. Scripts must be pure since resolving a forward reference can require another evaluation.

- `public string Pending { get; }`: Pending JSON request with target, activity, source and indexed fields. Null fields are unresolved calculations. Null request means the job has completed or failed.
- `public PdfXfaImport Result { get; }`: Completed static AcroForm view. Unavailable after failure or during calculation.
- `public void Accept(string value)`: Supplies a scalar result for the pending field and continues calculation.
- `public void Require(string path)`: Resolves an indexed forward reference before retrying the pending script. Unknown fields, repeated requests and cyclic dependencies are rejected.
- `public byte[] SaveDynamic()`: Updates bound datasets after successful calculation. The dynamic revision retains original scripts and historical values. For script-free delivery use Result.Document.Save().

## PdfXfaSession

```csharp
public sealed class PdfXfaSession
```

Single-owner XFA editing session. Each batch produces a fresh, independent static view.

- `public PdfXfaImport Current { get; }`: Last successfully calculated view. Direct edits to its AcroForm do not update the session.
- `public void Apply(IReadOnlyDictionary<string, string> values)`: Applies indexed inputs together, recalculates and reflows from the snapshot. Failure leaves the previous view intact.
- `public void ApplyFragments(IReadOnlyDictionary<string, string> fragments, IReadOnlyDictionary<string, string> values = null)`: Replaces edited fragment values by their current flat AcroForm names and reflows once. Supply ordinary indexed edits separately. Use the new mapping after each successful revision.
- `public void ReplaceRows(string subform, IReadOnlyList<IReadOnlyDictionary<string, string>> rows)`: Replaces all data rows of a repeating subform under a named root in one XDP stream or separate template and datasets streams. Index parents as section[1].row. Supports relative nested leaf bindings. Supply scalar inputs by template name. Recalculates and reflows atomically. SaveDynamic starts from a rewritten snapshot after this operation.
- `public void Reset()`: Discards all edits and rebuilds the initial view.
- `public byte[] SaveDynamic()`: Writes an incremental dataset update for supported, unambiguous bound leaves. The output retains the original packets, scripts and previous values. Use Current.Document.Save() for static delivery.
