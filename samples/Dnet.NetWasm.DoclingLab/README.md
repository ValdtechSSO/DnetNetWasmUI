# Docling Lab

A standalone browser sample for [Dnet.Docling](../../src/Dnet.Docling/README.md).
A Web Worker loads the C# NetWasm AOT module. Files stay in memory in the browser.
Opening another file terminates the previous worker, including a conversion still in progress.

## Run locally

From the repository root, run

```sh
dotnet publish samples/Dnet.NetWasm.DoclingLab -c Release
python3 tools/e2e/serve_static.py samples/Dnet.NetWasm.DoclingLab/bin/Release/net10.0-netwasm/publish 8769
```

Open [Docling Lab in Spanish](http://127.0.0.1:8769/) or [in English](http://127.0.0.1:8769/?lang=en).
The VS Code F5 task also serves the lab on port 8769.

## Inspect a conversion

1. Open a file up to 32 MiB in any [supported format](../../src/Dnet.Docling/README.md#readers). Dropping multiple files opens a batch.
2. PDF files open directly in **Original PDF**. The local [PDF.js viewer](../../tools/e2e/docling/viewer/THIRD-PARTY-NOTICES.md) renders the source bytes independently of the C# converter. Use the page arrows, zoom, **Expand** or **Boxes** to inspect the document. The optional rectangles show estimated block locations. **Extracted** switches to the reader's text and images in reading order. Other formats open in that reconstructed view. It shows up to 20 embedded raster images within an 8 MiB budget and never follows document URLs.
3. Switch to **Blocks** for roles and page numbers. In **Chunks**, choose simple word windows, hybrid word budgets or UTF-8 byte tokens. Apply a limit and overlap to the existing document. Hybrid results expose retrieval IDs, source ranges and unit counts.
4. Copy or download the selected view. The block and chunk downloads use the lab's own JSON structure. Markdown downloads always contain the entire conversion.
5. Use **Export** for Docling JSON, extended JSON with local resources, HTML, TXT or Markdown with embedded pictures. Each table adds a CSV option. Each image adds its original bytes and a PNG conversion through the existing Dnet.Photon library. The original remains available if Photon cannot decode the image.

The time shown covers conversion and Markdown generation, excluding file reads, WebAssembly startup, chunking and rendering. The lab bounds each structured preview at 300 entries or 120,000 characters, and the Markdown preview at 3,000 lines or 120,000 characters. Partial structured views disable JSON export. Scans require OCR, which is outside the scope of this sample.

## Compare with Rust

Select **Compare with Rust** to run the same file through [docling.rs-wasm 2.100.1](../../tools/e2e/docling/reference/THIRD-PARTY-NOTICES.md) in a second worker. The standalone lab ships the pinned reference locally. Opening the comparison loads its 17,575,232-byte Wasm module on demand. Closing the dialog stops the reference worker. Dnet.Docling and its NuGet package remain independent of Rust.

The dialog distinguishes identical Markdown from matches after converting CRLF and CR to LF and removing one final newline. Other whitespace and formatting differences count. Use the arrows to navigate all different line numbers or download the changed pairs as JSON. Lines are compared by position, so an inserted line can cause multiple differences. The two Markdown downloads retain the original outputs.

## Benchmarks and batches

**Benchmarks & batches** runs the current file, a local selection or seven built-in parity examples. Each document gets one warm-up followed by 1, 5, 10 or 20 conversions. The worker alternates engine order. Timings include conversion and Markdown generation, excluding file reads, startup, chunking and rendering. Values below the browser timer resolution can appear as zero. A single run is unsuitable for speed rankings.

The table reports median and 95th percentile in milliseconds, equality after newline normalization and the largest sampled C# managed heap size immediately after a conversion. This sample excludes browser, PDF.js and Rust allocations. The CSV includes raw timing series and file sizes. The tab keeps its last 500 rows in memory. Closing the dialog stops the active batch. See [measurements and limitations](../../docs/docling/acceptance.md).

### Reproducible cases

| Input | Result with the pinned reference |
| --- | --- |
| Built-in Teide sample | The first difference is on line 5. C# keeps the image link. Rust emits a placeholder followed by its caption. |
| Two-column DOCX and its Markdown export | The data and column alignment match after line-ending normalization. |
| Chromium PDF containing a full sentence | The text matches after line-ending normalization, including the expanded ligature in “fifty”. |
| Chromium PDF containing only “Digital PDF” | C# extracts the text. The reference reports no text layer. The lab keeps the C# result available. |

These checks cover the model-free Rust converter. They do not establish parity with the Python pipeline, OCR or machine-learning models.

## Browser tests

With Playwright browsers installed, run `samples/Dnet.NetWasm.DoclingLab/test.sh`. The tests publish the app and exercise uploads, previews, chunk settings, JSON exchange with Rust, benchmarks, theme changes, downloads and error recovery under a strict Content Security Policy in Chromium and WebKit. Both browsers verify the rendered colors of a two-page PDF, navigation, zoom and switching between original and extracted content. The Showcase Docker image serves the lab at `/netwasm/docling-lab/` with the default base path.
