# Performance and size

## Method

- Release publish (`dotnet publish -c Release`: NetWasm AOT, `wasm-opt -Oz`, NetWasm GC), measured with
  `node tools/size-report.mjs <publish dir>`: raw, gzip -9 and Brotli q11 per file, `.d.mts` and
  `.type-symbols` excluded (not downloaded; `NetWasmTypeNames=false`). Same machine and toolchain as
  environment.md.
- These are first measurements to set budgets from, not targets met. Start-up, interaction latency and
  memory need the repeated-run protocol of the plan (≥ 20 runs, median and p95) and are **not measured
  yet** (see "Pending").

## Download size (2026-12-06, NwUi 0.19.0, NetWasm.Sdk 0.16.0)

| Scenario | `.wasm` Brotli | Dnet CSS Brotli | Total Brotli | Total raw |
|---|---:|---:|---:|---:|
| Phase 1 spike (template app + JSON source generation + interop experiments, no Dnet) | — | — | 293.4 KiB | 1233.0 KiB |
| `samples/Dnet.NetWasm.Minimal` — one `DnetButton` from the **package**, `AddDnet()` | 58.7 KiB | 42.9 KiB | **156.0 KiB** | 834.5 KiB |
| `samples/Dnet.NetWasm.Showcase` — 5 pages, sample catalog (1555 keys × 2), Bootstrap, 6 themes | 224.7 KiB | 42.9 + 21.9 (themes) KiB | 370.1 KiB | 2244.0 KiB |
| `samples/Dnet.NetWasm.Minimal` after the whole Phase 3 batch (still one Button) | 58.7 KiB | 42.9 KiB | 158.6 KiB¹ | 843.9 KiB |
| `samples/Dnet.NetWasm.Showcase` — 14 pages | 312.5 KiB | 42.9 + 21.9 KiB | 464.3 KiB | 2786.8 KiB |
| `samples/Dnet.NetWasm.Minimal` after Phase 4 (still one Button) | 60.1 KiB | 42.9 KiB | 161.4 KiB² | 856.5 KiB |
| `samples/Dnet.NetWasm.Showcase` — 19 pages (+ 5 overlay demos) | 359.3 KiB | 42.9 + 21.9 KiB | 516.9 KiB | 3080.8 KiB |
| `samples/Dnet.NetWasm.Showcase` — 20 pages (+ /InputText, form family) | 487.0 KiB³ | 42.9 + 21.9 KiB | 655.1 KiB | 3722.2 KiB |
| `samples/Dnet.NetWasm.Minimal` after the form family (still one Button) | 60.1 KiB | 42.9 KiB | 161.4 KiB | 856.5 KiB |
| `samples/Dnet.NetWasm.Showcase` — 23 pages (+ Select, Autocomplete, FormValidation) | 535.3 KiB | 42.9 + 21.9 KiB | 732.9 KiB | 4218.7 KiB |
| `samples/Dnet.NetWasm.Minimal` after the `.nwui` rewrite (ADR-0010, still one Button) | 64.0 KiB | 42.9 KiB | 165.3 KiB⁴ | 870.5 KiB |
| `samples/Dnet.NetWasm.Showcase` — 23 pages after the `.nwui` rewrite | 539.9 KiB | 42.9 + 21.9 KiB | 737.6 KiB | 4264.2 KiB |
| `samples/Dnet.NetWasm.Showcase` — 31 pages, with time zone data for ten zones (B-18) | 743.3 KiB | 42.9 + 21.9 KiB | 1124.2 KiB⁵ | 9038.0 KiB |
| `samples/Dnet.NetWasm.Minimal` after AdminLayout (still one Button) | 64.0 KiB | 42.9 KiB | 166.1 KiB⁶ | 873.0 KiB |
| `samples/Dnet.NetWasm.Showcase` — every ported page (+ /Localization, /theming) on the AdminLayout shell, the sample's MainLayout | 773.3 KiB | 42.9 + 21.9 KiB | 1159.3 KiB | 9303.0 KiB |
| `samples/Dnet.NetWasm.Minimal` after the grid (still one Button) | 64.0 KiB | 42.9 KiB | 169.5 KiB⁸ | 887.6 KiB |
| `samples/Dnet.NetWasm.Showcase` — + BlgGrid and its eight client-side sample pages | 850.0 KiB | 42.9 + 21.9 KiB | 1239.6 KiB⁷ | 9838.8 KiB |
| `samples/Dnet.NetWasm.Minimal` after the image editor (still one Button) | 64.0 KiB | 42.9 KiB | 169.5 KiB⁹ | 887.6 KiB |
| `samples/Dnet.NetWasm.Showcase` — + /ImageEditor and the `Dnet.NetWasm.ImageEditor` package | 894.5 KiB | 42.9 + 21.9 KiB | 1818.2 KiB¹⁰ (1294.1 KiB without Photon) | 12104.1 KiB |
| `samples/Dnet.NetWasm.Minimal` after `DnetVirtualize` (still one Button) | 64.0 KiB | 42.9 KiB | 177.1 KiB¹¹ | 925.2 KiB |
| `samples/Dnet.NetWasm.Showcase` — Select, Autocomplete and List panels virtualized (ADR-0016) | 922.6 KiB | 42.9 + 21.9 KiB | 1853.9 KiB¹² | 12655.7 KiB |

