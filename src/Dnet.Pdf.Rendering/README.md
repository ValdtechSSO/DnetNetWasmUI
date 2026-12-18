# Dnet.Pdf.Rendering

Optional managed rendering and raster export for Dnet.Pdf, backed by Dnet.Docling.Rendering and Dnet.Image.

Installing `Dnet.Pdf.Rendering` also restores the core editor. Keep all PDF dependencies on the same release. See the [integration guide](https://github.com/ValdtechSSO/DnetNetWasmUI/blob/main/docs/pdf/production.md) for an isolated .NET 10 example, the optional browser worker and release checks.

```csharp
using Dnet.Pdf.Rendering;

var preview = new PdfPreview(File.ReadAllBytes("input.pdf"));
var page = preview.Render(0, scale: 2);
File.WriteAllBytes("thumbnail.png", preview.Thumbnail(0, longSide: 224).ToPng());
File.WriteAllBytes("page.png", page.ToPng());
File.WriteAllBytes("masked.pdf", preview.MaskedCopy(0, [new PixelBox(40, 80, 320, 52)], scale: 2));
```

- Thumbnail renders one page at the requested long side from 16 to 1,024 pixels. It uses the preview cache and leaves viewer navigation unchanged.
- Render indices start at zero. Region rendering uses the underlying renderer's unrotated pixel coordinates. The cache and its scratch space each have a separate limit equal to the constructor capacity. Create a fresh preview for a changed PDF.
- PdfViewer tracks the last successful page and scale. FindNextPage wraps to the beginning. FindWords locates extracted word substrings and returns normalized rotated bounds. FindPhrase groups adjacent words on the same page. It cannot find all sensitive content.
- MaskedDocument accepts individually reviewed matches from the same preview. Every page becomes a raster. Only the supplied rectangles are covered. Review the rendered result before sharing.
- MaskedCopy writes one new page from RGB pixels, without the input objects or a text layer. PixelBox uses top-left coordinates on the displayed rotated raster at the requested scale. Use the same scale for preview and export. Verify all regions visually in an independent reader. The original and the preview remain unchanged.
- For an unsigned AcroForm with missing widget appearances, preview `document.WithFormAppearances(regularTtf).CopyForViewing().Save()` to inspect the static output. To keep fields editable, save the repaired document before calling `CopyForViewing`. See [form repair](../Dnet.Pdf/README.md#acroforms-without-appearances).
- Flatten writes image-only pages from the supported visual appearances. Selectable text, links, forms, bookmarks, tags and signatures do not survive rasterization. Unsupported content can disappear. Review the rendered result before distribution.
- PrintCopy creates an image-only PDF/X-4 candidate with a supplied CMYK printer ICC profile. Dnet.Image.ColorManagement converts sRGB samples to the output condition. Bleed insets the trim box inside the existing media box and never invents artwork. The export discards spot colors, overprint, text, forms and signatures. Check dimensions, appearance and resolution with a production PDF/X preflight tool before printing.
- ArchiveCopy adds an sRGB output intent, file identifiers and PDF/A-2b metadata to the flattened document. Supply an appropriate sRGB ICC profile, for example IccProfile.Srgb.Bytes from Dnet.Image.ColorManagement. Check each result with an independent validator.
- SearchableCopy supplies borrowed gray8 or binary pixels to a synchronous provider and places its printable Latin-1 lines as an invisible overlay on a new raster page. SearchableDocument processes pages in order, preserves empty results and checks cancellation between pages. For isolated high-contrast symbols in a fixed typeface, teach PdfTemplateRecognizer with Learn and pass its Recognize method. It requires white gutters between rows and glyphs and uses ? for ambiguous matches. For general scans use BeginOcr, send each NextPng result to a local Tesseract worker, call AcceptTsv on the corresponding result and call Finish after every page. The session accepts level 5 Latin-1 words above the confidence threshold. It rejects empty documents and out-of-page boxes. The caller supplies the OCR engine and models. DnetPdfLab includes a browser example. Do not combine sensitive source pixels with an untrusted provider.
- The input model, rendering limits, font substitution and supported PDF constructs are inherited from Dnet.Docling. Large exports may require lowering the scale. Maximum output size is 128 MiB.

## Read-only recovery

Use `PdfReadOnlyPreview` when a damaged resource prevents a normal preview. Keep the original bytes for download. This path excludes signed, protected and XFA documents.

```csharp
using Dnet.Pdf.Rendering;

var original = File.ReadAllBytes("input.pdf");
var preview = new PdfReadOnlyPreview(original, recoverStructure: true);
var view = preview.Render(0, scale: 1);
foreach (var notice in view.Notices)
    Console.WriteLine($"{notice.Code} page={notice.PageIndex} object={notice.ObjectId}");
if (view.Image is null)
    Console.WriteLine("Page unavailable");
else
    Console.WriteLine($"Preview size in bytes {view.Image.ToPng().Length}");
```

- Leave `recoverStructure` at its default of `false` to require a readable index. Opting in allows a single damaged classic revision to be reconstructed in logical page order. The recovered view can lose pages, forms, annotations and metadata.
- Render each zero-based page independently. A null image means the page is unavailable. A non-null image can still be incomplete. Always display notices alongside the page. A null page index identifies a document notice, included in each result. A null object ID means there is no attributable indirect object.
- Each page has a budget of 64 isolated reader exceptions. Document and page notices are each limited to 128 entries plus an overflow warning. Argument errors, cancellation and raster size limits still propagate.
- The API exposes no document save or editing operation. Never use partial output to verify redaction, signatures or completeness. See the [reader checks](https://github.com/ValdtechSSO/DnetNetWasmUI/blob/main/docs/pdf/reader.md) for measured coverage.

## Render one page from a stream

```csharp
using var source = File.OpenRead("input.pdf");
using var png = File.Create("first.png");
PdfPreview.WritePagePng(source, 0, png);
var detail = PdfPreview.RenderPage(source, 0, scale: 2, region: new Dnet.Docling.PageRegion(0, 0, 256, 256));
```

Use these static methods for a single page or a small region. The readable, seekable input starts at its current position and returns there even on failure. Both streams stay open. Supply a separate writable destination and discard partial output on error or cancellation. The page index starts at zero. Region coordinates are unrotated pixels at the requested scale. Scale must be positive and at most eight.

The display reader skips unselected page contents and omits the searchable snapshot. It accepts up to 1792 MiB of unencrypted input with a 128 MiB physical read budget, including rereads. Some indexes require scanning the file. The result cannot validate other pages or signatures. A PNG can stream in horizontal strips. Rotated pages, transparency groups and images can require a full raster. Each output is limited to 16,777,216 pixels and 16,384 pixels per side. For repeated searches or full-document operations, create a preview once.

## Progressive transfer and virtual viewing

```csharp
using var source = File.OpenRead("web.pdf");
var complete = await PdfPreview.OpenProgressiveAsync(source,
    page => File.WriteAllBytes("provisional.png", page.ToPng()), source.Length);
File.WriteAllBytes("first.png", complete.Render(0).ToPng());

var viewer = new PdfVirtualViewer(File.ReadAllBytes("web.pdf"), 8 * 1024 * 1024);
foreach (var entry in viewer.Viewport(0, Math.Min(2, viewer.PageCount), scale: 1, overscan: 1))
    if (entry.Visible) File.WriteAllBytes($"page-{entry.Index}.png", entry.Image.ToPng());
```

The progressive reader accepts a nonseekable stream and an optional remaining byte count. It buffers up to 128 MiB. The callback runs before the tail arrives on supported classic linearized inputs with self-contained first-page artwork. It can run off the UI thread. Always replace provisional content with the complete result and discard it if the transfer fails. Ordinary PDFs, forms, annotations on the first page, encrypted files and unsupported indexes cannot use the early preview. Normal opening still requires a supported unencrypted PDF. For an existing downloader, inspect the first 1,024 bytes with `PdfDocument.FirstPageByteCount` and pass the requested prefix to `PdfPreview.TryRenderFirstPage`. Zero or null means wait for the full input.

The virtual viewer indexes the unsigned source once and uses `CopyForViewing` to materialize requested pages. It supports the same display artwork and document limits. It retains up to 128 raster entries keyed by page and scale within the byte limit. Source objects, temporary buffers and references held by the caller are additional. Use one viewer per document and serialize access. Stop enumeration or cancel when the viewport changes. `CacheHits`, `RenderCount`, `CachedPages` and `CachedBytes` describe the active viewer. `ClearCache` releases its raster references.

Use `viewer.Search("invoice total", firstPage: 0, pageCount: 2, cancellation: token)` to search a valid range. For a seekable input use `PdfPreview.SearchPages(stream, query, firstPage, pageCount, token)`. One search indexes its input and decodes the selected pages in order. Disposing the enumerator restores the stream position. The stream limits are 1,792 MiB of input and 128 MiB of physical reads. Neither path rasterizes the pages. A single term matches substrings and multiple terms match whole consecutive words within a page, ignoring case. Each result contains the rotated display bounds for all matched words. Searching extracted text cannot find all text in scans or guarantee redaction.

## Compare two documents

```csharp
var before = new PdfPreview(File.ReadAllBytes("before.pdf"));
var after = new PdfPreview(File.ReadAllBytes("after.pdf"));
bool sameStructure = before.SameStructure(after);
foreach (var delta in before.ComparePages(after, scale: 1, tolerance: 2, includeMap: true))
    if (delta.Changed) File.WriteAllBytes($"diff-{delta.PageIndex}.png", delta.DifferencePng!);
```

`SameStructure` compares page counts, bookmarks, editable field names, types and maximum lengths, and the recovered tag hierarchy. `ComparePages` pairs pages by index and returns the recovered text, block types, heading levels and cell-count differences through the text and structure indicators. It also checks dimensions, rotation and shape counts. Missing pages have null text. Pixels are compared in display coordinates at equal scale with an inclusive RGBA channel tolerance. Red pixels identify differences. The map is limited to 16 million pixels. Process one result at a time. Insertions can shift subsequent pairs and the checks do not compare every PDF object.

For inserted or deleted pages use `before.CompareAlignedPages(after, includeMap: true)`. It pairs a longest ordered sequence of identical nonempty page texts occurring once on each side and compares the intervening pages in order. `BeforeIndex` and `AfterIndex` refer to the two documents. A missing side has a null index. `Difference.PageIndex` is the output row. Every pair still goes through the geometry and raster checks. Repeated pages, scans, changed running headers and reordered sections can be ambiguous.

## Local OCR

`RecognizeLocalAsync` supplies one page PNG at a time to an application-provided local recognizer. Pass one to eight distinct language codes, static TrueType faces and an asynchronous callback that returns Tesseract TSV. The progress callback receives completed pages and cumulative accepted words. The default minimum confidence is 30. Cancellation and failure discard partial output. The host controls the recognizer and its access to data.

On desktop .NET, choose a trusted local Tesseract executable and model directory by absolute path. Install the matching trained data separately. Each page uses a separate process, redirected pipes, a default 60-second timeout and a maximum of 4 Mi characters of TSV. The engine is external to the managed package.

```csharp
var searchable = await preview.RecognizeTesseractAsync(
    enginePath, modelDirectory, ["eng", "spa"], [regular], cancellation: token);
```

The rendering package includes the optional browser modules `browser/local-ocr.mjs` and `browser/ocr-worker.js`. [DnetPdfLab](../../samples/DnetPdfLab/README.md) shows the required NetWasm exports and how to serve Tesseract.js 6.0.1, its LSTM core, model files and an embeddable font on the same origin. Publish the classic worker beside `worker.min.js`. It adapts the initialization of user-supplied language files. The engine, fonts and trained data are separate application assets. The browser does not need a remote OCR service.

## Editable Office exports

```csharp
var source = new PdfPreview(File.ReadAllBytes("report.pdf"));
File.WriteAllBytes("report.docx", source.ExportDocx());
File.WriteAllBytes("report.xlsx", source.ExportXlsx());
File.WriteAllBytes("report.pptx", source.ExportPptx());
```

Word receives editable paragraphs, table cells, inline images and a section per page preserving orientation and page size within Word limits. Word can repaginate text. Excel receives a sheet per page with text, recovered grids, preferred column widths, row heights and print orientation. Cells are literal strings, including numbers and text beginning with an equals sign. PowerPoint receives one slide per page with native text shapes, tables and pictures in unrotated coordinates. Mixed page sizes share one canvas. Word and PowerPoint use the first recovered text style for the block, including typeface and RGB color, and estimate relative grid widths from cell content. Fonts must be available to the reader. Pictures are decoded and composited against white. Excel omits pictures.

These exports depend on recovered reading order and table detection. Expect differences in typography, merged cells, clipped images, diagrams and complex layouts. Review hidden or clipped content before distribution. Scanned pages need OCR for editable text. Forms, scripts, signatures, original spreadsheet formulas and vector drawing instructions are omitted. Each in-memory export accepts up to 1,000 pages, 50,000 blocks, 100,000 spreadsheet or table cells and 16 million decoded picture and mask pixels. Unsupported images can fail the export.

## Unicode recognition results

Use `preview.SearchableUnicodeDocument(recognize, regularTtf)` for a synchronous provider or `preview.BeginUnicodeOcr(regularTtf)` for the sequential TSV workflow. Supply a static, embeddable TrueType font covering the recognized scripts. One face is shared across pages. The Unicode layer stores logical text and glyph mappings, fits each invisible run to the supplied box and fails on missing glyphs. The recognizer, language models, word order and accuracy remain the provider’s responsibility. The default Latin-1 methods still work without embedding a font.

For mixed scripts use `preview.SearchableMultilingualDocument(recognize, [regular, fallback])` or `preview.BeginMultilingualOcr([regular, fallback])`. Pass up to 16 ordered static TrueType faces, 8 MiB each and 32 MiB total. The layer embeds used faces and preserves logical text through ActualText. Supply a complete line in logical order for bidirectional shaping. TSV rows retain provider word order. Recognition languages depend on the host OCR models and available glyphs.

## Photograph optimization

`document.OptimizePhotographs(1600, quality: 85)` downsamples supported 8-bit DeviceRGB JPEG and JPEG 2000 images into smaller JPEG streams. This is lossy. Independent gray soft masks keep their own grid. The optimizer skips matte, custom decode, color key and embedded alpha cases. Review fine detail and transparent edges. Input limits are 16,777,216 pixels per image and 48 million processed pixels in total.

## Editing a paragraph or removing reviewed words

```csharp
var preview = new PdfPreview(bytes);
var revised = preview.RewriteParagraph(selectedBlockIndices,
    new Dnet.Docling.DocumentBox(36, 80, 460, 190),
    "Replacement text that wraps inside this area.", regularTtf, fontSize: 12);
var redacted = preview.RedactWords(reviewedMatches, regularTtf);
File.WriteAllBytes("redacted.pdf", redacted.Content);
```

These are independent operations on one snapshot. Select zero-based `LayoutBlocks` from one page. `RewriteParagraph` replaces the selected text with a single style, using measured glyph advances, word boundaries and explicit line breaks. Coordinates are unrotated points from the upper left. The result retains the surrounding reconstructed artwork. Overflow and detected collisions with other words or images fail. Text in groups, clipping text, rotated or vertical runs and table editing are outside this path. Inspect surrounding paths yourself. This operation may reuse source font programs and is unsuitable for redaction.

`RedactWords` accepts reviewed `FindWords` or `FindPhrase` results from the same preview. It removes whole intersecting words, drops original file history, attachments and metadata, rebuilds simple paths and shapes remaining text with a caller-provided font. Supply a clean, licensed TrueType face covering the visible text. The output may change typeface or spacing. For pictures, groups, clipping, overlapping paths and other complex marks it rasterizes the affected page and masks the specified rectangles. `RasterizedPages` lists those zero-based pages, including complex pages elsewhere in the document. Check padding, all repeated occurrences and the final text and pixels independently. The operation cannot discover secrets outside the reviewed regions. Use `MaskedDocument` for an entirely image-based export.

## Recovering existing layouts

```csharp
var preview = new PdfPreview(sourceBytes);
var blocks = preview.LayoutBlocks;
var edits = new Dictionary<(int Block, int Word), string>();
for (int i = 0; i < blocks.Count; i++)
    for (int j = 0; j < blocks[i].Words.Count; j++)
        if (blocks[i].Words[j].Text == "Draft") edits[(i, j)] = "Final";
var positioned = preview.RebuildLayout(regularTtf, boldTtf, edits, backgroundScale: 2);
var readingCopy = preview.ReflowLayout(regularTtf, boldTtf, new PdfFlowOptions(420, 595, 25));
```

LayoutBlocks exposes inferred reading order, styles, table rows and word cells. Coordinates are unrotated points from the top left. Block and word indices are zero-based. Page numbers start at one.

RebuildLayout creates new selectable text at the recovered word positions with the supplied fonts, RGB colors, page rotation and clipping. A replacement spans the original cell, so large length changes may distort glyphs. A missing standalone symbol can use its original single-layer outline in a new Type 3 font. Source graphics and artifacts are rasterized underneath. Complex interleaving, vertical writing, text effects and exact typeface matching have limits. This operation drops live widgets, signatures and links. Review the result visually. Do not use it as redaction.

For a trusted source with permission to reuse embedded fonts, use `preview.RebuildWithSourceFonts(regularTtf, boldTtf, edits)`. Unchanged words use original static TrueType glyph IDs, advances, transformation matrices and Unicode mappings where available. Edits and unsupported words follow the supplied-face path. No invisible copy of the old text is painted behind the edit. The preview retains decoded font data and placement metadata within the reader's font budget. Up to 128 distinct source font streams can be re-embedded. Variable, restricted and bitmap-only faces are excluded from reuse. Full source font streams can contain unused glyphs and metadata. Use a separate redaction workflow for sensitive data.

The underlay still uses the managed rasterizer. Source fonts improve text fidelity but cannot preserve every overlapping vector, color transform, text effect or hinting decision. The [ledger](../../docs/pdf/ledger.md) records independent measurements for both reconstruction paths.

### Native composition

```csharp
var scene = preview.RebuildComposition(regularTtf, boldTtf, edits);
File.WriteAllBytes("composition.pdf", scene.Save(PdfSaveMode.Compact));
```

This opt-in path uses the same zero-based word edits and font permissions as `RebuildWithSourceFonts`. It merges positioned words, artifacts, paths, images and transparency groups in source paint order. Foreground marks still cover edited text. Output includes native clipping paths and strokes, isolated and knockout groups, alpha and luminosity soft masks, blend modes, axial and radial shading, vector tiling patterns, RGB mesh triangles and transformed images with opacity masks. Vertical replacements must fit the recovered character cells. Editing text that defines a clipping path is rejected.

The new document is static. Output reflects marks supported by the managed reader. Paths can be flattened into segments, patch meshes become triangles, gradients use sampled RGB ramps and image color conversion can differ from the original viewer. Rebuilt vertical glyphs are individually positioned and may extract as separate words. Limits include 16 nested groups and 32 Mi pixels of decoded images and opacity masks per reconstruction. Review missing marks, complex typography and color-critical output independently. Independent grayscale soft masks retain their own resolution and interpolation flag. Combining a soft mask with existing image alpha still requires a shared sample grid.

When source bytes are available, [PdfDocument.RebuildArtwork and ComposeSheets](../Dnet.Pdf/README.md#preserve-native-artwork-and-impose-pages) preserve the original paint operators and resource graph. Use them for static output or page placement that needs the source curves, text clipping and shading functions. These methods leave rasterization to the output viewer. For viewer-drawn notes, highlights and stamps use `PdfDocument.CopyForViewing`. The [ledger](../../docs/pdf/ledger.md) compares four output paths and records separate before-and-after checks in PdfPreview, PDFium, Poppler and macOS Quartz. Each renderer can interpret fonts and annotations differently.

Use `ReflowEditedLayout` to replace text blocks and individual table cells together. The returned document is a new static layout. Pass zero-based indices from `LayoutBlocks`. Inspect the recovered rows and reading order before editing.

```csharp
var edited = preview.ReflowEditedLayout(regularTtf, new PdfFlowOptions(420, 595, 25),
    paragraphs: new Dictionary<int, string> { [paragraphIndex] = newText },
    cells: new Dictionary<(int, int, int), string> { [(tableIndex, 1, 2)] = "125.00" });
```

This path retains recovered rectangular tables and places small rasters next to vertically overlapping paragraphs even when painted later. The width including the gutter must fit 38% of the target column per side. One picture can float on each side. Other pictures remain standalone. Matching stops after one million candidate comparisons. Geometry and flow are inferred. Vector decorations, interactive content and signatures are discarded.

ReflowLayout repaginates text in reading order. Set PdfFlowOptions.PreservePageBreaks to start the next source page on a fresh output page. Long edits can still add pages. Set Header and Footer to generate new running text with {page} and {pages} after pagination. It joins adjacent paragraph lines and keeps headings with their body where possible. By default tables become delimited text and pictures are excluded. Set `RecoverGraphics = true` to paginate rectangular tables and recover raster pictures against white. Small pictures can float at the nearest edge of the following paragraph. Larger pictures stand alone. Replacing a table by block supplies plain text. Repeated margins are omitted. Pass replacements indexed by block for longer edits. Reading order, heading levels and table geometry are inferred when tags are absent. Image-only scans require OCR first.

## Native print artwork

```csharp
var job = PdfPressDocument.FlowRichText([regularTtf, boldTtf], [
    new PdfParagraph([new PdfTextRun("Proof ", 1, 18), new PdfTextRun("42", 0, 14)])
], new PdfFlowOptions(300, 200, 25));
job.FillRectangle(0, new(15, 20, 90, 60), new(1, 0, 0, 0));
job.FillPolygon(0, [(50, 20), (175, 20), (175, 120)], new(0, .8, .2, 0),
    spot: "Orange", tint: .75, overprint: true, opacity: .65);
var bytes = job.Save("Proof", "Press condition", printerIcc, bleed: 9);
var findings = PdfDocument.Open(bytes).InspectPrint();
```

For blank artwork start with `new PdfPressDocument()` and `AddPage(width, height)`. Page indices start at zero. Dimensions include bleed in points. Coordinates start at the lower left. Artwork paints in call order. AddImage expects CMYK samples already converted to the chosen output condition. Channel values, tint and opacity range from zero to one. Named spots use a Separation space with a single consistent CMYK equivalent per name. Names allow up to 63 ASCII letters, digits, dots, underscores or hyphens. Transparency uses a DeviceCMYK page group.

Save embeds the supplied CMYK output ICC and keeps text and graphics live in newly authored files. PrintCopy remains the raster route for existing input. InspectPrint checks a reopened candidate for selected metadata, boxes, output profile header, resource types, spot definitions, embedded font streams and interactive entries. An empty list covers only those checks. A production PDF/X-4 preflight and press proof are still needed to review conformance, effective resolution, ink limits, overprint behavior and the actual bleed artwork.

The [interoperability harness](../../docs/pdf/ledger.md#reproduction) can check both generated print examples with an independent PDF/X-4 validator and retain the exact approved bytes and SHA-256 digests locally. Results apply only to those files.
