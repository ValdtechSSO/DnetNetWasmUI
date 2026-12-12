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

## Browser tests

With Playwright browsers installed, run `samples/Dnet.NetWasm.DoclingLab/test.sh`. The tests publish the app and exercise uploads, previews, chunk settings, language and theme changes, downloads and error recovery in Chromium and WebKit under a subpath and a strict Content Security Policy.