¹ The extra 2.6 KiB are `dnet.mjs` and the two custom-element scripts, served but only downloaded by
apps that link `dnet.mjs`. The Minimal wasm did not grow: AOT keeps only reachable code, so components an
app does not use cost nothing.

² +1.4 KiB of wasm: `AddDnet()` now registers the overlay services, so their code is reachable even in an
app that never opens an overlay; +1.4 KiB of served `dnet-overlay-behaviors.js` (downloaded only with
`dnet.mjs`). Still under the proposed 165 KiB budget.

³ 64.8 KiB of it is `System.Text.RegularExpressions`, used by the sample's `[RegularExpression]` email rule
(`DnetValidators.RegularExpression`); with `EmailAddress` instead the wasm is 422.2 KiB. Only apps that use
the regular-expression rule pay for it.

⁴ +3.9 KiB of wasm (+14.1 KiB raw): with the components authored as `.nwui` templates (ADR-0010), the app
compiles NetWasm.UI's template runtime (static HTML templates cloned and bound), which the hand-written
`Html.Button(...)` did not use. Measured with `tools/check-package.sh` on the same machine at `ed4ac13`
(161.4 KiB, before the rewrite) and after it (165.3 KiB). It is 2.4 %, under the 5 %/10 KiB alert threshold,
but 0.3 KiB over the proposed 165 KiB budget for Minimal. The showcase grew by 4.6 KiB (0.6 %). The Minimal
budget was then set to 170 KiB (decision of 2026-12-06).

⁵ 177.6 KiB of it (3282.4 KiB raw) is `Dnet.NetWasm.Showcase.wasm.tz-info`, the time zone data for ten zones. Only a
browser whose zone is not UTC downloads it. All 598 zones would cost 1.84 MiB Brotli (38.8 MiB raw). The library,
and so `samples/Dnet.NetWasm.Minimal`, ships no zone data.

⁶ +0.8 KiB: `dnet-admin-layout.js` (0.7 KiB Brotli), served with `dnet.mjs`, and `AddDnet()` registering the layout's
message service. The Minimal wasm is unchanged (64.0 KiB): AdminLayout is not referenced. Under the 170 KiB budget.

⁷ +80.3 KiB: the grid's components and model (+76.7 KiB wasm), `dnet-blgrid.js` (3.4 KiB Brotli, served with `dnet.mjs`) and the
eight pages.

⁸ The Minimal wasm is unchanged: the grid is not referenced. The +3.4 KiB is `dnet-blgrid.js`, which the package serves with the
other `dnet.mjs` scripts. Minimal does not link `dnet.mjs`, so a browser never downloads it, but the size report counts every
published file. Minimal is 0.5 KiB under the 170 KiB budget. The next served script would cross it unless the report leaves out
files the app does not load.

⁹ Unchanged: the editor's components are in the library but not referenced, so AOT drops them, and its script and Photon are
in the separate `Dnet.NetWasm.ImageEditor` package, which Minimal does not reference (ADR-0014).

¹⁰ +578.6 KiB published, of which 524.1 KiB is Photon (`photon_rs_bg.wasm` 506.1, `photon_rs.js` 15.0, licence 3.0), downloaded only
once an editor opens a picture (browser test `Photon_is_downloaded_only_once_an_editor_opens_a_picture`). The rest, +54.5 KiB, is
what the showcase downloads at start: the editor's components, the page and the `[JSImport]` interop (+44.5 KiB wasm), the editor
script bundled into `netwasm.page.mjs`, the page's stylesheet (1.1 KiB) and the sample's logo (4.2 KiB).

