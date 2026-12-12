# Dnet.Docling model-free acceptance matrix

The reference is [docling.rs-wasm 2.100.1](../../tools/e2e/docling/reference/THIRD-PARTY-NOTICES.md). Conversion also runs without loading it. This matrix covers local extraction, conversion and retrieval. The project makes no claim of general equivalence to the Python pipeline. OCR, embedding models and model downloads are outside this scope.

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 1. Model and export | `DoclingExportTests` checks heading parents, escaped HTML, delimited cells, JSON round trips and cyclic references. `DoclingLabTests` passes the exported JSON table to Rust and verifies its Markdown. | Supported DoclingDocument fields only. Extended JSON preserves Dnet-specific fields. |
| 2. Readers | `DoclingFormatTests` checks BOMs, quoted CSV, TSV, HTML, sparse sheets, shared strings, cached values and slide ordering. The AOT smoke test reads TXT, HTML, XLSX and PPTX. | Structural conversion. No formula evaluator, CSS or presentation renderer. |
| 3. Word and Markdown | `DoclingFormatTests` covers inherited styles, numbering, explicit page breaks, merged and nested cells, links, notes, images, quotes and pipe tables. `DoclingTests` covers code and overlap. | Nested Word tables follow the parent. Markdown dialect support is partial. |
| 4. Digital PDF | `DoclingTests` covers simple and Identity-H font widths, kerning, text spacing, rotation, cropping, reading order, columns, titles, margins, table rows, forms, bookmarks, simple incremental updates and broken revision rejection. `DoclingLabTests` checks word highlighting, page jumps and selection beyond the first 300 blocks. | Vertical bounds and missing font metrics are estimated. Encrypted files and complex xref chains are unsupported. |
| 5. Retrieval | `DoclingRetrievalTests` checks stable identifiers, source ranges, sentence boundaries, code, repeated headers, UTF-8 counts and ordered BPE merges. | Model-specific vocabulary and pre-tokenization are caller responsibilities. |
| 6. Images | Tests inspect DOCX picture bytes, decode generated PDF grayscale pixels, round-trip extended JSON and download a Photon PNG from a local image in both browsers. | Selected encoded raster formats and PDF image streams. No remote downloads. |
| 7. Additional inputs | `DoclingFormatTests` covers EPUB spine order, ODT, ODS, ODP, RTF, LaTeX, AsciiDoc, multipart EML and MSG mini-streams, including rejection of cycles. | Common text constructs. No macro execution or email attachment traversal. |
| 8. Lab and validation | `DoclingLabTests` exercises local uploads, exports, differences, seven parity examples, batch history CSV, PDF viewer, error recovery and strict CSP. The Showcase image has a dedicated route with deployment checks. | Line comparison is positional. The browser heap sample measures managed allocations still present after conversion. |
| 9. Performance | `tools/e2e/docling-perf` measures medians and checks repeated output digests. The lab uses size optimization, bounded previews and worker cancellation. | Local measurements vary by device and load. |

## Advanced conversion and browser tools

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 10. PDF compatibility | `DoclingTests` checks mixed character widths, overly broad code spaces, inline raster data, CMYK color conversion and incremental cross-reference streams. | Direct generation-zero updates only. Encrypted files, some filters and compressed-object revisions remain unsupported. |
| 11. Styles and geometry | Extended JSON round trips preserve word boxes, font names, sizes, colors, simple paths and page rotation. | Vertical metrics and CMYK colors are approximate. Complex drawing and font programs are outside the extracted model. |
| 12. Tables and columns | Grid tests check headers, empty cells, multiline content and word styles. Reading order can split up to four column regions. | Grid detection requires consistent borders. Irregular spans and complex columns can still be misread. |
| 13. PDF navigation | Chromium and WebKit exercise thumbnail and continuous views, navigation, text selection and search highlights. | PDF.js renders original bytes. The text layer uses up to 12,000 positioned entries per page. |
| 14. Editing | Browser and unit tests cover text correction, heading levels, table cells, block movement, parent recalculation and undo. | Edits affect extracted data. The lab retains one undo step and edits tables up to 2,000 cells. |
| 15. Office | `DoclingFormatTests` covers multilevel Word counters, Excel dates and numbers, and picture information in presentations. | Selected number formats and cached spreadsheet values only. No Office layout engine. |
| 16. Retrieval export | Ranked BPE merges support binary tokens. JSON Lines records include stable IDs, units, heading paths, block ranges and available coordinates. Tests read back exported records. | Supply a local vocabulary. Model-specific pre-tokenization, special tokens and embeddings are outside scope. |
| 17. Batches and streaming | Tests check paragraph streaming across CRLF boundaries, cancellation, input limits and ZIP downloads. The browser converts files sequentially. | Only plain text streams by paragraph. Other inputs buffer one document at a time. ZIP output stays in memory. |
| 18. C# reconstruction | The lab rasterizes font contours and PDF paths and uses Photon for raster images, text fallback and PNG encoding. Browser tests check pixels, rotation and PNG output. | Roboto substitutes for unavailable glyphs. The preview has a maximum side of 1,800 pixels. |
| 19. Interchange and regression checks | `DoclingExportTests` round-trips multiple source pages and character spans for a single block. Release checks cover AOT, browser behavior, API docs, forbidden APIs, third-party files and repeated conversion digests. | A tested subset of DoclingDocument. Wider corpus testing and production memory profiling remain open. |

