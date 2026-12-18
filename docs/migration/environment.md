# Environment, versions and licences

Recorded on 2026-12-06 for the first preview. NetWasm.UI and its SDK were updated on 2026-12-12 and 2026-12-18.
Validate each dependency upgrade separately and record the results in [progress.md](progress.md).

## Sources

| Source | Version | Commit |
|---|---|---|
| DnetBlazor (`ValdtechSSO/DnetBlazor`, `main`) | 6.2.1 (+ a no-op commit) | `5f06e7830ac49d3c9725f012507ba6bc6b3c0d5b` |
| NetWasm.UI (`matengo/NetWasm.UI`) | tag `v0.22.0` | `4920150fe3e0f07d4670f45c8cf8d251f98d2d97` |
| NetWasm SDK (`zion-sati/NetWasm`) | tag `v0.17.0` (compiler banner `0.17.0 (6323b136)`) | `6323b136847437296f759e1e8682588ba285cb7e` |

The DnetBlazor files this repository reuses are listed with their SHA-256 in `styles.upstream.json`
(`npm run check:upstream-css` verifies them). The NetWasm.UI docs read for the port are those of the
`v0.19.0` tag: getting-started, components, templates, reactivity, libraries, component-library-tutorial,
headless-libraries (skimmed), testing, js-interop, compatibility, services; NetWasm: LIMITATIONS,
support-status, corelib-runtime, licensing.

## Toolchain

| Tool | Version | Where it is pinned |
|---|---|---|
| .NET SDK | 11.0.100 (`rollForward: latestPatch`) | `global.json` |
| NetWasm.Sdk | 0.17.0 | `global.json` `msbuild-sdks` and the external example project |
| NwUi, NwUi.Browser, NwUi.Testing | 0.22.0 (library range `[0.22.0, 0.23.0)`) | `Directory.Packages.props` (`NwUiVersion`) |
| App target framework | `net10.0-netwasm` | showcase and minimal csproj |
| Library target frameworks | `Dnet.NetWasm`: `netstandard2.1;net10.0` (ADR-0011); `Dnet.NetWasm.Themes`: `netstandard2.1`; `Dnet.NetWasm.ImageEditor`: `net10.0-netwasm` (ADR-0014); `LangVersion latest` | `src/*/*.csproj` |
| Test target framework | `net10.0` (desktop runtime 10.0.x) | test csproj |
| xUnit / runner / Test SDK | 2.9.3 / 3.1.1 / 17.14.1 | `Directory.Packages.props` |
| Microsoft.Playwright.Xunit | 1.61.0 (CLI 1.61.1-beta) — same as Dnet.Blazor.BrowserTests | `Directory.Packages.props` |
| Playwright browsers | chromium-1255 (headless shell), firefox-1532, webkit-2311 (WebKit 26.5) | installed by the Playwright CLI |
| Node.js | 24.18.0 locally (DnetBlazor CI uses 22.x) | — |
| webpack / css-loader / postcss-loader / autoprefixer / mini-css-extract-plugin | 5.76.3 / 6.7.3 / 7.1.0 / 10.4.14 / 2.7.5 | `package.json` + `package-lock.json` (DnetBlazor's lock, Photon removed) |
| Culture data for the localization generator | desktop .NET 11.0.0 on macOS 27.0.1 (system ICU) | `tools/Dnet.NetWasm.LocalizationGen` |
| Photon (browser test reference) | 0.3.3, npm `@silvia-odwyer/photon` | `third-party.json` (SHA-256 of each file) |
| Packages | deterministic, SourceLink (SDK), symbols in `.snupkg`, version `DnetNetWasmVersion` | `Directory.Build.props` |

Host: macOS 27.0.1 (Darwin 27.0.0, arm64).

The NwUi templates used for the Phase 1 spike were `NwUi.Templates::0.19.0` (`netwasm-ui`,
`netwasm-ui-lib`); the generated projects match the ones in this repository (same properties,
`NetWasmGarbageCollector=NetWasm`, `NetWasmTypeNames=false`).

## Commands

```bash
npm ci --ignore-scripts
npm run check:upstream-css        # vendored Dnet files unchanged
npm run lint:css                  # token rules R1–R10
npm run check:contrast            # WCAG gate for the material themes
npm run build:css                 # rebuild assets/dnet-styles.css (byte-identical to the Blazor bundle)
dotnet run --project tools/Dnet.NetWasm.LocalizationGen -- --check   # CI adds --strings-only: culture tables follow the ICU (B-17)
dotnet build DnetNetWasm.slnx -c Release
dotnet test tests/Dnet.NetWasm.UnitTests -c Release
tests/Dnet.NetWasm.BrowserTests/run.sh                                  # publish AOT + E2E
tests/Dnet.NetWasm.BrowserTests/run.sh --with-blazor ../DnetBlazor      # + computed-style parity
tools/check-package.sh            # pack, consume from samples/Dnet.NetWasm.Minimal, size budget (180 KiB)
tools/check-reproducible-pack.sh  # two clean packs give identical package contents
tools/check-external-consumer.sh  # samples/Dnet.NetWasm.Examples built outside the repository from the packages, browser-tested
npm run check:third-party         # Photon's files unchanged
npm run check:forbidden-apis      # no Blazor types, reflection, dynamic or expression compilation in src
dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release [-- --check]   # docs/api
node tools/docs-snippets.mjs [--check]   # the guides' code blocks from samples/Dnet.NetWasm.Examples
node tools/build-llms.mjs [--check]      # docs/llms.txt and docs/llms-full.txt
node tools/inventory/build-matrix.mjs --from ../DnetBlazor
```

The same commands are VS Code tasks and launch configurations in `.vscode` (README, "In VS Code").

Playwright browsers: `tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/node/<rid>/node
tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/cli.js install chromium firefox webkit`.

## Licences

| Component | Licence | Notes |
|---|---|---|
| DnetBlazor (source of the port, styles, catalogs) | Datalnet LSA 20211220 (`LICENSE.txt`, copied unchanged) | The port is by the same owner; the package carries the same licence file. |
| NetWasm.UI (`NwUi*`) | MIT | |
| NetWasm SDK — tooling (compiler, SDK, toolchain) | **NetWasm Community License 1.0** | Free for individuals, education, open source, evaluation and organisations with < 250 employees and < USD 10 M revenue; larger organisations need a GitHub Sponsors tier. Bundling/redistributing the tooling needs a separate agreement. **The owner must confirm which case applies before production use.** |
| NetWasm SDK — runtime, CoreLib, JS host, generated support code | MIT (GC implementations Apache-2.0) | What ships inside the published app. "Generated Output may be licensed and distributed under terms chosen by its author." |
| Photon 0.3.3 (C# port in `Dnet.Image`) | Apache-2.0 | The port includes the licence and [notices](../../src/Dnet.Image/THIRD-PARTY-NOTICES.md). The reference JS and WASM live under `tools/e2e/image/reference` (ADR-0019). |
| Bootstrap 4.3.1 (showcase only) | MIT | The Blazor sample's page base; not part of the packages. |
| webpack toolchain (build only) | MIT | Not shipped. |
| Playwright (tests only) | Apache-2.0 | Not shipped. |

No package has been published. Publishing needs the owner's explicit authorisation (plan §2).
