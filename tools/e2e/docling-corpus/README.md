# Local comparison with Python Docling

See the [quality runner](../docling-quality/README.md) for the 24-file smoke sample, optional full corpus, Office visual comparisons and offline DSS checks.

Use a fresh output directory for each run. The two optional scripts require Python 3.12 and the packages installed by Docling 2.158.0. Python is only a development reference. The PDF reference uses NativePdfFormatOption, which reads digital text without OCR or layout models.

From the repository root with the reference environment activated, run

```sh
out=$(mktemp -d)
corpus=tools/e2e/docling-corpus
python "$corpus/mixed.py" "$out/mixed"
python "$corpus/compare.py" "$out/reference" docs "$corpus/samples" "$out/mixed"
dotnet run --project "$corpus" -c Release -- --emit-markdown "$out/candidate" docs "$corpus/samples" "$out/mixed"
python "$corpus/compare.py" "$out/reference" --candidate "$out/candidate"
dotnet run --project "$corpus" -c Release -- --read-json "$out/reference/json"
```

The generated cases exercise four languages and variable table, paragraph and slide counts. They share templates. Use trusted public fixtures only. Both directories contain extracted text and a JSON subdirectory, keyed by input SHA-256 and extension. Generated Office ZIP timestamps may change between runs, so use the same inputs for both converters. Without `--emit-markdown` the C# runner keeps its usual digest-only output.

The scorer compares unique reference inputs. It reports exact Markdown equality after trimming outer whitespace and normalizing line endings. Word counts use Unicode NFC, case folding and repeated word occurrences. Precision divides the intersection by the candidate count, recall by the reference count. These metrics ignore word order and geometry. Inspect the ten lowest-scoring pairs by digest. The Python scorer also validates each candidate JSON against the Docling model. The last command imports the Python models into C# and exercises extended JSON round trips. Missing candidates, invalid models and conversion errors fail the run. Fixed Markdown expectations and extended JSON round trips are checked separately by the C# runner.

To compare Office heading conventions, repeat the C# export with --docling-markdown
before --emit-markdown and use a separate candidate directory. The option affects
only the candidate Markdown. The standard export is still compared against the
Rust fixtures, and both forms are checked after extended JSON import.

## Continuous regression checks

The build workflow runs `python3 tools/e2e/docling-corpus/check-archive.py` against all three committed renewal PDFs. OpenSSL checks the detached signature, two document timestamps and altered-content controls at a fixture-relative verification time. The browser checks the archive result independently in the AOT worker.

Run `python tools/e2e/docling-corpus/check-mixed.py` in a development environment with python-docx 1.2.0, openpyxl 3.1.5 and python-pptx 1.0.2. The CI step generates 64 DOCX, XLSX, PPTX and PDF inputs each. It compares trimmed Markdown from the Docling heading profile with the 256 digests in `mixed-reference.tsv`. Python Docling 2.158.0 produced the reference outputs. The generator and reference tools are test dependencies only. The test checks extraction and round trips. Lab tests separately compare TrueType widths with the browser's canvas metrics.

To review a reference update, run `mixed.py` and `compare.py` on the same generated input directory, then run `check-mixed.py --inputs PATH --reference CACHE --record NEW.tsv`. The output path must be new. Only the independent Python cache can supply expected digests. Review changes before replacing the tracked file. Use the private checks below for real documents without adding them to the repository.

## Local regression checks for real documents

Use a new baseline file outside the source directories. The runner stores sorted SHA-256 digests of the input, Markdown, extended JSON and retrieval chunks with the file extension. Treat the manifest as private. It can identify known documents by hash. Keep the same input filenames because they can be part of the exported model.

```sh
corpus=tools/e2e/docling-corpus
dotnet run --project "$corpus" -c Release -- --record-baseline /tmp/docling.tsv /path/to/corpus
dotnet run --project "$corpus" -c Release -- --check-baseline /tmp/docling.tsv /path/to/corpus
```

The check fails on added, removed or changed entries, including duplicate inputs. Recording refuses to overwrite a file. A matching snapshot checks repeatability. To measure agreement with an independent Python Docling cache, use the commands above with `compare.py --candidate` and add `--min-word-f1 0.95` to enforce a per-document minimum or `--require-exact` to require trimmed Markdown equality. A high word score does not establish correct layout or reading order.

## Local GitHub Flavored Markdown comparison