## PDF fidelity

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 20. TrueType | Tests cover simple and composite contours, glyph positioning, kerning, ligatures and invalid fonts. | Hinting is skipped. Outlines stay in memory and are omitted from extended JSON. |
| 21. Vector paths | Curves, winding rules and nested paths survive extended JSON. The lab compares original and reconstructed pages with a keyboard-accessible overlay. | Curve flattening and antialiasing can affect edge pixels. |
| 22. Transparency | Pixel checks cover separate figure opacity, a grayscale image mask, clipping and RGB blending. | Image masks require 8-bit grayscale samples. |
| 23. CFF1 | Tests exercise Type1C, CID font selection, local and global subroutines, curves, recursion limits and font fallback. | Some Type 2 operators remain unsupported. |
| 24. Layer composition | Words, images, fills and strokes share a paint order. Form bounding boxes, nested groups, isolated and non-isolated backdrops and group opacity have regression tests. | Text clipping is covered in phase 32. |
| 25. CFF2 | An embedded OpenType font exercises the default instance, variation regions, blend operands, charstring boundaries and malformed indexes. Both browsers check the glyph interior and exterior. | Hinting is skipped. |
| 26. Knockout groups | Pixel tests cover opaque, transparent and half-opaque objects over earlier shapes inside a knockout group. Group flags survive extended JSON. | Geometric coverage follows the renderer’s path and glyph sampling. |
| 27. Soft masks | Tests cover alpha, luminosity, the backdrop outside the mask bounds, position at definition time, reset, private words and pictures, and extended JSON. | Temporary group and mask buffers share a 64 MiB budget. |
| 28. Color profiles | RGB matrix and gray ICC samples exercise text, strokes, fills, inline images, PNG predictors, sampled and parametric curves and damaged profile fallback. Chromium and WebKit check both vector and image output. | XYZ connection space, 8-bit samples. JPEG data passes through. Embedded CMYK output profiles are covered in phase 34. |
| 29. Transfer functions | Sampled, exponential, stitching and arithmetic masks are evaluated into 256 levels and round-trip in extended JSON. A browser check distinguishes half opacity from its square. | Linear sample interpolation. Bounded calculator arithmetic. Unsupported or cyclic functions use identity. |
| 30. CMYK printer profiles | ICC A2B0 transforms support lut8Type, lut16Type and lutAToBType. Unit tests cover four inks, damaged profiles, DefaultCMYK and image samples. Browser checks compare vector and raster colors. | Lab or XYZ connection space. Multilinear grid interpolation and device fallback. |
| 31. CFF2 axes | Tests cover defaults, clamping, font selection, avar mapping and unchanged word boxes. The browser test changes a width axis with the keyboard, checks a pixel and resets it. | Applies to CFF2 outlines. No TrueType gvar, avar version 2 or changes to advances. |
| 32. Text rendering | Tests cover stroke and fill opacity, invisible text, clipping across multiple text operations, restored state and extended JSON. Chromium and WebKit check letter interiors, outlines and clipped pixels. | The clip uses available glyph outlines. Strokes approximate joins and caps with rounded ends. |
| 33. Image geometry | Tests preserve image matrices and interpolation in extended JSON. Both browsers check rotation, reflection, shear, interpolation and off-page cropping. | The renderer samples at pixel centers with optional bilinear interpolation. Downsampling can alias fine detail. |
| 34. Color selection | Tests cover device defaults, embedded PDF/X and PDF/A print profiles, relative, absolute, perceptual and saturation intents, graphics state restoration, shared images, overrides, mask opacity and damaged tables. Both browsers check intent-dependent pixels. | Embedded CMYK printer profiles only for output intents. Absolute color uses the available media white point. JPEG data passes through. |

