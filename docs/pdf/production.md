# Integrating Dnet.Pdf

The shared build targets .NET 10. Its version comes from [Directory.Build.props](../../Directory.Build.props).
The examples use the local preview feed. They work before a registry release.

## Choose a package

| Install | What gets restored | Intended use |
| --- | --- | --- |
| `Dnet.Pdf` | `Dnet.Docling` | Create, edit, assemble, protect and save documents |
| `Dnet.Pdf.Rendering` | The core pair, `Dnet.Docling.Rendering`, `Dnet.Image` and `Dnet.Image.ColorManagement` | Preview, search, PNG and editable Office exports and raster operations |

Keep the six components at the same release. The editor uses internal APIs in the parser.
`Dnet.Image.Pdf` is a separate image extension. It is unnecessary for either installation.

### Try the package outside this repository

Use the repository SDK and an installed .NET 10 SDK. Run from the repository root in Bash.

```bash
tools/check-pdf-packages.sh
feed="$PWD/artifacts/pdf/packages"
version="$(sed -n 's:.*<DnetNetWasmVersion>\(.*\)</DnetNetWasmVersion>.*:\1:p' Directory.Build.props)"
example="$(mktemp -d)"
cp tools/e2e/pdf-consumer/{Consumer.csproj,Program.cs} "$example/"
(
  cd "$example"
  echo '{"sdk":{"version":"10.0.100","rollForward":"latestFeature"}}' > global.json
  args=(-p:PdfVersion="$version" -p:WithRendering=true)
  dotnet restore --packages "$example/cache" --source "$feed" -p:NuGetAudit=false "${args[@]}"
  dotnet run -c Release --no-restore "${args[@]}"
)
echo "$example"
```

The [application](../../tools/e2e/pdf-consumer/Program.cs) writes `invoice.pdf` and `invoice.png`.
It reopens the compact copy, checks the title and attached CSV, searches for a word and checks the PNG signature.
Set `WithRendering=false` in a fresh directory to run the core example. That variant checks that rendering and
image assemblies are absent and locates the optional XFA worker. The script runs both variants automatically.
NuGet auditing is disabled only for these isolated restores from a local feed. Keep auditing enabled in normal builds.

### Stream a report

```csharp
using Dnet.Pdf;

var document = new PdfReport("Sales")
    .Table(["Product", "Units"], [["Support", "2"], ["License", "4"]])
    .Document;
using var output = File.Open("sales.pdf", FileMode.CreateNew, FileAccess.Write);
document.Save(output);
```

Use a new destination. Discard partial files on error. Keep one owner per document.
Normal input and output default to 128 MiB. An explicit Open budget can increase this to 1792 MiB for owned copies. For a stable seekable source up to 1792 MiB,
use `EditLarge` for a full or incremental rewrite or `ExtractPages` for a smaller selection. The
[editor contract](../../src/Dnet.Pdf/README.md) lists read, decode and output limits.
Use distinct files, discard failed output and publish the temporary copy only after verification.
`Save(Stream)` avoids the extra output array. It still keeps the document index in memory.

### Preview a saved snapshot

```csharp
using Dnet.Pdf.Rendering;

var preview = new PdfPreview(File.ReadAllBytes("sales.pdf"), capacity: 8 * 1024 * 1024);
File.WriteAllBytes("page-1.png", preview.Thumbnail(0, longSide: 224).ToPng());
```

The cache and scratch area each have their own capacity. Total process memory includes other allocations.
A new edit needs a new snapshot. Inspect critical files in an independent viewer before distribution.
See the [rendering contract](../../src/Dnet.Pdf.Rendering/README.md) for OCR, masking, flattening and print output.

For a damaged local PDF, see [read-only recovery and reader regression checks](reader.md). DnetPdfLab marks recovered pages as partial and downloads the unchanged input.

### NetWasm and optional scripts

Use a `net10.0-netwasm` module with a package reference in place of the project reference in
[PdfAuthoring](../../tools/e2e/pdf-wasm/PdfAuthoring.csproj). For an application that explicitly supports
scripted forms, expose the package path and publish its worker as a separate asset. Define `PdfVersion` in the
consuming project. With central package management put the version in the central file.

