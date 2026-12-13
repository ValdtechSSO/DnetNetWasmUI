# DnetDocLab

A standalone browser sample for [Dnet.Docling](../../src/Dnet.Docling/README.md).
A Web Worker loads the C# conversion module. Files stay in memory in the browser.

Open **Doc** in the header to search the Spanish and English feature guide and the generated C# reference.
**Open** takes you to a tool when it is available for the current document. Press Escape to return to the Lab.
The guide loads on demand. Serve `docs.mjs`, `api/Dnet.Docling.txt` and `api/Dnet.Docling.Rendering.txt` from the published folder.

The page mounts the library's `DnetSelect` through NetWasm.UI portals with a shared `DnetOverlay`. The selectors cover language, export, outline, chunk strategy, signatures, block roles, benchmark repetitions and PDF choices. The Lab publish includes the separate `controls/` module and its Dnet assets. Keep that directory alongside the worker when serving the Lab.

The Lab build splits the Adobe CMap tables into `docling-cmaps.bin` with an integrity hash in `docling-cmaps.mjs`. Serve both next to the worker. The worker fetches them from the same origin when a document first needs a named encoding or CID collection. Include both files in offline deployments. The NuGet library continues to embed its maps.
Use **Stop** while opening a document to terminate its worker and discard the partial result. Opening another file also terminates the previous worker. A failed ZIP batch discards the partial archive. You can start another conversion without reloading the tab.

The [stability and security ledger](../../docs/docling/security.md) records limits and regression tests. **ZIP · All images** uses generated names such as `image-0001.png` and accepts at most 10,000 images with 64 MiB of combined source bytes. The table CSV download prefixes formula-like cells with an apostrophe and quotes them. Ordinary signed decimal numbers remain numeric. Import untrusted values as text, especially after saving the file again in a spreadsheet. JSON and the library's `ToCsv()` keep original cell values.

The main worker and ZIP batch reader use 64 KiB windows for PDF, TXT, TEXT, CSV, TSV, DOCX, XLSX, PPTX, OpenDocument and EPUB when the worker provides `FileReaderSync`. PDF uses random access and can skip unreferenced streams. Checking signed ranges can still require reading most of the file. Text and delimited files are read by line, including quoted cells spanning multiple lines. Passwords, PDF form edits, variable font adjustments, other formats and browsers without this API can require a complete input buffer.

Office preview pages are available individually as PNG exports. Excel page previews honor sheet-local print areas, repeat designated rows and columns, apply print scaling and show the portion of a chart on each page. CSV exports retain the original table, including cells outside the print areas, without repeated titles.

The worker sends JSON output to browser-owned Blob parts in chunks of at most 64 KiB. Conversion still retains the parsed model, and a single large JSON value can require a larger internal writer buffer. Load the published `lab-io.mjs` adapter when embedding this sample so the runtime receives the `doclingIO` imports.

## Run locally

Choose **Ejecutar todo** (F5) in VS Code or run `python3 -B tools/e2e/run_samples.py` from the repository root.
When the terminal prints `Samples ready`, DnetDocLab is available on port 8769 alongside the other four samples.

To run DnetDocLab on its own, use

```sh
dotnet publish samples/DnetDocLab -c Release
python3 tools/e2e/serve_static.py samples/DnetDocLab/bin/Release/net10.0-netwasm/publish 8769
```

