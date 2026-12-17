# Dnet.Pdf implementation ledger

Starting point `db5f2e1`. Existing Docling extraction, rendering, form revisions and archive evidence checks and Dnet.Image.Pdf generation are inherited. Count only new public operations here. A phase stays partial until its outstanding scope is independently checked. Reopen a passing case only with a failing fixture, a newly agreed requirement or a named metric and baseline. Record the change and outcome in this file. Keep unsupported inputs explicit.

## Second pass on 17 December 2026

Base commit `1df9e4d`. Each row records a new acceptance case. The first-pass evidence below remains the baseline. A passing case stays closed unless a reproducible failure, changed requirement or explicitly selected measurement justifies reopening it. Remaining boundaries are separate work.

| Phase | New evidence | Remaining boundary |
| --- | --- | --- |
| 01 Objects | Escaped names, duplicate aliases, nonzero generations and mismatched references are exercised. RebuildIndex restores an unsigned classic file missing its final startxref and EOF. qpdf and PDFium reopen the result. | Multiple revisions with nonzero generations, lost objects and ambiguous trailers are rejected. |
| 02 Save | PreserveNumbers round-trips sparse IDs with a free list. qpdf accepts a rewrite after page removal. | Rewritten generations normalize to zero. A rewritten file has new physical offsets. |
| 03 Pages | Selected form widgets and their resources follow their pages. Merging matching flat Dnet.Pdf forms works. Duplicate names fail before mutation. | Nested fields, incompatible form resources, tags, layers and XFA imports are rejected. |
| 04 Layout | Aligned, justified, bold and colored boxed paragraphs check fit before painting. Weighted cells wrap across pages with repeated headings. Tagged exports use actual TrueType advances. | No automatic bidirectional shaping or general rich-text reflow. |
| 05 Lab | Reusable PdfViewer, wrapped page search, substring replacement, undo and redo with a shared limit of 12 snapshots and 32 MiB. Browser checks include keyboard redo, branching and mobile width. | Viewer state and rendering are reusable. The toolbar remains specific to the sample. |
| 06 Review | Reply targets survive an incremental round trip. Parent removal is blocked until replies are removed. | XFDF exchange covers field values only. Annotation interchange is separate. |
| 07 Forms | Checkbox appearances, choice widgets, selected-page XFDF fill, duplicate field and DTD rejection. qpdf accepts the subset revision. | Flat scalar values only. No XFA designer or script execution. |
| 08 Content | Bounded substring replacement within WinAnsi Type 1 and TrueType strings including TJ arrays and quote operators. Tests preserve kerning offsets, other arrays and unrelated pages. | No cross-string replacement, reflow or removal of historical copies. |
| 09 Optimize | Three equal RGB payloads, two at 64 × 64 and one at 32 × 128, save over 12,000 bytes. Decoded page pixels match on all three pages. qpdf linearized input rewrites successfully. | Sharing requires matching parameters and exact Flate bytes. The writer does not produce linearized output. |
| 10 Protection | FindWords suggests review boxes. MaskedDocument rasterizes all pages. Pixel checks cover 0, 90, 180 and 270 degrees and compare an untouched page. | Discovery is limited to extracted words. Visual review is required. Text, structure and signatures are discarded. |
| 11 Signatures | Two detached approvals and a subsequent RFC 3161 document timestamp preserve earlier prefixes. OpenSSL checks the local TSA token. Docling checks integrity and coverage. All ten signed corpus documents remain read-only in ordinary editing. | Test keys are ephemeral. Issuance, trust, revocation policies and end-to-end PAdES-LTA conformance remain external. |
| 12 Standards | veraPDF 1.30.4 passes three generated fixtures, raster PDF/A-2b, tagged PDF/A-2a and PDF/UA-1. PDFium recovers accented, Greek and euro text in the two embedded-font copies. | These are file-specific machine checks. Review font permissions, language, reading order and visual semantics. No general conversion to PDF/UA or PDF/X. |
| 13 OCR | SearchableDocument preserves blank results and honors cancellation. A locally trained template recognizer reads scaled scan digits and reports identical glyph templates as ambiguous. | Separated, high-contrast symbols in known typefaces only. General recognition still needs a provider. |
| 14 Interoperability | 21 generated files passed qpdf plus the encrypted copy with a reader password. PDFium checked repair, linearized input rewrite, masks, tagged text, page counts, OCR and the timestamped document. | Controlled corpus. No extrapolation to arbitrary PDFs or public trust stores. |

