# Prerelease 0.1.0-preview.1

A local, partial prerelease (plan §10): packed and tested here, **not published**, and **not stable**. Publishing to NuGet and
tagging need the owner's authorisation.

## Packages

| Package | Target | Contents |
|---|---|---|
| `Dnet.NetWasm` 0.1.0-preview.1 | `netstandard2.1`, `net10.0` | Components, services, localization, `dnet-styles.css`, `dnet.mjs` and its custom elements |
| `Dnet.NetWasm.Themes` 0.1.0-preview.1 | `netstandard2.1` | Six themes |
| `Dnet.NetWasm.ImageEditor` 0.1.0-preview.1 | `net10.0-netwasm` | The image editor's `[JSImport]` side, its script, Photon 0.3.3 (Apache-2.0) |

Each package has a README, the Datalnet licence, XML documentation, symbols (`.snupkg`) with SourceLink to the commit, and
deterministic contents (`tools/check-reproducible-pack.sh`). Build them with `tools/check-package.sh` into `artifacts/packages`.

## Scope

Of Dnet.Blazor 6.2.1's 39 families, 38 are ported and `implemented-unverified`, and `FloatingDoubleList` is `pending`. `Virtualize`
is `DnetVirtualize`, the port of the ASP.NET Core component that Dnet.Blazor's panels use. Dnet.Blazor's own copy is obsolete and
unused (ADR-0016). The matrix lists every family with its evidence:
[component-matrix.md](component-matrix.md).

Every page of the Blazor sample has its counterpart in the showcase except:

- `/FloatingDoubleList`: the family is **not ported** (`pending`, deferred at the owner's request).
- `/ServerSideOperationsExample`: it posts to an API that the client sample does not host, and it is not in the sample's menu.

## Evidence (2026-12-07)

- Build: `DnetNetWasm.slnx` in Release, 0 warnings with `TreatWarningsAsErrors`.
- Tests: the unit tests and the browser suite (AOT publish; Chromium, with WebKit for the smoke, image editor, grid and parity
  cases); computed-style parity with the running Blazor sample in four themes; the strict Content Security Policy on the showcase
  (`SecurityTests`). Counts and dates: [progress.md](progress.md).
- Consumption: `samples/Dnet.NetWasm.Minimal` from the packages (177.1 KiB Brotli, under its 180 KiB budget), and the guides'
  examples built **outside the repository** from the packages and run in Chromium and WebKit under the strict policy
  (`tools/check-external-consumer.sh`).
- Checks: vendored stylesheets byte-identical to Dnet.Blazor's, Photon's files unchanged, no forbidden API (Blazor types,
  reflection, `dynamic`, expression compilation), generated localization tables, API reference, guides and llms files current.

## Why not `verified`, and what is open

| Gap | Where |
|---|---|
| Firefox has not run: it cannot start in the agent's sandbox; the CI workflow runs it but has never been executed (nothing pushed) | B-06 |
| No pixel comparison against Dnet.Blazor's official Linux goldens (computed-style parity runs instead) | B-04 |
| `DnetFloatingDoubleList` not ported | matrix |
| Generic components cannot be used from an app's `.nwui` templates | B-14 (NetWasm.UI) |
| `DnetInputBase<TValue>` is not a public base class | B-15 (NetWasm.UI) |
| Spanish 12-hour times: one space character differs from Blazor WebAssembly | B-17 (needs the owner's choice of data source) |
| Dates are UTC unless the app ships time zone data | B-18 (documented for apps) |
| Start-up, interaction latency and long-session memory not measured with the plan's repeated-run protocol; grid benchmarks against the same scenario not run | performance.md |
| Two image editors open at once and the editor's export cap are not exercised end to end | progress.md, Phase 8 |
| NetWasm compiler licence for the owner's organisation not confirmed | environment.md |

Deliberate deviations from Dnet.Blazor's API and behaviour, family by family: [compatibility.md](compatibility.md). Decisions:
[decisions](decisions).

## Next steps that need the owner

1. Push the branch so that the CI workflow runs (Firefox, Linux) and, with `DNET_BLAZOR_PARITY`, the parity job.
2. Decide B-17's data source and whether to port `DnetFloatingDoubleList` before a first public preview.
3. Confirm the NetWasm Community License case, then authorise publishing (and its own workflow).
