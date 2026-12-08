# Dnet.NetWasm

The Datalnet component library for [NetWasm.UI](https://github.com/matengo/NetWasm.UI): the look, design
tokens, themes and accessibility of [Dnet.Blazor](https://github.com/ValdtechSSO/DnetBlazor), built natively
on signals and compiled ahead of time to WebAssembly with NetWasm. It does not use or emulate Blazor.

**Status: preview `0.1.0-preview.1`, not published.** Every Dnet.Blazor family in scope is ported (`DnetFloatingDoubleList` is out of scope):
the basic components, the overlays (dialogs, toasts, tooltips, connected and floating panels), forms and validation, selects,
autocompletes, lists, pick lists, the date, week and time pickers, tree, steppers, the AdminLayout dashboard, the `BlgGrid` data
grid and the image editor, with localization, the full stylesheet and the themes. They are `implemented-unverified`, not
`verified`: the interaction suites have not run in Firefox (CI runs its smoke test) and the pixel comparison against the
official Linux goldens has not run (see
[the prerelease notes](docs/migration/prerelease.md) and [the component matrix](docs/migration/component-matrix.md)).

**Documentation:** [guides](docs/guide/README.md) · [API reference](docs/api/README.md) · [design tokens](docs/styling/tokens.md) ·
[differences from Dnet.Blazor](docs/migration/compatibility.md) · for AI agents: [llms.txt](docs/llms.txt).

## Use it

The app targets `net10.0-netwasm` with NetWasm.Sdk 0.16.0 (see `global.json`) and references
`NwUi.Browser` 0.19.x plus `Dnet.NetWasm` (and optionally `Dnet.NetWasm.Themes`):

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

The image editor's browser side is a separate package, `Dnet.NetWasm.ImageEditor` (its script and Photon, ADR-0014): reference
it and register it after `AddDnet()`, then place a `DnetImageEditor` and call `ShowDialog` with the image bytes:

```csharp
var services = new Services().AddDnet().AddDnetImageEditor();   // using Dnet.NetWasm.ImageEditor;

var editor = new DnetImageEditor { OnImageSelected = stream => { /* the edited image */ }, OnCancel = () => { } };
await editor.ShowDialog(new MemoryStream(bytes));
``` Switch themes with `document.documentElement.dataset.dnetTheme =
"dark"` (or `liquid-glass`, `liquid-glass-dark`, `modern`, `compact`, `high-contrast`), exactly as with
Dnet.Blazor. Differences from the Blazor API: [docs/migration/compatibility.md](docs/migration/compatibility.md).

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

- **Run and Debug (F5):**
  - *Showcase (publish, serve, Chrome)* publishes the showcase (AOT, a few minutes), serves it at http://127.0.0.1:8765 and opens
    Chrome with the JavaScript debugger.
  - *Showcase (last publish, Chrome)* skips the publish.
  - *Guides' examples (pack, publish, serve, Chrome)* packs the three packages and runs `samples/Dnet.NetWasm.Examples` from them
    at http://127.0.0.1:8766.

  Stopping the debugger stops the servers. C# runs as AOT WebAssembly, so breakpoints work in the JavaScript modules only.
- **Terminal → Run Task:**
  - `build` (Cmd+Shift+B) and `test: unit`.
  - `playwright: install browsers`, once before the browser tests.
  - `test: browser`: the full suite, about 17 minutes. `test: browser, filtered` runs one class against the served showcase.
  - `test: browser with Blazor parity`: asks for the DnetBlazor checkout.
  - `test: external consumer`, `packages: pack and check`, `check: static`.
  - `servers: stop all`.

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

Locally:

```bash
docker build -f Dockerfile.showcase -t dnetnetwasmui-showcase . && docker run --rm -p 8088:80 dnetnetwasmui-showcase
DNET_NETWASM_BROWSER_TESTS=true DNET_NETWASM_SUBPATH_URL=http://localhost:8088/netwasm \
  dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~SubPathHostingTests
```

`SubPathHostingTests` serve the publish under `/netwasm/` by themselves. `DNET_NETWASM_SUBPATH_URL` points them at the
container instead.

## Migration records

[docs/migration](docs/migration): environment and licences, component matrix, dependency scan, baseline,
progress, compatibility, performance, decisions (ADRs) and blockers.

## Licence

Same licence as Dnet.Blazor: see [LICENSE.txt](LICENSE.txt). NetWasm.UI is MIT; the NetWasm compiler
tooling is under the NetWasm Community License (see environment.md).
