# Docling release checks

The [manual workflow](../../../.github/workflows/docling-quality.yml) runs a 24-file sample by default. Select the full run for a release. None of the reference engines or Python dependencies ship in the library. All conversion, rasterization and signature checks run locally.

## Package contract

`bash tools/check-docling-package.sh --version 1.1.0` builds twice and checks the public signatures of the packaged DLL against [api-1.0.txt](api-1.0.txt) plus three read-only additions for the unreleased 1.1: `PdfArchiveProof.SignatureAlgorithm`, `PdfArchiveProof.CertificateDigest` and `DocumentPaint.AlphaIsShape`. The 1.0 snapshot stays unchanged. It also runs a separate consumer. No feed upload occurs. To review a proposed API change, run the following command and compare the result with the committed contract. The signature list follows the API reference generator and omits documentation text. This check covers the signatures displayed by that generator, including enum values. It cannot detect behavioral changes.

```sh
dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release -- --contract src/Dnet.Docling/bin/Release/net10.0/Dnet.Docling.dll artifacts/docling/contract.txt
```

## Public corpus

Run from the repository root with Python 3.12, curl and the repository .NET SDK.

```sh
python3 tools/e2e/docling-quality/public.py artifacts/docling/public --fetch
python3 tools/e2e/docling-quality/public.py artifacts/docling/public --report artifacts/docling/quick.json
python3 tools/e2e/docling-quality/public.py artifacts/docling/public --full --fetch --report artifacts/docling/full.json
```

