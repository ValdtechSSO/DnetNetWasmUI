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

1. Start with the built-in field notes or drop a digital PDF, DOCX or UTF-8 Markdown file up to 32 MiB.
2. Compare the reconstructed preview with the Markdown. The preview uses extracted blocks, so it does not reproduce the original layout. Only the built-in sample displays its local illustration. Uploaded HTML and image references remain text.
3. Switch to **Blocks** to inspect the structural roles and PDF page numbers. In **Chunks**, set the word limit and overlap and select **Apply**. The C# engine splits the existing document again. Headings provide context outside the word limit.
4. Copy or download the selected view as Markdown or JSON. The JSON is a lab representation of the block or chunk list. The Markdown download always contains the entire conversion.

The time shown covers conversion and Markdown generation, excluding file reads, WebAssembly startup, chunking and rendering. The lab bounds each structured preview at 300 entries or 120,000 characters, and the Markdown preview at 3,000 lines or 120,000 characters. Partial structured views disable JSON export. Scans require OCR, which is outside the scope of this sample.

## Compare with Rust

Select **Compare with Rust** to run the same file through [docling.rs-wasm 2.100.1](../../tools/e2e/docling/reference/THIRD-PARTY-NOTICES.md) in a second worker. The standalone lab ships the pinned reference locally. Opening the comparison loads its 17,575,232-byte Wasm module on demand. Closing the dialog stops the reference worker. Dnet.Docling and its NuGet package remain independent of Rust.

The dialog distinguishes identical Markdown from matches after converting CRLF and CR to LF and removing one final newline. Other whitespace and formatting differences count. It compares all text, then shows an excerpt around the first mismatch. Both downloads retain the original outputs. Each time covers one conversion to Markdown with an initialized module. File reading, module startup and rendering are excluded. Single runs are sensitive to browser scheduling and are unsuitable for speed rankings.

### Reproducible cases

| Input | Result with the pinned reference |
| --- | --- |
| Built-in Teide sample | The first difference is on line 5. C# keeps the image link. Rust emits a placeholder followed by its caption. |
| Two-column DOCX and its Markdown export | The data and column alignment match after line-ending normalization. |
| Chromium PDF containing a full sentence | The text matches after line-ending normalization, including the expanded ligature in “fifty”. |
| Chromium PDF containing only “Digital PDF” | C# extracts the text. The reference reports no text layer. The lab keeps the C# result available. |

These checks cover the model-free Rust converter. They do not establish parity with the Python pipeline, OCR or machine-learning models.

## Browser tests

With Playwright browsers installed, run `samples/Dnet.NetWasm.DoclingLab/test.sh`. The tests publish the app and exercise uploads, previews, chunk settings, language and theme changes, downloads and error recovery in Chromium and WebKit under a subpath and a strict Content Security Policy.