## Validation on 12 December 2026

### Text rendering, image placement and color selection

The isolated Release build with the committed Photon library passed 527 unit tests, including 75 Docling cases. The Chromium and WebKit lab tests, AOT converter smoke test, 103-file API check, forbidden API check and third-party check passed. The lab module measured 3,424,060 bytes and 747,429 bytes with Brotli.

On the local one-page résumé both engines used embedded outlines for 348 of 348 words. All 72 comparable lines matched the horizontal edges from PDF.js to three decimal places in points. At 420 × 590 pixels, the mean absolute red-channel difference against each browser's original preview was 4.22 in WebKit and 5.65 in Chromium on a 0–255 scale. This is a single-document check. Rasterization and print color differences remain visible. The private document stays outside the repository.

The three performance fixtures retained the phase 31 output digests, chunk counts and median allocations. Keeping image matrices with optional picture placements reduced allocations for the 50,000-word Markdown fixture from 7,375,168 bytes during development to 7,095,120 bytes in the final run.

### Transfer functions, printer profiles and variable fonts

The isolated Release run passed 522 unit tests including 70 Docling cases, both lab browser cases, the converter smoke test, the 103-file API check and the forbidden API and third-party checks. The module measured 3,381,966 bytes and 738,551 bytes with Brotli. All three conversion digests and chunk counts matched phase 28.