Save the [GFM specification](https://github.github.com/gfm/) as HTML and install
Beautiful Soup 4 in a development environment. The comparison reads the saved page.
It neither downloads examples nor opens the resulting markup in a browser.

```sh
python tools/e2e/docling-corpus/gfm.py /path/to/gfm.html --require-all
```

The report lists mismatched example numbers for three exports. The safe profile
uses `ToHtml()` without the article wrapper. The trusted profile uses
`ToTrustedGfmHtml()` with both extensions on. The section profile disables
tag filtering for the base HTML blocks chapter and bare autolinking for the base
Autolinks chapter. It leaves both extensions enabled elsewhere. The strict switch
fails on any section-profile mismatch. The report always includes the two fixed
profiles, the number of cases per configuration and the input SHA-256.

Eight examples in the pinned specification illustrate base rules that change
when both extensions are enabled. Examples 140, 141, 142, 145 and 147 show raw HTML
blocks before [tag filtering](https://github.github.com/gfm/#disallowed-raw-html-extension-).
Examples 617, 620 and 621 show the base behavior before
[extended autolinking](https://github.github.com/gfm/#autolinks-extension-).
The literal comparison stays visible at 669/677 for the trusted export.
The offline check pins a separate aggregate digest of all 677 normalized
cmark-gfm preset outputs in specification order.
With `--official`, the tool also requires the normalized HTML for all eight to
match SHA-256 digests from cmark-gfm with both extensions on. Missing links,
lost filtering and any other unexpected output in those cases fail the run.

To check the separate `ToTrustedCmarkGfmHtml()` profile and verify the reference digests independently, install `cmarkgfm==2025.10.22`
in the development environment alongside Beautiful Soup and run

```sh
python tools/e2e/docling-corpus/gfm.py /path/to/gfm.html --verify-cmark
```

This switch compares all 677 normalized fragments against the Python binding’s `github_flavored_markdown_to_html` preset with raw HTML enabled. It also checks each of the eight examples twice with cmark-gfm. The base
configuration must match the published HTML and the full configuration must
match the stored digest. Only this optional cross-check needs the Python binding.
Raw HTML is enabled in the reference renderer and the output stays in memory.

Comparison normalizes surrounding whitespace, newlines between adjacent tags,
self-closing syntax for void elements and quote entities. It compares markup,
without asserting identical DOM layout, accessibility, security or round trips.

## Local PDF rendering comparison

Run the [Lab](../../../samples/Dnet.NetWasm.DoclingLab/README.md#run-locally)
on port 8769 and build Dnet.NetWasm.BrowserTests in Release with its Playwright
browsers installed. Supply a trusted local PDF.js build directory containing
`pdf.min.mjs`, `pdf.worker.min.mjs` and any companion renderer module.
The reference code is loaded only in the comparison browser.

```sh
node tools/e2e/docling-corpus/render-pdf.mjs /path/to/pdfjs/build [file.pdf directory ...]
```

The runner compares a synthetic stroke page followed by every page of
each supplied unencrypted PDF. It visits directories recursively in sorted order and skips symbolic links. It reports the mean absolute RGB channel error
and the number of pixels with any channel differing by more than 32 out of 255.
The reference uses PDF.js outlines with font-face loading disabled. The Lab
uses the normal PNG export resolution. Input numbers start at one. Browser
rasterization varies, so compare each engine against its own baseline.

Pass a complete local pdfjs-dist installation's `build` directory to include its sibling `standard_fonts`, `cmaps`, `wasm` and `iccs` assets. Missing reference assets can affect the measurements. The summary records which directories were available. Example with a per-page error limit of 8 on a scale from 0 to 255 and up to five pages per input follows.

```sh
PDF_PAGES=5 PDF_MAX_ERROR=8 node tools/e2e/docling-corpus/render-pdf.mjs /path/to/pdfjs-dist/build /path/to/corpus > report.jsonl
```

Use `PDF_EXTENDED=1` to add five generated pages covering the 14 standard faces at three sizes and translucent marks in a repeating tile. They require no private inputs. The summary includes the highest individual page mean in `highest`. For example, run the focused set with a maximum per-page mean of one intensity level.

```sh
PDF_EXTENDED=1 PDF_MAX_ERROR=1 node tools/e2e/docling-corpus/render-pdf.mjs /path/to/pdfjs-dist/build
```

Zero or omitted PDF_PAGES means all pages. PDF_MAX_ERROR defaults to 255 for measurement. Failed conversions, render errors and pages above the configured limit set a nonzero exit code. Summaries give the pixel-weighted mean error and total counts per engine. No file names or document text are included in the JSON lines. Use a trusted reference build and a local test corpus.

If PDF.js reports an image decoding failure, the affected page fails with
`reference-image`. Its comparison against the incomplete page is retained
as `unreliableError` and excluded from the summary. To check those pages
with an independent local renderer, set `PDF_POPPLER=pdftoppm` (or use
an absolute path to the executable). The runner feeds the document to
Poppler on standard input and compares the same cropped page. Small pages
up to 450 pixels per side use a 4× reference sampled at pixel centers.
Reports identify those pages with `pdfjsImageError` and `reference: "poppler"`.
The summary counts them in `alternate`. The same error threshold applies.
Only the test runner invokes Poppler. The runner starts a fresh browser between
documents after a batch reaches 32 pages. A single longer document stays in one
browser so it only needs one conversion.

## Local signed PDF fixtures

The three original signed PDFs use a disposable self-signed RSA certificate. Run `python3 tools/e2e/docling-corpus/signed.py` with OpenSSL to regenerate them. The generator verifies each detached signature independently, then discards the temporary private key. Each run produces different signatures. Tests cover SHA-256 and SHA-384 with signed attributes and SHA-512 without attributes. The certificate is never added to a trust store.

Run `python3 tools/e2e/docling-corpus/signed.py --chain` to regenerate the separate pair `signed-chain.pdf` and `signed-root.der`. The PDF carries the signer and intermediate CA certificates. The root is a disposable public test anchor for the explicit .NET trust check. The generator verifies the chain with OpenSSL and discards all private keys. Tests derive the verification time from the fixture to avoid dependence on the current date.

Use `python3 tools/e2e/docling-corpus/signed.py --evidence` to recreate the separate time stamp and revocation fixtures. The generator verifies the tokens with OpenSSL. `signed-timestamp.pdf` covers the document byte ranges. `signed-stamped.pdf` has an unsigned CMS attribute binding a time stamp to the signature. `signed-evidence-root.der` is the public test root. The root and issuer CRLs cover the chain. The revoked CRL lists the PDF signer and leaves the TSA unaffected. Tests use a fixed offset from certificate issuance, including a date after the CRLs expire.

## Offline compatibility checks

Use a local copy of the [GFM specification](https://github.github.com/gfm/) and the build directory of pdfjs-dist 6.5.438 with its adjacent resource directories. Install Playwright’s Chromium and WebKit and Python with Beautiful Soup. Set `PYTHON` to select the interpreter. Run from the repository root with restored dependencies.

```sh
bash samples/Dnet.NetWasm.DoclingLab/test.sh
bash tools/e2e/docling-corpus/check-compatibility.sh /path/to/gfm.html /path/to/pdfjs/build
```

The check compares the decompressed WASM with the original module, runs `gfm.py --official`, converts the local corpus and compares eight generated PDF pages with PDF.js in each browser. It serves the local publish itself. Each page must have mean absolute RGB error at most 1 on a 0–255 scale. The GFM check pins the HTML by SHA-256, requires all 677 normalized section cases and rejects new mismatches in safe and trusted modes.

To replace just the offline archive test material, run `python3 tools/e2e/docling-corpus/signed.py --archive` with OpenSSL. It generates an independent test root, three DER OCSP responses and a PDF with an earlier signature plus a timestamped DSS revision. Temporary private keys are discarded. Keep the fixture files together and never use the test root for real documents.

Use `python3 tools/e2e/docling-corpus/signed.py --renewal` with OpenSSL to replace `signed-renewal-root.der`, `signed-renewal.pdf` and `signed-renewal-edited.pdf` as a set. The generator verifies the detached CMS and timestamp tokens with OpenSSL. Both files include an ESSCertIDv2-bound signer, a signature timestamp and two document timestamps. In the edited variant a new page content stream changes the receipt before the final timestamp. Both seals still verify cryptographically. The archive report must flag the altered document. Tests use an explicit verification time based on certificate issuance. The disposable CA is only for these fixtures.

Use `python3 tools/e2e/docling-corpus/signed.py --pss` to replace only `signed-pss.pdf` and `signed-pss-root.der`. This fixture uses RSA-PSS signatures for the signer, issued certificates, CRL and OCSP. Its by-key OCSP batch includes a revoked peer and a valid issuer. It uses SHA-384 and SHA-512 certificate bindings, explicit TSA directory names and two document timestamps. Verify it with `check-archive.py` and the [DSS runner](../docling-quality/README.md). Never use any test CA as a production anchor.