The Release solution built with zero warnings and errors. All 1,644 unit tests passed, including 33 PdfDocumentTests. Chromium and WebKit passed the AOT lab scenario. All five launcher tests passed. The generated API check covered 120 files and the forbidden API scan passed. The published lab WASM measured 6,951,417 bytes before HTTP compression. PDFium independently located each of the five original digits and confirmed that the corresponding center pixels in the reviewed copy are black.

The initial corpus inventory counted eleven PDFs. Ten are signed and the eleventh is an unsigned report. The test now checks the signed set for write protection and separately rewrites the report. The same allocation workload still reports 177,344 bytes for Save() and 9,720 for Save(Stream.Null). No further optimization pass was opened for that measurement.

## First-pass scope at `1df9e4d`

| Phase | Acceptance case | Baseline status |
| --- | --- | --- |
| 01 Objects | Inspect catalog, pages, revisions and inherited geometry | Partial. Bounded reads from byte spans and seekable streams, object keys, references, encoded streams and inherited boxes. Reuses Docling. No general repair, nonzero generations or escaped dictionary keys. |
| 02 Save | Reopen full and incremental output, preserve the original prefix | Partial. Full and incremental round trips. Reject signed inputs and linearized append. No preservation of physical object numbering on rewrite. |
| 03 Pages | Merge, split, move, rotate and crop with shared resources | Partial. Assembly, duplication, internal links, flat bookmarks, attachments and bounds. Reject forms, tags, layers and dangling page destinations when importing. |
| 04 Layout | Paginate a report, repeat table headings and page numbers | Partial. Latin-1 Courier reports with wrapping and repeated headers. No rich layout or auto-sized cells. |
| 05 Lab | Run C# in a browser and download edited pages | Partial. AOT worker and six-sample launcher on port 8770. One undo. No reusable viewer component yet. |
| 06 Review | Persist and reopen standard annotations | Partial. Notes, highlights with explicit appearances, links and removal. No threaded review or XFDF. |
| 07 Forms | Create a form and fill it | Partial. Create text widgets, fill with existing Docling revision writer and flatten visible pages to images. No general designer or new XFA engine. |
| 08 Content | Edit page marks and save a new document | Partial. Draw selectable text, images, clear page marks and replace complete WinAnsi Type 1 Tj operands. No general paragraph reflow. |
| 09 Optimize | Reduce repeated streams and measure sizes | Partial. Flate when smaller, exact repeated page command sharing, reachable-object rewrite and shared resources within an import. No linearization. |
| 10 Protection | Encrypt output and remove sensitive content from an exported copy | Partial. AES-256 R6 output on .NET and single-page raster mask. No automatic discovery of sensitive material. |
| 11 Signatures | Verify detached signature byte coverage | Partial. Detached CMS callback with one invisible field. No timestamp issuance, multiple signatures or PAdES certification. |
| 12 Standards | Report specific document issues without certifying conformance | Partial. Generate tagged headings and paragraphs with MCIDs, a parent tree, language and XMP. Check geometry, title, language, tags, XMP, actions and output intent. No PDF/A, UA or X certification. |
| 13 OCR | Consume local recognition results on a scan | Partial. Grayscale and threshold input, provider bounds, one-page searchable export. Provider must supply recognition. |
| 14 Interoperability | Compare independent readers, AOT, resources and failure paths | Partial. qpdf, PDFium, OpenSSL, .NET and two browser engines on controlled inputs. No market-wide compatibility claim. |

## Design inputs