An independent local check compared eight CMYK samples against ColorSync using the system Generic CMYK profile. The largest channel difference was 7 on a scale of 0 to 255. A PDF embedding [Source Serif 4 Variable](https://github.com/adobe-fonts/source-serif/blob/release/VAR/SourceSerif4Variable-Roman.otf) produced outlines for 73 of 73 characters. Chromium and WebKit exposed weight and optical size controls at a viewport width of 390 pixels. The font and printer profile are excluded from the repository.

### CFF2, knockout groups, soft masks and ICC

The isolated Release build passed 519 unit tests including 67 Docling cases, both Chromium and WebKit lab runs, the AOT smoke test, the 103-file API check and the forbidden API and third-party checks. The module measured 3,321,649 bytes and 725,293 bytes with Brotli. All three conversion digests and chunk counts matched phase 24.

The browser tests check the reconstructed pixels of a vector-only PDF with zero blocks. Unit tests check empty chunks and Markdown and preserve the paths through extended JSON. A separate local check embedded five system profiles in synthetic vector PDFs, covering sRGB, Display P3, Adobe RGB and two gray profiles. No system profiles or private documents are distributed.

### Transparency, CFF and paint order

The isolated Release build passed 511 unit tests including 59 Docling tests, both Chromium and WebKit lab cases, the converter smoke test, the 103-file API check and the forbidden API and third-party checks. The module measured 3,257,238 bytes and 710,170 bytes with Brotli. All three performance fixtures retained the earlier output digests.

The browser fixture compares 15 RGB blend swatches to PDF.js within four intensity levels per channel. For SoftLight, both browsers check the C# pixel against the [W3C formula](https://www.w3.org/TR/compositing-1/#blendingsoftlight) for backdrop RGB (51, 153, 204) and source RGB (204, 102, 51). The expected result is (89, 141, 180). The WebKit canvas reference differed by up to 14 levels during validation. Pixel tests also check the overlap of two opaque shapes inside a half-opacity group and distinguish Multiply over an isolated backdrop from Multiply over blue.

A separate local PDF with an OpenType STIXGeneral font yielded 73 of 73 glyphs including accented Latin characters. Chromium and WebKit rendered the four text runs with embedded outlines. The test did not add a font or private PDF to the repository.

### Embedded fonts and vector paths

The Release build with the committed Photon library passed 507 unit tests including 55 Docling tests, both lab browser cases, the converter smoke test, API generation checks and the forbidden API and third-party checks. The module measured 3,169,173 bytes and 690,469 bytes with Brotli. The conversion harness returned the same three output digests as the previous run.

The synthetic PDFs exercise TrueType ligatures, transformed contours, compound glyphs, broken and cyclic fonts, nested clipping and compound fills. Chromium and WebKit check pixels inside a letter and its counter, a clipped image and a frame with a hole. All 348 words of the local résumé used embedded glyphs in both browsers. Glyph coverage measures the availability of outlines and does not guarantee identical antialiasing or color handling.

### Phases 10–19 baseline

The advanced changes passed 504 unit tests including 52 Docling tests, both Docling Lab browser cases and the AOT smoke test in an isolated checkout with the committed Photon library. All 103 generated API files were current. The forbidden API and third-party checks passed.

On a local one-page résumé, Chromium and WebKit exposed 348 selectable words, seven headings and one image. The horizontal edges of all 72 comparable text lines agreed with PDF.js within one point. This check covers text positions on one document. It does not measure glyph shape or pixel fidelity. The private document is excluded from the test suite.

### Navigation and outline baseline

The PDF metrics, navigation and outline updates passed 494 unit tests, both Docling Lab browser cases and the AOT converter smoke test in an isolated checkout. The generated API check passed for 103 files.

The outline tests cover physical page order, nested bookmarks, named and direct destinations, cropped coordinates, cyclic references and extended JSON round trips. Chromium and WebKit navigate from the extracted view to a named position on the original PDF, then back to the cover in the expanded viewer. A Markdown heading after the 300th block remains reachable.

### Initial nine phases

A clean export of the selected changes, excluding the separate Photon edits, passed 484 unit tests including 32 Docling cases. The converter smoke test exercised both Chromium and WebKit. Two lab cases ran under a strict policy, one per browser. The generated API reference check passed for 103 files. The Docker smoke check verified the lab route, worker policy, JavaScript and WebAssembly types, and Brotli response.

The seven built-in TXT, Markdown, CSV, HTML, AsciiDoc and EML cases matched the pinned Rust converter after line-ending normalization. They are small regression fixtures. Known differences remain on the Teide image reference and the short Chromium PDF described in the [lab guide](../../samples/Dnet.NetWasm.DoclingLab/README.md).

## Reproducing the measurements

Run these commands from the repository root with the pinned SDK and Playwright installed.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release
tools/e2e/docling/run.sh
samples/Dnet.NetWasm.DoclingLab/test.sh
dotnet run --project tools/e2e/docling-perf -c Release
npm run check:forbidden-apis
npm run check:third-party
```

The .NET 10 console harness creates synthetic inputs once. Each sample measures conversion, Markdown serialization and hybrid chunking, excluding hashing. Three warm-up passes precede nine measurements. Allocations use the current managed thread. The SHA-256 digests include Markdown, chunk IDs, ranges, counts and text. They stayed identical before and after the optimizations.

| Workload | Input bytes | Chunks | Median ms before → after | Median allocated bytes before → after |
| --- | ---: | ---: | ---: | ---: |
| 2,000 CSV rows | 40,911 | 32 | 6.705 → 1.452 | 7,290,896 → 1,685,072 |
| 50,000 Markdown words | 255,009 | 209 | 2.653 → 2.312 | 7,758,232 → 6,815,112 |
| UTF-8 byte budget | 19,009 | 84 | 0.407 → 0.200 | 1,863,384 → 565,200 |

The baseline already included hybrid chunking. Optimizations reuse window offsets, accumulate row budgets, write table padding directly and count UTF-8 spans without allocating every prefix. These timings describe one machine. Browser measurements are available separately in **Benchmarks & batches**.

The run after phases 10–19 measured 1.500 ms and 1,685,088 allocated bytes for CSV, 3.117 ms and 6,855,072 bytes for Markdown and 0.193 ms and 569,216 bytes for the UTF-8 byte budget. The three chunk counts remained 32, 209 and 84 respectively.

The Release Docling Lab AOT module grew from 2,338,876 to 3,091,242 bytes and from 519,078 to 676,069 bytes with Brotli at the smallest-size setting. These figures exclude the JavaScript runtime and optional PDF.js and Rust modules. The latter load only when the corresponding feature is requested.
