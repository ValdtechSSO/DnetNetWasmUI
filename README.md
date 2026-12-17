# Dnet.NetWasm

[![Dnet.NetWasm](https://img.shields.io/nuget/vpre/Dnet.NetWasm?label=Dnet.NetWasm)](https://www.nuget.org/packages/Dnet.NetWasm)
[![Dnet.NetWasm.Themes](https://img.shields.io/nuget/vpre/Dnet.NetWasm.Themes?label=Dnet.NetWasm.Themes)](https://www.nuget.org/packages/Dnet.NetWasm.Themes)
[![Dnet.NetWasm.ImageEditor](https://img.shields.io/nuget/vpre/Dnet.NetWasm.ImageEditor?label=Dnet.NetWasm.ImageEditor)](https://www.nuget.org/packages/Dnet.NetWasm.ImageEditor)

The Datalnet component library for [NetWasm.UI](https://github.com/matengo/NetWasm.UI): the look, design
tokens, themes and accessibility of [Dnet.Blazor](https://github.com/ValdtechSSO/DnetBlazor), built natively
on signals and compiled ahead of time to WebAssembly with NetWasm. It does not use or emulate Blazor.

**Status: preview `0.1.0-preview.1`, published on NuGet.org as a prerelease
([release](https://github.com/ValdtechSSO/DnetNetWasmUI/releases/tag/v0.1.0-preview.1)); not stable.** Every Dnet.Blazor family in scope is ported (`DnetFloatingDoubleList` is out of scope):
the basic components, the overlays (dialogs, toasts, tooltips, connected and floating panels), forms and validation, selects,
autocompletes, lists, pick lists, the date, week and time pickers, tree, steppers, the AdminLayout dashboard, the `BlgGrid` data
grid and the image editor, with localization, the full stylesheet and the themes. They are `implemented-unverified`, not
`verified`: the interaction suites have not run in Firefox (CI runs its smoke test) and the pixel comparison against the
official Linux goldens has not run (see
[the prerelease notes](docs/migration/prerelease.md) and [the component matrix](docs/migration/component-matrix.md)).

**Documentation:** [guides](docs/guide/README.md) · [API reference](docs/api/README.md) · [design tokens](docs/styling/tokens.md) ·
[differences from Dnet.Blazor](docs/migration/compatibility.md) · for AI agents: [llms.txt](docs/llms.txt).

## Use it

The packages are on NuGet.org as prereleases:

| Package | What |
|---|---|
| [`Dnet.NetWasm`](https://www.nuget.org/packages/Dnet.NetWasm) | The components, services, localization and the Dnet stylesheet |
| [`Dnet.NetWasm.Themes`](https://www.nuget.org/packages/Dnet.NetWasm.Themes) | Dark, compact, high contrast, modern, Liquid Glass and Liquid Glass dark (optional) |
| [`Dnet.NetWasm.ImageEditor`](https://www.nuget.org/packages/Dnet.NetWasm.ImageEditor) | The image editor's browser side and Dnet.Image (only for `DnetImageEditor`) |

The app targets `net10.0-netwasm` with NetWasm.Sdk 0.16.1 and references `NwUi.Browser` 0.21.x
([getting started](docs/guide/getting-started.md) has the whole project file):

```bash
dotnet add package NwUi.Browser --version 0.21.0
dotnet add package Dnet.NetWasm --prerelease
dotnet add package Dnet.NetWasm.Themes --prerelease   # optional
```

A minimal app:

```csharp
using Dnet.NetWasm;
using Dnet.NetWasm.Components.Button;
using NetWasm.UI;
using NetWasm.UI.Browser;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

BrowserApp.Start(new App(), new Services().AddDnet(), "#app");   // es-ES by default; AddDnet("en-US")

public sealed class App : Component
{
    protected override Node Build()
    {
        var clicks = new Signal<int>(0);
        return Main(
            new DnetButton { Variant = DnetButtonVariant.Outlined, OnClick = () => clicks.Value++,
                             ChildContent = new Slot(() => Text("Guardar")) },
            P(Text(clicks)));
    }
}
```

`NwUi.Browser` links `_content/Dnet.NetWasm/assets/dnet-styles.css` (and the themes, when referenced)
from `index.html` at build time. Apps that use Spoiler, PillTabs, any overlay, the grid, a virtualized list (`DnetVirtualize`,
the Select, Autocomplete and List panels) or the AdminLayout dashboard also add
`<script type="module" src="/_content/Dnet.NetWasm/assets/dnet.mjs"></script>` (Dnet's custom elements,
the counterpart of `dnet-blazor.js`; overlays need it for the focus trap, focus return and scroll lock, virtualized lists for
their viewport observers, and `DesktopLayout` to keep the minified menu in `localStorage`).

Overlays render into one container placed once in the root component, like Dnet.Blazor's `<DnetOverlay>`;
`AddDnet()` registers `IOverlayService`, `IDialogService`, `IToastService`, `ITooltipService`,
`IConnectedPanelService` and `IFloatingPanelService`:

```csharp
return Div(Main(/* routes */), new DnetOverlay { BaseZindex = 1100 });

// anywhere below it
var dialogs = Inject<IDialogService>();
var reference = dialogs.Open(r => new MyEditor { Reference = r }.Render(),
    new DialogConfig { Title = "Edit profile", Width = "520px", Height = "auto" });
reference.Close += result => { /* result.CloseReason, result.ComponentData */ };
```

The image editor's browser package, `Dnet.NetWasm.ImageEditor`, brings in [Dnet.Image](src/Dnet.Image/README.md).
Large reduced exports use [on-demand C# workers](src/Dnet.NetWasm.ImageEditor/README.md#large-selections). Register the editor after `AddDnet()`, then place
a `DnetImageEditor` and call `ShowDialog` with the image bytes.

```csharp
var services = new Services().AddDnet().AddDnetImageEditor();   // using Dnet.NetWasm.ImageEditor;

var editor = new DnetImageEditor { OnImageSelected = stream => { /* the edited image */ }, OnCancel = () => { } };
await editor.ShowDialog(new MemoryStream(bytes));
```

Switch themes with `document.documentElement.dataset.dnetTheme =
"dark"` (or `liquid-glass`, `liquid-glass-dark`, `modern`, `compact`, `high-contrast`), exactly as with
Dnet.Blazor. Differences from the Blazor API: [docs/migration/compatibility.md](docs/migration/compatibility.md).

## BlgGrid benchmark (1,000,000 × 20 rows)

Measured locally on a MacBook Pro (Apple M5 Pro, 18-core CPU, 64 GB unified memory, macOS 27.0.1, Chrome 149 headless, 1× CPU, 1400×1000 viewport, medians of 5 interleaved runs + 1 warmup, dataset checksum `1000000:19e5eebe`, run `main-b81c367`) using the [Infinite Table benchmark harness](https://github.com/infinite-table/datagrid-performance-comparison/tree/743e496aae56aeacdac13fe3409a9586fafd8f98):

| Case (1,000,000 × 20 rows) | DnetNetWasmUI (`b81c367 AOT`) | Infinite (`11.1.0`) | AG Grid (`36.3.0`) | MUI X (`9.19.0`) | TanStack (`9.3.1`) |
|---|---:|---:|---:|---:|---:|
| first rows painted (ms) | **63.4** | 165.0 | 563.3 | 263.6 | 220.3 |
| sort string ascending (ms) | **267.0** | 1,019.9 | 2,221.0 | 2,628.6 | 3,489.8 |
| sort string descending (ms) | **56.8** | 1,034.9 | 2,558.2 | 2,656.2 | 3,358.9 |
| sort number ascending (ms) | **164.4** | 243.4 | 1,940.4 | 1,036.4 | 2,524.4 |
| sort number descending (ms) | **50.9** | 232.4 | 1,914.1 | 1,341.6 | 2,470.4 |
| scroll jump, median (ms) | 7.2 | 13.0 | 11.9 | 7.1 | **4.6** |
| scroll jump, scripting (ms) | **25.4** | 78.4 | 93.8 | 53.7 | 29.5 |
| vertical scroll, p95 frame (ms) | **8.7** | 8.8 | **8.7** | **8.7** | 8.9 |
| vertical scroll, full frames (%) | 98.9 | **99.9** | 59.2 | 99.4 | 99.3 |
| horizontal scroll, p95 frame (ms) | **8.7** | 9.0 | 9.2 | 9.1 | 13.8 |
| fast scroll, blank or wrong cells (%) | **0.0** | 23.5 | 2.3 | **0.0** | 2.9 |
| fast scroll, blank screencast frames | **0 / 571** | **0 / 570** | 2 / 575 | 2 / 572 | 4 / 568 |
| update 1,000 rows (ms) | **16.7** | 146.8 | 63.3 | 218.1 | 183.0 |
| update 1,000 rows, sorted (ms) | **23.8** | 232.0 | 2,066.5 | 867.4 | 2,197.0 |
| update 1,000 rows, filtered (ms) | **17.7** | 131.4 | 129.3 | 317.9 | 520.4 |
| live 50/s stream, end lag (ms) | **10.4** | 166.3 | 57.1 | 329.4 | 341.8 |
| live 50/s stream, frame rate (fps) | **120.0** | 15.8 | 29.9 | 7.9 | 5.6 |
| live 50/s sorted, end lag (ms) | **11.4** | 276.6 | 2,304.8 | 1,182.5 | 2,597.3 |
| live 50/s sorted, frame rate (fps) | **119.0** | 8.8 | 0.5 | 1.7 | 0.5 |
| live 50/s filtered, end lag (ms) | **10.4** | 144.3 | 138.7 | 571.4 | 966.9 |
| live 50/s sorted, blocking time (ms) | **0.0** | 3,197.0 | 6,067.0 | 4,825.0 | 6,420.0 |
| last reachable row (scrollbar) | **1,000,000** | **1,000,000** | **1,000,000** | 838,860 | 838,860 |

**Full reports & live demos:** [Interactive HTML report](https://datalnet.com/netwasm/report.html) · [Compact table](https://datalnet.com/netwasm/benchmark-table.html) · [1,000,000 Rows live demo](https://datalnet.com/netwasm/MillionRowsExample) · [Live 120 FPS demo](https://datalnet.com/netwasm/Live120FpsExample) · [Markdown report](artifacts/grid-performance/infinite-table/report.md) · [Raw samples](artifacts/grid-performance/infinite-table/results.json) · [Performance notes](docs/migration/performance.md).

## Build and test

Requirements: .NET SDK 11.0.100 (and the .NET 10 runtime for tests), Node.js 22+, Python 3 (static
server for browser tests). Full command list: [docs/migration/environment.md](docs/migration/environment.md).

```bash
npm ci --ignore-scripts && npm run lint:css && npm run check:contrast
dotnet build DnetNetWasm.slnx -c Release
dotnet test tests/Dnet.NetWasm.UnitTests -c Release
tests/Dnet.NetWasm.BrowserTests/run.sh                       # AOT publish + Playwright
tests/Dnet.NetWasm.BrowserTests/run.sh --with-blazor ../DnetBlazor   # + parity with the Blazor sample
tools/check-package.sh                                       # pack + package consumer + size budget
tools/check-reproducible-pack.sh                             # two clean packs give identical packages
tools/check-external-consumer.sh                             # the guides' examples, outside the repo, from the packages
npm run check:third-party && npm run check:forbidden-apis    # vendored files, no Blazor/reflection/dynamic
dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release   # regenerate docs/api
node tools/docs-snippets.mjs && node tools/build-llms.mjs    # refresh the guides' code and the llms files
```

The showcase: `dotnet publish samples/Dnet.NetWasm.Showcase -c Release`, then serve
`samples/Dnet.NetWasm.Showcase/bin/Release/net10.0-netwasm/publish` with
`python3 tools/e2e/serve_static.py <dir> 8765`. A third argument, `/netwasm/`, serves it under that path, as the deployment
does.

### In VS Code

Open the folder and install the recommended C# extensions (`.vscode/extensions.json`; for `.nwui` highlighting, NetWasm.UI's
`nwui.vsix` from its releases).

- **Run and Debug (F5)** offers **Ejecutar todo** and **DnetPdfLab**. The first publishes all six apps in Release, builds the local
  packages for the examples and opens [Showcase](http://127.0.0.1:8765/) and [DnetPdfLab](http://127.0.0.1:8770/) in Chrome.
  The debugger targets Showcase. Choose **DnetPdfLab** to publish, serve and debug only the PDF editor.
  The terminal also links to the [guide examples](http://127.0.0.1:8766/), [Trace Viewer](http://127.0.0.1:8767/),
  [DnetImageLab](http://127.0.0.1:8768/), [DnetDocLab](http://127.0.0.1:8769/) and [DnetPdfLab](http://127.0.0.1:8770/). The first AOT build can take a few minutes.
  [DnetDocLab](samples/DnetDocLab/README.md) and [DnetPdfLab](samples/DnetPdfLab/README.md) start with the other samples.
  You can also start all six from the repository root with `python3 -B tools/e2e/run_samples.py`.

  F5 reuses servers already serving the same folders. If a reused server exits, the task takes over its
  port within two seconds of it becoming free. Stopping debugging stops only the servers started by F5.
  C# runs as AOT WebAssembly, so breakpoints work in the JavaScript modules only.
- **Terminal → Run Task:**
  - `build` (Cmd+Shift+B) and `test: unit`.
  - `playwright: install browsers`, once before the browser tests.
  - `test: browser`: the full suite, about 17 minutes. `test: browser, filtered` runs one class against the served showcase.
  - `test: browser with Blazor parity`: asks for the DnetBlazor checkout.
  - `test: external consumer`, `packages: pack and check`, `check: static`.
  - `samples: stop` stops the sample servers started by the launch task.

## Deploy the showcase

The showcase runs at https://datalnet.com/netwasm/, next to the Dnet.Blazor sample on https://datalnet.com.

- [Dockerfile.showcase](Dockerfile.showcase) publishes it with `-p:ShowcaseBasePath=/netwasm/`, which writes index.html's
  `<base href>`. The router and every local URL follow it. nginx serves the site under `/netwasm/` with
  [tools/deploy/showcase.nginx.conf.template](tools/deploy/showcase.nginx.conf.template), which sets the MIME types, gzip,
  the page for every route, the cache headers and the Content Security Policy that `SecurityTests` runs under.
- The `deploy-showcase` workflow (manual, [.github/workflows/deploy-showcase.yml](.github/workflows/deploy-showcase.yml))
  pushes the image to `ghcr.io/valdtechsso/dnetnetwasmui` and starts
  [dnetnetwasmui-docker-compose.yaml](dnetnetwasmui-docker-compose.yaml) on the Valdtech VPS. That is the same flow as DnetBlazor's
  `deploy-blazor-components`.
- In DnetWebProxy, `route-dnetnetwasmui-showcase` sends `datalnet.com/netwasm/*` to `192.168.0.79:80` without changing the path.
  Deploy the container before that proxy change.
- [DnetPdfLab](samples/DnetPdfLab/README.md) uses [Dnet.Pdf](src/Dnet.Pdf/README.md) for local PDF editing, assembly and export. See the [PDF ledger](docs/pdf/ledger.md) for coverage.
- [DnetImageLab](samples/DnetImageLab/README.md) compares [Photon 0.3.3 rebuilt with SIMD](samples/DnetImageLab/SIMD.md) in Rust and Dnet.Image in C# with NetWasm SIMD side by side.
- [Optional Dnet.Image packages](docs/image-extensions.md) add drawing, typography, advanced processing, modern codecs, colour conversion, reusable scenes, SVG, PDF and WebGPU filters independently.
  It has its own publish under `/netwasm/dnet-image-lab/`. Run it locally on port 8768. Its reference WASM stays separate from the editor.
- The same image serves the [trace viewer](samples/Dnet.NetWasm.TraceViewer/README.md) at
  https://datalnet.com/netwasm/trace-viewer/: its own publish, optimised apart from the showcase, under its own Content Security
  Policy (NetWasm.UI's strict one plus the Trusted Types policy that creates its engine's worker). The proxy route above covers it.

Locally:

```bash
docker build -f Dockerfile.showcase -t dnetnetwasmui-showcase . && docker run --rm -p 8088:80 dnetnetwasmui-showcase
DNET_NETWASM_BROWSER_TESTS=true DNET_NETWASM_SUBPATH_URL=http://localhost:8088/netwasm \
  dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~SubPathHostingTests
```

`SubPathHostingTests` serve the publish under `/netwasm/` by themselves. `DNET_NETWASM_SUBPATH_URL` points them at the
container instead.

## Publishing to NuGet

A `vX.Y.Z` tag matching `DnetNetWasmVersion` runs [publish-nuget.yml](.github/workflows/publish-nuget.yml): the whole CI, then
the three packages to NuGet.org with Trusted Publishing. Setup and release steps:
[docs/nuget-publishing.md](docs/nuget-publishing.md). The first release, `0.1.0-preview.1`, was published this way on 2026-12-09.

## Migration records

[docs/migration](docs/migration): environment and licences, component matrix, dependency scan, baseline,
progress, compatibility, performance, decisions (ADRs) and blockers.

## Licence

The Dnet.NetWasm UI components, including the ImageEditor integration, use the
[Dnet.Blazor commercial terms](LICENSE.txt). The embedded image processor has its own licence.

**Dnet.Image**, **Advanced**, **Animation**, **ColorManagement**, **Drawing**, **Gpu**, **Gpu.Native**, **ModernFormats**, **Pdf**, **Scene**, **Typography** and **Vector**
ship under [Apache-2.0](src/Dnet.Image/LICENSE.md). The C# port credits Silvia O'Dwyer and the Photon
contributors. Third-party code and data retain their respective terms. See the
[image licence inventory and redistribution guide](docs/image-licensing.md).

NetWasm.UI is MIT. The NetWasm compiler tooling is under the NetWasm Community License
(see [environment.md](docs/migration/environment.md#licences)).