¹¹ The Minimal wasm is unchanged: `DnetVirtualize` is not referenced. The +7.6 KiB is `dnet-virtualize.js` (37.4 KiB raw), which the
package serves with the other `dnet.mjs` scripts. Minimal does not link `dnet.mjs`, so a browser never downloads any of them (15.7 KiB
Brotli in all), but the size report counts every published file. Measured that way, Minimal was 7.1 KiB over the 170 KiB budget. The
owner chose to keep counting every published file and raised the budget to **180 KiB** (decision of 2026-12-07).

¹² +35.7 KiB: `dnet-virtualize.js` (7.6 KiB) and +28.1 KiB of wasm, measured together with the Select and grid parameter changes
that are in the same working tree (progress.md, 2026-12-07).

Observations:

- The Dnet stylesheet (343 KiB raw, 42.9 KiB Brotli) is the same bundle Dnet.Blazor ships; it is loaded
  whole whatever components an app uses, as in Dnet.Blazor. Splitting it per component is possible later
  (the sources are per component) but would change how consumers link styles; not done.
- The NetWasm runtime modules (`netwasm.runtime.*.mjs`, ~45 KiB Brotli) are a fixed cost of every app.
- Themes cost nothing unless the app references `Dnet.NetWasm.Themes`.
- Most of the showcase's wasm is the demo's own copy (the sample catalog and its reverse lookup), not the
  library.

## Budgets

Alert thresholds from plan §8.3, applied per scenario against the numbers above: investigate a Brotli
increase of more than 5 % or 10 KiB, whichever comes first. The Minimal budget is approved; the showcase is
tracked per page.

| Scenario | Budget (Brotli total) |
|---|---:|
| Minimal (Button only) | **180 KiB** (approved 2026-12-07, note 11; before that 170 KiB from 2026-12-06, note 4, and the proposed 165 KiB; currently 177.1 KiB) |
| Showcase | grows with each ported page; track per page added |

## Pending

- Start-up (FCP, app ready) cold/warm, local network and mobile profile, ≥ 20 runs.
- Granular updates: node/listener counts per interaction (the route-cycling test already checks that 50
  round trips leave the DOM node count unchanged).
- Interaction latency medians/p95 and comparison with the same scenarios on Blazor WebAssembly
  (interpreted and AOT).
- Memory beyond node/listener counts (JS heap and wasm memory over long sessions).

## Image editor edit cycles (Phase 8 gate, 2026-12-07)

`ImageEditorTests.Repeated_edit_cycles_leave_no_nodes_listeners_or_heap_behind` (Chromium, DevTools `Performance.getMetrics`
after two forced GCs, plus a walk of the attached document). One cycle opens the sample's logo, turns it, applies (an export
through the browser, read back into .NET), clears the result, opens it again and cancels. After one warm-up cycle, then after 25
and 50 cycles:

| Attached nodes | Live nodes | JS event listeners | JS heap used |
|---|---|---|---|
| 1537 → 1537 → 1537 | 1907 → 1907 → 1907 | 79 → 79 → 79 | 4.3 → 4.8 → 4.9 MiB |

The heap grows by 0.5 MiB over the first 25 cycles and 0.1 MiB over the next 25: bounded, not a leak per cycle. Photon's own
WebAssembly memory is loaded once and reused.

## Overlay open/close cycles (Phase 4 gate, 2026-12-06)

`OverlayTests.One_hundred_open_close_cycles_leave_no_nodes_or_listeners_behind` (Chromium, DevTools
`Performance.getMetrics` after two forced GCs, plus a walk of the attached document). After one warm-up
cycle, then after 100 and 200 cycles:

| Overlay | Attached nodes | Live nodes | JS event listeners |
|---|---|---|---|
| Dialog | 296 → 296 → 296 | 343 → 343 → 343 | 34 → 34 → 34 |
| Connected panel | 310 → 310 → 310 | 360 → 360 → 360 | 33 → 33 → 33 |
| Tooltip | 286 → 286 → 286 | 333 → 333 → 333 | 45 → 45 → 45 |
| Floating panel | 292 → 292 → 292 | 363 → 363 → 363 | 34 → 34 → 34 |

With a single forced GC the live-node count read +55 after the first 100 dialog cycles while the attached
count stayed flat; a second GC collects them, so it was collection timing, not retention.