Only `--fetch` downloads missing inputs. It checks SHA-256 before accepting each file. Offline runs verify the cache and stage only the selected inputs. Keep the cache local. The manifest contains the tier, expected Markdown SHA-256, source SHA-256, extension and URL. It contains no personal documents or document contents. The sources include [RFC Editor publications](https://www.rfc-editor.org/), [Microsoft workshop materials](https://github.com/microsoft/WhatTheHack), [Office documentation](https://github.com/OfficeDev/office-js-docs-pr), [Power BI samples](https://github.com/microsoft/powerbi-desktop-samples) and [Plotly datasets](https://github.com/plotly/datasets). Source terms apply. Some inputs share templates.

There are three quick cases per format. The full set includes the quick cases. The converter checks Markdown, plain text, block, page and image counts, chunk boundaries and content after extended JSON import. The check lists every Markdown mismatch together with its source and both output hashes. It fails before writing a successful report. The expected Markdown hashes capture the reviewed C# run. Independent extraction checks also run against [Python Docling](../docling-corpus/README.md). Review source changes separately from conversion changes before updating hashes. Never silently replace a missing file.

The report records conversion microseconds, managed allocation deltas, page, image and table counts, individual warning codes by input digest and a histogram of warnings. The JSON round trip must preserve the warnings. For all 66 Office inputs the runner also compares [public-office.tsv](public-office.tsv) in both sample and full runs for the selected files. Its columns are source SHA-256, page, image, table, block and chunk counts, then sorted warning codes separated by commas or a dash for none. Review each change against the source before editing this baseline. The check catches lost previews even when Markdown is identical. It cannot detect all changes in page appearance. Initial conversions include warm-up. RSS is sampled after conversions, and the OS process peak is null when unavailable. The process also runs chunking and JSON comparisons. These numbers cannot predict per-file WebAssembly memory.

## Office comparisons

Install the test-only Python packages in an isolated environment and put LibreOffice's `soffice` on PATH. The output directory must be new.

```sh
python3 -m pip install python-docx==1.2.0 openpyxl==3.1.5 python-pptx==1.0.2 Pillow==13.0.0 pypdfium2==5.15.2
python3 tools/e2e/docling-quality/office.py artifacts/docling/office-check
```

This generates a Word table, a two-page Word footnote case, a two-slide presentation, a worksheet and a picture placement test. The footnote case checks the content on each page and exercises two negative controls. The comparison must reject different input bytes and reduced page text F1 even when overall extraction is unchanged. LibreOffice receives only those generated inputs and uses a temporary profile. The C# renderer processes one document per process. PDFium rasterizes the reference at 72 dpi. A missing page, a blank render or a failed export fails the check. The smoke thresholds in `office.py` cover these fixtures only.

Compare a directory of trusted, uniquely named Office files with same-stem PDFs exported locally by Word, Excel or PowerPoint. Use separate directories for each engine. The command consumes the existing exports, so it can also run without Office installed.

```sh
python3 tools/e2e/docling-quality/visual.py inputs microsoft-pdfs artifacts/docling/ms-first
python3 tools/e2e/docling-quality/visual.py inputs microsoft-pdfs artifacts/docling/ms-next --baseline artifacts/docling/ms-first/metrics.json
```

Supply local TrueType faces to measure the effect of font substitution. Repeat `--font "Calibri=/path/to/Calibri.ttf"` for other family names or variants such as `Calibri-Bold` and `Calibri Light`. Use the same faces for both runs of a baseline comparison. Font files stay local.

Open `index.html` in the output directory to compare each page. The divider reveals the reference on the left and the managed rendering on the right. Expand **Pixel differences** to inspect absolute RGB differences. Keep the adjacent image directories with the report. Keep one reviewed baseline across candidate builds to detect cumulative changes. The comparator checks input bytes, reference pixels, supplied font digests, geometry, placement and visual errors. It scores positioned text independently per page, splitting letter and digit boundaries to accommodate superscripts attached to a word. Older reports only support checks for fields they contain. Reuse the same input files for byte comparisons. Regenerating an Office archive can change timestamps inside the ZIP.

Keep these outputs private. They include extracted text, tables, page PNGs and absolute pixel differences. Pages are aligned at the top left with white padding, without stretching. The metrics include mean absolute RGB error, error on pixels below luminance 245 in either image, token multiset F1, sequence similarity, exact nonempty cell F1 by table and coordinates, and greedy one-to-one picture box intersection over union. Missing comparisons appear as null. Worksheets with explicit margins can use their physical print frame when the cells fit on one page. The reader includes sheet names in extracted text. Compare baselines with the same inputs, reference version and fonts.

## Combined Office release check

For a single run, provide one trusted input directory with all three formats and separate folders of same-stem PDFs from the two office suites. The command builds and tests the Lab, compares each set of references and measures the published worker. It never launches Office. Add `--no-build` only when reusing current builds. Local `--font` arguments apply to the visual comparisons. The browser test uses the default fonts.

```sh
python3 tools/e2e/docling-quality/office-release.py inputs microsoft-pdfs libreoffice-pdfs artifacts/docling/first
python3 tools/e2e/docling-quality/office-release.py inputs microsoft-pdfs libreoffice-pdfs artifacts/docling/next --baseline artifacts/docling/first
```

The baseline option checks visual and extraction metrics for both suites. Browser timings remain descriptive.

## Office in WebAssembly

Run the Lab tests to build the AOT worker and the Playwright test project. The measurement script uses their existing dependencies. Pass a directory containing at least one trusted file of each type (DOCX, XLSX and PPTX). The generated inputs above are suitable.

```sh
bash samples/DnetDocLab/test.sh
node tools/e2e/docling-quality/office-wasm.mjs artifacts/docling/office-check/inputs artifacts/docling/office-check/wasm.json
```

Add `--preview` and use a separate report file to measure the initial RGBA preview and a second request from cache. The test modifies the JavaScript result and checks that the cached copy is independent. It then compares the final raster with the decoded PNG outside the timed interval. Add `--pdf` to include all PDFs in the same directory. Conversion errors fail the run.

The script serves only program files on loopback. Each browser opens a fresh worker per file, runs one warmup, then records 20 iterations. The report includes Chromium and WebKit versions, page counts, conversion through Markdown, first-page times, output sizes, input and RGBA digests and the largest sampled managed heap sizes after conversion and across all measured stages. Each iteration converts the file again before requesting page one. The final PNG is decoded in the browser for the pixel digest. Both modes use a 1,800-pixel limit. Memory samples include warmup and exclude browser allocations and the JavaScript heap. Timing excludes startup and transfer to the worker. A missing preview or invalid PNG signature fails the run. Compare timings on the same host and browser versions. The report contains local filenames.

## Large inputs, page navigation and batches

[The performance ledger](../../../docs/docling/performance.md) lists the closed metrics and the evidence required to revisit one. The Lab test script runs the three fixed workloads after publishing and testing the worker. To repeat only the measurements with an existing build, use Node, Python 3 and the Playwright browsers installed for the test project.

```sh
node tools/e2e/docling-quality/scale-wasm.mjs artifacts/docling/scale.json tools/e2e/docling-quality/scale-baseline.json
```

The runner compares six output digests and sampled managed heap sizes with the checked-in record. It rejects missing samples, changed output or a value above 110% of its recorded maximum. Wall time is descriptive. The report is written separately, including on a comparison failure. Omit the baseline argument only to collect independent reference measurements. The original worker and the optimized worker can both run the same harness. The ZIP check uses Python’s standard library to read every entry in order and verify its name, CRC and decompressed bytes.

## Archive evidence

With JDK 21 and Maven available, run the independent [European Commission DSS](https://ec.europa.eu/digital-building-blocks/DSS/webapp-demo/doc/dss-documentation.html) check and its managed counterpart.

```sh
bash tools/e2e/docling-quality/dss/check.sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~DoclingTests.Archive_
```

Maven resolves the pinned DSS dependencies before validation. The runner also requires a passing RSA-PSS renewal with a second test root and checks a batch containing an unrelated revoked certificate. Only repository fixtures, the embedded evidence and the explicit test CA are used. Both runs use the day after the test CA became valid. The fixture with a changed page has intact signatures on signed revisions. Docling also inspects page changes between revisions and returns `indeterminate` with `document-changed-after-signing`. A separate damaged signed byte must fail both integrity checks. These tests do not establish qualified status, historical trust-list coverage or full regulatory conformance.

See [measured results and limits](../../../docs/docling/acceptance.md#checking-for-regressions-across-revisions).