[Ben Bowen's TinyFFR notes](https://benbowen.blog/post/advanced-csharp-used-to-make-tinyffr) and [TinyFFR](https://github.com/Egodystonic/TinyFFR) suggest spans, bounded reuse and caching. Keep ownership explicit. Do not retain native pointers or pin the WASM heap. Validate any speed claim against the same input and build.

## First measured run

- P01–P04 and P06–P13. Nine PdfDocumentTests passed. The mixed sample keeps an external PDF fixture and a generated report separate.
- P05. Upload initially depended on a file chooser click. Set the default operation to open and test upload directly. A malformed header caused a managed exception diagnostic in both browsers. Reject it before the worker. Chromium and WebKit then passed the full edit, undo, download, reopen, invalid input and mobile checks.
- P14. The three-page 36,504-byte report allocated 177,336 managed bytes per byte-array save and 9,712 when streamed to Stream.Null. Five warmups and 30 measured saves on .NET 10. Stream.Null excludes destination storage and I/O. Compare allocation only. This is a baseline, not a before/after speedup.
- qpdf read the report, object-stream revision, compact copy, filled form, masked image, search layer, encrypted and signed copies. PDFium checked rotation, search text and mask pixels. OpenSSL supplied temporary detached CMS. Docling verified integrity and whole-file coverage. No key or certificate is saved in this repository.

## Verification on 17 December 2026

| Change | Evidence | Reopen only when |
| --- | --- | --- |
| P01–P03 input and assembly | Stream origin, bounds, cancellation, incremental prefix, geometry, binary attachments and remapped destinations pass. | Another reference format or a failing fixture is available. |
| P04–P05 reports and preview | Repeating headers and page counts pass. The preview previously inherited the converter's empty-text failure. A blank page now renders as white and extracting it still reports no content. | A supported visible page differs, or the document layout specification changes. |
| P06–P09 editing | The compact writer shares identical commands after comparing the bytes. A test replaces one copy and verifies that the other keeps its original text. Flate, notes, highlights, fields, multiple-page flattening and cancellation pass. | New font encodings, field types or measurable output targets are selected. |
| P10–P13 protection and access | The provider fixture supplies recognition results. PDFium checks searchability and rendered mask pixels. qpdf reads the tagged document and Docling recovers the heading, paragraphs and parents. | New independent evidence or a defined compliance profile is available. |
| P14 integration | 1,626 unit tests passed, including 15 PdfDocumentTests. Chromium and WebKit passed the AOT edit and download flow. All four launcher tests passed. A standalone package consumer rendered a rotated page at 842 × 595. | Any check fails or the supported runtime changes. |

The full Release solution built with zero warnings and errors. After adding blank-page handling the affected projects were rebuilt and retested. The final lab WASM measured 6,916,231 bytes before HTTP compression. The same allocation workload measured 177,344 bytes for Save() and 9,720 for Save(Stream.Null). This small difference against the first run is recorded without reopening the metric. The comparison excludes stream destination storage and is not a browser heap benchmark.

## Reproduction

Run from the root with the repository SDK, browser test dependencies, qpdf and OpenSSL 3 with CMS and timestamp support. Set `DNET_VERAPDF` to an absolute veraPDF CLI path with Java available to enable all three external profile checks. Without this variable the harness generates the files and skips profile validation. Pass an absolute Python interpreter with pypdfium2 to enable the additional independent reader. Omit the argument for the qpdf and OpenSSL checks alone.

```sh
dotnet build DnetNetWasm.slnx -c Release
dotnet test tests/Dnet.NetWasm.UnitTests -c Release
samples/DnetPdfLab/test.sh
python3 -B tools/e2e/test_run_samples.py
dotnet run --project tools/e2e/pdf -c Release -- "$(command -v python3)"
dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release -- --check
```

The optional desktop harness creates temporary signing and timestamp certificates and deletes the temporary directory on exit. Test-only credentials never protect user files. The browser build has no qpdf, OpenSSL, Python or external OCR dependency. The packages need the matching Dnet.Docling build because the PDF object index is shared internally.
