# Dnet.Docling model-free acceptance matrix

See the [stability and security ledger](security.md) for package validation, export limits, cancellation and recovery checks.

See the [WASM performance ledger](performance.md) for completed optimizations, their regression tests and the rules for reopening a metric.

The [DnetDocLab guide](../../samples/DnetDocLab/README.md#working-with-long-documents) records the viewer changes after `172021d`. Chromium and WebKit cover panel visibility, report privacy, 3,003 Markdown lines, a Unicode page boundary, 605 chunks and complete JSON downloads from a partial preview.

The [Lab page comparison](../../samples/DnetDocLab/README.md#compare-pages-and-measure-differences) after `44e1ddc` adds a local PNG reference and downloadable difference map. The browser checks cover one pixel at the exact threshold, rotated pages at both resolutions, text and form edits, block coordinates, merged table anchors, phase measurements and ZIP cancellation at 50% followed by a fresh run. The internal C# baseline measures changes to the extraction. Independent visual checks require a reference image from another renderer.

The [Doc button](../../samples/DnetDocLab/README.md) opens a bilingual guide with 46 entries across eight sections. DnetDocLabTests checks each section, compares the displayed C# signatures with both generated references and opens chunk settings without replacing the document in Chromium and WebKit.

For the latest Office, XFA and PDF archive coverage, see the [1.1 candidate](#dnetdocling-11-candidate). Historical results describe the code at the time of each run.

The reference is [docling.rs-wasm 2.100.1](../../tools/e2e/docling/reference/THIRD-PARTY-NOTICES.md). Conversion also runs without loading it. This matrix covers local extraction, conversion and retrieval. The project makes no claim of general equivalence to the Python pipeline. OCR, embedding models and model downloads are outside this scope.

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 1. Model and export | `DoclingExportTests` checks heading parents, escaped HTML, delimited cells, JSON round trips and cyclic references. `DnetDocLabTests` passes the exported JSON table to Rust and verifies its Markdown. | Supported DoclingDocument fields only. Extended JSON preserves Dnet-specific fields. |
| 2. Readers | `DoclingFormatTests` checks BOMs, quoted CSV, TSV, HTML, sparse sheets, shared strings, cached values and slide ordering. The AOT smoke test reads TXT, HTML, XLSX and PPTX. | Phases 57–59 add selected Office layout and arithmetic. CSS remains unsupported. |
| 3. Word and Markdown | `DoclingFormatTests` covers inherited styles, numbering, explicit page breaks, merged and nested cells, links, notes, images, quotes and pipe tables. `DoclingTests` covers code and overlap. | Nested Word tables follow the parent. Markdown dialect support is partial. |
| 4. Digital PDF | `DoclingTests` covers simple and Identity-H font widths, kerning, text spacing, rotation, cropping, reading order, columns, titles, margins, table rows, forms, bookmarks, simple incremental updates and broken revision rejection. `DnetDocLabTests` checks word highlighting, page jumps and selection beyond the first 300 blocks. | Vertical bounds and missing font metrics are estimated. Phase 49 adds password support. Some cross-reference chains remain unsupported. |
| 5. Retrieval | `DoclingRetrievalTests` checks stable identifiers, source ranges, sentence boundaries, code, repeated headers, UTF-8 counts and ordered BPE merges. | Supply model-specific ranks. Phase 61 adds cl100k_base pre-tokenization. |
| 6. Images | Tests inspect DOCX picture bytes, decode generated PDF grayscale pixels, round-trip extended JSON and download a Dnet.Image PNG from a local image in both browsers. | Selected encoded raster formats and PDF image streams. No remote downloads. |
| 7. Additional inputs | `DoclingFormatTests` covers EPUB spine order, ODT, ODS, ODP, RTF, LaTeX, AsciiDoc, multipart EML and MSG mini-streams, including rejection of cycles. | Common text constructs. No macro execution or email attachment traversal. |
| 8. Lab and validation | `DnetDocLabTests` exercises local uploads, exports, differences, seven parity examples, batch history CSV, PDF viewer, error recovery and strict CSP. The Showcase image has a dedicated route with deployment checks. | Line comparison is positional. The browser heap sample measures managed allocations still present after conversion. |
| 9. Performance | `tools/e2e/docling-perf` measures medians and checks repeated output digests. The lab uses size optimization, bounded previews and worker cancellation. | Local measurements vary by device and load. |

## Advanced conversion and browser tools

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 10. PDF compatibility | `DoclingTests` checks mixed character widths, overly broad code spaces, inline raster data, CMYK color conversion and incremental cross-reference streams. | Phase 40 adds selected compressed-object revisions. Phase 49 adds password support. Some filters remain unsupported. |
| 11. Styles and geometry | Extended JSON round trips preserve word boxes, font names, sizes, colors, simple paths and page rotation. | Vertical metrics and CMYK colors are approximate. Complex drawing and font programs are outside the extracted model. |
| 12. Tables and columns | Grid tests check headers, empty cells, multiline content and word styles. Phase 38 extends the original four-region reading order. | Grid detection requires a closed frame. Irregular spans and complex columns can still be misread. |
| 13. PDF navigation | Chromium and WebKit exercise thumbnail and continuous views, navigation, text selection and search highlights. | The worker draws pages from the initial C# layout. The text layer uses up to 12,000 positioned entries per page. |
| 14. Editing | Browser and unit tests cover text correction, heading levels, table cells, block movement, parent recalculation and undo. | Edits affect extracted data. The lab retains one undo step and edits tables up to 2,000 cells. |
| 15. Office | `DoclingFormatTests` covers multilevel Word counters, Excel dates and numbers, and picture information in presentations. | Selected number formats and cached spreadsheet values only. No Office layout engine. |
| 16. Retrieval export | Ranked BPE merges support binary tokens. JSON Lines records include stable IDs, units, heading paths, block ranges and available coordinates. Tests read back exported records. | Supply a local vocabulary. Model-specific pre-tokenization, special tokens and embeddings are outside scope. |
| 17. Batches and streaming | Tests check paragraph streaming across CRLF boundaries, cancellation, input limits and ZIP downloads. The browser converts files sequentially. | Phase 46 adds CSV and TSV row streaming. Full conversions buffer one document at a time. ZIP output stays in memory. |
| 18. C# reconstruction | The lab rasterizes font contours and PDF paths and uses Dnet.Image for raster images, text fallback and PNG encoding. Browser tests check pixels, rotation and PNG output. | Roboto substitutes for unavailable glyphs. The default preview has a maximum side of 1,800 pixels. See phase 41 for high resolution. |
| 19. Interchange and regression checks | `DoclingExportTests` round-trips multiple source pages and character spans for a single block. Release checks cover AOT, browser behavior, API docs, forbidden APIs, third-party files and repeated conversion digests. | A tested subset of DoclingDocument. Wider corpus testing and production memory profiling remain open. |

## PDF fidelity

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 20. TrueType | Tests cover simple and composite contours, glyph positioning, kerning, ligatures and invalid fonts. | Hinting is skipped. Outlines stay in memory and are omitted from extended JSON. |
| 21. Vector paths | Curves, winding rules and nested paths survive extended JSON. The lab compares the initial layout and the edited PNG with a keyboard-accessible overlay. | Curve flattening and antialiasing can affect edge pixels. |
| 22. Transparency | Pixel checks cover separate figure opacity, a grayscale image mask, clipping and RGB blending. | Image masks require 8-bit grayscale samples. |
| 23. CFF1 | Tests exercise Type1C, CID font selection, local and global subroutines, curves, recursion limits and font fallback. | Some Type 2 operators remain unsupported. |
| 24. Layer composition | Words, images, fills and strokes share a paint order. Form bounding boxes, nested groups, isolated and non-isolated backdrops and group opacity have regression tests. | Text clipping is covered in phase 32. |
| 25. CFF2 | An embedded OpenType font exercises the default instance, variation regions, blend operands, charstring boundaries and malformed indexes. Both browsers check the glyph interior and exterior. | Hinting is skipped. |
| 26. Knockout groups | Pixel tests cover opaque, transparent and half-opaque objects over earlier shapes inside a knockout group. Group flags survive extended JSON. | Geometric coverage follows the renderer’s path and glyph sampling. |
| 27. Soft masks | Tests cover alpha, luminosity, the backdrop outside the mask bounds, position at definition time, reset, private words and pictures, and extended JSON. | Temporary group and mask buffers share a 64 MiB budget. |
| 28. Color profiles | RGB matrix and gray ICC samples exercise text, strokes, fills, inline images, PNG predictors, sampled and parametric curves and damaged profile fallback. Chromium and WebKit check both vector and image output. | XYZ connection space, 8-bit samples. JPEG data passes through. Embedded CMYK output profiles are covered in phase 34. |
| 29. Transfer functions | Sampled, exponential, stitching and arithmetic masks are evaluated into 256 levels and round-trip in extended JSON. A browser check distinguishes half opacity from its square. | Linear sample interpolation. Bounded calculator arithmetic. Unsupported or cyclic functions use identity. |
| 30. CMYK printer profiles | ICC A2B0 transforms support lut8Type, lut16Type and lutAToBType. Unit tests cover four inks, damaged profiles, DefaultCMYK and image samples. Browser checks compare vector and raster colors. | Lab or XYZ connection space. Multilinear grid interpolation and device fallback. |
| 31. CFF2 axes | Tests cover defaults, clamping, font selection, avar mapping and unchanged word boxes. The browser test changes a width axis with the keyboard, checks a pixel and resets it. | Phase 36 adds TrueType gvar. No avar version 2 or changes to advances. |
| 32. Text rendering | Tests cover stroke and fill opacity, invisible text, clipping across multiple text operations, restored state and extended JSON. Chromium and WebKit check letter interiors, outlines and clipped pixels. | The clip uses available glyph outlines. Strokes approximate joins and caps with rounded ends. |
| 33. Image geometry | Tests preserve image matrices and interpolation in extended JSON. Both browsers check rotation, reflection, shear, interpolation and off-page cropping. | The renderer samples at pixel centers with optional bilinear interpolation. Downsampling can alias fine detail. |
| 34. Color selection | Tests cover device defaults, embedded PDF/X and PDF/A print profiles, relative, absolute, perceptual and saturation intents, graphics state restoration, shared images, overrides, mask opacity and damaged tables. Both browsers check intent-dependent pixels. | Embedded CMYK printer profiles only for output intents. Absolute color uses the available media white point. JPEG data passes through. |

## Document fidelity, retrieval and release checks

The entries below describe the tested cases for phases 35–48. The last column tracks the remaining work for each area.

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 35. PDF paint | Axial and radial gradients, shading patterns, transform inversion, dash phase across corners and JSON round trips. Lab tests sample gradients, strokes and gaps. | Phase 52 adds selected stitched functions, tiles and meshes. Joins and caps remain approximate. |
| 36. Fonts | Monochrome Type 3 glyphs, encoding differences, Identity-V metrics and TrueType gvar. Tests cover shared and embedded peaks, packed points, interpolation, composite offsets and damaged data. | No arbitrary Type 3 programs, full CJK maps, TrueType hints or point-attached components. |
| 37. Raster images | Packed samples, ink-dependent stencils, CCITT Group 3 and 4 and a full-size JBIG2 MMR region. Tests read decoded PNG rows and both browsers sample CCITT and stencil pixels. JP2 and J2C streams round-trip as original bytes. | Phases 50 and 51 add selected pixel decoders. OCR remains outside scope. |
| 38. Layout | Up to eight reading regions, sparse rows with missing values and rectangular row and column spans inferred from interrupted grid rules. Tests preserve merges when editing an unrelated cell. | Borderless detection needs repeated aligned columns. Broken frames, irregular spans and ambiguous reading orders can fall back to prose. |
| 39. Semantics | Direct heading tags, inline ActualText and hierarchical AcroForm values. Tests distinguish logical text from painted words and skip password fields. | Phase 71 adds the source hierarchy. No interactive form execution or redaction guarantees. |
| 40. Revisions | Tests resolve designated entries in new object streams referenced by an incremental cross-reference stream and reject mismatched ordinals. | Phase 49 handles selected protected updates. Hybrid cross-reference chains and nonzero generation updates remain unsupported. |
| 41. Reconstruction | High resolution doubles the pixel density up to a 3,000-pixel maximum side. Chromium and WebKit check the 2,400-pixel output on a 400-point page. | Temporary layers retain the 64 MiB limit. Page reconstruction remains approximate. |
| 42. Word layout | Tests cover section page sizes, saved breaks, page-relative floating pictures and horizontal and vertical merged cells. | Phase 57 adds estimated layout. Nested tables follow the parent as separate blocks. |
| 43. Spreadsheets and slides | Tests check custom numeric formats, cached chart data as tables, and slide placeholders inheriting layout roles and master position. | Phases 58 and 59 add chart previews, arithmetic and theme colors. Slide animation remains unsupported. |
| 44. Text interchange | Markdown underscore emphasis, heading suffixes and short table delimiters. HTML row and column spans survive Docling JSON and HTML export. | Partial CommonMark, HTML and DoclingDocument coverage. Markdown and CSV have no general cell merge representation. |
| 45. Token budgets | Tests use a supplied token counter, reserve prompt capacity and reject invalid counts or conflicting settings. | The caller supplies any vocabulary, pre-tokenization and model-specific rules. |
| 46. Streaming | Tests cover quoted CSV and TSV rows spanning input buffers, cancellation and row limits. Seekable inputs can avoid the second full byte buffer. | Phase 62 adds PDF page iteration and direct ZIP conversion. |
| 47. Regression corpus | CI compares five Markdown outputs independently against the pinned Rust converter and C#. The corpus runner also checks extended JSON round trips, chunk budgets and IDs. | Round trips check consistency only. The five small reference files do not establish parity on arbitrary documents. |
| 48. Packaging | The local check compares extracted package contents and symbols from two builds and runs a separate .NET 10 consumer using only the local feed. CI and the tagged release workflow include Docling. | NuGet.org publishing depends on the release workflow and registry configuration. The local check never publishes. |

## Protected PDFs

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 49. Passwords and revisions | `DoclingPasswordTests` checks the [qpdf fixtures](../../tools/e2e/docling/fixtures/README.md), matching word geometry, protected updates, incorrect and empty passwords, owner and user access, tampering, stream cancellation and unchanged caller bytes. Chromium and WebKit exercise the local dialog, cancellation, retry, local C# preview, PNG export, view-only restrictions, export and batch handling. | Standard encryption only. No certificates, full Unicode password preparation or custom crypt filters. Protected input is opened individually and exports are unencrypted. |

## Image decoding, Office layout and larger inputs

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 50. [JPEG 2000](https://www.itu.int/rec/T-REC-T.800) | OpenJPEG 2.5.4 vectors exercise JP2, J2C, odd dimensions, multiple code blocks, color conversion, reversible 5/3 and irreversible 9/7 transforms. Both browser engines sample a reconstructed pixel and download the PNG. Original bytes survive archival. | Phase 66 extends tile, layer and sampling support. Unsupported streams retain only the original. |
| 51. [JBIG2](https://www.itu.int/rec/T-REC-T.88/en) | MMR and arithmetic generic regions, four adaptive templates, shared and local arithmetic symbol dictionaries. Tests compare bitmaps against MuPDF and combine test data from Annex H. | Phase 67 extends text and halftone support. Up to four segment references. |
| 52. Shading | Round trips preserve colors at sampled points inside and outside rectangular tiles, stitched functions and type 5 triangular lattices. | Phase 68 adds complex colored cells and curved meshes. |
| 53. Type and language | Tests check multiple Type 3 fills under transforms and a supplementary character in a UniJIS UTF16 font. | Phase 69 adds predefined and embedded CMaps, CID-specific advances and multicolor outlines. |
| 54. Sparse tables | Tests align amounts to the right, preserve missing numeric cells and leave trailing prose outside the table. | Uses alignment and repeated numeric evidence. Ambiguous layouts remain heuristic. |
| 55. Structure | Role aliases, nested structure elements, named properties and page-local MCIDs resolve headings, captions and logical text independently of visible words. | Phase 71 adds reading order, marked content in forms and extended JSON structure export. |
| 56. Revisions | Tests read PNG-predicted Flate cross-reference updates and verify that the latest content wins. | No certificate decryption, arbitrary generations or hybrid cross-reference chains. |
| 57. Word | Tests cover section margins, wrapping, saved breaks, inferred paragraph page breaks and stream position. The lab exports positioned DOCX pages to PNG. | Basic spacing and table geometry. Tall blocks, floating content, typography and complex sections may diverge from Word. |
| 58. Sheets | Tests check arithmetic precedence, absolute references, ranges, forward and cyclic references, cached values, number formatting and preserved unsupported expressions. | Numeric arithmetic and rectangular SUM on the same sheet. No general calculation engine or external references. |
| 59. Slides and charts | Tests preserve theme fills, paragraph positions, direct text color and chart flags in extended JSON. Browser tests check a chart preview and its data table. | Estimates text widths. Chart previews use grouped bars for selected cached series. No animation or exact slide layout. |
| 60. Interchange | Multiline Markdown formulas, HTML code indentation, attribute spacing, deleted text and Docling JSON original text have regression tests. | Partial dialect and schema coverage. |
| 61. Token counts | Tests cover digit groups, contractions, whitespace and Unicode. The browser loads local ranks, splits text and downloads JSONL. | [cl100k_base](https://github.com/openai/tiktoken/blob/main/tiktoken_ext/openai_public.py) ordinary text only. Caller supplies matching ranks. |
| 62. Incremental conversion | Tests stop before a damaged later page, cancel between pages and use a seekable ZIP stream without taking ownership. | PDF iteration retains the input and object index. Document-wide bookmarks and margin detection require full conversion. |
| 63. Memory | The performance program measures first-page allocations with a 4 MiB image on the next page and fails above 2 MiB. Ordinary indexing reads bytes in place. | Multi-revision PDFs may require a full string. The AOT module includes the extra decoders. |
| 64. Corpus | Eleven synthetic documents run through the pinned Rust converter and C#. Nine Markdown outputs match exactly after line-ending normalization. Separate snapshots check the code fence language and HTML ampersand differences. | Tests compare with docling.rs-wasm, without general Python parity claims. |
| 65. Packaging | The local check accepts an explicit stable candidate, compares two builds, verifies the version and consumes it in an independent .NET project. | The shared release version and NuGet.org publishing remain separate release steps. |

## Additional decoder coverage

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 66. JPEG 2000 | [OpenJPEG fixtures](../../tools/e2e/docling/fixtures/jpeg2000/README.md) check five progression orders, quality layers, 4:2:2 and 4:2:0, odd and one-pixel tile boundaries and partial code blocks. Tests check reordered tiles and reject duplicate tiles, missing tiles and invalid lengths. Chromium and WebKit sample all four tiles after AOT reconstruction. | One tile part per tile, default precincts and zero grid origins. No alpha or tile-local coding overrides. Bounds on blocks, packet visits and contributions apply alongside the sample limit. |
| 67. [JBIG2 text and halftones](https://www.itu.int/rec/T-REC-T.88/en) | Annex H tests cover mixed arithmetic and Huffman coding, raw and MMR symbol sheets, transposed strips and two encodings of the same four-plane halftone checked against Poppler. Damaged segments leave the PDF text readable. The AOT lab checks an eight-by-four glyph before and after refinement. Annex H segments 16–18 combine dictionary refinement, aggregation and resizing in text. Tests also cover page crops, intermediate regions and prediction with both templates. | Standard tables A–O. No custom Huffman tables or retained dictionary contexts. Up to 4 million halftone grid cells and 1,048,576 pixels per collective row, subject to the image work budget. |
| 68. [PDF patterns and meshes](https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/pdfreference1.3.pdf#page=242) | Path fills, holes, strokes, clipping, signed steps, free-form triangles and shared patch edges. Tests sample type 6 and 7 surfaces before and after JSON export. Chromium and WebKit check the curved boundary and three pattern repetitions in the AOT renderer. | 128 marks and 512 path operations per cell, 16 patches per mesh with 8 × 8 subdivisions. Limits apply to spatial indexing and the document’s total triangle count. No uncolored or overlapping cells, nested patterns or mesh functions. |
| 69. [CID mapping](https://github.com/adobe-type-tools/cmap-resources) and [Type 3](https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/pdfreference1.3.pdf#page=318) | Source codes resolve to CIDs for horizontal and vertical metrics and glyph lookup. Tests cover code lengths 1–4, inherited ranges, ligatures, supplementary characters, Japanese, Chinese and Korean text, explicit glyph IDs and damaged CMaps. Chromium and WebKit check Japanese text and a Type 3 glyph with inherited green, an even-odd red fill and a blue stroke. | 180 named encoding maps across five Adobe collections, plus Identity-H/V. Embedded CMaps support CID character and range entries, up to 128 code spaces and eight levels of stream inheritance. Type 3 supports up to 256 solid fills or stroke segments per glyph. No execution of nested forms or images, font substitution for missing CJK outlines, or arbitrary PostScript. |
| 70. Managed PDF viewer | The worker renders the main canvas, thumbnails and continuous pages from the initial model. Chromium and WebKit check rapid page changes, rotation, crops, highlighting, editing, unmodified original bytes, independent blend swatches and absence of viewer asset requests. | The original opens separately through the browser. View-only access and PDFs that cannot be converted have no inline page raster. |
| 71. Tagged PDF structure and reading order | Unit tests check nested headings, inline text, list labels, figures, alt text, page and form scopes, parent number trees, cycles, duplicate IDs, artifacts, mixed layout, chunks, edits, page iteration and extended JSON. The lab tests open a two-page tagged fixture in Chromium and WebKit. Chromium also prints a tagged page with absolutely positioned paragraphs whose visual order reverses the source order. | Logical ordering applies within physical pages. Unclaimed blocks keep geometric slots. Table cells use layout detection. Annotation object references are skipped. Structure and reverse-index traversal share 100,000 visits and a depth limit of 64. |

### Phases 72–82

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 72. Complex tables | Tagged TR, TH and TD content follows structure order. Cell spans and Word nesting survive extended JSON. `LogicalTables()` joins matching adjacent PDF pages and Word fragments. | Untagged pages are never joined by guessing. Incomplete tags use geometric fallback. |
| 73. Hybrid revisions and certificates | Tests cover classic indexes with XRefStm supplements, bad pointers, local AES-256 recipients, mismatched recipients and restricted extraction. A separate local CMS probe opened an RSA-enveloped seed. | Adobe.PubSec s5 with a shared AESV3 filter. The caller supplies CMS decryption. No certificate picker or signature validation. |
| 74. Word layout | Equal columns, column breaks, long paragraph flow, keep-lines, widow control and alignment. Header rows repeat across pages while vertical merges stay together. | Estimated font advances and row heights. A split paragraph uses plain words. Oversized indivisible content can exceed its column. |
| 75. Spreadsheet formulas | Bounded evaluation covers forward and quoted sheet references, circular references, rectangular aggregates, ABS and ROUND. | Cached values take priority. External and unknown expressions stay as text. |
| 76. Presentation graphics | PowerPoint cached bar and line series use frame coordinates. Browser and JSON consumers share the slide shapes. | Default colors, linear scales and simple grouping. No 3D or animation. |
| 77. Markdown and JSON | Tasks, HTTP autolinks, strikethrough, ragged pipe rows, checkbox labels and nested JSON references using either cref or $ref. | GFM coverage is partial. Schema validation alone does not ensure semantic equivalence. |
| 78. Local tokenizers | o200k_base and cl100k_base run with supplied ranks. A local comparison of 5,000 multilingual samples matched Python tiktoken counts for o200k_base. Both browsers exercise the selector. | Ordinary text only. No ranks or model files are distributed. |
| 79. PDF streaming | Seekable streams use a 32 KiB index window. Tests cover unread payloads, current position, early disposal, cancellation, limits and incremental updates. | The index, images, fonts and page content still need memory. Protected PDFs use the buffered API. |
| 80. Lab size | Chromium and WebKit check that the first Japanese fixture triggers a same-origin download with integrity verification. The companion binary is 404,063 bytes. | Deploy both companion files. The packaged converter retains all tables. |
| 81. Python comparison | The [differential runner](../../tools/e2e/docling-corpus/README.md) checks model-free conversion in both directions. | Repeated synthetic layouts and repository documentation dominate the corpus. Word counts omit order and geometry. |
| 82. Package | Stable candidate 0.1.0 passed two independent builds, content and symbol checks and a .NET 10 local consumer. The optional [standalone release](../nuget-publishing.md) uses the existing NuGet environment. | Local validation only. Public publication requires the updated workflow and trusted publishing. |
| 83. PDF streams and coordinates | ASCIIHex, ASCII85, LZW with both EarlyChange settings, RunLength, Flate chains, packed TIFF prediction and UserUnit scaling of cropped pages, drawings, words and destinations. | Up to eight filters per chain. Decoding also enforces a byte budget. |
| 84. Excel grid | Sparse rows, merged ranges, mixed absolute and relative references in shared formulas, comparisons, arithmetic, conditional branches, elapsed time and custom date formats. | Uses cached values first. Numeric formula evaluation remains bounded. |
| 85. PowerPoint geometry | Nested group transforms, rotation and reflection, picture matrices, outlines, connectors and selected preset shapes. | Text alignment and complex shape geometry remain approximate. |
| 86. Word revisions | Accepted changes, inherited paragraph properties, field links, alternate content and nonuniform table widths. | Static document view without review history or automatic field refresh. |
| 87. GFM conversion | The [local harness](../../tools/e2e/docling-corpus/README.md) exercises nested containers, links, entities, tasks and aligned tables in three HTML export configurations. | Only trusted documents may use the raw HTML export. DnetDocLab uses the safe export. |
| 88. PDF filter stages | Inline arrays preserve the following text. TIFF and PNG prediction work on content and intermediate filters. Cross-reference streams support chained decoding. | Inline images still require a recognized outer encoding and a supported pixel format or JPEG. |
| 89. Excel expressions | Local names override workbook names. Numeric names, named ranges, logical formulas, inferred shared coordinates, power, roots and directional rounding are tested. | No external workbook access or macro execution. Dynamic arrays and many specialized functions remain unsupported. |
| 90. Office Markdown | The optional Docling heading profile follows the measured Word title and section levels, and omits Excel worksheet labels. It is also available in the Lab. | The original export and chunk hierarchy stay unchanged. Matching headings does not guarantee layout or content equivalence. |
| 91. PDF vector strokes | The Lab checks all three caps and joins, clipped miters, closed contours, dotted lines, dash phase, nonuniform transforms and translucent corners. Extended JSON preserves pen geometry. | The page renderer approximates round pens with bounded polygons. Type 3 and tiled pattern internals use separate stroke paths. |
| 92. PDF raster images | Color keys use raw component ranges before color conversion. Separate masks honor stencil polarity and matte correction. The browser samples a minified stripe image and three masked image placements. | Matte recovery is limited to gray and RGB. Repeated reduction approximates the filter footprint, particularly under shear. |
| 93. PDF fallback words | The Lab compares the pixels of a horizontal word with a 90-degree rotation and a clipped copy. Unit tests cover reflection, skew, rise, kerning and extended JSON. | A substitute typeface can still differ from the original. This positioning applies to horizontal writing. |
| 94. Base 14 | Standard advances, Courier fixed pitch, Symbol and Dingbats character mappings, and explicit PDF width precedence. | Latin tables use WinAnsi positions. Custom encoding differences can still require explicit widths. |
| 95. Substitute fonts | ConvertPdfWithFonts accepts local TrueType data. AOT tests load one PDF and one TTF together. | Requires usable Unicode mappings and suitable fonts. |
| 96. Coverage | Direct outline rendering replaces the temporary fallback bitmap. Both browser tests and .NET check rotated coverage and cropped words. | Unhinted outlines, with 4, 8 or 16 samples. |
| 97. Writing systems | W2 spacing survives vertical fallback and extended JSON. ReversedChars tests cover Arabic, Hebrew and supplementary characters. | No general bidi inference or OpenType shaping. |
| 98. Patterns | Uncolored stencils can overlap neighboring cells. Axial and radial ramps support per-channel functions and pattern opacity and blend settings. | Up to four overlapping cells per axis subject to path budgets. |
| 99. Screen appearances | Normal AP streams fit their transformed BBox to Rect. Tests cover selected, hidden and password widgets, highlights and separate artifact words. | Static appearances and selected fallback designs. No XFA, actions or interactive form editing. |
| 100. Image streams | A 16-bit OpenJPEG fixture, striped JBIG2 with unknown page height and RGB output intent exercise extended decoding. | See the [decoder limits](../../src/Dnet.Docling/README.md#pdf-image-streams). |
| 101. Regions and zoom | A tile matches an RGBA crop with vectors, text, clips and images. Cache identity and eviction, rotation and page limits have tests. The Lab refines zoom after a delay. | The renderer still walks page marks and decodes intersecting images. |
| 102. Visual comparison | The [local runner](../../tools/e2e/docling-corpus/README.md#local-pdf-rendering-comparison) checks every page in both browsers, reports failures and supports error thresholds. | Corpus and PDF.js resources affect results. |
| 103. Reusable API | [Dnet.Docling.Rendering](../../src/Dnet.Docling.Rendering/README.md) supplies RenderPage, RGBA and PNG. The same renderer runs in the Lab and a standalone .NET consumer. | Optional assembly with managed Dnet.Image dependency. |

The saved [GFM specification](https://github.github.com/gfm/) had SHA-256 `b153d814fdfc8624bb6da7449162c1cd707a637f7d1c1b636eb44b9cf63fa220`.
Of its 677 examples, 574 matched safe HTML and 669 matched trusted HTML with both extensions on.
The chapter configuration matched 677 after markup normalization. The 43 base HTML block examples
use tag filtering off and the 19 base autolink examples use extended autolinking off.
This result covers those fixtures and does not establish universal conformance.

### Dnet.Docling 1.1 candidate

General compatibility work closed at `32a98ed` with the scope and limitations below. Subsequent work targets performance and memory consumption in the AOT worker. The existing compatibility fixtures and visual references remain in use.

| Area | Evidence | Limits |
| --- | --- | --- |
| Word | Tests cover size and color changes inside a word, script-specific fonts, right-to-left run origins, mark placement and stacked accents. Searchable text retains logical order. The baseline test checks superscripts, subscripts, positive and negative offsets, following-line placement and extended JSON reload. | Script metrics come from the selected font when available. Missing or unusable values require estimates. Substitutions and shaping across formatting boundaries can differ from Word. Line breaking and bidirectional layout remain approximate. |
| Word fonts | Tests exercise major and minor theme fonts, TrueType collections, OS/2 and horizontal header line metrics, independent script dimensions and malformed optional data. Both Lab browsers produce identical positioned words for the same TrueType face supplied as TTF and TTC. | Named TTC faces and zero-based `#index` selection share a limit of 128 substitute faces. The tests cover the second face and invalid indexes. Theme selection covers the Latin, East Asian and complex-script slots. Script-specific supplemental typefaces and exact word processor line spacing remain partial. |
| Word page text | Three pages exercise first, even and default headers, Roman page numbers, simple and complex fields, footnotes, final endnotes and extended JSON. Other tests cover legal numbering, counters that continue across levels, facing-page anchors and Arabic joining across colors. | Page text uses the font, size and color of the first text run per paragraph. A change in the width of a page field can affect line wrapping. |
| Word note pagination | Tests move the reference line with its note, split a table, preserve logical rows and explicit line breaks, respect earlier columns and saved breaks, reserve space for multi-line headers and footers, and carry a long note onto a numbered continuation page before endnotes. Automatic marks retain the original IDs in extraction. Chromium and WebKit export the new second page as a PNG and verify the note placement in extended JSON. | Footnotes balance across up to 45 equal-width columns. The physical page controls `eachPage` numbering, including table references. Custom separator artwork is outside these checks. An indivisible note line taller than the usable page reports `word-note-overflow` and remains available in extraction. |
| Excel charts | Pixel checks cover a 100 × 50 pie chart over cell text and a second chart split across four pages at 50% scale with repeated title rows and columns. Both cases include extended JSON reload. Chromium and WebKit export two PNGs, a single worksheet CSV and two page clips in JSON. | Drawings do not create pages beyond the grid. A single-page chart can move or shrink to fit the print frame with `sheet-chart-fit`. |
| Excel printing | Tests cover manual scaling, automatic breaks, adjustment to one or two pages, a free height target, repeated columns and the `sheet-scale` warning when a target is unattainable. | Print areas use default margins when absent. Manual scale ranges from 10% to 400%. Automatic fit searches whole percentages from 10% to 100%. Each axis supports a single contiguous title strip. Splitting a merge at its boundary disables repetition. |
| Excel print areas | Tests exercise ordered unions of sheet-local A1 ranges, full rows and columns, escaped names, repeated titles, partial merges and extended JSON. In both browsers, a two-page worksheet prints column B with a clipped chart while the CSV retains A and B. | The preview resolves names on the current sheet, `OFFSET`, `INDEX` and dimensions using `COUNT`, `COUNTA`, `ROWS` or `COLUMNS`. Both browsers use a dynamic area. Unsupported expressions, invalid selections and cross-sheet references can suppress the preview with `sheet-print-area`. Print areas do not redact CSV, text or JSON. |
| PDF | Chromium and WebKit each read 131,737 bytes in three calls of at most 65,536 bytes from a synthetic 4,194,969-byte PDF with an unused 4 MiB stream. Both recovered the expected text through extended JSON. A unit test compares signature metadata for windowed and buffered input. | These counts measure file reads. Signed ranges or referenced data can span almost the entire input. Encrypted files and variable font adjustments can require buffering. |
| Text | Tests cover line endings, multiline CSV quotes, escaped quotes, TSV and Latin-1 fallback. The Lab worker reads TXT, TEXT, CSV and TSV through the same file windows. | The parsed model, individual lines and complete cell values still require memory. Browsers without `FileReaderSync` use a full input buffer. |
| Package | The 1.1.0 candidate retained the 1.0 public signatures, added the read-only `PdfArchiveProof.SignatureAlgorithm` property and passed reproducible payload and symbol checks and an independent .NET 10 consumer. | Local builds only. The contract check covers signatures. |
| Word note formatting | The tests combine automatic and literal marks, document and section settings, independent footnote and endnote counters, columns inherited or overridden by the section, continuation pages, a standard separator, tab alignment and exact line spacing. Chromium and WebKit verify both columns on the second page. | The preview estimates the separator length and tab geometry. Continued text can differ when a later section changes the column width. |
| Word picture and table layout | Two triangular contours check line-band intersections and wrap distances. Individual table rules check color, stroke width, inside edges and nil suppression. | Text uses one side of the outer contour on each line. Through-wrap holes, decorative borders and all shared-edge conflicts are not modeled. |
| Word language and notes | Tests select supplemental Japanese, traditional Chinese, Arabic and Hebrew faces. A three-page test checks automatic numbering, literal marks and a table. Tab leaders are drawn separately from searchable text. | The font must be available to reproduce its metrics. Mark widths and leader positions are estimated. |
| Excel | Tests cover vertical merges with fixed, hidden and automatic rows, non-leading print titles on both axes, a 4,800-cell sheet with a wide column, missing and explicit print setups, reversed traffic lights and numeric, percentage and percentile thresholds. | Three-level traffic lights, arrows and flags use approximate icons. Formula evaluation, conditional formats and chart pagination cover a subset of Excel. |
| PowerPoint | Tests require closed outlines for rounded rectangles, stars, arrows and octagons. Connectors stay open and rings preserve their holes. Tests cover vertical overflow, explicit clipping, shape growth, saved and recalculated text scales and positions after JSON import. | Static outlines use default proportions. Arbitrary adjustments, timelines, animations and full slide typography are outside the preview. |
| XFA | Tests cover descendant and relative paths, ambiguous values, bound records, local assignments, calculated dependencies, rejected host calls and a three-page field with a single editable value. Both browsers exercise conditional visibility after edits. | The [supported script grammar](../../src/Dnet.Docling/README.md) is deliberately local and bounded. General JavaScript, the complete SOM and event model, external calls and arbitrary writes remain unsupported. Multiline continuations require vertical flow with sufficient space and no conflicting height cap. |
| Signed PDF | An [OpenSSL fixture](../../tools/e2e/docling-corpus/README.md#local-signed-pdf-fixtures) combines RSA-PSS, SHA-384 and SHA-512 certificate bindings, TSA directory names and by-key OCSP with one unrelated revoked peer. Tests reject modified parameters, invalid signatures and a forbidden signature scheme. | The [managed verifier](../../src/Dnet.Docling/README.md#checking-archived-pdf-revisions) supports selected RSA profiles, explicit trust anchors, direct complete CRLs and issuer OCSP. Other key families, delegated OCSP, indirect or delta lists, full trust-list history and general DocMDP/FieldMDP policies are outside this result. |
| Regression | 969 Release tests including 517 Docling cases, both DnetDocLab browser tests, the AOT smoke test, the 24-file sample and the 1,000-file corpus passed. | The visual sample covers three generated Office files. Page, text, reading order and table metrics were checked against the previous release run. Separate fixtures exercise note pagination. |
| DOCX font substitution | With the same Calibri family files, ink error fell from 79.07 to 59.40 against LibreOffice and from 77.01 to 72.10 against Word. Mean RGB error fell from 0.267 to 0.189 and from 0.262 to 0.241 respectively. | The average width adjustment for Calibri and Cambria estimates Latin text. Missing glyphs and other scripts can produce different results. |

#### Archive cross-check

The independent DSS 6.5.1 runner classified the new RSA-PSS sample as PAdES-BASELINE-LTA with TOTAL_PASSED. The managed report returned `evidence-verified` for the signer, signature timestamp and two document timestamps. OpenSSL also verified the three detached byte ranges and rejected modified inputs. The earlier changed-page sample still has cryptographically intact seals. DSS accepted those seals and Docling reported `document-changed-after-signing`. Both validators rejected the damaged signature case. These results concern individual files and explicit test roots. They do not establish full PAdES-LTA conformance.

#### Public preview checks

On the same 1,000 sources as `36388e0`, all Markdown digests and the numbers of blocks, chunks, images and tables stayed fixed. Two workbooks changed page counts. Input 109 went from 11 to 12 pages. Input 659 went from zero to 57 pages across three sheets. The first sheet has print settings and the other two omit the setup element. Using Letter unconditionally produced 61 pages and raised mean RGB error for the Microsoft Excel reference from 0.352 to 0.375. Keeping A4 when the setup element is absent restores the previous reference result. All 57 rendered pages contain positioned text. The 18,683 whitespace-separated tokens in the preview match the multiset of nonempty table tokens, including repetitions.

The [Office baseline](../../tools/e2e/docling-quality/public-office.tsv) fixes the counts and warning codes for the 66 Office inputs by digest. The runner caught the 61 versus 57 difference even though the Markdown matched. This check and the independent visual comparisons serve different purposes.

Warnings fell from 140 to 109 across the same 100 inputs. There are no remaining `slide-geometry`, `sheet-limit`, `sheet-pagination`, `sheet-paper` or `text-clipped` reports in this set. Four warnings remain possible in the measured inputs.

| Code | Files | Meaning |
| --- | ---: | --- |
| `font-substitution` | 66 | All Office inputs used fallback fonts in this run. The recovered workbook now reaches text layout. Original typefaces can change line and page breaks. |
| `latin1-input` | 34 | These CSVs required the Latin-1 fallback. A successful decode does not establish the author's intended code page. |
| `slide-animation` | 5 | The preview renders static slides. |
| `sheet-auto-scale` | 4 | An oversized column required reducing an implicit print scale. Manual scales remain authoritative. |

#### Checking for regressions across revisions

With the same 470 Docling tests from `7457702` and a forced rebuild of the library, `287f1cd` failed 17, `b86ccca` failed 7 and `7457702` passed all 470. All seven failures at `b86ccca` were also present at `287f1cd`. The expanded suite adds ten cases and strengthens the existing exact line spacing assertion. On `7457702`, nine new cases and the stronger assertion failed. Revision `36388e0` passed all 480. The replay used isolated source snapshots. This evidence covers behavior asserted by those tests.

The full corpus exposed a difference missed by the 24-file sample. In `Challenge3-Blueprints.docx` (input 909), a Word paragraph containing JSON spans two pages. The older conversion flattened line breaks. Revision `7457702` preserved breaks within each page but lost indentation and added a blank line at the page boundary. Automatic page and column breaks now preserve source whitespace in Markdown and plain text, including after extended JSON import. Splitting a formatted paragraph still exports the visible text of links.

Only that [manifest](../../tools/e2e/docling-quality/public.tsv) output digest changed, from `C7F73AF8…` to `F04D25A5…`. To derive the expected output independently, retain the previous Markdown outside the template, concatenate the original paragraph’s Word text nodes and convert its 38 line breaks to LF. Both templates parse as the same JSON value. The new Markdown matched this reconstruction byte for byte. All 1,000 source digests and the other 999 output digests stayed fixed.

The [LibreOffice check](../../tools/e2e/docling-quality/office.py) now includes a generated two-page DOCX. Its last line would fit on the first page without the note. The check compares the positioned words on each page with the reference, including the note. Per-page token F1 was 1.0 on both pages. Comparing the same input and reference with the previous library, mean RGB error decreased from 5.171 to 3.644 and from 2.518 to 2.268. The global extraction score was 0.95. The test deliberately changes the source digest and page score in separate copies of the report to verify both failures. The Microsoft comparison below uses the original three inputs.

#### Office reference measurements

The table shows mean absolute RGB error followed by ink error on a 0–255 scale. Lower values are better. The local font set includes Calibri, Calibri Bold, Calibri Light and Cambria. Both suites use the same three files. Excel rewrote the synthetic workbook when exporting the first Microsoft Excel reference. Cell values and margins were unchanged. The new workbook and fresh Calc export form a separate baseline.

| File | Microsoft Office | LibreOffice |
| --- | --- | --- |
| DOCX | 0.230 / 68.28 | 0.130 / 42.54 |
| XLSX | 0.352 / 89.41 | 0.296 / 73.68 |
| PPTX page 1 | 0.685 / 55.57 | 1.229 / 86.74 |
| PPTX page 2 | 0.688 / 55.48 | 1.264 / 88.03 |

Table cell F1 was 1.0 in Word and Excel comparisons. Text F1 and reading order were both 1.0 on DOCX and PPTX and 0.9375 on XLSX. The worksheet name is included in extraction. [Run the local checks](../../tools/e2e/docling-quality/README.md#office-comparisons) with separate PDF directories for each engine.

#### AOT browser measurements

[The worker test](../../tools/e2e/docling-quality/office-wasm.mjs) used the same inputs without local fonts. Each worker completed one warmup and 20 measured conversions. Times are p50 / p95 in milliseconds. Heap values show the largest sample of managed allocations in MiB. They exclude JavaScript and other browser memory. These timings describe one machine and exclude startup.

| Browser | File | Conversion through Markdown | First-page PNG | Managed MiB |
| --- | --- | --- | --- | --- |
| Chromium | DOCX | 4.5 / 5.5 | 9.7 / 10.1 | 13.92 |
| Chromium | XLSX | 0.8 / 1 | 9.8 / 10.1 | 15.91 |
| Chromium | PPTX | 1.1 / 1.5 | 13.2 / 13.5 | 15.60 |
| WebKit | DOCX | 4 / 6 | 10 / 10 | 13.92 |
| WebKit | XLSX | 2 / 2 | 9 / 10 | 15.20 |
| WebKit | PPTX | 1 / 3 | 13 / 13 | 15.57 |

#### WASM rendering and memory

The measurements below compare `32a98ed` with the optimized renderer on the same host in Chromium 149.0.7827.55 and WebKit 26.5. Each cell shows the previous and current result. The preview and PNG runs used separate workers. Both reconverted the input before each first-page request, including the warmup. Preview mode also fetched the page from cache and checked that modifying the JavaScript copy left the cached raster intact. Each measured request used the same 1,800-pixel limit and sampling quality.

| Browser | Source | Preview median ms | Preview managed MiB | PNG median ms | PNG managed MiB |
| --- | --- | ---: | ---: | ---: | ---: |
| Chromium | DOCX | 5.6 → 5.2 | 32.76 → 13.76 | 66.7 → 9.7 | 23.54 → 13.92 |
| Chromium | PDF from DOCX | 6.9 → 6.1 | 24.00 → 17.84 | 68.7 → 10.6 | 24.76 → 18.08 |
| Chromium | PDF from PPTX | 88.9 → 9.3 | 23.28 → 15.74 | 149.6 → 14.3 | 24.18 → 15.97 |
| Chromium | PPTX | 8.4 → 8.1 | 28.71 → 15.88 | 69.7 → 13.2 | 19.79 → 15.60 |
| Chromium | XLSX | 5.6 → 5.3 | 26.70 → 14.61 | 64 → 9.8 | 18.30 → 15.91 |
| WebKit | DOCX | 6 → 5 | 32.76 → 13.76 | 78 → 10 | 23.54 → 13.92 |
| WebKit | PDF from DOCX | 6 → 6 | 24.00 → 17.84 | 80 → 10 | 24.76 → 18.49 |
| WebKit | PDF from PPTX | 86 → 8 | 23.28 → 15.74 | 160 → 14 | 24.18 → 15.97 |
| WebKit | PPTX | 8 → 7 | 28.71 → 15.88 | 78 → 13 | 19.79 → 15.57 |
| WebKit | XLSX | 5 → 5 | 26.70 → 14.61 | 70 → 9 | 18.30 → 15.20 |

The decoded first-page RGBA digests matched across both modes and revisions for all ten browser and input pairs. PNG files were 59–65% smaller in this sample. The Brotli module grew from 2,983,025 to 2,984,948 bytes. The Office visual checks retained the same per-page metrics against both reference suites. A separate Excel PDF with incremental revisions returned `unsupported` on the baseline and was excluded from both timing runs. The XLSX itself was included.

These are repeated conversions of small files. The largest observed managed sample includes earlier allocations awaiting collection and excludes JavaScript, the browser process and unused linear memory. It is not a continuous peak measurement. Timing improvements and compression ratios can vary on photographic pages and larger files.

### Earlier Office pagination and browser memory checks

| Area | Evidence | Limits |
| --- | --- | --- |
| Word | Tests cover minimum and exact row heights, wrapping, continuation headers, vertical merges and preservation of clipped text in the logical table. | A row or merged group taller than a page can overflow. The preview reports this through `word-row-overflow`. |
| Excel | Tests check manual breaks in both directions, both page orders, automatic breaks around merges, repeated leading titles and extended JSON reload. Browser tests download two page PNGs and a single CSV. | Pagination requires explicit margins. Oversized groups or excess pages can require the compact grid. |
| Typography | The shared wrapper keeps an emoji sequence together and wraps Japanese text before the character preceding a comma. | Selected punctuation rules only. Full Unicode line breaking and script shaping remain partial. |
| Visual review | Local reports for two Microsoft Office and three LibreOffice inputs matched the preceding RGB and ink baselines with and without local fonts. Chromium decoded all 21 review images and moved all seven dividers. | Reference PDFs are supplied locally. Microsoft Excel was not measured. |
| Browser I/O | On a synthetic 4,261,062-byte DOCX with 2,048 paragraphs and an unused 4 MiB entry, Chromium and WebKit each read 135,186 bytes through three worker reads. The largest read was 65,536 bytes. Both parsed the 452,651-byte extended JSON export with all paragraphs intact. | These are bytes read across the worker file interface. They do not measure peak memory. Documents with more referenced entries require more reads. |
| Regression | 874 Release tests including 422 Docling tests, both DnetDocLab browser tests and the 24-file quick corpus passed. | The 1,000-file result below belongs to the previous release check. |

### Earlier release checks on 13 December 2026

The [quality runner](../../tools/e2e/docling-quality/README.md) defaults to **24 public documents**. The optional pre-release sweep checks 1,000 distinct inputs by digest. Neither the documents nor a user profile are required to build the library. Source URLs and expected digests are in the manifest.

| Check | Local result | Scope |
| --- | --- | --- |
| Public corpus | 24/24 quick and 1,000/1,000 full | 352 Markdown, 151 HTML, 151 TXT, 150 digital PDFs, 130 CSV, 37 DOCX, 19 PPTX and 10 XLSX. Round trips and Markdown regression, including repeated templates. |
| Original failures | 147 fixed on the unchanged inputs | 106 PDFs with padded CMap endpoints, 34 Latin-1 CSVs, six Office table round trips and one slide deck with section references. |
| LibreOffice | Five pages across four fixtures | Token F1 and order were 1 for Word and PowerPoint text and 0.9375 for Excel. Cell F1 was 1 for the Word and Excel tables. Picture intersection over union was 0.9994. |
| Microsoft Office | Three pages from local Word and PowerPoint PDF exports | Token F1 and order were 1. Mean RGB errors were 0.366 for Word and 2.288 and 2.330 for PowerPoint with fallback faces. Excel export timed out. |
| PDF archive | DSS 6.5.1 and managed tests ran against the repository fixtures | DSS reported TOTAL_PASSED for both signed revision sequences and TOTAL_FAILED with HASH_FAILURE for an altered signed byte. The managed unchanged-content check also rejects the page change in the sealed edited revision. |
| Tests | 867 Release unit tests including 415 Docling tests, two browser tests and the AOT smoke test passed | The Lab module measured 9,531,823 bytes and the published Brotli file measured 2,914,010 bytes. GitHub-hosted execution remains unverified. |

### Earlier Dnet.Docling 1.0 candidate

The following measurements use the same local Office inputs and reference PDFs. Each cell gives the mean RGB error over the entire page followed by the error over ink pixels on a 0–255 scale. Lower values are better. The local font run supplies Calibri, Calibri Bold and Calibri Light. Those fonts are not redistributed.

| Reference | Fallback faces | Local faces |
| --- | --- | --- |
| Word | 0.366 / 95.45 | 0.292 / 83.28 |
| PowerPoint, slide 1 | 2.288 / 121.66 | 0.685 / 55.57 |
| PowerPoint, slide 2 | 2.330 / 121.94 | 0.688 / 55.48 |
| LibreOffice Writer | 0.317 / 87.67 | 0.248 / 76.21 |
| LibreOffice Impress, slide 1 | 2.576 / 129.44 | 1.229 / 86.74 |
| LibreOffice Impress, slide 2 | 2.628 / 129.80 | 1.264 / 88.03 |
| LibreOffice Calc | 0.396 / 88.55 | 0.135 / 38.03 |

The previous Word rendering scored 0.786 / 77.56 against Microsoft Word. Removing the extra grid and changing paragraph spacing reduced whole-page error while ink error rose. These fixtures cannot establish pixel parity.

| Area | Verified behavior | Limits |
| --- | --- | --- |
| Layout | Word uses inherited line spacing, cell margins, border presence and visual word positions for mixed RTL paragraphs while preserving logical order. PowerPoint resolves theme faces and text insets. Excel uses a print frame for supported paper sizes and margins. | Partial bidi and shaping. Complex wrapping, individual table edges and print pagination remain approximate. Sheets that exceed the frame fall back to a compact grid with a warning. |
| XFA | Repeated named subforms honor minimum and initial counts, indexed FormCalc presence and docReady during reflow after edits. | Bounded local evaluation. General SOM, JavaScript and arbitrary event loops remain unsupported. |
| Archived signatures | Historical root windows can distinguish signer and timestamp authority use. Tests cover inclusive start, exclusive end, stale evidence and rejected roles. | The caller supplies trust history. Offline checks cover a restricted RSA profile and do not certify PAdES-LTA conformance. |
| JSON | Standard and extended UTF-8 output matches the string export on non-seekable streams. On the 5,000-paragraph .NET fixture median managed allocations were 1,104,864 bytes to a null stream and 8,141,744 bytes to a string. | The browser transfers a complete UTF-8 buffer. Large individual values and the document model still consume memory. The allocation measurement excludes conversion and does not measure browser peak memory. |
| Package | The 1.0.0 check compares two builds, the packaged public declarations and a separate consumer. | Local artifacts only. The API snapshot cannot verify behavior. |

### Earlier Office layout, XFA and PDF archive coverage

These checks extend phases 148–152. Earlier rows describe coverage at the time of each phase.

| Area | Acceptance and evidence | Remaining limits |
| --- | --- | --- |
| Word | `DoclingFormatTests` checks word widths in unequal columns, exclusion distances, top-and-bottom wrapping, the image box and the return to full-width lines. | Local TrueType or standard fallback metrics. Tight and through wraps use bounding boxes. The preview chooses one side per line and does not follow arbitrary contours. |
| Excel | Tests combine mixed relative and absolute references, disjoint ranges, priority, property overrides, stop conditions, color interpolation, automatic row height and fixed-row clipping. DnetDocLab exports a three-stop sheet and checks the original CSV. | Numeric conditions use the current sheet. No general Excel calculation engine or icon sets. Auto-height excludes vertical merges. |
| PowerPoint | Tests check placeholder inheritance across master, layout and slide, per-property overrides, mapped scheme colors, shaded fills, open Bézier outlines, elliptical arcs and ordered shape guides with inherited dimensions. | A subset of DrawingML guides. Complex text shaping and animation remain unsupported. |
| XFA | Tests exercise nested aggregate wildcards, bound dataset resolution, parent scopes, initialization, enter, change, exit, ready, final property states, required values, visibility, captions and repagination. DnetDocLab hides and restores a choice control and reopens the saved dataset. | Local FormCalc subset. No JavaScript, general SOM or arbitrary event scheduling. Multiline sizing is estimated within one page. |
| PDF archive | `ValidatePdfArchive` examines a CAdES signature and two successive RFC 3161 document timestamps against explicit roots and sealed evidence. Tests cover a valid prefix, altered page content with valid seals, stale evidence, a different root, an unsealed tail, damaged bytes, future dates and a stricter algorithm policy. | The same managed path builder runs in .NET and browser AOT for the supported RSA, CMS, CRL and OCSP profiles. No full PAdES-LTA conformance verdict, universal historical trust policy or general modification permissions. |

The isolated Release run on 13 December 2026 passed 853 unit tests, including 401 Docling cases. Chromium and WebKit tested the Lab against the optimized AOT publish. Both compared positioned Roboto glyph widths with independent Canvas measurements within 0.04 pt and checked that a missing font triggers a visible warning. The same browser tests verified a signed archive with an explicit root and historical UTC time, rejected the wrong root and flagged changed page content despite valid seals. OpenSSL independently checked both fixtures including altered-content controls. The optimized Lab module measured 9,458,490 bytes and 2,900,423 bytes with Brotli.

The local baseline reproduced 427 inputs in two orders, including repository files, generated inputs and a private document. A deliberately incomplete run failed. All 256 regenerated mixed inputs matched the frozen Python Docling Markdown reference after normalization. These synthetic cases cover four languages and four file types with repeated layouts. No private inputs are in the CI manifest. All eight PDF.js pages stayed below the mean RGB error threshold of 1 in both browsers. Both the section profile and the cmark-gfm preset matched 677 normalized cases.

The [continuous checks](../../tools/e2e/docling-corpus/README.md#continuous-regression-checks) run with the repository build workflow. The API exposes detected issues through `CompatibilityWarnings` and the Lab displays localized messages. A clear warning list does not guarantee exact rendering.

See the [archive report contract](../../src/Dnet.Docling/README.md#checking-archived-pdf-revisions) and [fixture generator](../../tools/e2e/docling-corpus/README.md). Treat `indeterminate` as requiring further review.

### Rendering, Office and regression coverage, phases 145–154

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 145. cmark-gfm | `ToTrustedCmarkGfmHtml()` matches 677/677 normalized fragments with cmarkgfm 2025.10.22. The section profile still matches 677/677. Tests cover code language attributes, tasks, direct strong nesting and containers. | Opt-in trusted input. Normalization allows whitespace and serialization differences. Other Markdown exports keep their own policies. |
| 146. Field typography | Tests cover GSUB clig substitutions, times and currency in mixed Hebrew and European runs. Directional marks influence ordering without drawing glyphs. | Selected horizontal runs and scripts. Full Unicode bidi and complex shaping are outside this subset. |
| 147. PDF graphics | A shared four-point sampler handles Order 3 mask transfers and gradient channels. Tests check knot colors, interpolated gray and opacity. | Approximate cubic interpolation with repeated endpoints on one input axis. |
| 148. XFA | Recalculation changes access and mandatory properties, rejects locked edits and flags a missing required field. Tests exercise At and Stuff string functions. | Local initialization rules. Arbitrary events, reflow and scripting remain unsupported. |
| 149. PDF signature evidence | Tests resolve OCSP and certificate streams from VRI in an appended revision, check the detached signature identifier and keep the older document timestamp partial. | Offline evidence only. A matching index cannot establish identity or archival validity. No claim of PAdES-LT or LTA conformance. |
| 150. Word | Tests split text across unequal columns and pages and align an anchored image against the column and page margins. Tables use the active column width. | Estimated wrapping. No general text flow around floating shapes. |
| 151. Excel | Tests cover median, sums of squares, variance and standard deviation, including dotted function names. Numeric conditions change preview colors and an anchored chart expands the sheet. | Constant cellIs thresholds, first matching style and bounded preview grids. |
| 152. PowerPoint | Tests show inherited solid backgrounds and non-placeholder master decorations, including hidden master shapes. Six more preset polygons and first-series pie charts use the shared renderer. | No animation, custom geometry engine or full theme cascade. |
| 153. Package memory | XML entries stream directly from ZIP with expansion limits, DTD rejection and whitespace tests. In a DOCX with 4 MiB of XML comments, median allocations over nine measured runs fell from 5,295,120 to 29,152 bytes. | The fixture isolates input buffering. The parsed tree and media still consume memory. |
| 154. Regression checks | The [corpus runner](../../tools/e2e/docling-corpus/README.md#local-regression-checks-for-real-documents) reproduced 425 local inputs in a different order and rejected a missing-input run. Two local Office samples also passed strict Markdown and word F1 checks against Python Docling. | Snapshots measure stability. The local corpus includes generated templates, repository documents and a private PDF. |

The isolated Release run on 13 December 2026 passed 835 unit tests, including 383 Docling cases. The optimized DnetDocLab module measured 9,085,723 bytes and the Brotli sidecar measured 2,827,309 bytes. The eight synthetic PDF pages stayed below the mean RGB error limit of 1 in Chromium and WebKit. Both browsers retained 348/348 outlined words and matched 72/72 comparable line edges in the local résumé.

### GFM extension verification after phase 144

The [comparison tool](../../tools/e2e/docling-corpus/README.md#local-github-flavored-markdown-comparison)
now verifies the eight differences independently against cmark-gfm. The base profiles
match the published examples in all 677 cases. With both extensions on, the trusted
export matches 669 published fragments directly and all eight separate cmark-gfm
expectations. Tag filtering changes five script or style examples. Extended autolinks
change two URLs and one email address. These results cover the pinned inputs only.

A separate comparison of all 677 normalized fragments with the Python binding’s
`github_flavored_markdown_to_html` preset and raw HTML enabled found 24 other
differences. They involve code language attributes, checkbox attribute ordering,
entities, nested emphasis, autolinks, XMPP paths and HTML comments. In those 24
cases Docling matches the published examples. The preset comparison is distinct
from the eight two-extension checks above.

On 13 December 2026 the isolated Release suite passed 827 unit tests, including 22
GFM tests. Tests cover both switches independently and together, extended JSON
round trips and rejection of bare URLs with underscores in either of the last two
domain labels. Earlier subdomains, paths and explicit angle-bracket links retain
their own rules.

### Forms, evidence, Office previews and compatibility checks, phases 134–144

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 134. FormCalc functions | Exercises local calls, date pictures, financial calculations and bounded call frames. | Numeric Gregorian pictures and selected financial inputs. |
| 135. XFA events | Tests initialize, exit, validation, conditional presence and references through parent and form paths. | Local scripts only. No general SOM engine or page reflow. |
| 136. XFA write-back | Reopens edited standalone XML and packetized datasets with escaped text and bound calculations. The Lab downloads an edited copy. | Unsigned, unencrypted, existing bindings only. Old values remain in earlier revisions. |
| 137. Text shaping | Tests a contextual alternate with lookahead and visual placement of a pre-base vowel sign. | Selected scripts and format 3 contextual chains with single substitutions. |
| 138. Offline OCSP | Tests issuer binding, revocation, missing evidence and damaged responses. | One issuer-signed SHA-2 response per DER input. No delegated responder or network calls. |
| 139. Embedded evidence | A two-revision PDF tests DSS, explicit trust, document timestamp coverage and rejection of a coverage link after appending bytes. | Global arrays only. No claim of PAdES LT or LTA validation. |
| 140. PDF graphics | Tests interleaved sampled gradients, opacity and source-space interpolation. Browser comparisons include RGB samples and multiply blending. | One-dimensional sampled functions with linear interpolation. |
| 141. Office layout | Tests Word justification, slide text alignment and Excel merged cells, hidden rows, widths, fills and text colors. Browser tests export a sheet PNG. | Approximate positions. Excel previews have per-sheet and workbook budgets. |
| 142. GFM regression | The pinned suite checks each profile against its own baseline. Section settings match 677/677, trusted matches 669/677 and safe matches 574/677. | Normalized markup. Safe output deliberately escapes active HTML. |
| 143. Rendering cost and delivery | A local page rendered with the same PNG digest before and after the change. Median allocations fell from 4,322,936 to 4,276,080 bytes over nine runs after three warmups. The 9,015,491-byte Lab module round-trips through a 2,814,418-byte Brotli file. | One .NET sample at scale 1. Compressed delivery depends on server configuration. |
| 144. Compatibility checks | [The offline check](../../tools/e2e/docling-corpus/README.md#offline-compatibility-checks) combines WASM round-trip, GFM, corpus and visual regressions. | Uses local reference files and browser installations. |

On 13 December 2026 the isolated Release suite passed 814 unit tests, including 362 Docling cases. Both Lab browser tests and all 167 corpus inputs passed. In trusted GFM mode with both extensions enabled, examples 140, 141, 142, 145, 147, 617, 620 and 621 differ from the expected HTML. Across eight synthetic pages the highest per-page mean absolute RGB error against PDF.js was 0.306 in Chromium and 0.644 in WebKit. Both browsers retained 348 out of 348 outlined words and matched all 72 comparable line edges in a local résumé.

### Calculations, typography and signature evidence, phases 128–133

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 128. FormCalc expressions | Tests cover variables, conditions, inactive branches, comparisons, arithmetic, text and dependencies after editing. | Local calculation scripts only. Phases 134–135 extend local functions, dates, finance and selected paths. |
| 129. Ligatures | Tests place a combining accent on the last component of a GSUB ligature, including recovery from a truncated GPOS table. | Contiguous same-font letter sequences up to eight BMP characters. No general contextual substitution engine. |
| 130. Time stamps | OpenSSL fixtures exercise document and signature timestamps in .NET, Chromium and WebKit. Unit tests alter content and signature bytes and reject future authority times. | SHA-2, RSA and a single SHA-256 ESSCertIDv2 binding. Browser checks integrity only. |
| 131. Revocation | Direct CRLs cover the complete certificate chain. Tests distinguish a revoked signer from an unaffected TSA and exercise missing, damaged, truncated and stale evidence. | Explicit .NET inputs. Phases 138–139 add offline OCSP and embedded evidence. Partitioned lists and delta CRLs remain unsupported. |
| 132. FormCalc loops | Tests iterate repeated rows in both directions, assign local variables, reject writes to other fields and bound infinite loops. | At most 1,024 iterations per loop within the document budget. |
| 133. Pair positioning | Tests check X and Y placement and horizontal advance for both glyphs in a pair, including the following origin. | Unhinted horizontal text. Vertical advances and device corrections are skipped. |

The isolated Release run on 13 December 2026 passed 805 unit tests, including 353 Docling cases, both Lab browser cases and the converter AOT smoke test. All 166 corpus inputs passed, including six signed or timestamped PDFs. Maximum per-page mean absolute RGB error across the six synthetic comparisons was 0.306 in Chromium and 0.644 in WebKit. Both browsers retained 348 outlined words and matched all 72 comparable line edges in the local résumé. The optimized Lab module measured 8,753,375 bytes before transport compression.

### PDF forms, integrity and text layout, phases 119–127

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 119. Form export | Reopen two incremental saves with Unicode text, list values and checkbox states. Browser tests download a PDF and reopen it in a fresh worker. qpdf checked both a classic and an object-stream source after saving. Poppler rendered the same updated label in both copies. | Earlier values remain in the file. The viewer regenerates text appearances. No signed or encrypted output, XFA write-back or redaction. |
| 120. Signature integrity | Test a detached CMS fixture, change the body, damage the signature, truncate its DER header and append uncovered bytes. The browser differentiates integrity and identity. | Single issuer-and-serial signer. The default reader skips path validation. Phase 126 adds explicit roots. |
| 121. XFA layouts | Tests cover absolute coordinates, captions, named bindings, options, checks, horizontal wrapping, repeated vertical groups and explicit page breaks. | A subset of the template and data packets. Phase 124 adds numerical calculations. External data remains disabled. |
| 122. Field typography | Synthetic TrueType fonts test horizontal advances, both GPOS pair formats, malformed lookups, a Latin ligature, Arabic initial forms and the non-joiner. | Generated fields only. Phase 125 adds selected anchors. Complex scripts and full bidirectional layout remain incomplete. |
| 123. SHA-2 signatures | Three OpenSSL-generated fixtures cover SHA-256, SHA-384 and SHA-512 with and without signed attributes. | RSA PKCS#1 v1.5 with a supported modulus and exponent. Full PAdES validation remains outside scope. |
| 124. XFA calculations | Tests cover dependencies, repeated invoice lines, decimal rounding, edits, failed inputs, division by zero, cycles, blocked JavaScript and nesting limits. The Lab shows recalculated totals and warnings. | Numeric FormCalc subset for standalone templates. No write-back or general scripts. |
| 125. Combining marks | Synthetic TrueType tests check base anchors, stacked marks, pen position and fallback on truncated GPOS data. | Regenerated fields, design coordinates and nonspacing marks. Device corrections and mark-to-ligature placement remain unsupported. |
| 126. Signer paths | An OpenSSL fixture with an intermediate CA exercises explicit roots, a different key with the same subject, date checks, uncovered bytes and damaged content. Duplicate signature names invalidate ambiguous results. | Opt-in .NET X509Chain. No revocation, timestamps, identity or legal validation. |
| 127. Certificate comparison | Lab tests exercise malformed, mismatched and matching fingerprints and clearing on a new document. | Browser comparison requires an independently sourced SHA-256 certificate fingerprint. No CA trust store in the Lab. |

The 13 December 2026 isolated Release run passed 798 unit tests, including 346 Docling cases, both Lab browser cases and the converter AOT smoke test. All 164 corpus inputs passed, including four signed documents. The maximum per-page mean absolute RGB error across six generated visual fixtures was 0.306 in Chromium and 0.644 in WebKit. The local résumé retained 348 outlined words and 72 comparable line edges. The optimized Lab module measured 8,680,059 bytes before transport compression.

### PDF rendering and forms, phases 108–118

| Phase | Acceptance and evidence | Limits |
| --- | --- | --- |
| 108. Glyph edges | Embedded and fallback outlines use linear scan coverage. The visual comparison measures the result at screen resolution. | Unhinted outlines still vary from browser rasterization. |
| 109. Standard faces | All 14 fallback faces match embedded controls within one channel level. The generator handles exponential notation in widths and indexes both symbol fonts by name. | Supplied faces and embedded fonts take precedence. |
| 110. Ligatures and reading direction | Tests cover GSUB ligature coverage formats 1 and 2, malformed tables and mixed Hebrew, digits and Latin text in a generated widget. | Exact ligatures within one PDF code and basic field order only. Contextual shaping and general Unicode bidi remain open. |
| 111. JBIG2 | A type 53 size table decodes the same pixels as table A. A second dictionary reuses retained refinement statistics. | Bounded tables and compatible bitmap contexts only. |
| 112. JPEG 2000 | Raw and boxed test streams cover straight and premultiplied opacity, CDEF, an RGB matrix ICC profile and extended JSON. | Trailing alpha, supported gray and RGB profiles, existing packet limits. |
| 113. Tiling patterns | Overlapping translucent red and blue marks reproduce the expected RGBA row on paper after a JSON round trip. | Normal blending inside the tile. |
| 114. PDF forms | Tests cover edited text, choices, checkbox state, locked controls and validation. Both browsers reopen an edited value and sample the regenerated PNG. | Editable snapshot of an unencrypted PDF. No PDF writer. |
| 115. XFA | Repeated indexed dataset paths bind to AcroForm. A standalone top-to-bottom text template flows onto a second page and excludes a password control. | Selected named text fields only. Scripts, calculations, complex bindings and arbitrary layouts remain unsupported. |
| 116. PDF revisions | The reader counts incremental updates, compares a signature gap with its hex contents and checks the SHA-256 digest against an independent concatenation. | Describes original byte coverage. No CMS verification or trust evaluation. |
| 117. Render memory | A repeated image at two scales matches a region rendered separately. The renderer reuses up to 8 MiB of decoded buffers per render. Font literals use UTF-8 data. | Full source images can still require decoding. |
| 118. Visual fixtures | The optional extended corpus generates four typography pages and one translucent pattern in addition to the stroke reference. The runner reports each page, the maximum and a weighted mean. | Results describe the inputs and resolutions tested. |

The 13 December 2026 Release run used the same 91 inputs and 254 pages as the preceding fine-rule check. The reference was PDF.js 6.5.438 with all four asset directories and three Poppler comparisons. Each engine improved on 226 pages and was unchanged on 28. No page exceeded the threshold of 10. The local résumé was the page with the highest remaining error. It retained 348 outlined words and all 72 comparable line edges were within one point.

| Engine | Pixel-weighted mean absolute RGB error / 255 | Résumé mean / 255 | Pixels with a channel error over 32 |
| --- | ---: | ---: | ---: |
| Chromium | 0.983 → 0.374 | 2.714 → 2.144 | 586,297 of 539,433,504 |
| WebKit | 0.879 → 0.101 | 2.626 → 1.907 | 49,219 of 539,433,504 |

The separate six-page generated set passed with a per-page threshold of 1 in both browsers. Its highest means were 0.306 and 0.644. The Times sheet exposed a parsing error in widths written as `1e3`. Correcting it brought the sheet from 4.109 to 0.258 in Chromium and from 3.943 to 0.048 in WebKit.

The isolated build with the committed Dnet.Image sources passed 782 unit tests including 330 Docling tests, both Lab browser cases, the AOT smoke test, 160 conversion inputs, the 104-file API check and the third-party and forbidden API checks. A standalone package consumer rendered the local résumé to PNG. The optimized Lab module measured 8,331,087 bytes before transport compression. Embedding the additional faces increases download size. Using UTF-8 data for the font literals reduced the intermediate 10,973,100-byte build.

### Fine PDF rules at screen resolution

The Lab and the standalone C# renderer use the same minimum pen width at
the selected zoom. Tests cover a grid at three scales, nonuniform transforms,
near-parallel axes under shear, clipped translucent dashes across tiles and
widget underlines. Chromium and WebKit inspect the ink and the adjacent paper
in the exported PNG. The isolated Release run passed 754 unit tests including
302 Docling cases and both Lab browser cases.

The [visual comparison](../../tools/e2e/docling-corpus/README.md#local-pdf-rendering-comparison)
used the same 91 inputs as the preceding check, with PDF.js 6.5.438 and the
three independent Poppler references. Each browser completed all 254 pages.
Mean absolute RGB error decreased on 28 pages and stayed unchanged on the
other 226. Values below are on a scale of 0 to 255. The overall mean is
weighted by pixel count.

| Engine | Technical PDF page 137 | Page 144 | Overall mean | Highest remaining page mean |
| --- | ---: | ---: | ---: | ---: |
| Chromium | 8.086 → 0.714 | 6.736 → 0.704 | 1.066 → 0.983 | 2.714 |
| WebKit | 8.058 → 0.623 | 6.721 → 0.623 | 0.964 → 0.879 | 2.626 |

The local résumé retained the same pixel error, 348 positioned words and
72 comparable line edges within one point in both engines. Results describe
the tested screen resolutions. Fine lines can look heavier than their
geometric width when zoomed out.

### Regression checks after phase 103

The second run used the same 91 inputs, PDF.js 6.5.438 assets and PNG resolution
as phase 103. The comparison below keeps only the 251 pages with a working
PDF.js image reference in both runs. The mean is weighted by pixel count.
The last column counts pixels where at least one channel differs by more than 32.

| Engine | Previous mean / 255 | New mean / 255 | Pages above 10, before → after | Pixels above 32, before → after |
| --- | ---: | ---: | ---: | ---: |
| Chromium | 5.739 | 1.066 | 41 → 0 | 4.10% → 0.84% |
| WebKit | 5.664 | 0.964 | 40 → 0 | 4.09% → 0.39% |

PDF.js reported a decoding error on three JBIG2 Huffman fixtures and returned
blank canvases. The [comparison tool](../../tools/e2e/docling-corpus/README.md#local-pdf-rendering-comparison)
now flags such pages. With `PDF_POPPLER=pdftoppm` the three images matched
the independent reference exactly in each browser. Without a second renderer
the missing reference produced an explicit failure in a separate check.

A technical PDF contained Windows symbol maps for embedded text faces and
unembedded Courier in its tables. Page 9 recovered embedded outlines for
822 of 822 words. The four Courier styles are checked against the same
CFF faces embedded in test documents. The largest remaining difference was
page 137 of that document, at 8.09 in Chromium and 8.06 in WebKit. This is
a local regression corpus with related inputs and limited form coverage.

The isolated Release run with the committed Dnet.Image dependency passed 747 unit
tests, both Lab browser cases and the AOT smoke case. The widget cases cover
inherited text and style, stale appearances, password exclusion, multiline and
comb layout, choice labels and scrolling, radio marks and captions. The browsers
also check field pixels. The separate conversion corpus passed 160 documents
with 11 references. Both browsers retained 348 positioned words and all 72
comparable line edges within one point on the local résumé. A package consumer
exported a 1191 × 1684 PNG.

### PDF rendering through phase 103

The isolated Release run with the committed Dnet.Image dependency passed 735 unit tests
(283 Docling), both Lab browser cases and the AOT smoke case. The conversion corpus
covered 160 files with 11 Rust references. A .NET 10 application consuming only
the local rendering package and its transitive dependencies exported a 1191 × 1684 PNG.

The separate local visual run used PDF.js 6.5.438 with standard fonts, CMaps,
Wasm codecs and ICC assets. The 91 inputs included the stroke fixture, 64 generated
documents from one family, a résumé, a long technical PDF and 24 focused fixtures.
Both engines rendered all 254 pages. The comparison used measurement mode.
A separate zero-tolerance run correctly failed on the stroke fixture.

| Engine | Mean absolute channel error out of 255, weighted by pixels | Pixels with any channel error above 32 | Pages with mean error above 10 |
| --- | ---: | ---: | ---: |
| Chromium | 5.740 | 4.10% | 44 |
| WebKit | 5.664 | 4.09% | 43 |

Three tiny JBIG2 fixtures have particularly large differences relative to their
area. A matching page count does not establish visual parity. The résumé retained
348 positioned words and all 72 comparable line edges were within one point.
Its pixel error depends on the reference assets and browser.

### PDF rendering through phase 93

The [local pixel comparison](../../tools/e2e/docling-corpus/README.md#local-pdf-rendering-comparison)
uses a 900 × 1200 synthetic page. With PDF.js 6.5.438 as the reference,
the count of pixels with any RGB channel differing by more than 32 fell
from 31,197 to 108 in Chromium and from 31,272 to 163 in WebKit. These
figures apply to the stroke fixture. Browser tests also check individual
colors in masks, overlaps, corners, reduced images and fallback text.

### Phase 90 validation

The isolated Release run passed 708 unit tests, including 256 Docling tests.
The Lab ran in Chromium and WebKit with a 5,799,016-byte AOT module.
The corpus runner checked 416 files including 11 Rust references and imported
412 Python models with no failures. Python Docling 2.158.0 validated the 412
standard JSON exports. The optional Office heading profile matched trimmed
Markdown on all 66 DOCX, 65 XLSX, 64 PPTX and 65 PDF examples. The Office and
PDF sets are mostly generated from repeated layouts. Two additional inputs
cover Word heading levels and a workbook with multiple sheets.

Across all 412 inputs the default export matched 137 exactly. The Office profile
matched 267, with 99.53% word precision and 99.63% recall. Most Markdown sources
retain syntax that Python normalizes. This comparison measures text and JSON.
It does not certify pixel fidelity or a complete implementation of Office or PDF.

### Earlier release measurements through phase 82

On 13 December 2026 the isolated Release suite passed 683 unit tests, including 231 Docling tests, both Lab browsers and the converter smoke test. The final Lab module was 5,604,119 bytes before compression, down from 5,933,660. Brotli output decreased from 1,718,811 to 1,341,996 bytes. The extra CMap payload is fetched only if needed. The 4,195,122-byte synthetic PDF allocated a median 48,352 bytes to reach the first page from a seekable stream.

Python Docling 2.158.0 and Dnet.Docling compared 410 unique inputs, including 256 generated examples. All 410 Python models passed C# import and extended JSON round trips. Python validated all 410 standard C# exports. Exact trimmed Markdown matched on 137 files. Aggregate word precision was 99.43% and recall was 99.62%. The 65 digital PDFs and 64 presentations matched exactly on these fixtures. Excel sheet headings, escaped HTML entities and Markdown formatting contribute to differences elsewhere.

### PDF viewer and color calibration

The lab no longer ships PDF.js. The browser receives RGBA buffers one at a time. Navigation discards obsolete responses, and the original file link is revoked on replacement. Before edits and PNG preview share a renderer, so the overlay is useful for inspecting corrections and font variations. It cannot establish independent rendering fidelity.

For unprofiled DeviceCMYK, phase 70 used a synthetic grid of 6,561 solid patches. Each ink took values 0, .05, .15, .25, .4, .55, .7, .85 and 1. The reference was the center pixel of each 8 × 8 patch rendered by the phase 69 viewer (PDF.js 6.5.438, Chromium). For each RGB channel, fit the difference from 255 by least squares with four linear terms, their squares and all six pairwise products. Weight samples with all inks below .21 by ten and remaining binary corners by four. Round coefficients to tenths. Embedded profiles retain priority.

A separate 2,000-patch PDF used four successive values per patch from a Park–Miller generator starting at 1, multiplying by 16807 modulo 2147483647 and dividing by the modulus. With five fractional digits per operand, the mean absolute channel error against the saved reference fell from 14.66 to 1.09 on a 0–255 scale. The 95th percentile fell from 36 to 3 and the maximum from 89 to 10. These measurements describe agreement with the reference viewer. Physical print colors depend on the printing process.

On the one-page local résumé, the initial C# canvas measured 1,786 × 2,526 pixels. Against independent phase 69 reference images at that same size, mean absolute red-channel error was 1.48 in Chromium and 2.42 in WebKit. At the standard PNG size of 1,273 × 1,800 pixels the errors fell from 3.16 to 2.08 and from 3.24 to 2.13 respectively, using the same browser to scale the saved reference. These measurements cover a single file. Font hinting, unembedded glyphs and unsupported artwork can still differ.

### CMap data

Regenerate the packed C# tables and Adobe notices with `node tools/build-docling-cmaps.mjs <directory>`. Supply a directory containing clones of [cmap-resources](https://github.com/adobe-type-tools/cmap-resources) and [mapping-resources-pdf](https://github.com/adobe-type-tools/mapping-resources-pdf). The generator reads pinned revisions and emits the license alongside the tables. Update their hashes in `third-party.json` after intentional changes. With both clones checked out at the pinned revisions, run `dotnet run --project tools/e2e/docling-cmaps -c Release -- <directory>` to compare all 2,569,574 source codes and 113,496 CID strings against the original text files. The library and normal build do not require these checkouts.

### JBIG2 reference checks on 13 December 2026

Poppler and MuPDF agree with the decoder on all 296 pixels of the 37 × 8 Annex H region. For synthetic refinement data the two readers sometimes differ. The prediction tests follow [T.88 section 6.3.5.6](https://www.itu.int/rec/dologin_pub.asp?id=T-REC-T.88-200002-S%21%21PDF-E&lang=e&type=items#page=36). A typical row skips a pixel only when its full 3 × 3 reference neighbourhood is uniform. In the 8 × 4 template 1 regression with payload `4fe9d7d590ffac`, row 1 is typical and only columns 3 and 7 qualify, using zero-based coordinates. The C# output is `841cb844`. Poppler returned `a4605024` and MuPDF returned `841c3844` when using the page as the reference. The suite also includes separate mixed rows that match MuPDF and uniform rows that match both readers.

## Validation on 12 December 2026

### Phases 50–65

An isolated Release build of this branch passed 580 unit tests, including 128 Docling cases, both Chromium and WebKit lab tests and the AOT smoke test. All 160 documents passed the corpus checks, including the eleven reference files and two local PDFs. The private PDFs remain outside the repository. Both the shared preview version and local 0.1.0 package candidate passed the packaging and consumer checks.

Four synthetic JPEG 2000 inputs with reversible coding reproduced all source samples. In four additional irreversible cases, including a rate-limited RGB input, the largest difference from OpenJPEG 2.5.4 was one intensity level out of 255 per channel. This is a measurement on those inputs only.

On the one-page résumé both engines used embedded outlines for 348 of 348 words. All 72 comparable lines matched the PDF.js horizontal edges within one point. Rasterization still differed. Mean absolute red-channel error was 4.22 in WebKit and 5.65 in Chromium on the same downsampled comparison as phase 49. The local password probe also passed nine cases in each engine at a 390-pixel viewport width.

With the 4,195,122-byte synthetic PDF already loaded, first-page enumeration allocated a median of 14,704 additional bytes on .NET 10. This excludes fixture creation and the input array. The optimized DnetDocLab module grew from 5,089,705 to 5,242,302 bytes, or from 1,246,007 to 1,278,980 bytes with Brotli.

### Phase 49

The isolated Release run passed 561 unit tests, including 109 Docling cases and 13 password cases. A separate local comparison used AES-256 copies produced in memory with qpdf. Each of the two source documents was processed with generated object streams, without object streams and with linearization. All six conversions preserved Markdown, word positions, per-word glyph counts and image bytes. The résumé retained 348 positioned words and its embedded image. The other sample retained 93 positioned words. Neither local document is a test fixture.

Both browser suites passed against the AOT build. A separate 390-pixel viewport run opened all nine encrypted fixtures in Chromium and WebKit. Each viewer showed the original page. Eight cases allowed conversion, and the restricted user account could view the original only. The Latin password fixture includes both ñ and the euro symbol. The legacy viewer bridge translates the supplied password to PDFDocEncoding only when the C# reader identifies revision 2, 3 or 4.

The lab module grew from 3,648,918 to 5,090,139 bytes, or from 786,581 to 1,245,952 bytes with Brotli. The converter smoke application only calls the ordinary conversion API. Its AOT module grew from 2,830,202 to 2,930,507 bytes. The local package and symbol comparison, external consumer, API reference, guides, forbidden API, third-party and 154-document checks all passed.

### Phases 35–48

The isolated Release run with the committed Dnet.Image library passed 548 unit tests including 96 Docling cases, both Chromium and WebKit lab tests, the AOT smoke test, the 103-file API check and the forbidden API and third-party checks. The browser module measured 3,648,918 bytes and 786,581 bytes with Brotli. The local package and symbol comparison passed, followed by a successful consumer run.

Of the 154 inputs checked locally, 147 came from the repository documentation, five were synthetic documents with expected Markdown and two were additional local PDFs. All 154 passed the consistency checks. The five reference outputs matched both C# and docling.rs-wasm 2.100.1 after normalizing line endings. Only the synthetic documents and their reference outputs are checked in as fixtures.

The résumé check again found embedded outlines for 348 of 348 words and matching horizontal bounds for 72 of 72 comparable lines in each browser. Red-channel differences against PDF.js were 4.22 in WebKit and 5.65 in Chromium on the same measurement as phase 34. A separate local TrueType font yielded 73 of 73 character outlines. Moving the weight axis to its maximum changed the first point of all 73. Both browsers showed the width, optical size and weight controls.

### Text rendering, image placement and color selection

The isolated Release build with the committed Dnet.Image library passed 527 unit tests, including 75 Docling cases. The Chromium and WebKit lab tests, AOT converter smoke test, 103-file API check, forbidden API check and third-party check passed. The lab module measured 3,424,060 bytes and 747,429 bytes with Brotli.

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

The browser fixture now compares 15 RGB blend swatches to independent browser canvas composites within four intensity levels per channel. For SoftLight, both browsers check the C# pixel against the [W3C formula](https://www.w3.org/TR/compositing-1/#blendingsoftlight) for backdrop RGB (51, 153, 204) and source RGB (204, 102, 51). The expected result is (89, 141, 180). The WebKit canvas reference differed by up to 14 levels during validation. Pixel tests also check the overlap of two opaque shapes inside a half-opacity group and distinguish Multiply over an isolated backdrop from Multiply over blue.

A separate local PDF with an OpenType STIXGeneral font yielded 73 of 73 glyphs including accented Latin characters. Chromium and WebKit rendered the four text runs with embedded outlines. The test did not add a font or private PDF to the repository.

### Embedded fonts and vector paths

The Release build with the committed Dnet.Image library passed 507 unit tests including 55 Docling tests, both lab browser cases, the converter smoke test, API generation checks and the forbidden API and third-party checks. The module measured 3,169,173 bytes and 690,469 bytes with Brotli. The conversion harness returned the same three output digests as the previous run.

The synthetic PDFs exercise TrueType ligatures, transformed contours, compound glyphs, broken and cyclic fonts, nested clipping and compound fills. Chromium and WebKit check pixels inside a letter and its counter, a clipped image and a frame with a hole. All 348 words of the local résumé used embedded glyphs in both browsers. Glyph coverage measures the availability of outlines and does not guarantee identical antialiasing or color handling.

### Phases 10–19 baseline

The advanced changes passed 504 unit tests including 52 Docling tests, both DnetDocLab browser cases and the AOT smoke test in an isolated checkout with the committed Dnet.Image library. All 103 generated API files were current. The forbidden API and third-party checks passed.

On a local one-page résumé, Chromium and WebKit exposed 348 selectable words, seven headings and one image. The horizontal edges of all 72 comparable text lines agreed with PDF.js within one point. This check covers text positions on one document. It does not measure glyph shape or pixel fidelity. The private document is excluded from the test suite.

### Navigation and outline baseline

The PDF metrics, navigation and outline updates passed 494 unit tests, both DnetDocLab browser cases and the AOT converter smoke test in an isolated checkout. The generated API check passed for 103 files.

The outline tests cover physical page order, nested bookmarks, named and direct destinations, cropped coordinates, cyclic references and extended JSON round trips. Chromium and WebKit navigate from the extracted view to a named position on the original PDF, then back to the cover in the expanded viewer. A Markdown heading after the 300th block remains reachable.

### Initial nine phases

A clean export of the selected changes, excluding the separate Dnet.Image edits, passed 484 unit tests including 32 Docling cases. The converter smoke test exercised both Chromium and WebKit. Two lab cases ran under a strict policy, one per browser. The generated API reference check passed for 103 files. The Docker smoke check verified the lab route, worker policy, JavaScript and WebAssembly types, and Brotli response.

The seven built-in TXT, Markdown, CSV, HTML, AsciiDoc and EML cases matched the pinned Rust converter after line-ending normalization. They are small regression fixtures. Known differences remain on the Teide image reference and the short Chromium PDF described in the [lab guide](../../samples/DnetDocLab/README.md).

## Reproducing the measurements

Run these commands from the repository root with the pinned SDK and Playwright installed.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release
tools/e2e/docling/run.sh
samples/DnetDocLab/test.sh
dotnet run --project tools/e2e/docling-perf -c Release
node tools/e2e/docling-corpus/check-reference.mjs
dotnet run --project tools/e2e/docling-corpus -c Release -- docs tools/e2e/docling-corpus/samples
tools/check-docling-package.sh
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

The Release DnetDocLab AOT module grew from 2,338,876 to 3,091,242 bytes and from 519,078 to 676,069 bytes with Brotli at the smallest-size setting. These figures exclude the JavaScript runtime and optional PDF.js and Rust modules. The latter load only when the corresponding feature is requested.
