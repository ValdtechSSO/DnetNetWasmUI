# Integrating Dnet.Pdf

The shared build targets .NET 10. Its version comes from [Directory.Build.props](../../Directory.Build.props).
The examples use the local preview feed. They work before a registry release.

## Choose a package

| Install | What gets restored | Intended use |
| --- | --- | --- |
| `Dnet.Pdf` | `Dnet.Docling` | Create, edit, assemble, protect and save documents |
| `Dnet.Pdf.Rendering` | The core pair, `Dnet.Docling.Rendering`, `Dnet.Image` and `Dnet.Image.ColorManagement` | Preview, search, PNG export and raster operations |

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
Normal input and output are each limited to 128 MiB. For larger sources, use the seekable
`ExtractPages` path described in the [editor contract](../../src/Dnet.Pdf/README.md).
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

## Release checks

Run the following on macOS or Linux with qpdf, OpenSSL, Poppler and Python 3.12. macOS also uses Swift for Quartz.
The browser command requires the repository's Chromium and WebKit installations.

```bash
python3 -m venv artifacts/pdf/quality-env
artifacts/pdf/quality-env/bin/python -m pip install --only-binary=:all: -r tools/e2e/pdf/requirements.txt
tools/e2e/pdf/run-quality.sh "$PWD/artifacts/pdf/quality-env/bin/python"
tools/e2e/pdf-wasm/run.sh
samples/DnetPdfLab/test.sh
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
  Only JSON measurements under `artifacts/pdf/quality` are uploaded by the quality job.
- The [shared release](../nuget-publishing.md) verifies archive hashes and the dependency graph before publishing.
  Use a fresh shared version when any dependency has changed. A duplicate on NuGet.org is skipped, so an
  older package with the same version could otherwise be resolved by consumers. Local checks never publish.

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
