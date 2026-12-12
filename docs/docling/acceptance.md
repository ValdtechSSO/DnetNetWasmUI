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

## Validation on 12 December 2026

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

The final Release Docling Lab AOT module including the Photon integration measured 2,338,876 bytes and 519,078 bytes with Brotli at the smallest-size setting. This figure excludes the JavaScript runtime and the optional PDF.js and Rust modules. The latter load only when the corresponding feature is requested. The earlier, smaller three-format prototype is a different workload.