Open [DnetDocLab in Spanish](http://127.0.0.1:8769/) or [in English](http://127.0.0.1:8769/?lang=en).

## Inspect a conversion

To use a selector from the keyboard, focus it and press Enter, Space or Down. Use the arrow keys, Home or End to move through options, then Enter or Space to select. Escape closes the list first when editing a field in a dialog.

1. Open a file up to 64 MiB in any [supported format](../../src/Dnet.Docling/README.md#readers). Dropping multiple files opens a batch.
2. PDF files open in **PDF · C#**. The C# worker draws the initial layout locally. **Open original** gives the browser a local copy of the exact source bytes in a separate tab. Your browser may download the PDF instead. Use the page arrows, zoom, **Fit entire page** or **Expand**. **Extracted** shows text and images in reading order. Other formats open in that reconstructed view. It shows up to 20 embedded raster images within an 8 MiB budget and never follows document URLs.
3. Use **Blocks** to search the entire conversion. The C# worker ignores case and returns each matching block once, highlighting its first match. Page through the results with the arrows. For a single match with PDF coordinates the viewer jumps to its location automatically. Use **Show in PDF** to locate any other positioned result. The viewer highlights the whole words touched by the match, falling back to the block if word coordinates are unavailable.
4. Enable **Boxes** to select a block on the rendered page and see its extracted text. Use Tab to enter the overlay, the arrow keys or Home and End to move between areas, and Enter to select one. The rectangles are estimates. On dense pages the viewer limits the overlay to 500 areas plus the selected block.
5. In **Chunks**, choose simple word windows, hybrid word budgets, UTF-8 byte tokens, BPE, cl100k_base or o200k_base. For any ranked mode, open a matching local vocabulary up to 12 MiB with one Base64 token and integer rank per line. Apply a limit and overlap to the existing document. **Show in PDF** highlights the source blocks on the chunk's starting page.
6. Copy or download the selected view. Block and chunk downloads use the lab's own JSON structure. A complete filtered download contains the matching blocks with their zero-based source indices. Markdown downloads always contain the entire conversion.
7. Use **Export** for Docling JSON, extended JSON with local resources, HTML, TXT or Markdown with embedded pictures. **Markdown · Docling** reserves the first heading level for Word titles and omits Excel worksheet labels. Each table adds a CSV option. Cached Office bar and column series also show a grouped bar preview above the values when they fit within 32 categories and eight series. DOCX, PPTX and small XLSX sheets with page geometry can export approximate page PNGs. Hidden spreadsheet cells may still appear in the extracted tables and CSV. Word positions and slide text widths are estimates. Each image adds its original bytes. Supported images also have a PNG conversion through the existing Dnet.Image library. **ZIP · All images** bundles the extracted resources. After applying a hybrid, byte or BPE budget, **JSONL · RAG** downloads every retrieval chunk, including records beyond the preview. Each line contains its ID, text, unit count, headings, source range and available page coordinates.

### Working with long documents

Use **Preview only**, **Both panels** or **Output only** above the workspace. The layout stays selected when you change documents. Following a link to a hidden panel restores both panels.

- **Markdown** shows up to 3,000 lines and 120,000 UTF-16 code units per page. The arrows move through the text. A very long line continues on the next page with the same line number. Copy and download include the whole Markdown result.
- **Chunks** shows up to 300 entries and 120,000 UTF-16 code units at a time. Previous and next keep the source numbering. A new split starts on the first page. When the preview is partial, copy is disabled and the JSON download reads every chunk from the worker, up to 64 MiB. A single oversized chunk can be abbreviated on screen.
- **Report** shows the file size, time to produce Markdown, sampled .NET managed memory, document counts and compatibility warnings. The footer updates as the worker finishes each phase and returns to the Markdown summary. The table breaks down conversion or editing, metadata and Markdown, preview preparation and the latest chunk split. Each row gives the phase time and the managed heap sampled at its end. These samples exclude browser memory, canvas buffers and the rest of the WASM address space. A dash means the metric is unavailable. The JSON download includes phase samples, active chunk settings and recognized warning codes. It omits filenames and source text.

### Open a protected PDF

Open one PDF at a time. Enter its password in **Protected PDF** and choose **Open PDF**. Leave the field empty for a blank user password. Escape cancels the prompt. **Enter password** lets you try again. With a view-only password the lab disables extraction, inline rendering and export. Use **Open original** to view the encrypted file in your browser, which may prompt for its password again.

DnetDocLab passes the password only to the local C# worker and clears the input on submit or cancellation. The app does not save it in browser storage, history or downloads. Exports are unencrypted. The C# converter uses the security handler revision to distinguish legacy PDFDocEncoding and UTF-8 passwords. Protected documents do not participate in Rust comparison, current-file benchmarks or variable font adjustments. These actions would require reopening the source. Batch ZIP conversion asks you to open protected files separately.

See [supported encryption formats and limits](../../src/Dnet.Docling/README.md#password-protected-pdfs).

### Navigate the PDF

The [managed renderer](../../src/Dnet.Docling.Rendering/README.md) shows a quick 720-pixel first pass and refines the page up to 3,000 pixels on its longest side and three pixels per point. Zooming above 100% can request up to 4,000 pixels and four pixels per point. A 24 MiB cache retains pages for the current source document and serves matching PNG exports. Edited documents and variable-font overrides bypass this cache. The worker copies preview pixels directly from a temporary WASM view into a transferable JavaScript array. On a document change it releases the cache and can clear and reuse one unrotated buffer up to 12 MiB for an exact byte-length match. The worker checks managed memory at that boundary, initially at 16 MiB and then at least 4 MiB above the last post-collection live set. This collection trigger does not cap memory. If the page exceeds a rendering budget it retries once at a lower resolution. Use **Thumbnails** for a gallery or **Continuous** to scroll through larger pages. These views render pages near the viewport at up to 300 and 1,500 pixels respectively. The worker renders one page at a time. Choose a page to return to the main viewer. **Select text** places up to 12,000 positioned words or block fallbacks on the current page. Search in **Blocks** to highlight matching words.

To jump to a PDF page, click the page counter between the arrows, type a page number and press Enter. Press Escape to cancel. The counter uses physical pages starting at 1.

Use **Outline** to jump to a section. **Bookmarks** lists PDF destinations inside the open file. Selecting one scrolls the rendered page to the destination while retaining the current zoom. **Headings** lists titles found by the converter, including titles beyond the first 300 blocks. Choosing a PDF heading highlights its location. For other formats the lab opens the corresponding block and highlights its heading in the extracted preview when available. **PDF structure** shows the tagged hierarchy. Choose a section to jump to its first mapped block. Open **Inspect and edit** on a block to see its source path and any declared language. The selector shows up to 1,000 entries per group and appears only when there are destinations.

The PDF canvas follows paint order. The text selection layer, **Extracted**, downloads and chunks follow logical order within each page. Decorative artifacts remain visible on the canvas. Choose the extended JSON export to retain the source structure and artifact placements.

**PDF form** opens the editable controls detected in an unencrypted PDF. Choose **Apply changes** to refresh the preview and PNG. You can load local TrueType fonts alongside the PDF. Each submission reapplies the current edits to the original bytes. Closing the document discards unsaved edits. The form editor is hidden after block edits, for protected documents, for more than 300 editable fields or when the field description exceeds 1 MiB.

**Save PDF copy** downloads an incremental update for an unsigned, unencrypted AcroForm or a supported standalone XFA form with existing dataset bindings. It uses the values in the dialog and leaves your original file untouched. Earlier values are still present in the downloaded file. Never use this feature to remove sensitive data. Viewer fonts and regenerated field appearances can differ from the PNG preview. Signed PDFs and hybrid XFA support preview only. Failed validation and unresolved calculations block XFA saves. In standalone XFA forms, **Apply** updates supported FormCalc totals and text, including conditions and bounded loops over repeated groups. It recognizes selected single JavaScript assignments locally without running document scripts in the browser. Multiline text can continue on another page while retaining one editable value. Reopen **PDF form** to see read-only calculated values. A warning indicates that a calculation failed and its original value may be stale.

A signature notice reports integrity of the original PDF and whether later bytes fall outside the signature. Verification is local. For supported RFC 3161 timestamps the Lab shows token integrity and the signed UTC time. A timestamp is only a claim until its authority is trusted. The .NET API can verify that path and check supplied revocation lists. Expand **Compare certificate SHA-256 fingerprint** and paste the signer's expected fingerprint from an independent source. Enter 64 hexadecimal digits, optionally grouped in pairs separated by colons. A match identifies the corresponding signature by number. Opening another file clears the comparison. This fingerprint comparison alone does not validate the chain or establish identity. See [PDF forms and signatures](../../src/Dnet.Docling/README.md#pdf-forms-and-signatures) for supported formats.

For Office files, drop one DOCX, XLSX or PPTX together with local TTF or TTC files. Use the family name as the filename. A TTC can supply multiple named TrueType faces. To choose a single face, append its zero-based index before the extension. For example, `Cambria#1.ttc` selects the second face as Cambria. Word uses the font metrics for line spacing and raised or lowered text. The preview reserves space for footnotes, headers and footers. If a reference moves or a long note continues onto another page, the page selector and PNG export include the new pages. Extended JSON records their note positions. Compatibility messages identify detected font substitutions, clipped text, omitted geometry, skipped rules or unsupported XFA features. The original extraction is available even when a preview is incomplete.

For an unencrypted signed PDF, expand **Check signed archive**, choose the signature field and provide an independently trusted CA root in binary DER format. The optional time is interpreted as UTC. Leave it empty for the current time. The worker verifies the original bytes locally and reports the decision, reason, document timestamp count and proof count. Changing the field, root or time clears the previous result. A new file clears the root. The [archive report contract](../../src/Dnet.Docling/README.md#checking-archived-pdf-revisions) describes which certificate profiles are supported. This result cannot certify PAdES-LTA conformance.

### Compare pages and measure differences

For a PDF choose **Compare** on the current page. For DOCX, XLSX or PPTX choose an available page PNG in the export selector and click **Compare page**. **Side by side** shows the initial C# layout and the current extraction at the same resolution, independent of viewer zoom. The initial layout stays fixed across text edits, form changes and font adjustments. The two views use the same renderer, so a zero difference only proves that their pixels match.

For an independent check, export the same page from another viewer as a static PNG and choose **Load reference PNG**. The limit is 16 MiB, 16 million pixels and 8,192 pixels per side. The Lab composites transparency over white and flags any resizing to the rendered dimensions. Match the crop and dimensions for exact checks. **Use C# original** or closing the comparison releases the external reference.

**Differences** compares sRGB bytes using the largest absolute difference across red, green and blue at each pixel. Values above the selected threshold appear in yellow through red. The count and percentage include only those pixels. Δmax covers the entire image. Use **1:1** to examine individual pixels and **Save map** to download the full-resolution PNG at the selected threshold.

The renderer draws extracted words, colors, raster images, strokes and filled paths. The counter reports how many positioned words have complete outlines from embedded or user-supplied fonts. To supply substitutes, open or drop one unencrypted PDF together with up to 32 local TTF or TTC files (64 MiB total). The Lab uses the filenames without the extension as face names. Opening another document clears this selection. Multicolor Type 3 glyphs retain the paint order of their fills. The reader uses local Adobe CMaps to resolve CJK text and embedded glyphs. The renderer uses Roboto for missing outlines or corrected text. CJK text may still lack visible glyphs when the source PDF omits the font program. The preview preserves image rotation, reflection, shear and clipping, including curved outlines. It interpolates pixels when requested by the PDF. An image that extends off the page retains its original scale. The image download in **Export** retains the entire resource, including areas hidden by clipping.

Choose **Overlay** to align the two views. Drag across the page or use the slider's arrow keys. Home reveals the current PNG and End reveals the selected reference. **Save PNG** downloads the C# page. By default the longest side is limited to 1,800 pixels and each point to three pixels. Enable **High resolution** to increase these limits to 3,000 pixels and six pixels per point. Large transparency layers can exhaust the temporary buffer budget. A vector-only PDF can show zero blocks and zero chunks while its drawings remain available for reconstruction and PNG export.

The renderer samples stitched gradients, clipped repeating patterns, triangle lattices and curved meshes. It draws dashed lines, one-bit stencils, selected fax and JBIG2 images and supported JPEG 2000 streams. JP2 and J2C remain available in their original format. A decoded preview also enables PNG export. See the [limits of each decoder](../../src/Dnet.Docling/README.md). The renderer follows source paint order, applies path clipping to text, vectors and pictures, and handles separate fill and stroke opacity, 8-bit grayscale image masks and 16 [RGB blend modes](https://www.w3.org/TR/compositing-1/#blending). It handles isolated, non-isolated and knockout groups, plus alpha and luminosity soft masks with sampled, exponential, stitching and selected arithmetic transfer functions. Temporary groups and mask samples share a 64 MiB budget. The word counter excludes mask text. The renderer can use embedded letters as clipping paths. Invisible text remains available for extraction.

Page strokes respect butt, round and projecting square caps, miter limits, round and bevel joins, dotted dashes and the pen transform. Each stroke is composited once, including at overlaps. The renderer filters shrinking images and handles raw color keys, separate one-bit masks and supported gray and RGB matte colors. Fallback text keeps the orientation of a rotated, mirrored or sheared horizontal word and clips at the page boundary.

The reader converts supported ICC gray, RGB matrix and CMYK printer profiles to sRGB. It follows changes to the CMYK rendering intent, including per-image overrides, and recognizes embedded gray, RGB and CMYK output profiles in PDF/X and PDF/A. Substitute fonts, vertical writing, masks in unsupported color spaces, Type 3 and pattern strokes, antialiasing and print colors can still differ from the original. Use **Open original** to see the source layout.

For an embedded TrueType or CFF2 font with adjustable axes, **Compare** shows the font name, OpenType tags and current values. Move a slider and choose **Apply to PNG** to redraw using that instance. **Reset axes** restores the font defaults. This affects the preview and **Save PNG** only. The worker keeps the PDF bytes in memory for these adjustments and recomputes outlines when you apply changes. The extracted text, reading order, edits and chunks stay intact.

### Correct the extraction

In **Blocks**, choose **Edit** to inspect a block's type, source, structure and available styles. Positioned blocks show the page location and X, Y, width and height in points from the top left of the unrotated page. The inspector identifies blocks without coordinates. Tables show row and column counts. Focus a cell in an editable grid to see its one-based address and, for merged cells, the anchor and span. Correct text, change a paragraph into a heading, edit a table of up to 2,000 cells or move a block up or down. **Apply changes** updates the extraction and the exports. **Undo** restores the last revision. Changes live in the worker until you open another file or reload the page. Download extended JSON to save a corrected copy. The source file stays unchanged.

### Preview limits

The time shown covers conversion and Markdown generation, excluding file reads, WebAssembly startup, chunking and rendering. Each block results page and the chunk preview hold up to 300 entries or 120,000 characters. The Markdown preview holds up to 3,000 lines or 120,000 characters. Partial structured views disable copying and downloading the preview as JSON. Full document exports remain available through **Export**. Scans require OCR, which is outside the scope of this sample.

## Compare with Rust

Select **Compare with Rust** to run the same file through [docling.rs-wasm 2.100.1](../../tools/e2e/docling/reference/THIRD-PARTY-NOTICES.md) in a second worker. The standalone lab ships the pinned reference locally. Opening the comparison loads its 17,575,232-byte Wasm module on demand. Closing the dialog stops the reference worker. Dnet.Docling and its NuGet package remain independent of Rust.

The dialog distinguishes identical Markdown from matches after converting CRLF and CR to LF and removing one final newline. Other whitespace and formatting differences count. Use the arrows to navigate all different line numbers or download the changed pairs as JSON. Lines are compared by position, so an inserted line can cause multiple differences. The two Markdown downloads retain the original outputs.

## Benchmarks and batches

Both batch modes show the active file, processed count, percentage, elapsed wall time and success and failure counts. **Stop** terminates the worker immediately and leaves the counts visible. A new run starts at zero. ZIP conversion also displays the elapsed time and managed heap for the last completed file, including the work of adding its Markdown to the archive.

For bulk Markdown downloads, open **Benchmarks & batches**, choose **Convert to ZIP** and select the files. A separate worker processes files in sequence and reports progress. It writes Markdown directly into each ZIP entry and sends compressed data to the browser in blocks up to 64 KiB. Only a completed archive is offered for download. The browser still holds the resulting Blob. Closing the dialog cancels the job. The archive accepts up to 250 files, 64 MiB per input and 64 MiB of Markdown in total. Dropping multiple files directly on the lab starts a benchmark.

**Benchmarks & batches** runs the current file, a local selection or seven built-in parity examples. Each document gets one warm-up followed by 1, 5, 10 or 20 conversions. The worker alternates engine order. Timings include conversion and Markdown generation, excluding file reads, startup, chunking and rendering. Values below the browser timer resolution can appear as zero. A single run is unsuitable for speed rankings.

The table reports median and 95th percentile in milliseconds, equality after newline normalization and the largest sampled C# managed heap size immediately after a conversion. This sample excludes browser and Rust allocations. The CSV includes raw timing series and file sizes. The tab keeps its last 500 rows in memory. Closing the dialog stops the active batch. See [measurements and limitations](../../docs/docling/acceptance.md).

### Reproducible cases

| Input | Result with the pinned reference |
| --- | --- |
| Built-in Teide sample | The first difference is on line 5. C# keeps the image link. Rust emits a placeholder followed by its caption. |
| Two-column DOCX and its Markdown export | The data and column alignment match after line-ending normalization. |
| Chromium PDF containing a full sentence | The text matches after line-ending normalization, including the expanded ligature in “fifty”. |
| Chromium PDF containing only “Digital PDF” | C# extracts the text. The reference reports no text layer. The lab keeps the C# result available. |

These checks cover the model-free Rust converter. They do not establish parity with the Python pipeline, OCR or machine-learning models.

## Browser tests

With Playwright browsers installed, run `samples/DnetDocLab/test.sh`. The tests publish the app and exercise uploads, panel layouts, report privacy, Markdown and chunk pagination, chunk settings, JSON exchange with Rust, editing, undo, benchmarks, theme changes, ZIP and JSONL downloads and error recovery under a strict Content Security Policy in Chromium and WebKit. Both browsers verify page colors, navigation, zoom, word selection and the C# reconstruction including a rotated page. The Showcase Docker image serves the lab at `/netwasm/dnet-doc-lab/` with the default base path.

The last step checks managed memory and output identity for large text, repeated page visits and ZIP batches. See the [performance ledger](../../docs/docling/performance.md) for workload definitions, measurements and regression limits.

### Serving compressed WebAssembly

The publish step runs `pack-cmaps.mjs` and keeps both the original WASM and a Brotli quality 9 copy with the suffix `.wasm.br`. Configure the server to serve that copy for clients accepting Brotli with `Content-Encoding: br`, `Content-Type: application/wasm` and `Vary: Accept-Encoding`. Keep the original URL and serve plain WASM to other clients.
