# Dnet.Pdf

Managed PDF editing and generation for .NET 10 and NetWasm AOT. Preview release. Dnet.Pdf reuses the version-matched Dnet.Docling object index. Rendering is optional. This package makes no network requests.

For authoring alone, install only `Dnet.Pdf`. See the [integration guide](https://github.com/ValdtechSSO/DnetNetWasmUI/blob/main/docs/pdf/production.md) for an isolated .NET 10 example, the optional browser worker and release checks.

```csharp
using Dnet.Pdf;

var document = new PdfReport("Sales")
    .Paragraph("December report")
    .Table(["Product", "Units"], [["Support", "2"], ["License", "4"]])
    .Document;
document.SetLanguage("en");
document.AddNote(0, new PdfBox(40, 740, 20, 20), "Check units");
using var output = File.Create("sales.pdf");
document.Save(output);
```

```csharp
using Dnet.Pdf;

using var input = File.OpenRead("sales.pdf");
var document = PdfDocument.Open(input);
document.RotatePage(0, 90);
document.AddPage();
document.AddText(1, "Appendix", 40, 760, 16);
document.SetBookmarks([new("Sales", 0), new("Appendix", 1)]);
File.WriteAllBytes("new.pdf", document.Save(PdfSaveMode.Compact));
```

## Declarative composition and HTML

```csharp
var regular = File.ReadAllBytes("Regular.ttf");
var bold = File.ReadAllBytes("Bold.ttf");
var options = new PdfFlowOptions { Footer = new("{page} / {pages}", Size: 10) };
var invoice = PdfDocument.Compose([regular, bold], page => page
    .Component(header => header.Heading("Invoice", font: 1).Text("December"))
    .Row(["Customer", "Northwind"], [1, 3])
    .Table(new([["Item", "Units"], ["Support", "2"]]))
    .PageBreak()
    .ForEach(new[] { "Delivery", "Payment" }, (section, title) => section.Heading(title).Text("Details")),
    options);
File.WriteAllBytes("invoice.pdf", invoice.Save());

var html = """
    <style>
      @font-face { font-family: Brand; src: url(brand.ttf) }
      .title { font-family: Brand; font-size: 20pt; color: #155348 }
      .summary { display: flex }
    </style>
    <p class="title">Invoice</p>
    <div class="summary"><div>Customer</div><div style="flex:3">Northwind</div></div>
    <table><thead><tr><th>Item</th><th>Units</th></tr></thead>
      <tbody><tr><td>Support</td><td>2</td></tr></tbody></table>
    <p style="break-before:page">Terms</p>
    """;
var fromHtml = PdfDocument.FromHtml(html, [regular, bold], options,
    new Dictionary<string, int> { ["brand.ttf"] = 1, ["bold"] = 1 });
File.WriteAllBytes("terms.pdf", fromHtml.Save());
```

Composition reuses the rich text paginator. A component runs once. Use page options for repeating headers, footers, margins and column geometry. Use `Paragraph` with runs for mixed styles and floating pictures. A `Row` uses borderless text cells, relative weights and the same pagination rules as a table.

HTML input must have balanced tags. Paragraphs, headings, lists, line breaks, spans, standalone pictures and tables with header bands and row or column spans are supported. The cascade handles compound type, class and ID selectors, descendant and child combinators, specificity, source order, inline styles and `!important`. Ordered lists accept `start` and `value`. Supported text properties include family, size in pt, px, em or percent, bold via the supplied `bold` face, six-digit RGB color, alignment and bottom margin. Page breaks accept `break-before/after: page` and `page-break-before/after: always`. A horizontal flex row uses positive `flex-grow` or the first numeric `flex` value as a weight. `display: grid` accepts one to 64 positive fractional tracks such as `grid-template-columns: 2fr 1fr`. Items fill rows in order. Grid cells use plain text and the parent font. Nested rich cell styles, flex wrapping, absolute layout, pseudo-classes and general browser CSS are outside this subset. Unrecognized styling may be ignored.

Supply static TrueType faces by family or by the exact URL token inside an embedded `@font-face`. Map each image src to a `PdfFlowImage` through the `images` argument. Links and scripts are inactive and the importer never fetches resources. Missing images fail. Limit input to one million characters, 30,000 parsing steps, 64 levels and 256 style selectors.

## Edit isolated objects

```csharp
var page = new PdfDocument();
page.AddPage();
page.AddText(0, "Draft", 36, 740);
var line = page.VisualItems(0).Single();
page.ChangeVisual(0, line, new PdfBox(40, 710, 100, 14), "Final");
page.AddRectangle(0, new PdfBox(40, 700, 100, 2), 0x16665A);
```

`VisualItems` recognizes isolated Courier WinAnsi lines, axis-aligned image placements and solid RGB fills in supported plain or Flate streams. Coordinates are unrotated PDF points. Use the line height for the font size. The width follows the replacement text. Refresh selections after every mutation. Composite operators, arbitrary fonts, transformed groups and clipping cannot be edited this way. The selection scan is limited to 8 MiB of decoded streams and 4,096 objects per page. `RemoveVisual` can leave resources and prior revisions behind. Use redaction for sensitive content.

## Editing contract

- Each document has a single owner. Open takes a private snapshot. A stream must be seekable and is consumed from its current position. This is an in-memory object index. The default input and output limit is 128 MiB. For owned copies, pass an explicit byte budget of up to 1792 MiB to `Open(span, maxBytes)` or `Open(stream, maxBytes)`. Budgets above 128 MiB also increase the ordinary Save limit. Allow memory for the copy, the index and output. For larger sources see EditLarge and ExtractPages below. Object numbers are limited to 99,999 and the page count to 10,000. Individual decoders impose additional bounds.
- Indices are zero-based. Coordinates use unrotated PDF user units from the bottom left. CropBox hides content. Page rotation does not change drawing coordinates.
- Full output writes reachable objects with new object numbers. It retains referenced metadata, actions, attachments and other resources. Inspect object IDs again after opening a new file. PreserveNumbers keeps object numbers with free entries for gaps. PreserveReferences also keeps the generations of retained objects. Compact shares identical plain commands and simple Flate images, including differently compressed samples with the same decoding parameters and verified pixel bytes. It compresses eligible streams when this saves space. Saving does not sanitize retained resources.
- Incremental output preserves the original prefix, including previous values. It requires an existing non-linearized base revision. Save never changes the base. Reopen the returned file to append another revision. Always use an empty output distinct from the source and discard partial output on error.
- Open rejects encrypted inputs and ambiguous dictionary keys. It accepts escaped names and checked nonzero generations across revisions. Full and Compact normalize generations. RebuildIndex recovers a classic index with intact objects and a single intact trailer, even if the final EOF marker is missing. Signed documents detected by the reader cannot be saved. Signature detection does not validate trust. Do not edit documents requiring preservation of signatures, archival conformance or accessibility guarantees.
- Assembly imports the selected page graph and its dependencies. Document-level metadata and name trees stay with the source. Direct links must target included pages. Selected flat widgets follow their pages. Append requires distinct form names and matching Dnet.Pdf default resources. Use MergeWith for namespaced forms. Extraction prunes nested field siblings. Flat tagged documents with per-page MCID arrays can be extracted to a new document. Layer configurations require a whole document and a layer-free destination. Avoid importing pages with named destinations dependent on source catalog entries.
- Text drawing and reports use unembedded Courier and printable Latin-1. AddParagraph supports alignment, color and bold. Table is single-line. FlowTable wraps weighted columns and repeats headers across pages. ReplaceText matches complete Tj strings with explicit WinAnsi Type 1 fonts in plain or Flate streams. ReplaceOccurrences also handles substrings across adjacent Tj and TJ operators in the same stream and in single quote or double quote operands, including explicit WinAnsi TrueType. Neither operation interprets arbitrary character maps, changes text flow or removes old revisions. FlowText wraps and paginates new text using one embedded TrueType face, bidirectional ordering, ligatures and kerning. It preserves logical line text in ActualText and rejects unsupported glyph clusters.
- Notes and ReplyToNote preserve reply relationships. Remove replies before removing their parent. AddTextField, AddCheckBox and AddChoiceField create flat fields. ExportXfdf and FillXfdf exchange scalar values under the Adobe XFDF namespace. ExportReviewXfdf and WithReviewXfdf exchange notes, replies, highlights, underlines and strikeouts. AddTextMarkup groups up to 512 horizontal line rectangles in one annotation. XFDF preserves these quads, RGB color and opacity. Skewed quads are rejected. Custom appearance streams and actions are excluded. DTDs, duplicate field names and nested input fields are rejected.
- Opening an unsigned, uncertified AcroForm with a nonempty field list repairs unambiguous widget references in the working copy. A unique page annotation owner takes precedence over a stale page pointer. Detached fields retain their data without reviving discarded pages. An independent named text, choice or button widget missing from the list can rejoin it when the name is unique. XFA and ambiguous ownership are excluded. Saving an incremental revision retains the previous bytes, including any discarded content.
- FillFields delegates to the existing incremental Docling writer. Previous values remain in the file. The optional Dnet.Pdf.Rendering package can export a raster-only copy.
- TaggedText supplies basic heading and paragraph structure, language and XMP. Inspect returns observations for selected conditions. TaggedArchive and AccessibleText generate PDF/A-2a and PDF/UA-1 candidates with an embedded static TrueType font and Unicode map. Provide an embeddable font with all required glyphs, positioned left-to-right text and, for archiving, a valid sRGB ICC profile. Check every output independently, including visual layout, heading semantics and reading order.

## Undo, redo and restore

```csharp
var history = new PdfHistory(File.ReadAllBytes("invoice.pdf"), maxVersions: 12, maxBytes: 32 * 1024 * 1024);
var original = history.Current;
var rotated = history.Commit("Rotate cover", copy => copy.RotatePage(0, 90));
history.Undo();
history.Redo();
history.Restore(original.Id);
File.WriteAllBytes("restored.pdf", history.Save());
```

`Versions` lists the retained states including redo targets. A commit works on a private copy and serializes it before changing history. Editing an earlier snapshot drops later ones. Limits include the current PDF. The oldest versions expire first and IDs are never reused. If one file exceeds the byte limit the operation fails. For a trusted restart, store `history.ExportCheckpoint()` separately and reopen with `PdfHistory.FromCheckpoint(bytes, maxVersions, maxBytes)`. The selected version, retained IDs, labels and redo targets survive. The host chooses the new limits. An oversized timeline is rejected in full. Dispose of old snapshots after sensitive edits because they can still contain removed content.

Both history and shared review checkpoints have a 128 MiB total limit including their framing and SHA-256 digest. The digest detects accidental changes. Anyone able to replace the data can also replace the digest. Use authenticated, confidential host storage and enforce your own expiry and access policy. Never serve a checkpoint as a PDF.

## Navigate and label a document

```csharp
var report = PdfDocument.Open(bytes); // Three or more pages
report.SetOutline([
    new("Report", 0),
    new("Summary", 1, Depth: 1),
    new("Appendix", 2)
]);
report.SetPageLabels([
    new(0, PdfLabelStyle.RomanLower),
    new(2, PdfLabelStyle.Decimal, Prefix: "A-", Start: 7)
]);
var outline = report.ReadOutline();
var labels = report.PageLabels(); // i, ii, A-7, …
```

SetOutline accepts up to 10,000 entries at 32 levels in depth-first order. Expanded controls the initial state of a branch. Destinations follow the page object when you move it. ReadOutline also resolves local named destinations and GoTo actions. It rejects cycles and unsupported targets. Writing an outline uses fit-page destinations and replaces any prior styles and actions. Use SetBookmarks for a flat list.

Logical labels are separate from physical page indices and printed numbers. The first range starts at zero. Roman numerals stop at 3,999. Letter sequences repeat the same letter after Z. Set labels after assembly or clear them with `SetPageLabels([])` before reordering. Linearized delivery also accepts nested fit-page bookmarks and page labels.

## Document properties and embedded files

```csharp
var properties = report.ReadProperties();
report.SetProperties(properties with { Title = "Field notes", Author = "Research team" });
foreach (var entry in report.Attachments())
{
    if (entry.Key != "notes.txt") continue;
    byte[] notes = report.ReadAttachment(entry.Key, maxBytes: 64 * 1024);
    report.RemoveAttachment(entry.Key);
}
```

ReadProperties prefers Info and fills missing values from XMP. SetProperties replaces the title, author, subject, keywords and creator. Null clears a value. The default writes both Info and XMP, replacing localized variants and author sequences with a single value while keeping unrelated fields. Set `updateXmp: false` for Info alone. XMP has a 1 MiB decode limit. Recheck any required profile after editing.

Use `ReadLocalizedProperties` to retrieve XMP dictionaries keyed by language and the ordered author list. `SetLocalizedProperties` replaces those three properties while preserving keywords, creator tool and unrelated profile metadata. Supply up to 256 alternatives or authors per collection. A nonempty title or subject dictionary needs an `x-default` value for Info. The first author becomes the Info author. Empty collections clear their corresponding fields.

```csharp
var metadata = report.ReadLocalizedProperties();
var titles = new Dictionary<string, string>(metadata.Titles, StringComparer.OrdinalIgnoreCase)
{
    ["x-default"] = "Field notes",
    ["es"] = "Notas de campo"
};
report.SetLocalizedProperties(metadata with { Titles = titles, Authors = ["Ana", "José"] });
```

Attachments reads flat and hierarchical embedded-file name trees. Use Key for retrieval and removal. Treat FileName as untrusted display text. Reading yields bytes only, with a maximum decode budget of 16 MiB including intermediate filters. Removal flattens the remaining index. Other references and incremental revisions may still contain the data. Use a full save and review the result before distribution.

## Watermarks and Bates numbers

```csharp
var marked = report.WithPageMarks(
    new PdfPageMarks(Watermark: "DRAFT", Opacity: .2, BatesStart: 98, BatesPrefix: "DOC-", Digits: 4),
    firstPage: 1, pageCount: 2);
File.WriteAllBytes("proof.pdf", marked.Save());
```

WithPageMarks returns a separate copy. The example prints DOC-0098 and DOC-0099 on the second and third pages. Omit either mark to use the other alone. Numbers follow display rotation and sit inside the visible crop. Digits is the minimum width. The operation rejects numbers that cannot fit. The default uses standard Courier and printable Latin-1. For example, `report.WithUnicodePageMarks(new("ΔΟΚΙΜΗ", BatesStart: 1, BatesPrefix: "Лист-"), fontBytes)` embeds one static TrueType face for both marks. Supply a licensed font with every required character. Sizing uses its encoded advances. Use left-to-right text without contextual shaping. They are removable page content and can overlap existing artwork. Review placement before sharing.

## Extract and optimize a large source

```csharp
using var source = File.OpenRead("catalog.pdf");
var selection = PdfDocument.ExtractPages(source, [2, 0], cancellationToken);
selection.AddTextMarkup(0, PdfMarkupKind.Underline,
    [new PdfBox(40, 710, 160, 14), new PdfBox(40, 691, 92, 14)], 0x1854AC, .85);
var result = selection.OptimizeImages(1600, cancellationToken);
File.WriteAllBytes("selection.pdf", result.Bytes);
```

For a full edit, use a stable seekable source and a separate empty destination. Both can be up to 1792 MiB. Keep a temporary output until the operation succeeds.

```csharp
using var input = File.OpenRead("large.pdf");
using var output = File.Open("edited.tmp", FileMode.CreateNew);
PdfDocument.EditLarge(input, output, doc =>
{
    doc.AddText(0, "Reviewed", 32, 32);
    doc.AddPage();
}, cancellationToken);
```

The optional fourth argument `PdfSaveMode` accepts Full (default), PreserveNumbers, PreserveReferences or Incremental. A windowed incremental save copies the unsigned, unencrypted input prefix in 32 KiB chunks. It requires a non-linearized base with its final startxref and EOF in the last 64 KiB. Prior values remain readable. Do not use incremental output to remove confidential information. Compact mode requires an owned copy.

EditLarge restores the original position even on failure. Do not retain the editor or mutate the source. It indexes the full object graph, then copies unchanged payloads through a 32 KiB buffer. Index reads, callback reads and newly added stream data each have a separate 128 MiB limit. Full rewrites require unsigned, unencrypted input. Existing limits on decoding, individual operations and object counts apply.

ExtractPages reads a stable, seekable stream from its current position and restores that position. It accepts a source of up to 1792 MiB and uses a 32 KiB window. A direct stream length lets the parser skip the payload. Indirect lengths, object streams and revision chains may require additional reads. Indexing has a 128 MiB physical read budget. The object index and selected graph live in memory. Selected streams and the serialized result each remain subject to the 128 MiB limit. Normal import restrictions apply. A browser host must provide seekable access to benefit from this path.

OptimizeImages is optional and lossy. The integer argument limits the long side in pixels. The operation averages sample blocks, retains dimensions in page units and reports Resized and Skipped counts per image object. It handles plain or Flate 8-bit DeviceRGB and DeviceGray data up to 16,777,216 pixels per image with a 256 MiB decoded work budget. It skips masks, predictors and other codecs and keeps the original stream if recompression fails to save space. For lossless sharing and compression use Save(PdfSaveMode.Compact). Compact can also share byte-identical JPEG, JPEG 2000 and masked images with matching supported dictionaries and mask references. Dnet.Pdf.Rendering adds optional lossy OptimizePhotographs.

### Draw and combine documents

```csharp
doc.AddInk(0, [new(10,10), new(60,40), new(80,30)], 0xff0000, 4);
doc.AddPolygon(0, [new(90,20), new(100,50), new(140,10)], 0x008800);
doc.AddQuadHighlight(0, [new(10,100), new(90,110), new(92,94), new(12,84)], 0xffff00);
doc.AddImageStamp(0, new(160,20,40,40), width, height, rgb, "Reviewed");
```

These native PDF annotations include printable normal appearances. Use clockwise convex highlights starting along the top edge. Stamps accept top-down packed RGB8 up to 4,194,304 pixels. The XFDF exchange still supports its original horizontal markup subset.

Use `left.MergeDossiers(right)` to retain local outline trees, page labels as literal prefixes and attachment contents alongside supported MergeWith structures. Conflicting filenames fail. The decoded attachment budget is 16 MiB per file and 64 MiB total. Original attachment metadata and label numbering rules are lost.

If a classic file ends after complete objects with no trailer, try `PdfDocument.RecoverMissingTrailer(bytes)` on a copy. Recovery requires one catalog, generation zero, direct stream lengths and no previous revision. An optional cross-reference table must be structurally complete. Review every page and attachment before use. Trailer IDs, metadata and unreachable objects may be lost. Recovery does not sanitize actions or prove authenticity.

When the catalog, page tree or cross-reference table is also damaged, work on a copy and use the page-only salvage operation.

```csharp
var report = PdfDocument.SalvagePages(damagedBytes);
var pages = PdfDocument.Open(report.Bytes);
foreach (int id in report.OmittedObjectIds)
    Console.WriteLine($"Missing or unusable input object {id}");
```

The report lists the original page object IDs in output order, omitted leaves and missing children, and the ID of an incomplete final stream when detected. Salvage follows the remaining Kids arrays, ignores stale counts and reconstructs inheritance from the tree. A unique parentless tree can replace a missing catalog. Only a single generation-zero classic revision with complete object boundaries is supported. A stream length may refer to a previously scanned integer. Missing dependencies can exclude a whole page. Annotations, AcroForm values and catalog features are discarded. Text under an annotation can become visible.

Use `SalvageDamagedPages` only for partial recovery. It accepts the first reachable page in a cycle or repeated link, infers missing or inconsistent lengths from line-delimited stream endings and checks direct Flate streams against a shared 64 MiB expansion limit. Inspect `SkippedPageLinks`, `RepairedLengthIds`, `CorruptStreamIds` and `OmittedObjectIds`. Corrupt streams exclude dependent pages. Never rely on inferred boundaries to protect confidential data. Keep the original.

If the tree supplies no usable order, `allowPhysicalOrder: true` explicitly includes orphan page objects in file order. This can reveal discarded content. Check `UsedPhysicalOrder`, compare every page and review confidentiality before distribution. The graph checks cannot detect all corrupt payloads. Do not rely on salvage to remove hidden data, certify a signature or preserve redaction.

## PDF/UA-2 text

```csharp
var accessible = PdfDocument.AccessibleText2("Report", "en",
    [[new PdfTextLine("Report", 36, 770, 18, true), new PdfTextLine("First paragraph", 36, 730)]],
    File.ReadAllBytes("Regular.ttf"));
var issues = PdfDocument.Open(accessible).InspectProfile(PdfOutputProfile.Accessible2);
```

The [PDF/UA-2](https://pdfa.org/iso-14289-2-pdfua-2/) generator targets PDF 2.0 and uses a standard namespace, a Document element, H1 and P tags, per-page parent arrays and XMP identification with revision 2024. The inspector checks the generator’s structure and parent links. Supply an embeddable static TrueType face and positioned left-to-right lines in logical order. Validate the output independently with veraPDF and review the language, contrast, headings and reading order with assistive technology. For a new structured document, `AccessibleContent2` accepts positioned `PdfAccessibleElement` trees. Each page supplies its own hierarchy. Include lines in logical order, explicit table headers with row or column scope, spans, list labels matching the numbering style, RGB figure descriptions and checkbox labels. See the [complete sample](../../tools/e2e/pdf/Program.cs) under `--office`. It includes a nested list and table inside a section. Review the semantics yourself. Automatic tagging of arbitrary input, general form types and cross-page groups are outside this generator.

## Check a candidate profile

```csharp
var candidate = PdfDocument.Open(bytes);
var findings = candidate.InspectProfile(PdfOutputProfile.Accessible1);
```

Use `PdfDocument.ValidateProfile(bytes, profile, trustedValidator)` to require both local checks and a single independent machine report for the same bytes. The [integration guide](https://github.com/ValdtechSSO/DnetNetWasmUI/blob/main/docs/pdf/production.md) shows the command-line adapter and manual checks.

Run on a saved, reopened file. Archive2A, Archive2B and Accessible1 check identification metadata, resources and the conventions used by the corresponding generators. Tagged output requires page-level parent arrays and Unicode mappings. PrintX4 includes InspectPrint. Findings can flag unsupported constructs for manual review. A clean report still requires independent validation and checks of content semantics, reading order or press output as applicable.

## Combine independent documents

```csharp
var combined = first.MergeWith(second, fieldPrefix: "billing");
byte[] updated = combined.FillFields(new Dictionary<string, string> { ["billing.customer"] = "Alba" });
```

`MergeWith` copies whole unsigned page graphs into a new document. The first form keeps its names. The incoming field tree gains a parent, and conflicting default font keys are renamed in its default appearances. Choose a prefix that does not collide with an existing root. Incoming field actions, calculated forms, XFA, signatures and unsupported appearance operators or resource categories are rejected. Do not rely on document-level actions, metadata, bookmarks or named destinations surviving assembly.

Two default-on optional content configurations can be combined with independent visibility lists. For two whole tagged inputs, the reader preserves nested groups and distinct languages, combines compatible RoleMap and ClassMap entries and reindexes number trees for pages and tagged annotations. It requires a Document root, page MCID arrays with direct leaf indices and unambiguous parents. Conflicting maps, ID trees and mixed tagged and untagged inputs are rejected. Recheck accessibility and print conformance on the result.

## Preserve native artwork and impose pages

```csharp
var original = PdfDocument.Open(bytes);
var copy = original.RebuildArtwork([0]);
var sheet = original.ComposeSheets([
    new PdfArtworkSheet(600, 180, [
        new(0, new(0, 0, 300, 180)),
        new(0, new(300, 0, 300, 180))
    ])
]);
File.WriteAllBytes("sheet.pdf", sheet.Save());
```

Use these methods for trusted unsigned artwork when the output viewer should paint the original curves, text clips, shadings, masks, spot colors and fonts. The new graph retains native resources, layer configuration, page groups and output intents. A page selection must contain distinct indices. Sheets can repeat a page and share its Form XObject. Rectangles are in points from the lower left. Each rotated crop fits proportionally inside its rectangle. Later placements paint over earlier ones. Up to 16,384 placements are supported.

Visible normal annotation appearances are painted by default, using their selected state, bounding box and matrix. Pass `includeAppearances: false` to omit them. Missing AcroForm widget appearances are generated for supported fields. Other annotations without an appearance are skipped. View-dependent zoom or rotation flags are unsupported. When combining content streams into one form, the shared Docling decoder accepts up to eight filters per chain, including Flate, LZW, ASCIIHex, ASCII85 and RunLength. Intermediate expansions count against the budget. External streams are unsupported. Make text edits before building sheets or flattening appearances. Regular page streams remain directly editable if there are no appearances to flatten.

For a display copy, use `original.CopyForViewing([0])`. The output keeps passive markup as annotations. This lets a viewer draw notes without appearance streams, highlights from quadrilaterals and stamps with fixed zoom or rotation. The copy keeps markup geometry, appearance resources, text, author and subject where supplied. It discards popup and reply relationships and annotation actions. Supported types include Text, FreeText, Line, Square, Circle, Polygon, PolyLine, Highlight, Underline, Squiggly, StrikeOut, Stamp, Caret and Ink. Widgets are painted into the page using their normal appearances. Choose `RebuildArtwork` for static pages or `ComposeSheets` for imposition.

Interactive forms, catalog events, tags and navigation are discarded. Hidden and cropped data may survive in retained resources. These operations provide neither redaction nor sanitization. Review font permissions, color management and the final output in the intended viewer. The [visual comparison](../../docs/pdf/ledger.md#reproduction) checks original and output inside each renderer separately.

## AcroForms without appearances

```csharp
var original = PdfDocument.Open(bytes);
var repaired = original.WithFormAppearances(regularTtf);
byte[] interactive = repaired.Save();
byte[] display = repaired.CopyForViewing().Save();
```

`WithFormAppearances()` makes an independent interactive copy of a trusted unsigned AcroForm. It fills in missing normal appearances on page widgets and clears `/NeedAppearances`. Existing usable normal streams and rollover and down entries survive. Pass `regenerate: true` to replace normal artwork from field values, for example after an external edit left stale text. Regeneration can replace custom artwork and formatted labels. The operation retains field values and scripts but never executes the scripts.

The writer handles inherited text values and styles, multiline and comb fields, choice labels and multiselect lists, checks, radio groups with identifiable export states, pushbutton captions, solid fills, basic borders and quarter turns. Standard Latin faces use WinAnsi. For wider text supply a licensed embeddable TrueType face covering the required glyphs. This embeds a font in the generated appearances. A viewer can choose another font when editing the field.

`RebuildArtwork`, `CopyForViewing`, `ComposeSheets` and the print path automatically repair missing appearances on the selected visible or printable widgets. For Unicode run the explicit repair with a font first. Password and file-picker values are omitted from generated text streams. The interactive copy still contains the original data. Use a separate redaction workflow for sensitive files.

Signature appearances, XFA layout, rich text styling, button icons and exact viewer focus or field highlighting are outside this repair path. See the [desktop validation](../../docs/pdf/ledger.md#desktop-validation) for a reproducible example.

### Consistent form smoothing in PDFium

When you control both files and want the live and static fields to use the same drawing operation, generate both copies from one repaired snapshot.

```csharp
var form = PdfDocument.Open(bytes).WithClippedFormText(regularTtf);
byte[] editable = form.Save();
byte[] pages = form.CopyForViewing().Save();
```

This opt-in path regenerates normal appearances on a trusted unsigned AcroForm. It clips a solid fill to the text outlines using PDF rendering mode 7. Text remains searchable on the static page and the fields remain editable in the interactive file. The supplied embeddable TrueType face must cover all displayed values. Its outlines are required even for Latin text in the managed preview.

Regeneration replaces custom normal artwork and can change font weight, formatting and file size. Existing viewer highlights, editing controls and new appearances created by a viewer after editing can still differ. Use `WithFormAppearances` to retain existing usable normal artwork. See [measurements and desktop controls](../../docs/pdf/ledger.md#form-text-smoothing).

## Composing styled pages

```csharp
var report = PdfDocument.FlowRichText([regularTtf, boldTtf], [
    new PdfParagraph([new PdfTextRun("Invoice", 1, 18)], KeepWithNext: true),
    new PdfParagraph([new PdfTextRun("Balance "), new PdfTextRun("42", 1, 13, new PdfCmyk(0, .9, .8, 0))],
        SpaceAfter: 6, MinimumLines: 2)
], new PdfFlowOptions(595, 842, 36, Columns: 2, Gutter: 14));
var bytes = report.Save();
```

Supply up to 16 embeddable static TrueType faces in preference order. Each run selects a primary face by index. If a grapheme is missing, the composer tries the supplied faces in order. Unsupported clusters fail explicitly. Keep combining sequences and connected scripts within a single run. Kerning, contextual substitutions and mark placement use the shared Docling shaper within a piece. ActualText records logical line text after normalization. Spaces collapse and explicit line breaks remain. Columns fill left to right with line-level bidirectional ordering. Minimum line counts and heading grouping are best effort when a group exceeds a column. For existing pages, see the [layout recovery API](../Dnet.Pdf.Rendering/README.md#recovering-existing-layouts).

Attach a `PdfFlowImage` as `PdfParagraph.Picture` to float an RGB8 image beside a paragraph. Set Right to move it to the other edge. Use empty runs to place a standalone image or a `PdfFlowTable`. Set `OppositePicture` to a second image on the other edge. Each image releases its width as the text passes its lower edge.

```csharp
var grid = new PdfFlowTable([
    ["Invoice", "", ""],
    ["Group", "Item", "Amount"],
    ["Food", "Bread", "14"],
    ["", "Honey", "70"]
])
{
    ColumnWeights = [2, 3, 1],
    Alignments = [PdfAlignment.Left, PdfAlignment.Left, PdfAlignment.Right],
    HeaderRows = 2,
    Spans = [(0, 0, 1, 3), (2, 0, 2, 1)]
};
var report = PdfDocument.FlowRichText([regularTtf], [new([]) { Table = grid }]);
```

Each span specifies a zero-based row and column followed by row and column counts. Leave covered cells empty. Columns default to equal widths. The first row repeats by default. Use HeaderRows for a header band or set it to zero for a headerless table. A tall body row continues across columns or pages on line boundaries. Vertically joined rows move together and must fit with the header. Overlaps and spans crossing the header boundary fail. These settings apply to authored grids. Recovery cannot infer arbitrary cell merges from artwork.

Set PdfParagraph.PageBreakBefore for an explicit break. PdfFlowOptions.Header and Footer accept single-line PdfTextRun values with `{page}` and `{pages}`. Both use the selected face across the page width and require enough margin for 1.5 times the font size. They are marked as pagination artifacts. PreservePageBreaks applies to ReflowLayout in Dnet.Pdf.Rendering.

## Web delivery and dynamic forms

Use `document.SaveLinearized()` as the last step for web delivery. The writer emits two cross-reference sections and page, shared-object and optional outline hints from a private snapshot. It handles nested fit-page destinations and logical page labels. It places the AcroForm dependency graph with the catalog, including field hierarchies, appearance streams and default resources. Each indirect widget must appear once in the field tree and once in a page annotation array. XFA packet streams are retained without execution or conversion. Treat them as active content. For a static form use ConvertXfa before linearization. Vacant signature widgets, structure trees and optional content configurations are preserved. Signed files stay read-only. A subsequent ordinary full rewrite discards linearization.

`PdfDocument.ImportXdp(xdpBytes, values)` accepts a template and datasets packet. For an existing dynamic XFA PDF use `PdfDocument.Open(bytes).ConvertXfa(values)`. Supply indexed input paths such as `order[0].row[1].qty[0]`. The result contains a new AcroForm document and a path-to-field-name map. The Docling evaluator processes supported layouts, repeats, bindings and calculations. The static output contains fixed calculation results and printable Latin-1 appearances. Multiline text and captions wrap inside their boxes. Notes split across pages become page content in the static copy. Edit these through a session before delivery.

```csharp
var session = PdfDocument.OpenXdpSession(templateXml, datasetsXml, new PdfXfaOptions(regularTtf));
session.Apply(new Dictionary<string, string> { ["order[0].row[1].qty[0]"] = "10" });
var staticPdf = session.Current.Document.Save();
var boundPdf = session.SaveDynamic();
```

Use a combined XDP packet or separate template and datasets packets up to 2 MiB together. Rebind the template to a new dataset for complex row schemas. For an existing supported PDF use `document.OpenXfaSession(options)`. Pass an embeddable TrueType face for Unicode captions and values. The session snapshots inputs and applies batches atomically. Each batch recomputes from the latest snapshot and accumulated indexed values. Reset restores the initial data. Current is an independent static view. Direct edits to that document are excluded from the next recalculation.

XFA layout includes `rl-tb` and `rl-row`. Tables align up to 128 columns. Omit `columnWidths` to infer the grid from rows or use `-1` for individual automatic columns. The layout measures single cells after edits and calculations, shares the widths across row instances and fits automatic columns into the remaining width. A positive `colSpan` combines adjacent columns and `-1` consumes the rest. Multiline text increases the height of adjacent cells before pagination. A row taller than the content area can continue multiple text columns independently onto following pages. By default, split text becomes static appearance fragments in the AcroForm view. Save dynamic XFA to retain editable source data. Nested cells support repeated vertical groups and inner tables in both row directions. Unspecified subform widths share the remaining grid width. Groups marked intact stay together per occurrence. Each column continues independently and the last fragment determines where the following row begins. The first fragment reserves any vertical caption. Invalid grids and captions that leave no room for one line prevent import.

Enable `new PdfXfaOptions { EditableFragments=true }` on OpenXdpSession or OpenXfaSession to get separate multiline widgets. `Current.Fragments` maps each temporary flat name to its indexed path and character range in LF-normalized input. Pass changes keyed by these names to `ApplyFragments`, optionally alongside ordinary edits keyed by XFA path. This merges source ranges before recalculating and repaginating, preserving unedited text and avoiding synthetic newlines at soft wraps. Read the mapping again after each update. `SaveDynamic()` writes one logical value. Downloading a static AcroForm instead leaves separate controls with no link to the dataset.

For a hybrid whose field names differ from the template, use `FillHybrid(bindings, values)` with a reviewed mapping from each unique AcroForm name to its fully indexed template path and edits keyed by AcroForm name. The method works on a copy. Type or value conflicts, duplicate targets, locked edits and missing input mappings fail. Never guess which occurrence an ambiguous name denotes.

When an occurrence marked `keep intact="contentArea"` or `keep intact="pageArea"` exceeds the available *full* page height, Dnet.Pdf grows that page vertically. This keeps fields editable at their original scale. Other pages keep the template size. Where several columns share a page, the tallest required extent controls the page height. Check for mixed paper sizes before printing. This is a Dnet layout choice. The template is preserved on dynamic save, so other XFA viewers may paginate it differently. An internal forced break or a required page taller than 14,400 pt prevents import.

Replace one repeating leaf group under a named root in a single transaction. Supply exactly the named scalar input fields in each row. Omit calculated fields. Omitted old rows are removed. A failed operation leaves the session unchanged.

```csharp
session.ReplaceRows("row", [
    new Dictionary<string, string> { ["qty"] = "8" },
    new Dictionary<string, string> { ["qty"] = "5" }
]);
```

For nested rows use `session.ReplaceRows("section[1].row", rows)`. Index each parent relative to the named root. This path supports a combined XDP stream or separate template and datasets streams, including Flate compression. Only the edited packet is rewritten as plain XML. Groups must use implicit bindings. Scalar fields support relative paths such as `$.units` and `$.metrics.qty` with up to 16 segments. The editor refuses overlapping paths and unknown data elements in the old rows. It checks occurrence limits, preserves sibling edits and refreshes bound totals. Row replacement rewrites the session snapshot before appending the updated calculations. Reset still restores the original snapshot. Rebind the dataset to change parent groups or use bindings outside the current row.

### Calculation scripts

The managed evaluator supports FormCalc and a restricted JavaScript calculation language. In addition to local assignments it accepts initialized variables, branches, counted loops starting at zero, arithmetic, short-circuit conditions, selected Math and string methods, numeric formatting and indexed reads such as `xfa.resolveNodes("order.row[*].qty")`. Use explicit Number conversions for numeric field inputs. The result is assigned to `this.rawValue`. Only bound form controls are visible through the SOM resolver. The implementation limits source length, nesting, iterations, total work and output. It does not expose a JavaScript global object, network access, host methods, arbitrary property traversal or dynamic code generation.

For trusted application-specific calculations register a handler for each exact script source. The handler receives the destination field path and a synchronous reader of indexed fields. Use pure, bounded functions. The caller must enforce which documents and fields can use each handler. Do not pass document text to a host evaluator.

```csharp
var options = new PdfXfaOptions
{
    Calculations = new Dictionary<string, Func<string, Func<string, string>, string>>
    {
        ["this.rawValue = clientRate(qty.rawValue);"] = (target, read) =>
        {
            if (target != "order[0].rate[0]") throw new InvalidDataException();
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            decimal qty = decimal.Parse(read("order[0].qty[0]"), culture);
            return (qty * 1.25m).ToString("F2", culture);
        }
    }
};
var form = PdfDocument.OpenXdpSession(xdpBytes, options);
```

The session copies registrations on creation. Matching is ordinal on the XML script text including whitespace. Reopening a dynamic document requires the same registrations. The browser test in `tools/e2e/pdf-wasm` calls a precompiled application JavaScript function with a scalar argument through this interface. The handler implementation is never taken from the PDF. Unsupported calculation scripts and unrecognized events still fail import.

Only the static export discards executable packets. **SaveDynamic retains source packets, scripts and previous values** and requires unambiguous existing dataset leaves for edited fields. It is an incremental update of the session snapshot. Never use it to sanitize input or preserve a signature. Opening untrusted dynamic output in a script-enabled viewer can activate retained behavior.

### Optional browser JavaScript for trusted XFA

For reviewed ECMAScript field actions on desktop .NET, install the optional `Dnet.Pdf.Jint` package. Step each pending request using `PdfFormInterpreter.Step(job, authorize, cancellationToken)`. The callback must independently authorize the exact source, target and activity. A separate template and datasets XML file can start an XFA job through `PdfDocument.BeginXfaPacketScripts(template, datasets, edits)`. The existing XFA worker and the interpreter share the field facade. Both are intended for trusted, reviewed actions. Beyond the native expressions, a reviewed field event can start with an assignment to `this.presence`, `this.access` or `this.mandatory`. Named subforms can set their own presence on initialization or readiness. A property action can read calculated fields. The host checks the resulting value against the property's allowed states and applies it before the final layout. Read-only and required controls retain those flags in the static copy.

For an external JavaScript host, start a batch with `PdfDocument.BeginXdpScripts(xdpBytes, edits, regularTtf)` or `document.BeginXfaScripts(edits, regularTtf)`. The job takes an input snapshot. Each non-null `Pending` is a JSON request with the exact script, indexed target, activity and **all form field values**. Keep it private. The managed library has no JavaScript engine dependency and never starts a browser worker on its own.

Publish `browser/xfa-worker.mjs` from the package as a separate module. The browser test project shows how to link it from source. For each request, pass the returned string to `job.Accept(value)` or the missing indexed path to `job.Require(path)` and read `Pending` again. On a host error discard the job. A successful `job.Result.Document.Save()` gives a static PDF. Start a new batch for different inputs. See [the AOT exports](../../tools/e2e/pdf-wasm/Exports.cs) and [the browser tests](../../tests/Dnet.NetWasm.BrowserTests/PdfAuthoringTests.cs) for the bridge.

```js
import { evaluateXfa } from "./xfa-worker.mjs";

const reply = await evaluateXfa(request, {
    authorize: (source, target, activity) =>
        activity === "calculate" && target === "order[0].rate[0]" &&
        source === "this.rawValue = [qty.rawValue].map(Number)[0] / 2;",
    timeoutMs: 1000,
    signal: controller.signal
});
if ("require" in reply) bridge.requireField(reply.require);
else bridge.accept(reply.value);
```

The example assumes an application bridge to one managed job and an AbortController. Approval must be synchronous and come from application policy independent of the file. Only enable this for trusted documents and reviewed scripts. A fresh worker runs the approved source as a strict JavaScript function in a sandboxed frame with an opaque origin and a restrictive content security policy. The host page must permit the frame bootstrap and Blob workers. Timeout and cancellation dispose of the frame. This does not guarantee containment of malicious code or bound the browser's memory use. Keep the default managed path for unknown files.

Supported operations include scalar calculations, text-field initialization, enter, change, exit, ready, docReady and validation in the managed event sequence. The adapter exposes `this.rawValue`, `$`, parent and sibling fields, `xfa.event.name`, `xfa.event.target`, `xfa.resolveNode` and `xfa.resolveNodes` for indexed paths and repeated rows. The worker exposes `$form`, `xfa.form`, read-only child lists through `nodes`, same-name siblings through `all` and `instanceManager.count` for repeated subforms. Lists support `item(i)`. A relative lookup can climb to an enclosing field, select an adjacent instance such as `row[-1].qty` or start from `$.parent`. Only nodes represented in the supplied field snapshot are visible. Inputs are strings. Convert numeric inputs explicitly. Write only the target value or return a scalar. Return a boolean for validation. A forward reference can cause a rerun, so scripts must be synchronous, deterministic and free of side effects. Value events run before calculation. The Acrobat host API, general SOM expressions, arbitrary document mutation and UI events outside that sequence remain unsupported.

The bridge allows 64 requests, 4,096 fields, 4,096 characters per value, 16,384 characters per script, 2 MiB per request, 16 MiB total JSON and 256 MiB of cumulative snapshot parsing. A cycle or failed validation prevents completion. `SaveDynamic()` persists approved bound calculations even when there were no explicit edits. It retains the original executable packets.

### AcroForm field events

For trusted unsigned AcroForms, `document.BeginAcroFormScripts(edits, regularTtf)` snapshots the input and walks its field tree. Edits use fully qualified field names. The optional face supplies Unicode widget appearances. Without one the appearance writer uses Courier and printable Latin-1. The application must authorize every action. Ordinary opening, extraction and filling do not activate this host.

```csharp
var job = document.BeginAcroFormScripts(
    new Dictionary<string, string> { ["qty"] = "10" }, regularTtf);
while (job.Pending is string request)
{
    var reply = await RunApprovedFieldActionAsync(request);
    job.Accept(reply.Value, reply.Accepted);
}
byte[] output = job.Result.Save();
```

`RunApprovedFieldActionAsync` stands for the application's bridge to `evaluateXfa`. Require `model === "AcroForm"` in the fourth argument of the authorization callback and check the exact field, event and source. Map `{ value }` to an accepted value. For `{ rejected: true }`, call `Accept("", false)`. Rejection throws and invalidates the batch. Discard the job on any host error. An end-to-end example is in [the AOT browser test](../../tests/Dnet.NetWasm.BrowserTests/PdfAuthoringTests.cs).

- The supported sequence runs commit-time Keystroke and Validate on edited text fields, Calculate in the form's CO order with remaining fields in tree order, then Format. Display results update widget appearances separately from raw values. Calculated fields can be read-only. Direct edits to them are rejected.
- The worker exposes a field-oriented subset of the [Acrobat JavaScript API](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/jsapiref/JS_API_AcroJS.html). This includes `this.getField`, `getNthFieldName`, field counts, scalar value access, `event.value`, `event.rc`, numeric `util.printf`, `AFMakeNumber`, `AFSimple_Calculate`, `AFNumber_Format`, commit-time `AFNumber_Keystroke` and `AFRange_Validate`. It accepts a limited set of numeric and currency formats. Field writes are confined to the active target.
- XFA workers also expose field lookup, relative node resolution and `xfa.host.messageBox`. For `app.alert` or `messageBox`, the application may supply up to 16 exact responses in the worker option `answers`, for example `[{message:"Apply?", title:"Test", icon:2, buttons:2, reply:4}]`. Unmatched messages fail without opening UI. Keep decisions and answers independent of the file.
- The batch allows 4,096 fields, 256 single field actions, 16,384 characters per script, 4,096 characters per scalar and 16 MiB of requests. Password, file, signature and unsupported action chains fail before execution. Every approved script can see the full scalar snapshot. Button and choice values are inputs only. Parent actions, scripted child widgets, general viewer automation, persistent script globals and arbitrary side effects are outside this model.
- The completed full rewrite removes the field action dictionaries and calculation order. Other actions or embedded data may remain. This is neither a document sanitizer nor a way to preserve signatures. Keep untrusted PDFs on the managed path.

### Desktop Acrobat Pro

The optional [native desktop adapter](../../tools/e2e/pdf/desktop.md) drives a local licensed Acrobat installation using Apple events on macOS or OLE on Windows. The `PdfInterop` host can run its synthetic approval check or fill and recalculate a trusted, reviewed unsigned AcroForm. Acrobat may execute embedded actions. Keep the native host separate from browser uploads. The adapter checks the saved copy before exporting it to a new directory.

### Document actions and privileged requests

For reviewed unsigned documents, explicitly select `Open`, `WillSave`, `DidSave`, `WillPrint`, `DidPrint` or `WillClose`. Opening and saving a PDF never dispatch these events automatically. Open reads the JavaScript name tree followed by the catalog open action. The other events use catalog additional actions. JavaScript chains run in order, with a new worker per request. No script globals persist between requests.

```csharp
var job = document.BeginAcrobatAutomation(PdfAcrobatEvent.Open);
while (job.Pending is string request)
    job.Accept(await RunApprovedDocumentActionAsync(request));

var outputs = job.Execute(command =>
    command.Activity == PdfAcrobatEvent.Open && command.Target == "OpenAction" &&
    command.Source == reviewedSource && command.Operation == PdfAcrobatOperation.ExtractPages &&
    command.FirstPage == 0 && command.LastPage == 0 && command.Name == "cover.pdf");
```

With the optional [managed interpreter](../Dnet.Pdf.Jint/README.md), replace the loop above with `while (job.Pending != null) PdfFormInterpreter.Step(job, authorizeScript);`. Review `job.Proposals` before calling `Execute`. Both a single action and an ordered sequence use the same validated output types.

For an external JavaScript host, the application supplies the bridge `RunApprovedDocumentActionAsync`. For example, return the JSON string from this optional browser module and discard the job if the call fails.

```js
import { evaluateAcrobat } from "./xfa-worker.mjs";

const commands = await evaluateAcrobat(request, {
    authorize: (source, target, activity, model) => model === "Acrobat" &&
        target === "OpenAction" && activity === "Open" && source === reviewedSource,
    trustedFunctions: { exportCover: "extractPages" }
});
```

The optional binding supports an existing call such as `exportCover(this, {nStart:0, nEnd:0, cPath:"cover.pdf"})`. The host maps up to 32 helper names to `saveAs`, `print`, `extractPages` or `exportAsXFDF`. The worker also recognizes [Acrobat trusted functions](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/jsapiref/JS_API_AcroJS.html), balanced `app.beginPriv()` and `app.endPriv()`, `app.execMenuItem("Print")`, `this.numPages` and `event.target`. These calls only propose operations. Keep trusted functions and source approvals in application configuration. Never trust a script merely because it calls `app.trustedFunction`. Use the same reviewed-script restrictions as for the field worker.

- Treat every response as untrusted. C# validates the operation, filename and inclusive page range. `Execute` checks the whole batch against a second application policy before creating any outputs. Failure closes the job. At most 32 scripts, 16,384 characters per script, 32 commands and 128 MiB of aggregate output are accepted.
- The application receives in-memory bytes. Choose file destinations and any printer interaction separately. Names are ASCII suggestions up to 128 characters with a PDF or XFDF extension. Never interpret a suggested name as a trusted path. The print proposal carries a page range only. It cannot disable host confirmation or select a device.
- SaveAs drops catalog script triggers from the interactive snapshot. Other active content may remain. ExtractPages paints visible appearances and Print paints appearances marked for printing. Both yield static PDF pages. ExportXfdf includes the supported scalar form values. Review the data that each output can contain before granting its operation.
- There is no general Acrobat installation, application UI, persistent folder script engine or privileged access to the operating system. See the [AOT fixture](../../tests/Dnet.NetWasm.BrowserTests/PdfAuthoringTests.cs) and [host policy](../../tools/e2e/pdf-wasm/Exports.cs).

### Document definitions shared across events

Use `BeginAcrobatSequence` for a reviewed group of [Acrobat events](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/jsapiref/JS_API_AcroJS.html). The host supplies the exact order. This example invokes an existing button on the first page twice and authorizes two page exports and one interactive copy.

```csharp
var job = document.BeginAcrobatSequence([
    new(PdfAcrobatEvent.Open),
    new(PdfAcrobatEvent.PageOpen, Page: 0),
    new(PdfAcrobatEvent.MouseUp, Page: 0, Annotation: 0),
    new(PdfAcrobatEvent.MouseUp, Page: 0, Annotation: 0),
    new(PdfAcrobatEvent.PageClose, Page: 0)
], readableFields: ["number"]);
if (job.Pending is string request)
    job.Accept(await RunApprovedSequenceAsync(request));
var outputs = job.Execute(command => command.Page == 0 &&
    command.FirstPage == 0 && command.LastPage == 0 &&
    (command.Activity == PdfAcrobatEvent.MouseUp && command.Field == "order.save" &&
        command.Operation == PdfAcrobatOperation.ExtractPages &&
        command.Name is "A17-1-1.pdf" or "A17-1-2.pdf" ||
     command.Activity == PdfAcrobatEvent.PageClose &&
        command.Operation == PdfAcrobatOperation.SaveAs && command.Name == "batch.pdf"));
```

The application provides `RunApprovedSequenceAsync` using the browser module. The local policy below stands for an application-owned list of exact permitted sources, targets, events, pages and widget names. Review the combination of scripts as well as each script, since one can call a function defined by another.

```js
import { evaluateAcrobatSequence } from "./xfa-worker.mjs";

const reply = await evaluateAcrobatSequence(request, {
    authorize: (source, target, activity, model, {page, field}) =>
        model === "AcrobatSequence" && reviewedActions.some(a =>
            a.source === source && a.target === target && a.activity === activity &&
            a.page === page && a.field === field),
    trustedFunctions: {exportPage: "extractPages", saveCopy: "saveAs"}
});
```

- The browser verifies every approval before starting a single temporary worker. Include Open first to load named scripts. Named definitions and custom properties on `this` persist until this sequence finishes. Built-in document methods remain read-only. Each event body has its own local scope. There is no state across jobs. If present, WillClose must be last.
- PageOpen and PageClose target the document. MouseEnter, MouseExit, MouseDown, MouseUp, Focus and Blur target the widget at the zero-based index in the page Annots array. MouseUp falls back to the primary widget action. `this.pageNum` follows the page supplied with each event. Repeated triggers are allowed.
- The worker gets no field values by default. Up to 128 named scalar AcroForm values can be shared as read-only strings via `getField`, within 65,536 characters total. Password, file, signature and XFA values are excluded. Every script in the sequence can see the selected values. The target widget name is available even without a value.
- One request includes up to 32 triggers, 32 script invocations and 32 proposed commands in total. The reply contains one list per script, including empty lists. Approval is still required for every output. Treat the worker reply and its grouping as untrusted. Source metadata identifies the event body associated with a group, and cannot prove which helper emitted an operation. On failure discard the entire job. SaveAs removes consumed page and widget handlers and the catalog script triggers. Unrelated actions can survive.

## Protection and signing

```csharp
var workingCopy = PdfDocument.OpenEncrypted(input, password);
workingCopy.ReplaceOccurrences(0, "Draft", "Final");
byte[] protectedOutput = workingCopy.SaveEncrypted(newPassword, newOwnerPassword);
```

`OpenEncrypted` accepts unsigned Standard-handler revisions 2 through 6 on platforms with the required cryptography. Supply the owner password or an unrestricted user password. It builds a fresh **unencrypted** base revision in memory. All subsequent saves, including incremental saves, produce cleartext unless you explicitly use `SaveEncrypted` or `SaveForCertificates`. The two-argument password overload grants all user permissions. Specify restrictions explicitly on every protected rewrite. Signed rewrites remain unsupported.

```csharp
byte[] printable = workingCopy.SaveEncrypted(newPassword, newOwnerPassword, PdfPermissions.Print);
byte[] restricted = workingCopy.SaveForCertificates([recipient], PdfPermissions.Print | PdfPermissions.Fill);
byte[] editable = workingCopy.SaveForCertificates([editor]);
var clearCopy = PdfDocument.OpenForRecipient(editable, unwrapCms);
```

Two convenience methods cover the matching RSA-OAEP SHA-256 profile. For a PFX or P12 file with one private key, call `PdfDocument.OpenWithRecipientPfx(editable, pfxBytes, password)`. For a card exposed through the OS certificate store, select the certificate independently of the PDF, then delegate decryption to its provider.

```csharp
using var key = selectedCertificate.GetRSAPrivateKey()
    ?? throw new InvalidOperationException("RSA key unavailable");
var working = PdfDocument.OpenWithRecipientKey(editable, selectedCertificate, key);
var encrypted = working.SaveEncrypted(newPassword, newOwnerPassword);
```

The provider must expose the public key and support RSA-OAEP with SHA-256. It owns any PIN interaction. The library never exports private parameters. The local `tools/Dnet.Pdf.Recipient` console project demonstrates the store and PFX workflows. Neither method grants access to restricted recipients.

The three-argument `SaveForCertificates` overload can select the certificate’s Subject Key Identifier instead of issuer and serial. Both use a single RSA key transport recipient per envelope. See [CMS key transport](https://www.rfc-editor.org/rfc/rfc5652.html#section-6.2.1). `SignForCertificates` invokes the host signer on the encrypted byte ranges. `ReviewRecipientSignatures` decodes fields in a separate buffer while verifying the original encrypted ranges. It requires extraction permission. Pass separate authenticated trust roots and evidence for chain and revocation checks. The store helper’s `--review-store SHA256 input.pdf` command checks integrity and coverage only, without exporting a copy. Do not equate this with signer trust.

Authenticate each recipient independently. The writer accepts 1–32 current RSA key-encipherment certificates with 2048–8192-bit keys. It uses Adobe.PubSec s5 with AES-256 and RSA-OAEP SHA-256. All listed recipients share the requested permissions. Reader enforcement varies. Assistive access remains enabled. For editing supply a local CMS provider which returns null for an unrelated envelope or a fresh 24-byte decrypted payload. The library clears the returned array. Only unrestricted recipients can export an editable cleartext copy. Do not expose a key or decryption service to untrusted callers.

`ReviewSignatures(pdf, roots, evidence)` checks the original bytes with explicit DER CA roots, embedded DSS evidence and additional DER CRLs or OCSP responses. The report separates covered length, integrity, signer certificate fingerprint, path, revocation and timestamp results. Use `review.MatchesTrustPolicy(signerSha256, tsaSha256)` for a pinned whole-file signer and embedded timestamp with trusted paths and positive revocation evidence. Omit the second pin if a timestamp is optional. A trusted timestamp over an earlier revision does not imply a whole-file approval by its signer.

`AppendVerifiedSignature` signs a new revision with an optional `PdfSignatureAppearance`. The callback supplies detached CMS over two ranges. The method checks the new approval against the expected SHA-256 leaf fingerprint, trust chain, revocation evidence and full output length before returning bytes. Use an independently established fingerprint and trusted roots. Supply a short Latin-1 caption if a visible appearance is required. Review earlier signatures and the placement separately. No system trust list, qualified identity or regulatory assurance is implied.

SaveEncrypted writes AES-256 R6 output with separate printable ASCII user and owner credentials. The owner retains full permissions. Use a platform providing .NET cryptography. Credentials are supplied as managed strings and should never be logged. Validate integration on the target platform. Only desktop .NET encryption has been tested.

Sign accepts a synchronous callback that signs two ordered byte ranges as one detached DER CMS message. It creates one invisible approval field in a full copy without an existing AcroForm. AppendSignature and AppendTimestamp operate on source bytes and append a revision with a new field. They preserve earlier bytes and reject detected certification and field locks. The timestamp callback returns a DER RFC 3161 token. Key custody, CMS creation, signature verification, trust, revocation and time policies belong to the caller. Signature placement alone makes no PAdES claim.

AppendCadesSignature accepts caller-produced CAdES. AppendTimestampedSignature also adds an RFC 3161 unsigned signature-time-stamp attribute to single-signer CMS. Its second callback timestamps the raw signature bytes. SealArchive extends the document security store with DER certificates, CRLs or OCSP responses and appends a document timestamp. Supply a Dnet.Docling PdfArchivePolicy with explicit trust anchors. The method requires a verified signature timestamp and checks the named signature and subsequent seals before returning the new bytes. Preserve the previous file if validation fails. The application is responsible for trust history, current evidence and renewal scheduling.

For asynchronous sealing generate `PdfDocument.CreateArchiveTimestampRequest(original, sealName, evidence)` and pass the DER request to your chosen timestamp authority. Use its DER TimeStampResp or the RFC 3161 token directly. Both SealArchive and AppendTimestampedSignature accept either format. Only the token is embedded. The response wrapper can add up to 4096 bytes beyond the slot capacity. Call `PdfDocument.SealArchive(original, approval, sealName, evidence, (_, _) => token, policy, out var report)` using identical bytes, field name, capacity and evidence order. Supply the returned PDF as the next input for renewal. The API verifies embedded evidence under the selected policy. It does not certify regulatory compliance.

### Ordered approvals and renewal

`PdfDocument.ValidateArchiveApprovals(bytes, ["approval","second"], policy)` checks the exact set and order of up to eight flat approvals with signature timestamps followed by document seals. Require every returned status to equal `evidence-verified`. Only new invisible signature widgets with zero rectangles can follow the initial approval. Verification compares each signed revision with the sealed document, permits validation material and verifies each approval independently. File length times approval count is bounded at 128 MiB. Existing per-chain limits still apply. The strict single-approval ETSI comparison below is separate.

A host can run `MaintainArchive` periodically with these names, policy, a maximum age for the last document seal, a unique next field name, a trusted refresh callback returning `PdfDssEvidence` and an RFC 3161 callback. A still-fresh archive skips both callbacks. Zero age requests immediate renewal. On success, store the returned Document only after checking Renewed. Schedule before evidence expires, keep the old copy on failure and use trusted sources for new evidence. This operation does not download revocation data or schedule a background job.

### Independent archival validation

`PdfDocument.ValidatePadesLta(pdf, "approval", policy, trustedValidator)` first checks the signed revisions against the caller's archive policy. For one approval, one signature timestamp and one or more document timestamps, it then asks the host for a trusted ETSI TS 119 102-2 v1.4.1 validation report. Run an independent archival validator on the exact bytes supplied to the callback, enforce its XML schema and authenticate the result. Never accept XML from the input PDF or an untrusted client. The callback is synchronous and the library makes no network requests.

`Passed` requires a successful LTA process, matching signature value and byte ranges, validation material, and a distinct successful result matching the SHA-256 digest of every timestamp in order. Record `PdfSha256`, `ReportSha256` (UTF-8 XML), `Archive` and `Issue` with the host's policy and validation time. A rejected local check skips the callback. Malformed reports can throw `InvalidDataException`. A technical pass does not determine qualified status, apply EU trusted lists or constitute certification.

For new timestamps the writer orders the unsigned CMS certificate set according to DER before insertion, preserving the signed data. Existing files are never rewritten by validation. A noncanonical certificate set can pass legacy cryptographic review while failing this stricter check. See the [offline cross-check](../../tools/e2e/pdf/check_pades.py) for the synthetic test profile, independent DSS schema check and pyHanko controls.

See the [implementation ledger](../../docs/pdf/ledger.md) for evidence, reproducible checks and open work.

## Shared review

Create one authority per unsigned PDF. Authenticate participants on the host and give each a separate connection. Keep the factory private. All roles can read the entire file and log, which may contain older sensitive text.

```csharp
var room = new PdfCollaboration(bytes);
using var reviewer = room.Connect("Ana", PdfReviewRole.Reviewer);
using var editor = room.Connect("Ben", PdfReviewRole.Editor);
var first = reviewer.Read();
var note = reviewer.Commit(first.Revision, "review-1",
    new(PdfReviewAction.Comment, 0, "Check quantity", Area: new PdfBox(40, 120, 16, 16)));
var reply = editor.Commit(note.Number, "update-1",
    new(PdfReviewAction.Reply, 0, "Checked", Thread: note.Number));
editor.Commit(reply.Number, "close-1", new(PdfReviewAction.Resolve, 0, Thread: note.Number));
var reviewed = reviewer.Read().Bytes;
```

A stale expected revision fails. Read again and reconcile before sending a new edit. To retry an uncertain response, use the same connection, expected revision, key and payload. The editor can also reopen, rotate, add positioned text and replace supported occurrences. Annotation indices remain stable because the shared operations only append annotations. Replies, resolution and reopening are saved as PDF replies. Only discussions created by this authority or restored from its checkpoint support state changes. The authority serializes writes in memory and retains the current file and ordered change log. Default limits are 64 MiB per file and 4,096 changes. The host supplies transport, identity, persistence and recovery. See the [standalone browser SDK](https://github.com/ValdtechSSO/DnetNetWasmUI/blob/main/src/Dnet.Pdf.Web/README.md) for a local worker and transferable participant ports.

To resume a shared review, call `room.ExportCheckpoint()` on the trusted side. Restore with `PdfCollaboration.FromCheckpoint(data, maxBytes, maxChanges)`. The PDF and log share the same revision. Restoration checks the appended discussion notes, authors, targets and closure order against the PDF. The log may include earlier text from replacements. Apply the [checkpoint storage precautions](#undo-redo-and-restore) and retire the previous authority before accepting further writes. Reauthenticate users and assign fresh roles. Request keys only deduplicate retries during the original connection.

## Business templates

Supply static TrueType faces as for Compose. Reuse the same templates for different customers. Each result is a separate PdfDocument.

```csharp
var templates = new PdfBusinessTemplates("Dnet Studio", [fontBytes]);
var invoice = templates.Invoice("A100", "Ana Vega",
    [new("Design", 2, 12.5m), new("Review", 1, 5m)], "EUR", 0.21m);
var contract = templates.Contract("Terms", ["Delivery to {{client}} in {{days}} days"],
    new Dictionary<string, string> { ["client"] = "Ana Vega", ["days"] = "14" });
var report = templates.Report("Stock", "Spring", ["Item", "Quantity"], [["Kit", "12"]]);
PdfFormItem[] fields = [new("name", "Name"), new("ok", "Consent", true),
    new("city", "City", Choices: ["Paris", "Madrid"])];
var form = templates.Form("Enrolment", fields,
    new Dictionary<string, string> { ["name"] = "Ana Vega", ["city"] = "Madrid" });
```

Invoices round each quantity times price to cents, then round tax on the subtotal, with midpoints away from zero. The currency label and tax fraction are caller inputs. The default is English on A4. Use `new PdfBusinessTemplates("Dnet Studio", [fontBytes]) { Style = PdfBusinessStyle.Spanish with { Width = 612, Height = 792 } }` for Spanish captions and US Letter. Override individual captions, the language tag or the decimal separator on the style. Dimensions range from 360 to 1,440 points. Content supplied by the caller is displayed as given. Contracts substitute named fields once and reject missing placeholders. The signature lines are visual. Report headers repeat across pages. Forms use printable Latin-1, single-line values and a height-based layout with fourteen fields per A4 page or thirteen per US Letter page. Use short labels and values that fit. Field names must be unique.
