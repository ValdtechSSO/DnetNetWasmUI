# Docling Lab PDF viewer

The optional viewer uses [pdfjs-dist 6.5.438](https://www.npmjs.com/package/pdfjs-dist/v/6.5.438) from [Mozilla PDF.js](https://github.com/mozilla/pdf.js), under [Apache-2.0](LICENSE).
The minified ES modules are unchanged copies from the package build directory. The regular worker runs locally. No external document URL or dynamic code evaluation is required.

[third-party.json](../../../../third-party.json) records the package integrity and individual SHA-256 digests. Run `npm run check:third-party` to verify the files.