```xml
<ItemGroup>
  <PackageReference Include="Dnet.Pdf" Version="$(PdfVersion)" GeneratePathProperty="true" />
  <Content Include="$(PkgDnet_Pdf)/browser/xfa-worker.mjs"
           Link="xfa-worker.mjs" CopyToPublishDirectory="PreserveNewest" />
</ItemGroup>
```

Leave scripts disabled by default. Authorize each script and requested operation through application policy,
apply cancellation and time limits and isolate untrusted input. Never trust a document to grant itself access
to files or the network. The browser test uses controlled synthetic inputs. Host automation and platform
cryptography depend on the target environment.

## Reading and reviewing large files

Use the [progressive and virtual viewing guide](../../src/Dnet.Pdf.Rendering/README.md#progressive-transfer-and-virtual-viewing) for streamed downloads, page windows and cache limits. The same package supplies positional comparison and local OCR adapters. The [core history API](../../src/Dnet.Pdf/README.md#undo-redo-and-restore) retains complete files in memory. Include those copies in application budgets. For PDF/UA-2 see the [tagged text example](../../src/Dnet.Pdf/README.md#pdfua-2-text) and run the independent profile check below.

## Shared review, templates and the web SDK

The [core package](../../src/Dnet.Pdf/README.md#shared-review) has a synchronized authority for one document. Give authenticated users separate handles. The host chooses how to transport requests and persist snapshots. For restarts, protect [history and review checkpoints](../../src/Dnet.Pdf/README.md#undo-redo-and-restore) as sensitive data, authenticate them before opening and grant fresh participant roles. Conflicts require an explicit reread and reconciliation. Use the [business templates](../../src/Dnet.Pdf/README.md#business-templates) to generate invoices, contracts, reports and editable forms from separate datasets.

The [standalone browser distribution](../../src/Dnet.Pdf.Web/README.md) contains the worker, compiled NetWasm engine, ES modules, TypeScript declarations and license files. Run `tools/e2e/pdf-sdk/run.sh` to create `artifacts/pdf/sdk/Dnet.Pdf.Web.zip` and test an isolated consumer against the extracted archive in Chromium and WebKit. Serve the extracted directory over HTTPS. Both panels provide page search with word highlighting. The SDK tests verify read-only search, wrapping to earlier pages and invalidation on a new revision. Both panels use shadow DOM and independent page and zoom state. Use a distinct participant port per panel. Client code with the owner handle can grant roles. Never pass the owner to an untrusted frame. For connections across machines keep the .NET authority on your server.

## Release checks

Run the following on macOS or Linux with qpdf 12.4.2 or later, OpenSSL, Poppler and Python 3.12. macOS also uses Swift for Quartz.
Earlier qpdf releases misclassify objects that both a later page and the catalog reach, such as a layer, and reject correct page hints.
The browser command requires the repository's Chromium and WebKit installations.

```bash
python3 -m venv artifacts/pdf/quality-env
artifacts/pdf/quality-env/bin/python -m pip install --only-binary=:all: -r tools/e2e/pdf/requirements.txt
tools/e2e/pdf/run-quality.sh "$PWD/artifacts/pdf/quality-env/bin/python"
tools/e2e/pdf-wasm/run.sh
samples/DnetPdfLab/test.sh
tools/e2e/pdf-sdk/run.sh
```

- The [public corpus](../../tools/e2e/pdf/ProductionChecks.cs) uses archived IRS
  [Form 1040](https://www.irs.gov/pub/irs-prior/f1040--2023.pdf),
  [Schedule 1](https://www.irs.gov/pub/irs-prior/f1040s1--2023.pdf),
  [Form W-4](https://www.irs.gov/pub/irs-prior/fw4--2023.pdf) and
  [Publication 1](https://www.irs.gov/pub/irs-prior/p1--2017.pdf).
  On a cold run the harness fetches these files over HTTPS. To run offline, place them under
  `artifacts/pdf/public` or set `DNET_PDF_PUBLIC_CACHE`. SHA-256 is checked on every run.
  A changed or unavailable file fails the job. Inspect changed files before accepting a new baseline.
- Every public page must produce a nonuniform thumbnail. The three forms must reject edits and the publication
  must survive a compact save. The checks include separate signed and encrypted fixtures.
  They do not establish signature trust or visual identity for the public files.
- CI runs qpdf, OpenSSL, pypdf, PDFium and Poppler. The [ledger](ledger.md#reproduction) describes optional
  local checks with veraPDF, pyHanko, an ICC profile and preflight software. Keep private fixtures local.
  The quality job uploads JSON measurements under `artifacts/pdf/quality` and the synthetic strategic corpus.
- The [shared release](../nuget-publishing.md) verifies archive hashes and the dependency graph before publishing.
  Use a fresh shared version when any dependency has changed. A duplicate on NuGet.org is skipped, so an
  older package with the same version could otherwise be resolved by consumers. Local checks never publish.

## Interoperability evidence

The [strategic check](../../tools/e2e/pdf/check_strategic.py) requires qpdf, pdftoppm, pdftotext and the Python dependencies above. The quality run generates seven synthetic PDFs in `artifacts/pdf/quality/strategic` and compares twelve pages at 72 and 144 dpi. It checks annotation targets, form values and appearances, text markers, page geometry, ink and image differences. The [manifest](../../tools/e2e/pdf/release_evidence.py) records engine versions and document hashes. Set `DNET_VERAPDF` to include a PDF/UA-2 validation bound to the exact accessible sample. The local summary leaves missing desktop evidence pending.

For the native run, execute [the Windows workflow](../../.github/workflows/pdf-windows.yml) on the same sources and extract its artifact under `artifacts/pdf/windows`. It includes `pdf-windows.json`, `strategic/` and the desktop probe. The separate `tools/e2e/pdf/pack-desktop.sh` command builds a self-contained win-x64 probe and examples under `artifacts/pdf/desktop`. Follow the [desktop procedure](../../tools/e2e/pdf/desktop.md) in licensed Acrobat Pro and keep the original saved copy locally. Run the following from the repository root with the quality environment active.

```bash
python tools/e2e/pdf/release_evidence.py artifacts/pdf/quality/strategic \
  --windows artifacts/pdf/windows/strategic \
  --pro-save artifacts/pdf/windows/pro-saved.pdf \
  --output artifacts/pdf/desktop-evidence.json --require-all
```

The check compares source fingerprints over the core, rendering, Docling, fonts, build settings and PDF fixture code, requires the full native form matrix and reruns the desktop checks on the supplied save. It rejects missing evidence in strict mode. Keep reports from trusted jobs together with their CI provenance and operator records. Hashes detect mismatches. They cannot authenticate the machine, the operator or the viewer identity reported by JavaScript. These checks cover named samples and do not confer product certification.

## Check a release candidate against an independent profile

Set `DNET_VERAPDF` to the absolute path of the veraPDF CLI with its Java runtime available.
Set `DNET_KURA` to the absolute path of the Kura executable for X-4. Use application-controlled
binaries and an isolated account for untrusted files. Neither package installs these programs.
The checks below accept a single PDF up to 128 MiB.

```bash
dotnet run --project tools/e2e/pdf -c Release -- --validate 2a tagged.pdf
dotnet run --project tools/e2e/pdf -c Release -- --validate 2b archive.pdf
dotnet run --project tools/e2e/pdf -c Release -- --validate ua1 accessible.pdf
dotnet run --project tools/e2e/pdf -c Release -- --validate ua2 accessible2.pdf
dotnet run --project tools/e2e/pdf -c Release -- --validate x4 press.pdf
```

A completed run returns JSON with the SHA-256 digest, engine version, local findings and independent
rule IDs. Exit 0 requires both sets to be empty. Exit 1 means findings and exit 2 means no usable
verdict. The adapter limits execution to two minutes and reports to 8,388,608 characters.
The integration tests use veraPDF 1.30.4 XML and BentoPDF Kura Engine 1.4.1 check JSON.

In another host, pass a trusted synchronous adapter to `PdfDocument.ValidateProfile`. It must run the
requested check on the supplied bytes, without conversion or repair. The result digest identifies
the inspected file. It cannot authenticate a report from an untrusted adapter. Keep the original file,
versioned tool configuration, results and human review together. Local findings include unsupported
generator conventions. Review false positives against the intended profile. Check semantic reading
order, alternative text and assistive use manually. Obtain press approval for actual print conditions.

## Business documents, Office interoperability and comparative rendering

The [composition guide](../../src/Dnet.Pdf/README.md#declarative-composition-and-html) covers local HTML, fluent sections and isolated edits. The [Office guide](../../src/Dnet.Pdf.Rendering/README.md#editable-office-exports) describes which data survives export. Try editing and exporting the sample in [DnetPdfLab](../../samples/DnetPdfLab/README.md).

For the extended release checks, start with the quality environment above. The extra Office readers are only needed with `DNET_PDF_OFFICE=true`. The business check downloads seven pinned public PDFs on the first run. Set `DNET_PDF_PUBLIC_CACHE` to an existing directory of verified inputs to reuse a cache. SHA-256 changes require an explicit fixture review.

```bash
python="$PWD/artifacts/pdf/quality-env/bin/python"
"$python" -m pip install python-docx==1.2.0 openpyxl==3.1.5 python-pptx==1.0.2
DNET_PDF_BUSINESS=true DNET_PDF_OFFICE=true tools/e2e/pdf/run-quality.sh "$python"
"$python" tools/e2e/pdf/benchmark.py
```

- [Business checks](../../tools/e2e/pdf/check_business.py) verify page counts with PDFium. Every page must produce a nonblank Dnet thumbnail. The editor must refuse writes on three protected forms. The other four documents undergo compact save, reopen, qpdf validation and a PDFium pixel comparison between original and saved thumbnails. The temporary copies stay outside the reports directory.
- For desktop OCR, set `DNET_TESSERACT` and `DNET_TESSDATA` to the absolute paths of the executable and the directory containing eng, spa, fra, deu and ita trained data. The optional quality step compares the extracted text with five known phrases after rendering and recognition. Run independently with `dotnet run --project tools/e2e/pdf -c Release -- --native-ocr "$DNET_TESSERACT" "$DNET_TESSDATA"`.
- With the Office fixtures enabled, qpdf checks linearization of the tagged form. Setting `DNET_VERAPDF` also validates the structured table, list, figure and checkbox example against UA-2. The external check requires Java.
- [Office checks](../../tools/e2e/pdf/check_office.py) open the three exports, edit a table value and verify it after saving again. A formula-like value must remain literal in Excel. The same run checks HTML pagination, selectable text and qpdf syntax. Generate just those fixtures with `dotnet run --project tools/e2e/pdf -c Release -- --office artifacts/pdf/office`.
- [Comparative rendering](../../tools/e2e/pdf/benchmark.py) uses the Release build and the SHA-256 values recorded in `artifacts/pdf/quality/business.json`. To prepare just this data, run `dotnet run --project tools/e2e/pdf -c Release -- --business artifacts/pdf/public artifacts/pdf/quality` with the default cache. Use macOS or Linux with pdftoppm on PATH. The tool writes `artifacts/pdf/quality/benchmark.json` with per-input samples, engine details, dimensions, peak process RSS in MiB, elapsed milliseconds, encoded PNG bytes and RGB mean absolute error against PDFium.
- Three fresh processes per engine per file render the first page at 72 dpi. Engine order rotates. Time includes launching .NET, Python with PDFium or native Poppler, opening the PDF, rendering and writing the PNG. File caches may warm up. For dimension mismatches the comparison pads the bottom or right edge with white. Size measures the resulting PNG. PDFium serves as a reference and can also differ from the intended appearance. Repeat on the same host before drawing performance conclusions. These observations are separate from the existing managed allocation and WebAssembly size limits.

### Single-page rendering and native comparison

Use [RenderPage or WritePagePng](../../src/Dnet.Pdf.Rendering/README.md#render-one-page-from-a-stream) when the application only needs one page. The Web SDK uses this path and retains up to four recently used PNGs within 4 MiB per workspace. For viewer-only use, pass `{ readOnly: true }` to `createWorkspace` to skip the editable graph. A new review revision clears the cache. Editing still requires a complete document.

After preparing the seven business files, run each command separately on an idle machine. Use the same architecture and Release runtime for both Dnet versions. The native comparison requires the .NET 10 NativeAOT build tools, a C compiler, zlib development files and the Python packages above. The C program links the local PDFium library for measurement only. The Dnet packages and executable have no PDFium or Poppler dependency.

```bash
dotnet run --project tools/e2e/pdf -c Release -- --page-perf artifacts/pdf/public artifacts/pdf/quality
bash tools/e2e/pdf/benchmark-native.sh "$python" --require-parity
```

- The first command checks every page against the full Dnet preview at 72 dpi, including dimensions, decoded RGBA and input position. The resulting `page-warm.json` compares reopening the in-memory file for a snapshot plus PNG array with reopening it for direct PNG output to a null stream. Each document has five warm-ups and seven timed calls per operation. Allocation is per calling thread.
- The [native comparison](../../tools/e2e/pdf/benchmark-native.sh) publishes [PdfRender](../../tools/e2e/pdf-render/Program.cs) and builds a [PDFium driver](../../tools/e2e/pdf/pdfium-first.c). Both use PNG filter zero and default deflate compression. Dnet writes grayscale for opaque neutral vector bands and RGBA otherwise. The PDFium driver always writes RGBA. The PDFium driver paints annotations on white and must match the Python binding in the same pixel format. Poppler uses its own PNG writer. The previous three-process benchmark above keeps the original Python output format.
- `benchmark-page.json` records process samples, versions, input hashes, executable hashes and first-page errors. Six launches per engine and input rotate the starting order. For a seventh engine, add `--baseline /path/to/old/PdfInterop.dll --runs 7` with its original Release dependencies alongside. Every Dnet run must match the first Dnet run in size and RGBA. The parity option compares the median of per-input medians for elapsed time and peak resident memory against **both native references**. Each metric must be at most the lower of their two medians. Inspect the individual files as well.
- Measurements include process startup, file access, first-page rasterization at 72 dpi and PNG output. They do not measure warm rendering inside a native service, WebAssembly memory, other resolutions, fidelity to Acrobat or later-page navigation. Treat small differences as host-specific. See the [ledger](ledger.md) for the recorded baseline and results.

For the four outstanding first pages from pass 21, keep a separate NativeAOT executable published from `567cba8`. Run the following in the candidate checkout.

```bash
bash tools/e2e/pdf/benchmark-native.sh "$python" --previous-native /path/to/old/PdfRender --runs 16 --require-parity --require-four
```

The four native programs rotate in equal proportions. The Python PDFium control runs outside the timing loop. Both Dnet programs must match the [pinned first-page pixels](first-page-20261218.json). The additional gate checks that each of the four elapsed medians beats both the previous version and native PDFium. Inspect `artifacts/pdf/quality/benchmark-native.json` for all samples, including the three other documents.

### Browser memory

Run `tools/e2e/pdf-sdk/run.sh` first. Use the extracted `sdk` directories from the previous and candidate archives. The [memory probe](../../tools/e2e/pdf-sdk/memory.mjs) uses the Release browser tests' Playwright installation, a loopback server and the public PDFs in `artifacts/pdf/public`. Each document gets a fresh module worker. The probe observes WebAssembly memory only inside that test worker.

```bash
set -e
for browser in chromium webkit; do
  node tools/e2e/pdf-sdk/memory.mjs "$old_sdk" "$browser-before.json" "$browser" edit
  for mode in edit view; do
    node tools/e2e/pdf-sdk/memory.mjs "$new_sdk" "$browser-$mode.json" "$browser" "$mode" "$browser-before.json"
  done
done
```

Record linear memory capacity in bytes after startup, load and each render. Visit the first page at 100%, 200% and 100%, the last at 100%, then repeat the first three views. Capacity includes free space and excludes JS, browser and GPU allocations. Compare only loads supported by both versions. The probe checks page counts, PNG digests, repeated zooms and the expected editor rejection of the three signed inputs. With a baseline it also enforces non-increasing median and maximum capacity on the four comparable files per browser. Use separate report paths for repeated trials.

## Performance limits

The fixed three-page report uses five warm-ups and seven timed batches per operation in Release.
`quality.json` records median milliseconds, range and median managed bytes allocated on the calling thread.
These limits are regression alarms for this workload. They are neither peak memory measurements nor service
latency guarantees. `forms.json` contains per-resolution form comparisons.

| Operation | Calls per batch | Median time ceiling | Managed bytes per call |
| --- | ---: | ---: | ---: |
| Open | 10 | 5 ms | 256,000 |
| Save to array | 20 | 3 ms | 240,000 |
| Save to null stream | 20 | 3 ms | 16,384 |
| New preview and 224 px thumbnail | 1 | 90 ms | 1,600,000 |

The authoring module is limited to 11 MiB uncompressed. Each browser runs seven warmed dossier round trips
with a median ceiling of 250 ms. The virtual 192 MiB stream must read at most 128 KiB to extract the second
page. Record the input, failing metric and measured distribution in the [ledger](ledger.md) before changing a limit.
