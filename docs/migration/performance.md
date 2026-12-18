# Performance and size

## Method

- Release publish (`dotnet publish -c Release`: NetWasm AOT, `wasm-opt -Oz`, NetWasm GC), measured with
  `node tools/size-report.mjs <publish dir>`: raw, gzip -9 and Brotli q11 per file, `.d.mts` and
  `.type-symbols` excluded (not downloaded; `NetWasmTypeNames=false`). Same machine and toolchain as
  environment.md.
- These are first measurements to set budgets from, not targets met. The client-side grid interaction measurements below use the repeated-run
  protocol (≥ 20 runs, median and p95). See "Pending" for the remaining measurements.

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
| `samples/Dnet.NetWasm.Minimal` after the grid's additions and the PickList's look in every theme (still one Button) | 59.0 KiB | 42.9 + 2.3 KiB | 182.0 KiB¹³ | 948.4 KiB |
| `samples/Dnet.NetWasm.Minimal` after the List's paging footer (ADR-0028, still one Button) | 59.0 KiB | 42.9 + 2.4 KiB | 182.1 KiB | 948.9 KiB |
| `samples/Dnet.NetWasm.Minimal` after the PickList's fixed height (ADR-0029, still one Button) | 59.0 KiB | 42.9 + 2.5 KiB | 182.2 KiB | 949.3 KiB |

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

¹³ Measured on 2026-12-18 from the packages. Two served files grew it: `dnet-blgrid.js`, now 10.1 KiB (column resize, keyboard
navigation and the scrollbar gutter; ADR-0021), which took Minimal to 179.7 KiB, and `dnet-styles-netwasm.css` (2.3 KiB; ADR-0027),
the port's own rules, which every app links. That is 2.0 KiB over the 180 KiB budget, so the owner raised it to **185 KiB**
(decision of 2026-12-18).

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
| Minimal (Button only) | **185 KiB** (approved 2026-12-18, note 13; before that 180 KiB from 2026-12-07, note 11, 170 KiB from 2026-12-06, note 4, and the proposed 165 KiB; currently 182.2 KiB) |
| Showcase | grows with each ported page; track per page added |

## Pending

- Start-up (FCP, app ready) cold/warm, local network and mobile profile, ≥ 20 runs.
- Granular updates: node/listener counts per interaction (the route-cycling test already checks that 50
  round trips leave the DOM node count unchanged).
- Interaction latency medians/p95 and Blazor comparisons for components beyond the grid.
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

## Client-side grid interactions

Run the Playwright benchmark from the repository root with the pinned SDK and Playwright Chromium installed.

```sh
DNET_GRID_PERF=1 tests/Dnet.NetWasm.BrowserTests/run.sh --filter FullyQualifiedName~GridPerformanceTests
```

The runner publishes the Showcase in AOT Release. The three fixtures at `/BlGrid/performance/{1000,10000,50000}`
use the same three columns, deterministic data, a 560 px high grid, 40 px rows and virtualization over the entire
dataset. Chromium runs headless at 1280 × 900. Each size gets one discarded warm-up and 20 measured trials.
Each trial starts with a fresh navigation and waits for the grid and fonts. Loading is outside the timings.

- **Filter** measures a single input event that retains exactly 10% of the names, including the control's 300 ms debounce.
- **Sort** measures a click that orders the full dataset by a permuted numeric rank, after clearing the filter.
- **Group** measures a click that groups the sorted dataset by company. The probe verifies the ten distinct collapsed group labels.
- **Scroll** in the [bounded-surface comparison](#bounded-scroll-surface) moves 6,000 px down and back up over
  1.2 seconds each way, using relative scroll input. It samples the top, centre and bottom of the first column
  every animation frame, verifies row 150 at the destination and checks the return to the start.
  The historical tables below used a one-way sweep with centre-point sampling.

Action latency ends one animation frame after the expected DOM is observed, a proxy for the visible result.
Scroll percentiles pool frame intervals from the 20 trials. They describe this scripted scroll in headless Chromium.
Each size writes the summary, browser version and all samples to `artifacts/grid-performance/<runtime>/<rows>.json`.

Initial NetWasm-only run on 2026-12-07 with Chromium 149.0.7827.55, macOS 27.0.1 arm64. Times are median / p95 in milliseconds.

| Rows | Filter | Sort | Group | Scroll frame interval | Frames > 33.4 ms / sampled | Blank samples | Peak mounted rows |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | 318.5 / 320.3 | 14.0 / 14.9 | 14.9 / 15.1 | 8.3 / 9.1 | 0 / 2,888 | 0 | 56 |
| 10,000 | 316.0 / 317.5 | 15.2 / 17.4 | 15.2 / 15.5 | 8.3 / 9.1 | 0 / 2,886 | 0 | 56 |
| 50,000 | 324.8 / 328.8 | 23.6 / 30.3 | 21.7 / 24.9 | 8.3 / 9.1 | 0 / 2,888 | 0 | 56 |

### Dnet.Blazor and NetWasm comparison

Measured on 2026-12-07 on macOS 27.0.1 arm64 in headless Chromium 149.0.7827.55. All builds finished
before measurements. The same Playwright probe ran sequentially against the default Blazor WASM Release
publish (Mono, prebuilt runtime), NetWasm AOT, and Blazor WASM Release with `RunAOTCompilation=true`.
The AOT build log confirmed compilation of `Dnet.Blazor.dll`. Each combination passed all four operations
in 20 measured trials, 180 trials in total. Timings are median / p95 in milliseconds.

| Rows | Runtime | Filter | Sort | Group | Scroll interval | Intervals >33.4 ms / total | Blank samples | Peak mounted rows |
|---:|:---|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | NetWasm AOT | 318.7 / 321.0 | 13.8 / 14.4 | 14.6 / 15.4 | 8.3 / 9.0 | 0 / 2,889 | 0 | 56 |
| 1,000 | Blazor WASM, default Release | 337.3 / 342.5 | 21.1 / 24.3 | 12.5 / 13.5 | 8.3 / 9.0 | 0 / 2,877 | 0 | 56 |
| 1,000 | Blazor WASM, AOT | 324.0 / 328.3 | 17.8 / 19.8 | 14.3 / 15.0 | 8.3 / 8.9 | 0 / 2,888 | 0 | 56 |
| 10,000 | NetWasm AOT | 315.7 / 317.7 | 16.1 / 17.5 | 15.0 / 15.3 | 8.3 / 9.0 | 0 / 2,889 | 0 | 56 |
| 10,000 | Blazor WASM, default Release | 338.7 / 346.0 | 42.3 / 46.3 | 33.5 / 35.2 | 8.3 / 9.1 | 0 / 2,877 | 0 | 56 |
| 10,000 | Blazor WASM, AOT | 321.4 / 325.9 | 34.2 / 36.9 | 14.5 / 16.2 | 8.3 / 9.0 | 0 / 2,887 | 0 | 56 |
| 50,000 | NetWasm AOT | 323.1 / 327.9 | 24.4 / 29.7 | 22.4 / 24.4 | 8.3 / 9.0 | 0 / 2,887 | 0 | 56 |
| 50,000 | Blazor WASM, default Release | 367.1 / 376.7 | 131.9 / 150.7 | 86.6 / 100.8 | 8.3 / 9.0 | 0 / 2,883 | 0 | 56 |
| 50,000 | Blazor WASM, AOT | 339.9 / 343.6 | 97.6 / 103.7 | 37.8 / 40.2 | 8.3 / 8.9 | 0 / 2,884 | 0 | 56 |

### NetWasm AOT with 500,000 rows

Run the larger fixture on its own with the same browser, data distribution and interaction checks.

```sh
DNET_GRID_PERF=1 DNET_GRID_RUNTIME=netwasm DNET_GRID_ROWS=500000 tests/Dnet.NetWasm.BrowserTests/run.sh --filter FullyQualifiedName~GridPerformanceTests
```

On the same macOS arm64 host and Chromium version as the 50,000-row comparison, all 20 measured trials
completed after one discarded warm-up. The filter returned 50,000 matches and grouping produced ten
collapsed companies. The 6,000 px scroll was verified in each trial. Times are median / p95 in milliseconds.

| Rows | Filter | Sort | Group | Scroll frame interval | Frames > 33.4 ms / sampled | Blank samples | Peak mounted rows |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 500,000 | 401.4 / 405.9 | 234.0 / 241.9 | 210.9 / 223.0 | 8.3 / 9.0 | 0 / 2,885 | 0 | 56 |

### NetWasm AOT with 1,000,000 rows and 20 columns

```sh
DNET_GRID_PERF=1 DNET_GRID_RUNTIME=netwasm DNET_GRID_ROWS=1000000 tests/Dnet.NetWasm.BrowserTests/run.sh --filter FullyQualifiedName~GridPerformanceTests
```

This fixture adds 17 populated columns to the three used in the smaller benchmarks. It generates all data
locally, uses 40 px rows and retains the same filter, numeric sort and ten-company grouping. The probe checks
the declared column count and a value from the twentieth column before timing. A separate fresh navigation
checks the bottom of the viewport after scrolling to the end of the unfiltered data.

On macOS 27.0.1 arm64, Chromium 149.0.7827.55 completed one warm-up and 20 measured trials.
Times are median / p95 in milliseconds. The filter returned 100,000 rows and includes a 300 ms debounce.
Sorting and grouping acted on the full million rows. Startup and dataset creation are outside these timings.

| Filter | Sort | Group | Scroll frame interval | Frames > 33.4 ms / sampled | Blank samples | Peak mounted rows |
|---:|---:|---:|---:|---:|---:|---:|
| 498.1 / 502.7 | 624.2 / 736.7 | 439.2 / 488.7 | 8.3 / 16.7 | 3 / 2,561 | 144 (5.6%) | 56 |

The 6,000 px scroll reached its target in every trial. The first-column sample point was uncovered in
7 or 8 samples per trial. In a separate end-of-scroll check, the nominal row height summed to 40,000,000 px
but the measured scroll height was 33,554,432 px. At the maximum scroll position, the last row was mounted
with its top 2,600 px below the top of the 405 px viewport. Chromium could not display it by scrolling to
the bottom. Raw timings and the independent geometry check are in `netwasm/1000000x20.json` and
`netwasm/1000000x20-end.json` under `artifacts/grid-performance`.

### Bounded scroll surface

Measured on macOS arm64 with Playwright 1.61.0 and headless Chromium 149.0.7827.55. The baseline is commit
`fd72e0a`. Both 1,000,000 × 20 runs used the same Playwright probe, one discarded warm-up and 20 measured
trials, with fresh navigation between trials. The original and corrected AOT builds ran consecutively. All rows
and operations were local to the browser.

| 1,000,000 rows × 20 columns | Before | After |
|---|---:|---:|
| Filter, ms (median / p95) | 494.2 / 504.0 | 500.4 / 506.4 |
| Sort, ms (median / p95) | 658.0 / 716.7 | 649.0 / 669.6 |
| Group, ms (median / p95) | 495.1 / 508.7 | 494.9 / 519.9 |
| Scroll frame interval, ms (median / p95) | 8.3 / 10.3 | 8.3 / 9.5 |
| Intervals > 33.4 ms / sampled | 1 / 5,462 | 0 / 5,774 |
| Samples with a gap, down / up | 146 / 0 | 0 / 0 |
| Peak mounted rows | 56 | 56 |
| Scroll height, px | 33,554,432 | 4,000,000 |
| Top of final cell relative to viewport, px | 2600 | 365 |
| Final cell visible and hit-testable | No | Yes |

The viewport was 405 px high. A gap is one sampled frame in which at least one of the three first-column hit
tests missed a cell. Frames are sampled on the main thread. The filter timing includes the 300 ms debounce.
Sorting and grouping process the full dataset. Median filter time increased by 6.2 ms and median sort time
fell by 9.1 ms. Median grouping time moved by less than 1 ms. Its p95 increased by 11.2 ms.

| Control | Trials per build | Before gaps, down / up | After gaps, down / up | Last row before / after |
|---|---:|---:|---:|---|
| 50,000 × 3 | 2 | 0 / 0 | 0 / 0 | — |
| 500,000 × 3 | 2 | 0 / 0 | 0 / 0 | No / Yes |
| 500,000 × 20 | 20 | 0 / 0 | 0 / 0 | No / Yes |
| 1,000,000 × 3 | 2 | 14 / 0 | 0 / 0 | No / Yes |

In a separate trace on the baseline, the first mounted row jumped to 161,100 at `scrollTop = 1560`, exposing
both edges of the viewport. Filtering from the bottom briefly exposed both edges before settling on the last
matching row. In the corrected trace, the first sampled filtered frame already showed logical rows 99,990
and 100,000 at the two edges. The 500,000-row baseline also missed the bottom hit test despite placing
the final cell within the viewport. The endpoint check verifies both geometry and the cell under the pointer.

Run the following command on each revision, setting `DNET_GRID_RUN` to `before` or `after`. The JSON reports in
`artifacts/grid-performance/netwasm/{before,after}/1000000x20.json` contain the complete trials, frame
intervals, browser version and endpoint measurements.

```sh
DNET_GRID_PERF=1 DNET_GRID_RUNTIME=netwasm DNET_GRID_ROWS=1000000 DNET_GRID_COLUMNS=20 DNET_GRID_RUN=after \
  tests/Dnet.NetWasm.BrowserTests/run.sh --filter FullyQualifiedName~GridPerformanceTests
```

### Cells without rows, one signal per mounted cell (2026-12-08)

[ADR-0018](decisions/ADR-0018-grid-flat-cells.md) removes the row element and the grid-wide refresh of every mounted cell. The
1,000,000 × 20 fixture now also measures an update. It replaces the first 1,000 rows, every mounted one among them, with copies
that have another greeting and calls `SetRowDataAsync`. It ends one frame after every mounted greeting cell shows the new value.
The fixture has no `RowKeySelector`.

Both builds ran on macOS 27.0.1 arm64 with headless Chromium 149.0.7827.55. Each had one discarded warm-up and 20 measured trials,
with a fresh navigation between trials. The baseline is `1c0a8c7` with the same fixture, probe and test changes applied. The
change ran first, then the baseline, consecutively on the same host. Times are median / p95 in milliseconds.

| 1,000,000 rows × 20 columns | Before (`1c0a8c7`) | After |
|---|---:|---:|
| Filter (includes the 300 ms debounce) | 496.3 / 498.6 | 465.9 / 469.0 |
| Sort | 585.6 / 609.0 | 368.9 / 373.9 |
| Group | 413.7 / 427.7 | 418.3 / 427.7 |
| Update 1,000 rows (`SetRowDataAsync`) | 412.9 / 422.7 | 283.8 / 292.8 |
| Scroll frame interval | 8.3 / 9.7 | 8.3 / 10.0 |
| Intervals > 33.4 ms / sampled | 0 / 5,697 | 0 / 5,780 |
| Samples with a gap, down / up | 0 / 0 | 0 / 0 |
| Peak mounted rows | 56 | 56 |
| Final cell visible and hit-testable | Yes | Yes |

Three changes account for the gains:
- Without a column that spans rows, the grid no longer allocates three dictionaries for each of the million rows on every update.
- Sorting reads the integer rank directly instead of formatting and parsing it.
- An update no longer evaluates every mounted cell's bindings. It recomputes their values and writes the 1,000 rows' greeting
  cells that are mounted.

Grouping and scrolling stay within noise. The JSON reports are `artifacts/grid-performance/netwasm/{before,after}/1000000x20.json`.

```sh
DNET_GRID_PERF=1 DNET_GRID_RUNTIME=netwasm DNET_GRID_ROWS=1000000 DNET_GRID_COLUMNS=20 DNET_GRID_RUN=after \
  tests/Dnet.NetWasm.BrowserTests/run.sh --filter FullyQualifiedName~GridPerformanceTests
```

### Filtering, sorting and grouping with less work per row (2026-12-08)

The services keep Dnet.Blazor's results. [GridAlgorithmEquivalenceTests](../../tests/Dnet.NetWasm.UnitTests/GridAlgorithmEquivalenceTests.cs)
compare them with Dnet.Blazor's algorithm in four cultures. The work per row changes as follows:
- **Every operation's update of the rows.**
  - The tree is flattened into one list. Before, the grid built a list per node and then filtered a copy.
  - The id index is built only for a lookup outside the rendered window.
  - Without stable keys, selection keys are neither captured nor restored. That had walked the tree with one iterator per node.
  - A row's render key is made when a cell needs it.
  - The default filters are not called while none is set and every node is visible.
- **Filters.** A filter writes every node below the root, so the separate reset pass is skipped.
  - Advanced filters prepare their values once instead of once per row: lowered text, the ASCII test, and the parsed number and date.
    They read the cell once per filter. They compare ASCII text without lowering it, and integers without formatting them.
  - Simple filters format integers into a buffer.
- **Grouping.** It reads each row's value without Dnet.Blazor's cache keyed by a string per row.
- **Sorting.** It reads integers and decimals directly when the current culture writes them as the invariant parse reads.

Measured as in [the previous section](#cells-without-rows-one-signal-per-mounted-cell-2026-12-08), on the same host and browser, with
20 trials after one warm-up. The baseline is `17f7497`. Times are median / p95 in milliseconds.

| 1,000,000 rows × 20 columns | Before (`17f7497`) | After |
|---|---:|---:|
| Filter (includes the 300 ms debounce) | 465.7 / 468.2 | 423.9 / 428.4 |
| Sort | 364.9 / 380.9 | 214.8 / 219.6 |
| Group | 409.7 / 416.8 | 222.5 / 227.8 |
| Update 1,000 rows (`SetRowDataAsync`) | 282.2 / 288.4 | 89.6 / 92.2 |
| Scroll frame interval | 8.3 / 9.3 | 8.3 / 9.4 |
| Intervals > 33.4 ms / sampled | 0 / 5,773 | 0 / 5,771 |
| Samples with a gap, down / up | 0 / 0 | 0 / 0 |
| Peak mounted rows | 56 | 56 |

Without the debounce, filtering takes about 124 ms instead of 166 ms. Text sorting still compares with the current culture, as
Dnet.Blazor does. It is the slowest sort: about 800 ms for a million rows in desktop .NET with ICU, and it is not part of this
benchmark. The JSON reports are `artifacts/grid-performance/netwasm/algorithms-{before,after}/1000000x20.json`.

### Filtering while typing (2026-12-08)

Timings in the AOT build of the 1,000,000 × 20 page show where a filter pass went. The service took about 88 ms of it. A walk
over the million nodes cost about 29 ns per node, and `IndexOf(…, OrdinalIgnoreCase)` took 23–27 ms. Updating the rows took about
11 ms and refreshing the cells less than 1 ms. The changes:
- Rows are filtered, reset and flattened in a loop, not with a call per row.
- An ASCII text is searched for an ASCII filter with ASCII case folding, which gives `IndexOf(…, OrdinalIgnoreCase)`'s result; a text
  with any other character is searched by `IndexOf`. A text value skips `ToString()`.
- **Narrowing.** The default filter remembers its last pass over a tree without groups. A stricter filter on the same rows tests
  only the rows that passed: more text in a column's filter, or another column. With one text filter it also keeps those rows'
  texts. The rows that passed are spread over the heap, and reaching each text through its node and data cost about 450 ns a row,
  against about 40 ns for a walk in order. The grid forgets the pass when it rebuilds its rows.

The fixture now also measures a refinement: "Match 9" typed after "Match". Same host, browser and method as above, 20 trials.
The baseline is `914af8d`. Times are median / p95 in milliseconds, and both filters include the 300 ms debounce.

| 1,000,000 rows × 20 columns | Before (`914af8d`) | After |
|---|---:|---:|
| Filter "Match" | 424.6 / 427.9 | 370.4 / 378.1 |
| Refine to "Match 9" | 417.9 / 419.9 | 355.7 / 358.1 |
| Sort | 211.9 / 217.8 | 200.6 / 205.7 |
| Group | 221.2 / 229.3 | 221.6 / 225.0 |
| Update 1,000 rows | 90.8 / 93.8 | 78.7 / 81.4 |
| Scroll frame interval | 8.3 / 10.0 | 8.3 / 9.5 |
| Intervals > 33.4 ms / sampled, gaps | 0, 0 | 0, 0 |

After the debounce, filtering takes about 70 ms instead of 125 ms, and refining about 56 ms instead of 118 ms. Most of what remains
is replacing the 1,120 mounted cells with the new rows' cells, and the two frames the probe waits for. The JSON reports are
`artifacts/grid-performance/netwasm/filter-{before,after}/1000000x20.json`.

### Infinite Table benchmark, one million rows × 20 columns (2026-12-08)

Five production grids ran in the same headless Chrome for Testing 149.0.7827.55 on an Apple M5 Pro
(macOS ARM64, no CPU throttling). All generated the same 20 million cell values in the browser,
checksum `1000000:19e5eebe`. The table gives medians of five interleaved runs after one warm-up per
grid. Mount starts with data and runtime in memory. Sort starts at pointer input and ends at the
first frame committed with the correctly sorted viewport. [Reproduction and adapter](../../tools/e2e/infinite-grid/README.md)

| Grid | Mount (ms) | Sort code ↑ (ms) | Sort salary ↑ (ms) | Update 1,000 rows, plain view (ms) | Blank captures / all captures in fast scroll | Last reachable row |
|---|---:|---:|---:|---:|---:|---:|
| Infinite Table 11.1.0 | 174.9 | 928.8 | 245.1 | 203.9 | 0 / 577 | 1,000,000 |
| NetWasm AOT `40a5c68` | 666.6 | 1,788.3 | 1,289.8 | 418.8 | 0 / 578 | 1,000,000 |
| AG Grid Community 36.3.0 | 571.9 | 2,231.8 | 1,816.4 | 47.8 | 0 / 580 | 1,000,000 |
| MUI X Community 9.19.0 | 278.1 | 2,236.8 | 950.3 | 316.0 | 2 / 581 | 838,860 |
| TanStack Table 9.3.1 | 221.4 | 3,069.6 | 2,329.4 | 200.5 | 1 / 576 | 838,860 |

The fast-scroll check inspects compositor captures during a 20,000 px/s wheel gesture. A capture
counts once if any expected rows appear blank. Capture can skip frames under load. The final column
comes from a separate seek to the bottom. NetWasm updates use `SetRowDataAsync`, which rebuilds the
row tree from the million-row list.

During the 8,000 px/s vertical wheel gesture, NetWasm's median p95 interval between animation
callbacks was 24.5 ms in the initial run and 16.7 ms in the repeat. The other grids recorded
8.9–9.1 ms across the two runs. The repeat also decoded Chromium 149's compositor events with
the updated trace reader. Fully presented frames accounted for 71.5% for NetWasm, 99.9% for
Infinite Table, 58.8% for AG Grid, 99.6% for MUI X, and 99.9% for TanStack.

Both filtered-update scenarios failed NetWasm's viewport check before timing. The first matching row
has ID 1 and salary 133,805.55. NetWasm showed ID 80, salary 124,979. Its advanced numeric filter parses
cell values as integers. The grouped-update scenarios require visible salary sums in ten collapsed
department rows. Infinite Table and TanStack provide those sums in their benchmark configurations.
The benchmark's JS heap metric excludes WebAssembly linear memory.

### Decimal salaries, sorts and updates (2026-12-08)

A rerun of the Infinite Table benchmark on `130de60` still failed both filtered scenarios. It also measured a salary sort of
751.6 ms and an update of 1,000 rows in the salary-sorted view of 717.8 ms, against Infinite Table's 220.3 ms and 229.2 ms.
Salaries are decimal `double` values. The advanced number filter parsed them as integers, so a decimal salary never matched
([compatibility](compatibility.md)). Now the filter compares decimal numbers.

Timings in the AOT build of the 1,000,000 × 20 page showed the costs. Sorting a million doubles took about 51 ms to read the
values and 187 ms in `Array.Sort` of the sort items, against 63 ms for the keys sorted with their positions. Rebuilding the rows
for an update took 34–44 ms to build the nodes, 7–20 ms to flatten them and 4 ms to count them. The changes:
- **Decimal columns of doubles.** A decimal column sorts by the decimal each value's text parses to. For doubles within
  decimal's exact range, those decimals are in the doubles' order. Such a column sorts by the doubles, with the same comparisons
  and the same order of equal values, without a text and a parse per row.
- **Sort keys with positions.** Number, date and boolean sorts, and ascending text sorts, run `Array.Sort` on the keys with the
  rows' positions. It takes the same steps as the sort items, so equal rows end in the same order. A descending sort reverses the
  keys exactly. Descending text sorts keep the items.
- **Rebuilt rows.** A new tree lists its rows as they are built, instead of a walk and a count after it. The options are read
  once, not once per row.
- **Smaller row nodes.** The 24 values that only groups, spans and the app set live in one object, made when one is first
  set. A leaf's node takes about 50 bytes instead of about 150 in 32-bit WebAssembly, so an update allocates about half as much.

[GridAlgorithmEquivalenceTests](../../tests/Dnet.NetWasm.UnitTests/GridAlgorithmEquivalenceTests.cs) now compare the rows'
positions, not their values, so they detect equal rows left in another order. Each sort type is checked in both directions on
5,000 values with many equal keys, in random, sorted, reversed and organ-pipe order, in four cultures. A stable sort in place of
`Array.Sort` fails 12 of these cases.

The fixture's sales column is now a sortable decimal column with distinct values. An update also lowers the 1,000 rows' sales
below every other row, so in a view sorted by sales they move to the top. Each trial updates the rows, sorts by sales, updates
again in the sorted view and clears the sort. Same host, browser and method as above, 20 trials. The change ran first, then the
baseline `130de60` with the same fixture, probe and test. Times are median / p95 in milliseconds.

| 1,000,000 rows × 20 columns | Before (`130de60`) | After |
|---|---:|---:|
| Update 1,000 rows | 79.8 / 84.0 | 68.7 / 71.3 |
| Sort by sales (decimal `double`) | 636.4 / 669.3 | 150.3 / 159.2 |
| Update 1,000 rows, sorted by sales | 643.3 / 679.4 | 161.7 / 181.1 |
| Sort by rank (`int`) | 195.7 / 204.2 | 136.5 / 143.7 |
| Group | 226.8 / 257.9 | 205.4 / 246.1 |
| Filter "Match" (includes the 300 ms debounce) | 366.4 / 376.3 | 364.7 / 374.4 |
| Refine to "Match 9" | 349.6 / 357.3 | 350.5 / 355.1 |
| Scroll frame interval | 8.3 / 8.9 | 8.3 / 9.0 |
| Intervals > 33.4 ms / sampled, gaps | 0 / 5,766, 0 | 0 / 5,769, 0 |

Filtering and scrolling stay within noise. The pages' collector pauses grow with what an operation allocates: in one page, a
run of operations each allocating a million objects took up to 1.9 s once the heap had grown. The fixture reloads the page
between trials. The JSON reports are `artifacts/grid-performance/netwasm/update-{before,after}/1000000x20.json`.

The grouped scenarios of the Infinite Table benchmark need a salary sum on each collapsed department row. Dnet.Blazor's
grouping provided no aggregates at that revision.

### Infinite Table benchmark, current full rerun (`b81c367`, 2026-12-08)

Full 5-grid × 17-scenario rerun (395 valid measurements) in the same headless Chromium 149.0.7827.55 on Apple M5 Pro,
1,000,000 rows × 20 columns (`1000000:19e5eebe`), medians of five interleaved runs after one warm-up. All 15 common
scenarios — including both decimal-salary filtered update scenarios — now pass validation for NetWasm AOT. Full tables and
raw samples live in [artifacts/grid-performance/infinite-table/report.md](../../artifacts/grid-performance/infinite-table/report.md)
and [results.json](../../artifacts/grid-performance/infinite-table/results.json).

| Grid | Mount (ms) | Sort code ↑ / ↓ (ms) | Sort salary ↑ / ↓ (ms) | Update 1,000 rows plain (ms) | Update 1,000 rows sorted (ms) | Update 1,000 rows filtered (ms) | Live feed 50/s (fps) | Blank captures / total | Last reachable row |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| NetWasm AOT `b81c367` | 63.4 | 267.0 / 56.8 | 164.4 / 50.9 | 16.7 | 23.8 | 17.7 | 120.0 | 0 / 571 | 1,000,000 |
| Infinite Table 11.1.0 | 165.0 | 1,019.9 / 1,034.9 | 243.4 / 232.4 | 146.8 | 232.0 | 131.4 | 15.8 | 0 / 570 | 1,000,000 |
| AG Grid Community 36.3.0 | 563.3 | 2,221.0 / 2,558.2 | 1,940.4 / 1,914.1 | 63.3 | 2,066.5 | 129.3 | 29.9 | 2 / 575 | 1,000,000 |
| MUI X Community 9.19.0 | 263.6 | 2,628.6 / 2,656.2 | 1,036.4 / 1,341.6 | 218.1 | 867.4 | 317.9 | 7.9 | 2 / 572 | 838,860 |
| TanStack Table 9.3.1 | 220.3 | 3,489.8 / 3,358.9 | 2,524.4 / 2,470.4 | 183.0 | 2,197.0 | 520.4 | 5.6 | 4 / 568 | 838,860 |

During the 8,000 px/s vertical wheel gesture, NetWasm AOT recorded 119 fps rAF, 8.70 ms p95 interval, 98.9% fully presented
compositor frames (0% dropped), and 0% blank or stale samples at 20,000 px/s. Programmatic far jumps averaged a 7.24 ms
median (8.43 ms worst jump, 25.4 ms total scripting across all 10 jumps). In the 4,000 px/s horizontal sweep, NetWasm AOT
kept 120 fps rAF and 8.70 ms p95 interval (59.7% fully presented compositor frames, 54.8 ms layout, 30.9 ms style recalc).
Across all three high-frequency live-update scenarios (plain, sorted, and filtered, 50 batches/s × 100 rows), NetWasm AOT
sustained 119–120 committed fps with 10.4–11.4 ms end lag and 0.00 ms total blocking time.

### Reproducing the Dnet.Blazor comparison

Use the same Chromium installation for all runs. The following commands run from the NetWasm repository,
with DnetBlazor available next to it. The benchmark fixture is added to a temporary copy of the upstream
Showcase. The component and its browser assets come from upstream commit `5f06e7830ac49d3c9725f012507ba6bc6b3c0d5b`.

```bash
blazor_work=$(mktemp -d)
git -C ../DnetBlazor archive 5f06e7830ac49d3c9725f012507ba6bc6b3c0d5b \
  src samples Directory.Build.props global.json README.md | tar -xf - -C "$blazor_work"
cp tools/e2e/blazor-grid/GridPerformancePage.razor "$blazor_work/samples/Dnet.Shared/Pages/BlGridPages/"
(
  cd "$blazor_work" || exit 1
  client=samples/Dnet.ClientSide/Dnet.App.ClientSide.csproj
  dotnet publish "$client" -c Release -p:WasmBuildNative=false -o "$blazor_work/blazor-release" &&
  dotnet publish "$client" -c Release -p:RunAOTCompilation=true -o "$blazor_work/blazor-aot"
)
```

The AOT publish requires the .NET 11 `wasm-tools` workload. After the builds finish, run the NetWasm
command above and then the two Blazor runs sequentially. The same test performs readiness, cell-content
and scroll-destination checks for each implementation.

```bash
(
  set -e
  for runtime in blazor-release blazor-aot; do
    DNET_GRID_PERF=1 DNET_GRID_RUNTIME="$runtime" DNET_NETWASM_PUBLISH_DIR="$blazor_work/$runtime/wwwroot" \
      dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --no-build \
      --filter FullyQualifiedName~GridPerformanceTests
  done
)
```


### Incremental salaries in collapsed groups (2026-12-10)

At `31a7232` the adapter checks all ten department sums after grouped updates to the million-row grid.
Both public APIs ran against the same AOT binary. The full-list path scans for replacements. The keyed path
looks up only the submitted rows. Both maintain the affected group totals incrementally when membership
stays the same. The [comparison and both sets of raw samples](../../artifacts/grid-performance/infinite-table/comparacion.md#actualizaciones-agrupadas-en-netwasm-aot)
include update-to-paint latency, end lag, committed frames per second and blocking time.

### Sorting and grouping again in one page (2026-12-18)

The trials above each start in a new page, so they do not see what an operation leaves for the next one. A second benchmark,
`Measure_repeated_sorts_and_groupings_in_one_page`, stays in the 1,000,000 × 20 page and repeats a cycle: sort by rank (an
`int`), sort by sales (a decimal column of doubles), group by company (ten texts), ungroup, group by age (75 integers) and
ungroup. Each sort is by another column than the last, so it is a full sort. After each operation the fixture's button reads the
managed heap (`GC.GetTotalMemory`) and the number of collections; a growth is kept when no collection ran in the operation. The
probe also reads the size of the WebAssembly linear memory, which only grows. One cycle warms up and 20 are measured.

The change keeps what a sort and a grouping made instead of making it again:
- **Sorting.** The keys of the previous order, the rows' positions, a decimal column's values, a text sort's texts and packed
  keys, and the list a sort of the same tree replaces are the next sort's buffers. A kept buffer serves when it is long enough and
  not more than twice as long (the keys, when it has the rows' length); kept texts and values are cleared.
- **Grouping.** A first pass notes each row's group as a number and counts it; a second makes each group's list at its size and
  fills it. The lists no longer grow by doubling. An integer finds its group by its value, so its text is made once per value and
  not once per row. Removing the last grouping makes the list of rows at its size.

The results are the same: [GridBufferReuseTests](../../tests/Dnet.NetWasm.UnitTests/GridBufferReuseTests.cs) compare a service that
has worked before with a new one over every path of the sorts, check that a list still in a tree is never written again, and
compare the groups with Dnet.Blazor's one pass over a dictionary of lists.

Both builds ran on macOS 27.0 arm64 with headless Chromium 149.0.7827.55, twice each and alternately (before, after, before, after). The
baseline is `bdfffd5` with the same fixture, probe and test. Times are medians of the 20 cycles in milliseconds, one value per run.

| 1,000,000 rows × 20 columns | Before, ms | After, ms | Heap growth before | Heap growth after |
|---|---:|---:|---:|---:|
| Sort by rank (`int`) | 196.9, 192.6 | 193.2, 201.3 | 35.1 MiB | 19.8 MiB |
| Sort by sales (decimal `double`) | 134.1, 125.6 | 115.2, 121.3 | 46.0 MiB | 30.7 MiB |
| Group by company (10 texts) | 180.5, 186.1 | 189.2, 185.8 | 14.3 MiB | 8.1 MiB |
| Ungroup | 39.3, 37.6 | 37.0, 38.4 | 20.7 MiB | 12.7 MiB |
| Group by age (75 integers) | 243.8, 234.7 | 201.9, 207.9 | 29.4 MiB | 23.8 MiB |
| The cycle of five | 790.4, 782.5 | 753.0, 759.0 | | |
| Collections in the 21 cycles | 10 | 6 | | |
| Linear memory after the last cycle | 992.8 MiB | 1,004.5 MiB | | |

What changes is the memory, not the time. An operation leaves 19% to 44% less in the heap, and the collector runs 6 times instead
of 10. Sorting and grouping by a text take what they took; grouping by an integer column is about 14% faster. No operation
slowed down as the cycles went on, in either build, and none took more than 253 ms: this run does not reproduce the long pauses
noted [above](#decimal-salaries-sorts-and-updates-2026-12-08). The kept buffers cost 11.7 MiB of linear memory at the end.

What a sort still leaves is mostly the value each row's `CellDataFn` returns: an `int` or a `double` in an `object`, a million
of them. Two things measured on the way in the AOT build:
- Grouping by a text spends about 120 ns per row in the dictionary of texts, against 46 ns to read the value.
- The first pass of the grouping took 315 ms as a method called per row and 175 ms as one loop over locals. A dictionary keyed by
  the boxed value was slower than a text per row (140 ms against 86 ms for a million integers); a dictionary keyed by a `long` is
  what the table shows.

The standard benchmark, ten trials per build after one warm-up, stays where it was: sort 121.0 → 120.8 ms, sort by sales 140.8 →
137.7, group 209.8 → 188.6, update 15.3 → 15.3, update in the sorted view 15.1 → 15.4, filter 305.8 → 300.2, refine 271.5 → 277.3,
scroll frame interval 8.3 / 9.3 → 8.3 / 9.1 with no interval over 33.4 ms and no gap. The JSON reports are
`artifacts/grid-performance/netwasm/buffers-{before,after}-{1,2}/1000000x20-repeated.json` and `…-1/1000000x20.json`.
`DNET_GRID_RUN` now names any folder, and `DNET_NETWASM_PUBLISH_DIR` the build to measure.

```sh
dotnet publish samples/Dnet.NetWasm.Showcase -c Release && dotnet build tests/Dnet.NetWasm.BrowserTests -c Release
DNET_GRID_PERF=1 DNET_NETWASM_BROWSER_TESTS=true DNET_GRID_RUN=buffers-after-1 \
  dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --no-build --filter FullyQualifiedName~Measure_repeated
```

### Typed column values (2026-12-18)

[ADR-0031](decisions/ADR-0031-grid-typed-column-values.md) lets a column return its value with its type. The fixture
`/BlGrid/performance/1000000x20-typed` is the wide one with `IntegerDataFn` on the rank and the age and `DecimalDataFn` on the
sales; `DNET_GRID_TYPED=1` measures it. The [repeated benchmark](#sorting-and-grouping-again-in-one-page-2026-12-18) ran on
one AOT build, twice on each fixture and alternately, on the same host and browser. Times are medians of the 20 cycles in
milliseconds, one value per run; the second pair ran on a busier machine.

| 1,000,000 rows × 20 columns | `CellDataFn`, ms | Typed, ms | Heap growth, `CellDataFn` | Heap growth, typed |
|---|---:|---:|---:|---:|
| Sort by rank (`int`) | 196.2, 209.3 | 137.8, 143.9 | 19.8 MiB | 4.6 MiB |
| Sort by sales (decimal `double`) | 112.7, 138.2 | 82.3, 88.8 | 30.7 MiB | 7.8 MiB |
| Group by age (75 integers) | 205.2, 217.2 | 150.8, 158.2 | 23.8 MiB | 8.5 MiB |
| Group by company (10 texts) | 183.4, 226.2 | 183.4, 211.2 | 8.1 MiB | 8.1 MiB |
| Ungroup | 37.6, 40.6 | 38.4, 39.8 | 12.7 MiB | 12.7 MiB |
| The cycle of five | 740.3, 828.4 | 594.9, 642.7 | | |
| Collections in the 21 cycles | 6 | 3 | | |
| Linear memory after the last cycle | 1,015.9 MiB | 1,004.3 MiB | | |

The three operations that read a number take 27% to 31% less (the first run of each) and leave a quarter to a third of what
they left: the object per row is gone, and with it the work of making a million of them. The company is a text and the
ungrouping reads no value, so they stay where they were. The JSON reports are
`artifacts/grid-performance/netwasm/readers-{untyped,typed}-{1,2}/`.

```sh
DNET_GRID_PERF=1 DNET_NETWASM_BROWSER_TESTS=true DNET_GRID_TYPED=1 DNET_GRID_RUN=readers-typed-1 \
  dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --no-build --filter FullyQualifiedName~Measure_repeated
```

## Trace engine: NetWasm and Blazor WebAssembly (2026-12-10)

The trace viewer's engine (`samples/TraceViewer.Engine`) is plain C#: `NetTraceReader.cs`, `TraceData.cs` and `Profile.cs` use no
JavaScript interop. [tools/e2e/trace-engine](../../tools/e2e/trace-engine/README.md) compiles those same files for Blazor
WebAssembly and measures three builds in one browser. It was measured on the working tree on top of `7b78eed`, before the trace
viewer's first commit.

| Build | How it is built |
|---|---|
| NetWasm AOT | `dotnet publish samples/TraceViewer.Engine -c Release`: NetWasm.Sdk 0.16.0, `net10.0-netwasm`, the module the viewer opens in its worker |
| Blazor WASM, default Release | `tools/e2e/trace-engine/blazor` with `dotnet publish -c Release -p:WasmBuildNative=false`: .NET 11.0.0, trimmed, the Mono interpreter and the runtime Microsoft ships, as in the grid comparison |
| Blazor WASM, AOT | the same project with `-p:RunAOTCompilation=true` (`wasm-tools` workload 11.0.0). The build log lists `TraceEngine.Blazor.dll` among the 37 assemblies compiled ahead of time |

The Blazor project is a Blazor WebAssembly application with no components. It is outside `DnetNetWasm.slnx`, which builds with
the NetWasm SDK alone, because it needs the Blazor packages and the workload. It links the engine's four files unchanged,
`Exports.cs` included: an attribute of its own stands in for NetWasm's `[JSExport("name")]`, and a second class exports the same
operations with .NET's `[JSExport]`, each one a single call to the engine's method. No engine file was changed for it.

```bash
tools/e2e/trace-engine/run.sh
```

The command publishes the three builds, records the long trace if `artifacts/trace-engine/` has none (`record.sh 90 <file>`,
which leaves the bundled sample alone) and runs `bench.mjs`. That prints the tables below and writes them, with every sample, to
`artifacts/trace-engine/report.md` and `results.json`. The folder is ignored by git, and so is the trace.

- Every run is a new headless Chromium process with an empty profile that opens one build's page, so nothing is cached. The
  server is on the same machine and compresses nothing: the times hold no network. Builds take turns run by run. After one
  discarded round there are 20 measured runs per build and trace.
- The page's measuring code is the same file for every build and does what the viewer's worker does. **Runtime ready** runs from
  the start of the navigation until the engine's first call has returned. **Read** is the time inside `feed` for the file in
  4 MiB slices. **Build profile** is `finish`. A query is `select` + `flame` (1,200 px) + `hotMethods` + `tree` (5,000 rows), for
  the whole trace and for a 15 s range in its middle. The sample lasts 2.5 s, so its range is a sixth of it.
- Then, warmed up in the same page: both queries and `timeline` (400 slices) 20 more times, of which a run keeps the median; the
  chunks once more while the reader is at the end of the trace and ignores them, which shows what handing the bytes to C# costs
  without reading them; and the same file read and built a second time.
- The page fingerprints every answer (FNV-1a over the arrays' bytes) and the harness fails when two builds disagree. The three
  builds agreed in all 120 measured runs.
- Download is what one page load asked the server for, with Brotli quality 11 per file as `tools/size-report.mjs` computes it.
  For `dotnet.native.wasm` and `System.Private.CoreLib.wasm` that is the size of the `.br` file Blazor's own publish writes.
- The server sends the cross-origin isolation headers, so `performance.now()` resolves 5 µs instead of 100 µs. Neither runtime
  uses threads.

Chromium 149.0.7827.55, Apple M5 Pro (18 cores, 64 GiB), darwin 27.0.0 arm64. 20 measured runs per build and trace after one discarded warm-up, each in a new browser process with an empty profile; builds take turns. Times are median / p95 in milliseconds.

| Download until the engine answers | Files | Raw | Brotli q11 | Brotli ÷ NetWasm AOT | Largest files (Brotli KiB) |
|---|---:|---:|---:|---:|---|
| NetWasm AOT | 17 | 609.6 KiB | 158.5 KiB | 1.0× | `TraceViewer.Engine.wasm` 99.0, `netwasm.runtime.D0RcS_V5.mjs` 35.8, `netwasm.runtime.filesystem.Sa93wYYc.mjs` 7.1 |
| Blazor WASM, default Release | 43 | 7710.2 KiB | 2416.1 KiB | 15× | `dotnet.native.wasm` 980.2, `System.Private.CoreLib.wasm` 598.3, `icudt_EFIGS.dat` 150.6 |
| Blazor WASM, AOT | 43 | 20275.7 KiB | 4633.4 KiB | 29× | `dotnet.native.wasm` 3453.9, `System.Private.CoreLib.wasm` 436.2, `icudt_EFIGS.dat` 150.6 |

**storefront.nettrace**: 6.3 MiB in 2 chunks, 50,210 events, 19,110 samples, 14 threads, 2.5 s. The range is 1.06–1.48 s (3,220 samples). Every build gave the same answers in every run.

| First load in a new browser | Runtime ready | Read | Build profile | Whole trace, first | Range, first |
|---|---:|---:|---:|---:|---:|
| NetWasm AOT | 44.7 / 48.0 | 5.53 / 5.66 | 5.18 / 5.34 | 0.34 / 0.36 | 0.10 / 0.11 |
| Blazor WASM, default Release | 86.1 / 87.6 | 34.6 / 36.4 | 38.4 / 40.6 | 1.00 / 1.05 | 0.57 / 0.72 |
| Blazor WASM, AOT | 113 / 134 | 7.30 / 7.75 | 15.0 / 15.9 | 0.42 / 0.44 | 0.11 / 0.13 |
| Blazor WASM, default Release ÷ NetWasm AOT (medians) | 1.9× | 6.3× | 7.4× | 3.0× | 5.6× |
| Blazor WASM, AOT ÷ NetWasm AOT (medians) | 2.5× | 1.3× | 2.9× | 1.2× | 1.1× |

| Warmed up, same page | Chunks handed over, not read | Read, 2nd load | Build, 2nd load | Whole trace, warm | Range, warm | Timeline, warm |
|---|---:|---:|---:|---:|---:|---:|
| NetWasm AOT | 0.78 / 0.83 | 2.37 / 2.43 | 1.82 / 1.86 | 0.09 / 0.09 | 0.06 / 0.06 | 0.05 / 0.05 |
| Blazor WASM, default Release | 0.94 / 1.08 | 18.2 / 18.9 | 12.8 / 13.8 | 0.32 / 0.33 | 0.21 / 0.22 | 0.16 / 0.16 |
| Blazor WASM, AOT | 0.54 / 0.68 | 3.98 / 4.89 | 2.95 / 3.20 | 0.09 / 0.09 | 0.06 / 0.06 | 0.05 / 0.06 |
| Blazor WASM, default Release ÷ NetWasm AOT (medians) | 1.2× | 7.7× | 7.0× | 3.8× | 3.8× | 3.3× |
| Blazor WASM, AOT ÷ NetWasm AOT (medians) | 0.7× | 1.7× | 1.6× | 1.1× | 1.1× | 1.1× |

**storefront-90s.nettrace**: 136.3 MiB in 35 chunks, 1,748,883 events, 771,458 samples, 18 threads, 90.0 s. The range is 37.52–52.52 s (123,237 samples). Every build gave the same answers in every run.

| First load in a new browser | Runtime ready | Read | Build profile | Whole trace, first | Range, first |
|---|---:|---:|---:|---:|---:|
| NetWasm AOT | 45.0 / 49.9 | 52.9 / 54.6 | 30.5 / 31.0 | 1.52 / 1.62 | 0.70 / 0.75 |
| Blazor WASM, default Release | 85.4 / 87.0 | 372 / 387 | 140 / 143 | 7.40 / 7.73 | 3.79 / 3.94 |
| Blazor WASM, AOT | 111 / 118 | 69.8 / 72.2 | 61.1 / 63.1 | 1.74 / 1.88 | 0.76 / 0.80 |
| Blazor WASM, default Release ÷ NetWasm AOT (medians) | 1.9× | 7.0× | 4.6× | 4.9× | 5.4× |
| Blazor WASM, AOT ÷ NetWasm AOT (medians) | 2.5× | 1.3× | 2.0× | 1.1× | 1.1× |

| Warmed up, same page | Chunks handed over, not read | Read, 2nd load | Build, 2nd load | Whole trace, warm | Range, warm | Timeline, warm |
|---|---:|---:|---:|---:|---:|---:|
| NetWasm AOT | 6.29 / 6.82 | 47.6 / 48.8 | 16.1 / 16.3 | 1.26 / 1.28 | 0.68 / 0.69 | 1.25 / 1.26 |
| Blazor WASM, default Release | 16.0 / 16.6 | 347 / 358 | 102 / 104 | 6.54 / 6.78 | 3.54 / 3.59 | 5.18 / 5.30 |
| Blazor WASM, AOT | 8.46 / 9.87 | 61.2 / 63.8 | 34.6 / 35.0 | 1.37 / 1.40 | 0.71 / 0.72 | 1.36 / 1.39 |
| Blazor WASM, default Release ÷ NetWasm AOT (medians) | 2.6× | 7.3× | 6.3× | 5.2× | 5.2× | 4.2× |
| Blazor WASM, AOT ÷ NetWasm AOT (medians) | 1.3× | 1.3× | 2.2× | 1.1× | 1.0× | 1.1× |

What the numbers say:

- **Download.** The NetWasm build is 158.5 KiB; Blazor is 15 times that with the interpreter and 29 times with AOT. The 17
  NetWasm files include the 0.7 KiB `.type-symbols` file, which the module's page host does ask for. `size-report.mjs` on the
  whole NetWasm publish gives 166.7 KiB, because it adds the worker host's files, which a page does not ask for.
- **Start.** Without any network the NetWasm engine answers its first call 45 ms after the navigation starts. Blazor needs 85 to
  86 ms with the interpreter and 111 to 113 ms with AOT, whose runtime file is 15.2 MiB before compression.
- **Against Blazor AOT.** The queries are level (1.0 to 1.2 times). Reading is 1.3 times slower in Blazor AOT (1.7 times on the
  sample's second load), and building the profile 2.0 to 2.9 times on the first load and 1.6 to 2.2 times warmed up.
- **Against the default Release publish.** The interpreter is 6.3 to 7.7 times slower reading, 4.6 to 7.4 times building the
  profile and 3.0 to 5.6 times on the queries. The 136.3 MiB trace takes 372 ms to read and 140 ms to build, against 52.9 ms
  and 30.5 ms.
- **Interop is a small part of reading.** Handing the 35 chunks over without reading them costs 6.29 ms in NetWasm and 8.46 ms
  in Blazor AOT, of 47.6 ms and 61.2 ms for the second read. The difference in reading is the parsing code.

What makes the comparison unequal:

- **Two stacks, not two compilers.** NetWasm compiles for its own runtime, base library and garbage collector
  (`net10.0-netwasm`). Blazor is Mono with .NET 11.0.0's libraries. Collections, sorting and allocation are different code on
  each side, so the times compare the stacks as they ship.
- **Defaults on both sides.** NetWasm's Release publish optimizes for size (`wasm-opt -Oz`); Blazor's AOT compiles and links
  with `-O2`. Neither was tuned for this workload.
- **The least Blazor can be.** The Blazor application has no components, so a viewer written in Blazor would download more than
  these figures. The NetWasm figure is also the engine alone: the whole trace viewer downloads 710 KiB
  (samples/Dnet.NetWasm.TraceViewer/README.md).
- **Blazor's defaults carry what the engine does not use**, globalization data among it. The interpreter build published with
  `-p:InvariantGlobalization=true -p:InvariantTimezone=true -p:WasmBuildNative=true` downloads 1673.2 KiB, 11 times the NetWasm
  build; `-p:TrimMode=full` on top of that saved another 4.7 KiB. Only the three builds of the tables were timed 20 times.
- **No network in the times.** On a real connection the download is most of a first visit, and the difference in size would add
  to the difference in "Runtime ready". Blazor makes 43 requests and NetWasm 17.
- **Cold starts only.** A returning visitor has the HTTP cache and Chromium's cache of compiled code on either stack. That was
  not measured.
- **The page's main thread.** The viewer runs the engine in a worker. Here the three builds run on the page, where Blazor
  WebAssembly starts, so all are measured the same way.
- **Interop.** Each runtime's own marshaller takes the chunk into its memory and hands the results back, and that work is
  inside the times. Blazor's exports add one forwarding call per operation.
- **One machine, one browser, one workload.** An Apple M5 Pro and Chromium 149 (V8). Other engines, phones and slower
  processors were not measured, and neither was memory. The long trace is a recording made on this machine, so another
  recording gives other absolute numbers; the sample is the one in the repository.
- **The machine was in use**, with a load average near 4 on 18 cores. The p95 columns show how little the runs varied.

## Photon 0.3.3 and Dnet.Image on NetWasm AOT (2026-12-11)

The first managed port covers channel operations, box blur and nearest-neighbour resize.
Both engines processed identical RGBA8 fixtures in one headless Chromium 149.0.7827.55 page on macOS 27.0.1 arm64.
The browser test compared every output byte for 68 parity cases and every timed sample.
The following medians are from ten samples per engine after two warm-ups. The first engine alternated between samples.

| Operation | Source | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | --- | ---: | ---: | ---: | ---: |
| Invert | 512 × 512 | 0.20 | 0.10 | 0.30 | 0.30 |
| Box blur | 512 × 512 | 4.00 | 1.80 | 4.20 | 2.00 |
| Nearest to 256 × 256 | 512 × 512 | 1.70 | 0.10 | 1.80 | 0.20 |
| Invert | 1280 × 720 | 0.50 | 0.50 | 1.00 | 1.10 |
| Box blur | 1280 × 720 | 14.05 | 6.30 | 14.65 | 6.90 |
| Nearest to 640 × 360 | 1280 × 720 | 6.70 | 0.30 | 6.95 | 0.70 |

Kernel time includes one JS call with pixels resident in the engine. Round-trip time also includes loading the source pixels and
returning an owned JS pixel array. The managed implementation specializes box blur and nearest-neighbour sampling. The original
uses its generic convolution and resampling paths. These measurements compare those implementations. Sub-millisecond differences
are sensitive to browser timer precision. The following runs cover all resize filters and the full capped export path.

Reproduce with `tools/e2e/image/run.sh`. Each run writes the individual samples and medians to `artifacts/image/results.json`.
[Port coverage and benchmark protocol](../../src/Dnet.Image/README.md)

## Photon 0.3.3 resize filters on NetWasm AOT (2026-12-11)

The managed implementation samples vertically into a single floating-point scanline and then applies the horizontal filter.
The weights use the same clipping, normalization and final RGBA8 rounding as the original.
The AOT browser test compared every byte in 140 additional resize cases (five filters, two fixtures, 14 dimension pairs),
the earlier 68 parity cases and every warm-up and timed pair. The fixtures include transparent and high-contrast pixels,
single rows and columns, identity, mixed-axis scaling and non-integer ratios up to a 1920 × 1080 source.

Each time is the median of ten calls after two warm-ups. The benchmark alternates engine order in the same Chromium
149.0.7827.55 page on macOS 27.0.1 Arm64, with NetWasm SDK 0.16.0 and Release AOT. The round trip includes transferring source and result pixels.

| Source → target | Filter | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | --- | ---: | ---: | ---: | ---: |
| 512 × 512 → 256 × 256 | Nearest | 1.80 | 0.20 | 1.85 | 0.25 |
| 512 × 512 → 256 × 256 | Triangle | 3.10 | 1.50 | 3.10 | 1.65 |
| 512 × 512 → 256 × 256 | CatmullRom | 4.80 | 2.70 | 4.85 | 2.90 |
| 512 × 512 → 256 × 256 | Gaussian | 6.60 | 4.00 | 6.65 | 4.10 |
| 512 × 512 → 256 × 256 | Lanczos3 | 6.60 | 4.00 | 6.70 | 4.10 |
| 512 × 512 → 777 × 579 | Nearest | 10.35 | 1.10 | 10.60 | 1.40 |
| 512 × 512 → 777 × 579 | Triangle | 11.55 | 4.40 | 11.80 | 4.70 |
| 512 × 512 → 777 × 579 | CatmullRom | 13.60 | 6.30 | 13.80 | 6.70 |
| 512 × 512 → 777 × 579 | Gaussian | 16.00 | 8.20 | 16.35 | 8.50 |
| 512 × 512 → 777 × 579 | Lanczos3 | 16.10 | 8.30 | 16.40 | 8.70 |
| 1280 × 720 → 640 × 360 | Nearest | 8.05 | 0.60 | 8.30 | 0.95 |
| 1280 × 720 → 640 × 360 | Triangle | 11.20 | 5.10 | 11.45 | 5.50 |
| 1280 × 720 → 640 × 360 | CatmullRom | 17.10 | 9.40 | 17.35 | 9.80 |
| 1280 × 720 → 640 × 360 | Gaussian | 23.50 | 13.80 | 23.60 | 14.10 |
| 1280 × 720 → 640 × 360 | Lanczos3 | 23.50 | 13.80 | 23.70 | 14.20 |

Reproduce with `tools/e2e/image/run.sh`. The per-sample data and medians are written to `artifacts/image/results.json`.

## Editor export with C# and Photon 0.3.3 (2026-12-11)

The comparison runs the editor's browser module in headless Chromium 149.0.7827.55 on macOS 27.0.1 Arm64 with NetWasm 0.16.0 Release AOT.
A .NET host calls the editor through JS imports. Both paths use the same DOM selection, source bytes, preview and output cap.
The managed path supplies a per-export callback to a second NetWasm instance. At this stage the default editor path loaded the pinned Rust module.
Each export includes extracting the selection, compositing JPEG on white, copying pixels, resizing with Lanczos3,
encoding, drawing the preview, reading back the Blob and wrapping the received bytes in a .NET memory stream.
The timer excludes runtime startup, initial image decoding, user interaction and verification.

The table reports median elapsed milliseconds from ten alternating measurements per engine after two warm-ups.
Both inputs use RGBA. Noise is seeded pseudorandom data. Logo is the showcase logo over a translucent gradient.
The crop starts eight pixels from each edge of the source. Both dimensions are halved. JPEG uses quality 95.

| Input | Crop → output | Format | Bytes | Rust (ms) | C# (ms) | Time saved |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| Noise | 512 × 512 → 256 × 256 | PNG | 262,488 | 14.80 | 13.75 | 7.1% |
| Noise | 512 × 512 → 256 × 256 | JPEG | 100,245 | 15.00 | 12.50 | 16.7% |
| Noise | 512 × 512 → 256 × 256 | WebP | 252,930 | 13.05 | 11.30 | 13.4% |
| Noise | 1280 × 720 → 640 × 360 | PNG | 922,098 | 37.65 | 32.75 | 13.0% |
| Noise | 1280 × 720 → 640 × 360 | JPEG | 350,664 | 39.65 | 31.00 | 21.8% |
| Noise | 1280 × 720 → 640 × 360 | WebP | 888,572 | 32.60 | 25.15 | 22.9% |
| Logo | 1280 × 720 → 640 × 360 | PNG | 185,574 | 35.80 | 29.05 | 18.9% |
| Logo | 1280 × 720 → 640 × 360 | JPEG | 39,609 | 34.40 | 24.10 | 29.9% |
| Logo | 1280 × 720 → 640 × 360 | WebP | 154,108 | 32.50 | 25.30 | 22.2% |

All 108 export pairs, including warm-ups, produced identical files. The separate codec checks compare 72 files byte for byte
with the original and decode the managed output in Chromium using ImageDecoder. PNG and WebP also round-trip every RGBA byte.
These data cover the capped export path. An uncapped export uses the browser encoder.

Run `tools/e2e/image/run.sh` to recreate the measurements in `artifacts/image/results.json` under `Measurements.exports`.

## Photon 0.3.3 transformations and convolutions on NetWasm AOT (2026-12-11)

The comparison runs the pinned WASM and the Release C# build (NetWasm 0.16.0) in one Chromium 149.0.7827.55 page on macOS 27.0.1 Arm64.
All 1,152 additional cases matched in dimensions and every RGBA byte. The benchmark checked the 576 pairs
of outputs in the two tables as well, including warm-ups. Canvas comparisons use pixels read back from both canvases.
The original Gaussian blur traps on one-pixel axes, so the C# no-op for that case has a separate unit test.

Times are medians in milliseconds over ten alternating samples after two warm-ups. The kernel starts with the
input resident. The round trip includes loading fresh source pixels and reading back the result. For Canvas, the
kernel includes the DOM call and the round trip includes canvas readback. A dash indicates a median below the
browser timer's resolution. Small differences near 0.1 ms should be treated as ties.

The 3 × 3 filters generally took similar times. The specialized box blur and the Gaussian implementation with
rolling column sums saved more time. At 1920 × 1080 the managed Gaussian round trip took 31.35 ms versus 50.35 ms,
while global Sobel took 72.60 ms versus 75.05 ms. These measurements cover individual operations on seeded RGBA noise.

### All operations

The input is 512 × 512 except for `seam_carve`, which removes two columns and a row from 128 × 96.
Both crop variants select the same 448 × 416 rectangle. Padding is 16 pixels with RGBA (12, 34, 56, 78).
The two resize operations use Lanczos3. The browser resize preserves Photon's square canvas.

| Operation | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | ---: | ---: | ---: | ---: |
| `noise_reduction` | 4.10 | 4.00 | 4.30 | 4.20 |
| `sharpen` | 4.10 | 4.00 | 4.30 | 4.20 |
| `edge_detection` | 4.05 | 4.00 | 4.20 | 4.20 |
| `identity` | 4.00 | 3.90 | 4.20 | 4.10 |
| `box_blur` | 4.00 | 1.80 | 4.20 | 2.00 |
| `detect_horizontal_lines` | 4.00 | 3.90 | 4.15 | 4.20 |
| `detect_vertical_lines` | 4.00 | 3.90 | 4.20 | 4.10 |
| `detect_45_deg_lines` | 4.10 | 3.90 | 4.20 | 4.10 |
| `detect_135_deg_lines` | 4.00 | 3.90 | 4.15 | 4.10 |
| `laplace` | 4.05 | 3.90 | 4.20 | 4.10 |
| `edge_one` | 4.05 | 3.90 | 4.20 | 4.00 |
| `emboss` | 4.00 | 3.90 | 4.20 | 4.10 |
| `sobel_horizontal` | 4.05 | 3.90 | 4.20 | 4.00 |
| `sobel_vertical` | 4.00 | 3.90 | 4.20 | 4.10 |
| `prewitt_horizontal` | 4.00 | 4.00 | 4.20 | 4.20 |
| `sobel_global` | 9.40 | 9.10 | 9.60 | 9.30 |
| `gaussian_blur radius 4` | 5.80 | 3.90 | 5.95 | 4.10 |
| `crop 448 × 416` | 0.60 | — | 0.70 | 0.20 |
| `fliph` | 0.80 | — | 0.95 | 0.20 |
| `flipv` | 0.90 | 0.05 | 1.05 | 0.30 |
| `shearx −0.25` | 1.45 | 1.00 | 1.60 | 1.30 |
| `sheary 0.25` | 1.50 | 1.10 | 1.75 | 1.30 |
| `rotate 30°` | 6.55 | 4.60 | 7.00 | 5.10 |
| `resample 256 × 256` | 1.65 | — | 1.70 | 0.15 |
| `padding_uniform` | 0.70 | — | 0.90 | 0.20 |
| `padding_left` | 0.70 | 0.05 | 0.80 | 0.20 |
| `padding_right` | 0.70 | 0.10 | 0.85 | 0.25 |
| `padding_top` | 0.65 | 0.10 | 0.80 | 0.20 |
| `padding_bottom` | 0.60 | — | 0.80 | 0.25 |
| `resize 256 × 256` | 6.75 | 4.00 | 6.85 | 4.15 |
| `crop_img_browser 448 × 416` | 0.10 | 0.10 | 0.75 | 0.70 |
| `resize_img_browser 256 × 192` | 6.60 | 4.00 | 6.60 | 4.20 |
| `compress quality 85` | 14.90 | 4.80 | 15.10 | 5.00 |
| `seam_carve 126 × 95` | 1.00 | 0.35 | 1.00 | 0.35 |

`compress` is a Rust-only function. Its WASM equivalent passes JPEG bytes from `get_bytes_jpeg` to
`new_from_byteslice` via JavaScript. C# reconstructs the pixels from the same quantized blocks before entropy
coding. This compares two ways to obtain the same pixels. It includes a transfer that a direct Rust call would avoid.

### Larger inputs at 1920 × 1080

This second run gives the browser clock more time to resolve fast operations. Padding, shear, blur and rotation use the same parameters.

| Operation | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | ---: | ---: | ---: | ---: |
| `crop 1856 × 984` | 6.00 | 0.20 | 7.20 | 1.50 |
| `fliph` | 6.75 | 0.25 | 8.05 | 1.60 |
| `flipv` | 6.90 | 0.65 | 8.10 | 2.00 |
| `resample 960 × 540` | 12.75 | 0.40 | 13.20 | 1.20 |
| `padding_uniform` | 5.55 | 0.30 | 7.00 | 1.70 |
| `padding_left` | 4.90 | 0.25 | 6.20 | 1.70 |
| `padding_right` | 5.00 | 0.30 | 6.30 | 1.65 |
| `padding_top` | 4.70 | 0.20 | 6.00 | 1.60 |
| `padding_bottom` | 5.10 | 0.30 | 6.40 | 1.60 |
| `crop_img_browser 1856 × 984` | 0.60 | 0.60 | 6.30 | 6.35 |
| `gaussian_blur radius 4` | 48.95 | 30.00 | 50.35 | 31.35 |
| `sobel_global` | 73.65 | 71.10 | 75.05 | 72.60 |
| `sheary 0.25` | 13.90 | 10.50 | 15.75 | 12.25 |
| `rotate 30°` | 53.45 | 42.95 | 57.10 | 45.90 |

Reproduce with `tools/e2e/image/run.sh`. The report at `artifacts/image/results.json` includes the raw samples
and medians under `Measurements.operations` and `Measurements.largeOperations`.

## Photon 0.3.3 colour spaces and selective channels on NetWasm AOT (2026-12-11)

The pinned Photon WASM and the Release C# build (NetWasm 0.16.0) ran in one Chromium 149.0.7827.55 page on macOS 27.0.1 Arm64.
For 31 operations, all 325 untimed comparisons and 468 warm-up and timed pairs matched in dimensions
and every RGBA byte. Inputs include primary and secondary colours, a full grey ramp, transparency and
seeded noise. The checks cover mode fallback, negative adjustments and the two different hue units.

The original `selective_greyscale` export consumes its input and returns no pixels. C# retains the computed
pixels in place. The browser test checks its output against a separate JavaScript implementation of the source
formula for 15 fixtures and the 12 benchmark calls. The table reports only the measured call time for this
operation. Direct pixel parity and a round trip through the original export cannot be measured.

The tables report median milliseconds for ten samples following two warm-ups. Engine order alternates.
Kernel time includes the call with pixels resident. Round-trip time also includes constructing a fresh image
and copying out its pixels. The engines process identical seeded RGBA noise. Small differences near 0.1 ms
are sensitive to timer resolution. The cost of selective operations varies with the fraction of matching pixels.

### Colour and selective operations at 512 × 512

The general HSL, HSV, LCh and HSLuv calls use `shift_hue` with −0.125 turns. Named global adjustments use 0.25.
Gamma uses (0.8, 1.25, 2.2). Mixing uses RGB (19, 170, 212) at 40% opacity. The selective reference is RGB
(124, 124, 124). Selective rotation uses 45°, conversion moves 60% towards (10, 90, 240) and other adjustments use 0.25.

| Operation | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | ---: | ---: | ---: | ---: |
| `gamma_correction` | 0.20 | 0.30 | 0.40 | 0.40 |
| `mix_with_colour` | 1.10 | 0.60 | 1.20 | 0.80 |
| `hsl` | 7.05 | 6.30 | 7.25 | 6.40 |
| `hue_rotate_hsl` | 7.40 | 6.20 | 7.55 | 6.40 |
| `saturate_hsl` | 6.60 | 5.90 | 6.70 | 6.10 |
| `desaturate_hsl` | 7.15 | 5.80 | 7.30 | 6.00 |
| `lighten_hsl` | 7.05 | 5.95 | 7.15 | 6.20 |
| `darken_hsl` | 7.00 | 5.90 | 7.20 | 6.10 |
| `hsv` | 7.00 | 6.10 | 7.20 | 6.40 |
| `hue_rotate_hsv` | 7.50 | 6.20 | 7.65 | 6.40 |
| `saturate_hsv` | 6.50 | 6.00 | 6.60 | 6.20 |
| `desaturate_hsv` | 7.20 | 5.95 | 7.40 | 6.10 |
| `lighten_hsv` | 7.00 | 5.90 | 7.20 | 6.10 |
| `darken_hsv` | 6.95 | 5.90 | 7.10 | 6.10 |
| `lch` | 58.60 | 29.10 | 58.75 | 29.40 |
| `hue_rotate_lch` | 56.85 | 28.00 | 57.10 | 28.20 |
| `saturate_lch` | 57.00 | 28.20 | 57.20 | 28.35 |
| `desaturate_lch` | 60.20 | 29.70 | 60.40 | 29.95 |
| `lighten_lch` | 58.75 | 29.75 | 58.90 | 30.00 |
| `darken_lch` | 56.90 | 28.60 | 57.05 | 28.80 |
| `hsluv` | 145.85 | 64.25 | 146.05 | 64.50 |
| `hue_rotate_hsluv` | 145.80 | 64.90 | 145.90 | 65.15 |
| `saturate_hsluv` | 145.25 | 54.20 | 145.40 | 54.45 |
| `desaturate_hsluv` | 145.65 | 54.30 | 145.80 | 54.50 |
| `lighten_hsluv` | 147.25 | 65.45 | 147.45 | 65.65 |
| `darken_hsluv` | 145.10 | 64.40 | 145.30 | 64.75 |
| `selective_hue_rotate` | 34.70 | 7.30 | 34.85 | 7.45 |
| `selective_color_convert` | 23.35 | 3.20 | 23.50 | 3.30 |
| `selective_lighten` | 37.55 | 10.45 | 37.65 | 10.70 |
| `selective_saturate` | 36.75 | 9.90 | 36.90 | 10.10 |
| `selective_desaturate` | 38.05 | 10.50 | 38.25 | 10.80 |
| `selective_greyscale` | 27.20 | 2.50 | — | — |

### Selected colour operations at 1920 × 1080

The parameters match the smaller run. The managed code precomputes the three byte-to-linear sRGB tables
and the reference Lab colour. HSLuv saturation reuses the gamut boundary at unchanged hue and lightness.

| Operation | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | ---: | ---: | ---: | ---: |
| `gamma_correction` | 1.30 | 2.00 | 2.55 | 3.55 |
| `mix_with_colour` | 9.55 | 4.70 | 10.85 | 6.10 |
| `hue_rotate_hsl` | 62.55 | 49.50 | 63.85 | 50.90 |
| `hue_rotate_hsv` | 62.55 | 49.20 | 63.80 | 50.50 |
| `hue_rotate_lch` | 447.35 | 219.75 | 448.65 | 221.50 |
| `hue_rotate_hsluv` | 1121.40 | 498.40 | 1123.05 | 500.55 |
| `selective_color_convert` | 180.50 | 24.80 | 181.90 | 26.20 |
| `selective_saturate` | 287.80 | 77.85 | 289.25 | 79.25 |

Run `tools/e2e/image/run.sh` to recreate the measurements. The raw samples and medians are in
`artifacts/image/results.json` under `Measurements.colours`, `Measurements.largeColours` and `Measurements.greyscale`.

## Photon 0.3.3 effects and filters on NetWasm AOT (2026-12-11)

The comparison runs the original WASM and the Release C# build (NetWasm 0.16.0) in one Chromium 149.0.7827.55
page on macOS 27.0.1 Arm64. All 25 effects and 17 filter functions are timed. The checks also exercise the
22 names accepted by `filter` and its fallback to mauve. For the 41 deterministic operations, dimensions and
each RGBA byte matched in 728 untimed cases and 984 pairs of warm-up and timed calls.

The remaining effect, `oil`, selects a most frequent intensity bin. Photon uses hash map iteration order to
break ties, so repeated calls on identical inputs can select different colours. C# chooses the lowest winning
intensity. In 24 untimed cases, all 14,845 pixels with unique winners matched exactly.
Of 2,081 pixels with tied winners, 1,126 differed. The test enumerates every eligible bin from the original
source neighbourhood, checks that both outputs are valid RGBA averages of winners, and verifies the C# tie rule.
It repeats these checks outside the timer for each benchmark pair.

Times are medians in milliseconds from ten alternating measurements per engine after two warm-ups. The kernel
includes the operation on resident pixels. The round trip adds a fresh image load and extraction of an owned
JavaScript RGBA array. The timer excludes parity checks and handle disposal. A dash indicates a median below
timer resolution. Differences around 0.1 ms are sensitive to Chromium clock precision.

### Effects at 512 × 512

Oil uses radius 4 and intensity 55. All timing inputs are seeded RGBA noise. The normalized
input already spans the full RGB range. Separate parity fixtures exercise narrower ranges and constant channels.
Pixelization uses seven-pixel blocks, dithering uses depth 3 and contrast uses 37.5.

| Operation | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | ---: | ---: | ---: | ---: |
| `offset` | 1.40 | 0.15 | 1.60 | 0.30 |
| `offset_red` | 1.40 | 0.10 | 1.60 | 0.30 |
| `offset_green` | 1.40 | 0.10 | 1.60 | 0.30 |
| `offset_blue` | 1.40 | 0.10 | 1.55 | 0.30 |
| `multiple_offsets` | 2.10 | 0.30 | 2.30 | 0.50 |
| `halftone` | 0.90 | 0.25 | 1.10 | 0.40 |
| `primary` | 0.20 | 0.10 | 0.35 | 0.30 |
| `colorize` | 1.60 | 0.80 | 1.80 | 0.90 |
| `solarize` | 0.40 | 0.30 | 0.50 | 0.50 |
| `solarize_retimg` | 1.00 | 0.30 | 1.10 | 0.50 |
| `adjust_brightness` | 0.20 | 0.25 | 0.40 | 0.40 |
| `inc_brightness` | 0.10 | 0.20 | 0.30 | 0.50 |
| `dec_brightness` | 0.20 | 0.30 | 0.30 | 0.40 |
| `adjust_contrast` | 1.10 | 0.30 | 1.30 | 0.40 |
| `tint` | 1.10 | 0.30 | 1.30 | 0.40 |
| `horizontal_strips` | 0.30 | — | 0.40 | 0.20 |
| `color_horizontal_strips` | 0.30 | — | 0.40 | 0.15 |
| `vertical_strips` | 0.20 | — | 0.50 | 0.20 |
| `color_vertical_strips` | 0.25 | — | 0.40 | 0.20 |
| `frosted_glass` | 12.50 | 1.80 | 12.60 | 2.00 |
| `pixelize` | 0.20 | 0.10 | 0.30 | 0.20 |
| `normalize` | 0.70 | 0.40 | 0.80 | 0.60 |
| `dither` | 1.90 | 1.50 | 2.10 | 1.65 |
| `duotone` | 0.25 | 0.25 | 0.40 | 0.40 |
| `oil` | 466.20 | 27.40 | 466.35 | 27.50 |

### Filters at 512 × 512

The dispatcher uses `oceanic`. The two custom tints use RGB (41, 52, 63).

| Operation | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | ---: | ---: | ---: | ---: |
| `neue` | 0.10 | 0.05 | 0.20 | 0.30 |
| `lix` | 0.10 | 0.10 | 0.20 | 0.30 |
| `ryo` | 0.10 | 0.10 | 0.30 | 0.30 |
| `filter` | 1.00 | 0.60 | 1.10 | 0.80 |
| `lofi` | 7.80 | 6.20 | 8.00 | 6.40 |
| `pastel_pink` | 1.40 | 0.60 | 1.50 | 0.80 |
| `golden` | 2.10 | 0.90 | 2.30 | 1.20 |
| `cali` | 2.10 | 0.90 | 2.30 | 1.10 |
| `dramatic` | 1.20 | 0.60 | 1.40 | 0.80 |
| `monochrome_tint` | 2.30 | 1.20 | 2.40 | 1.40 |
| `duotone_violette` | 0.25 | 0.20 | 0.40 | 0.40 |
| `duotone_horizon` | 0.25 | 0.20 | 0.40 | 0.40 |
| `duotone_tint` | 0.30 | 0.20 | 0.50 | 0.40 |
| `duotone_lilac` | 0.30 | 0.20 | 0.40 | 0.40 |
| `duotone_ochre` | 0.30 | 0.25 | 0.45 | 0.40 |
| `firenze` | 2.35 | 1.20 | 2.55 | 1.40 |
| `obsidian` | 1.30 | 0.60 | 1.40 | 0.80 |

### Deterministic effects and filters at 1920 × 1080

All 41 operations use the same parameters as the smaller run.

| Operation | Rust kernel (ms) | C# kernel (ms) | Rust round trip (ms) | C# round trip (ms) |
| --- | ---: | ---: | ---: | ---: |
| `offset` | 11.30 | 1.00 | 12.50 | 2.30 |
| `offset_red` | 11.20 | 1.00 | 12.45 | 2.30 |
| `offset_green` | 11.20 | 1.00 | 12.35 | 2.30 |
| `offset_blue` | 11.00 | 1.00 | 12.25 | 2.25 |
| `multiple_offsets` | 17.40 | 2.10 | 18.60 | 3.30 |
| `halftone` | 7.90 | 1.80 | 9.10 | 3.15 |
| `primary` | 1.60 | 0.80 | 2.75 | 2.15 |
| `colorize` | 13.25 | 6.40 | 14.50 | 7.70 |
| `solarize` | 2.90 | 2.80 | 4.00 | 4.05 |
| `solarize_retimg` | 8.50 | 2.90 | 9.70 | 4.20 |
| `adjust_brightness` | 1.50 | 2.10 | 2.70 | 3.30 |
| `inc_brightness` | 1.40 | 2.05 | 2.55 | 3.40 |
| `dec_brightness` | 1.50 | 2.00 | 2.70 | 3.30 |
| `adjust_contrast` | 9.30 | 2.30 | 10.50 | 3.60 |
| `tint` | 9.75 | 2.10 | 10.95 | 3.40 |
| `horizontal_strips` | 2.10 | — | 3.30 | 1.35 |
| `color_horizontal_strips` | 1.90 | 0.10 | 3.20 | 1.30 |
| `vertical_strips` | 2.10 | 0.10 | 3.30 | 1.45 |
| `color_vertical_strips` | 2.00 | 0.10 | 3.15 | 1.40 |
| `frosted_glass` | 100.10 | 15.40 | 101.25 | 16.75 |
| `pixelize` | 1.50 | 0.60 | 2.70 | 1.80 |
| `normalize` | 5.25 | 3.30 | 6.50 | 4.60 |
| `dither` | 15.80 | 11.90 | 17.00 | 13.30 |
| `duotone` | 2.00 | 1.60 | 3.40 | 3.05 |
| `neue` | 0.80 | 0.65 | 2.10 | 2.10 |
| `lix` | 0.90 | 0.90 | 2.15 | 2.45 |
| `ryo` | 0.80 | 0.90 | 2.10 | 2.25 |
| `filter` | 9.45 | 4.80 | 10.70 | 6.30 |
| `lofi` | 66.35 | 49.40 | 67.70 | 50.80 |
| `pastel_pink` | 11.50 | 5.05 | 12.80 | 6.45 |
| `golden` | 18.60 | 7.20 | 19.85 | 8.60 |
| `cali` | 18.45 | 7.25 | 19.85 | 8.50 |
| `dramatic` | 10.70 | 4.85 | 11.90 | 6.30 |
| `monochrome_tint` | 20.30 | 9.65 | 21.60 | 11.25 |
| `duotone_violette` | 2.00 | 1.60 | 3.30 | 2.95 |
| `duotone_horizon` | 2.00 | 1.80 | 3.20 | 3.05 |
| `duotone_tint` | 2.00 | 1.75 | 3.20 | 3.05 |
| `duotone_lilac` | 2.00 | 1.70 | 3.30 | 3.10 |
| `duotone_ochre` | 2.00 | 1.60 | 3.30 | 2.90 |
| `firenze` | 20.05 | 9.30 | 21.55 | 10.65 |
| `obsidian` | 10.60 | 4.70 | 11.90 | 6.10 |

Reproduce with `tools/e2e/image/run.sh`. See `artifacts/image/results.json` under `Measurements.effectParity`,
`Measurements.effectRows`, `Measurements.filterRows` and `Measurements.largeEffects` for counts, parameters,
sizes, individual samples and medians.

## Photon 0.3.3 monochrome, composition, text, noise and browser helpers on NetWasm AOT (2026-12-11)

The Release NetWasm 0.16.0 build and the pinned Photon WASM ran in one Chromium 149.0.7827.55 page on
macOS 27.0.1 Arm64. All 29 remaining exports have C# counterparts. The 27 deterministic functions
matched in 369 untimed comparisons, plus 576 pairs during warm-up and measurement. The checks compare
dimensions and every RGBA byte for images, bytes for Base64 and ImageData extraction, and the paragraph
and its text for `run`. They cover all blend modes, signed clipping, extreme alpha values, fractional
Roboto glyph positions, palette and 16-bit PNG, and files generated by the three Photon encoders.

Both `add_noise_rand` and `pink_noise` trapped with `WebAssembly.RuntimeError: unreachable` in isolated
instances of the distributed WASM. The original produced no comparable output or time. Ten independent
checks used the same seeded uniform samples in C# and a JavaScript implementation of the Rust formulas.
The C# timings use the default random source. They do not measure a speedup over Photon.

Each number is a median in milliseconds from ten alternating samples after two warm-ups. The kernel
includes the operation on resident inputs and required JS calls. The round trip adds creating inputs
and reading the result, excluding cleanup and comparison. For Canvas, this includes creating the canvas,
populating it when needed, and reading back written pixels. Base64 starts with a JS string. The round
trip for image decoding ends with owned RGBA bytes. A dash means below timer resolution. Differences
near 0.1 ms are sensitive to Chromium timer precision.

The seeded image has random RGBA bytes. The second input is one pixel wider and taller with reversed
bytes. Watermark uses (-5, 2), blend uses soft light, and both text tests use “Photon 0.3.3” at 72 px.
Text has a fixed amount of work across image sizes apart from clipping and image-wide processing.
The main Base64 rows use PNG. The additional decoder rows use quality-85 baseline JPEG and lossless
VP8L from the original encoder. These measurements do not establish support for arbitrary JPEG or WebP
profiles. See [the decoder limits](../../src/Dnet.Image/README.md#composition-text-and-browser-helpers).

### All 29 functions at 512 × 512

| Operation | Photon kernel | C# kernel | Photon round trip | C# round trip |
| --- | ---: | ---: | ---: | ---: |
| `monochrome` | 0.25 | 0.25 | 0.40 | 0.55 |
| `sepia` | 1.70 | 0.40 | 1.80 | 0.60 |
| `grayscale` | 0.10 | 0.30 | 0.30 | 0.50 |
| `grayscale_human_corrected` | 0.40 | 0.45 | 0.60 | 0.65 |
| `desaturate` | 0.25 | 0.35 | 0.40 | 0.60 |
| `decompose_min` | 0.20 | 0.40 | 0.40 | 0.50 |
| `decompose_max` | 0.20 | 0.40 | 0.35 | 0.60 |
| `grayscale_shades` | 1.30 | 0.60 | 1.40 | 0.80 |
| `r_grayscale` | 1.10 | 0.20 | 1.30 | 0.30 |
| `g_grayscale` | 1.10 | 0.15 | 1.30 | 0.35 |
| `b_grayscale` | 1.10 | 0.20 | 1.30 | 0.40 |
| `single_channel_grayscale` | 1.10 | 0.20 | 1.30 | 0.40 |
| `threshold` | 0.40 | 0.60 | 0.60 | 0.70 |
| `watermark` | 2.35 | 1.60 | 2.60 | 2.00 |
| `blend` | 10.45 | 7.00 | 10.65 | 7.40 |
| `create_gradient` | 0.70 | 0.05 | 0.90 | 0.10 |
| `apply_gradient` | 6.35 | 3.15 | 6.55 | 3.40 |
| `draw_text` | 0.30 | 0.10 | 0.40 | 0.35 |
| `draw_text_with_border` | 1.30 | 0.45 | 1.50 | 0.60 |
| `run` | — | — | — | — |
| `get_image_data` | 0.30 | 0.20 | 0.80 | 0.70 |
| `putImageData` | 0.10 | 0.60 | 0.35 | 0.90 |
| `open_image` | 0.40 | 0.60 | 1.00 | 1.20 |
| `to_raw_pixels` | 0.20 | 0.45 | 0.50 | 0.80 |
| `to_image_data` | — | 0.40 | — | 0.50 |
| `base64_to_vec` | 1.50 | 2.00 | 1.50 | 2.00 |
| `base64_to_image` (PNG) | 2.20 | 4.70 | 2.30 | 4.90 |
| `add_noise_rand` | trap | 1.70 | trap | 1.80 |
| `pink_noise` | trap | 5.00 | trap | 5.25 |
| `base64_to_image` (JPEG) | 6.10 | 22.15 | 6.20 | 22.30 |
| `base64_to_image` (WEBP) | 9.70 | 23.60 | 9.85 | 23.75 |

### Pixel operations at 1920 × 1080

| Operation | Photon kernel | C# kernel | Photon round trip | C# round trip |
| --- | ---: | ---: | ---: | ---: |
| `monochrome` | 2.10 | 2.20 | 3.40 | 3.70 |
| `sepia` | 13.00 | 3.20 | 14.15 | 4.50 |
| `grayscale` | 1.30 | 2.20 | 2.60 | 3.55 |
| `grayscale_human_corrected` | 3.10 | 3.50 | 4.40 | 5.00 |
| `desaturate` | 1.95 | 2.75 | 3.20 | 4.20 |
| `decompose_min` | 1.70 | 3.00 | 3.00 | 4.40 |
| `decompose_max` | 1.20 | 2.90 | 2.50 | 4.40 |
| `grayscale_shades` | 10.85 | 4.85 | 12.10 | 6.40 |
| `r_grayscale` | 9.40 | 1.30 | 10.70 | 2.80 |
| `g_grayscale` | 9.50 | 1.40 | 10.85 | 2.80 |
| `b_grayscale` | 9.40 | 1.40 | 10.75 | 2.80 |
| `single_channel_grayscale` | 9.50 | 1.35 | 10.80 | 2.80 |
| `threshold` | 3.20 | 3.90 | 4.50 | 5.35 |
| `watermark` | 18.95 | 12.60 | 20.45 | 14.90 |
| `blend` | 82.00 | 55.20 | 83.45 | 57.30 |
| `create_gradient` | 3.65 | 0.30 | 4.70 | 1.10 |
| `apply_gradient` | 47.20 | 24.50 | 48.45 | 25.95 |
| `draw_text` | 1.40 | 0.10 | 2.70 | 1.60 |
| `draw_text_with_border` | 8.20 | 0.40 | 9.40 | 1.90 |

Reproduce with `tools/e2e/image/run.sh`. The raw samples, medians, parameters, counts and original
WASM errors are under `Measurements.remaining` in `artifacts/image/results.json`.

## Decoder and Canvas optimizations on NetWasm AOT (2026-12-11)

The previous table records the first port. This follow-up compares the same Photon 0.3.3 binary with the
previous and optimized Release NetWasm 0.16.0 builds in one Chromium 149.0.7827.55 page on
macOS 27.0.1 Arm64. All 18 cases passed on all three engines. Each case uses three
warm-ups and twelve timed samples per engine, with each of the six possible orders measured twice.
The test checked dimensions where applicable and every output byte after each group, giving 540 comparisons
against Photon including warm-ups. The full suite now also checks an indexed PNG and a JPEG generated by
Chromium (371 deterministic cases for this module group), plus independence of the input, ImageData, raw
pixel snapshot and managed image after mutation.

C# now looks up short Huffman codes in a table and checks longer codes against canonical ranges. JPEG
skips the inverse transform for constant blocks. VP8L reads four short codes together and falls back at
runs, long codes and the stream boundary. PNG reuses the private file buffer for IDAT, processes eight
CRC bytes per iteration and selects an inverse filter once per row. The same decoder profiles and limits
apply as [before](../../src/Dnet.Image/README.md#composition-text-and-browser-helpers).

The bridge adopts fresh imported arrays and uses synchronous memory views for writes. Returned ImageData
still gets independent storage. `get_image_data` measures a browser object handle, while `open_image`
also transfers pixels to the engine. A `putImageData` round trip includes reading the resulting canvas.
Both builds use the same JS setup for each fixture. For Base64 the timer starts with a JS string and the
round trip includes retrieving RGBA bytes. PNG, quality-85 JPEG and lossless WebP inputs are encoded once
by Photon before measurement. No startup, file generation, comparisons or handle disposal are timed.

The tables show medians in milliseconds. “Before” and “After” refer to C# and “Photon” to the Rust WASM.
A dash indicates a median below the browser timer resolution. Differences around 0.1 ms are sensitive to
timer precision. The noise and ramp inputs have different compressibility, so the two tables do not isolate
the cost of increasing resolution.

### 512 × 512 seeded RGBA noise

| Operation | Photon kernel | Before | After | Photon round trip | Before | After |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `get_image_data` | 0.30 | 0.20 | 0.20 | 0.70 | 0.70 | 0.65 |
| `open_image` | 0.40 | 0.70 | 0.30 | 0.90 | 1.20 | 0.90 |
| `putImageData` | 0.10 | 0.50 | 0.10 | 0.30 | 0.90 | 0.40 |
| `to_image_data` | — | 0.40 | 0.10 | — | 0.50 | 0.10 |
| `to_raw_pixels` | 0.20 | 0.40 | 0.15 | 0.50 | 0.80 | 0.45 |
| `base64_to_vec` (PNG) | 1.50 | 2.10 | 1.80 | 1.50 | 2.10 | 1.80 |
| `base64_to_image` (PNG) | 2.20 | 4.80 | 2.80 | 2.40 | 5.00 | 2.95 |
| `base64_to_image` (JPEG) | 6.20 | 22.45 | 8.60 | 6.30 | 22.60 | 8.70 |
| `base64_to_image` (WEBP) | 9.90 | 24.00 | 4.55 | 10.10 | 24.10 | 4.65 |

### 1920 × 1080 RGB ramp with varying alpha

| Operation | Photon kernel | Before | After | Photon round trip | Before | After |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `get_image_data` | 2.20 | 1.50 | 1.60 | 5.70 | 4.90 | 5.10 |
| `open_image` | 2.80 | 4.75 | 2.00 | 7.25 | 8.95 | 6.10 |
| `putImageData` | 0.80 | 4.10 | 0.90 | 2.60 | 6.25 | 2.90 |
| `to_image_data` | — | 3.25 | 0.60 | 0.15 | 3.75 | 0.90 |
| `to_raw_pixels` | 1.20 | 3.40 | 0.90 | 3.60 | 5.80 | 3.45 |
| `base64_to_vec` (PNG) | 3.50 | 4.80 | 4.20 | 3.50 | 4.80 | 4.20 |
| `base64_to_image` (PNG) | 22.90 | 54.35 | 37.40 | 24.00 | 55.30 | 38.25 |
| `base64_to_image` (JPEG) | 13.90 | 31.55 | 10.70 | 15.00 | 32.40 | 11.55 |
| `base64_to_image` (WEBP) | 34.80 | 80.15 | 21.10 | 35.90 | 81.05 | 21.95 |

The comparison report is in `artifacts/image/transfers.json`. To repeat the three-engine test, point
`DNET_IMAGE_BASELINE` at a saved publish directory containing the earlier `browser/` folder and
`canvas.mjs`, then run `tools/e2e/image/run.sh`. With no baseline the script measures the current build
against Photon. The SHA-256 digests of the benchmark binaries used at the time are listed below.

- Before `ef415387b1e4499d50eef0ef214af82b97223da0a9afbb3c6efc7b2ef39e4230`
- After `ccfd77c637770fb8c13375a135d00c4a753fd536a94d6171009cd85768862050`

## Image editor with selectable Rust and C# engines (2026-12-11)

Release AOT with NetWasm.Sdk 0.16.0, Chromium 149.0.7827.55, macOS 27.0.1 Arm64.
The benchmark opens one NetWasm application and runs both production editor engines on the same page.
At the time of this measurement, the default was Photon 0.3.3. The managed engine runs in the application's own instance.
Both use Canvas for decoding, editing, previews and native-size exports. The selected engine handles
Lanczos3 and encoding when the longest edge exceeds the limit.

The clock starts when the compressed bytes enter C#. The harness calls the editor's source and crop
bindings, waits for preload, zooms to 150%, rotates clockwise, flips horizontally, crops, updates
the preview and exports at quality 95. Timing ends when the result stream is available in C#.
The sources have an eight-pixel border around the listed crop, whose dimensions are shown before
rotation. The fixtures use seeded RGBA noise or a logo over a gradient with varying opacity.
The 1920 × 1080 cases use JPEG and WebP sources and produce 540 × 960 files.

Each engine gets two warm-ups and ten measured runs per case, alternating order. Times in milliseconds
are independent medians. Total includes opening, editing and export. The benchmark excludes startup,
network downloads, fixture creation, dialog rendering, file selection, user interaction time and
verification. It measures the processing path of a warm session. The separate Showcase tests drive the
actual controls and compare downloads in Chromium and WebKit.

| Fixture | Crop | Input → output | Limit | Photon export | C# export | Photon total | C# total | Time saved |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| noise | 512 × 512 | PNG → PNG | 256 | 15.40 | 13.20 | 22.55 | 20.30 | 10.0% |
| noise | 512 × 512 | PNG → JPEG | 256 | 15.60 | 12.70 | 22.25 | 19.65 | 11.7% |
| noise | 512 × 512 | PNG → WebP | 256 | 13.65 | 11.45 | 20.80 | 18.30 | 12.0% |
| noise | 1280 × 720 | PNG → PNG | 640 | 38.00 | 31.90 | 56.40 | 50.40 | 10.6% |
| noise | 1280 × 720 | PNG → JPEG | 640 | 39.85 | 31.15 | 57.75 | 49.20 | 14.8% |
| noise | 1280 × 720 | PNG → WebP | 640 | 33.25 | 25.90 | 51.60 | 45.10 | 12.6% |
| logo | 1280 × 720 | PNG → PNG | 640 | 36.85 | 29.40 | 54.90 | 47.50 | 13.5% |
| logo | 1280 × 720 | PNG → JPEG | 640 | 35.70 | 24.40 | 52.85 | 41.95 | 20.6% |
| logo | 1280 × 720 | PNG → WebP | 640 | 33.25 | 25.55 | 50.00 | 42.55 | 14.9% |
| logo | 1920 × 1080 | JPEG → JPEG | 960 | 71.15 | 47.45 | 92.05 | 67.70 | 26.5% |
| logo | 1920 × 1080 | WebP → WebP | 960 | 66.75 | 48.60 | 93.50 | 75.90 | 18.8% |
| noise | 512 × 512 | PNG → PNG | none | 9.60 | 9.60 | 16.20 | 16.35 | -0.9% |
| noise | 512 × 512 | PNG → JPEG | none | 9.60 | 9.10 | 16.35 | 16.30 | 0.3% |
| noise | 512 × 512 | PNG → WebP | none | 32.20 | 32.10 | 39.20 | 38.95 | 0.6% |

All 168 paired runs, including warm-ups, matched byte for byte on the cropped canvas, preview and
exported file. The harness also decoded the first result of each case to check its dimensions.
Across the 11 downscales, median total time fell by 10.0% to 26.5% with Dnet.Image. The median of
those 11 percentage savings was 13.5%. The three native-size controls differed by at most 0.25 ms.
These results describe the tested images and browser on this machine.

Run `tools/e2e/image/run.sh` to reproduce. The report in `artifacts/image/editor-workflow.json`
contains every measured sample and per-stage medians for both engines.

## Default image editor size and startup (2026-12-11)

[ADR-0019](decisions/ADR-0019-managed-image-editor.md) makes Dnet.Image the default. The editor NuGet
package shrank from 725,994 to 21,459 bytes. Both builds depend on the separate Dnet.Image package
(212,767 bytes in the new build). NuGet package sizes describe developer downloads.

### Showcase on NetWasm

All three publications used Release AOT, NetWasm.Sdk 0.16.0 and wasm-opt -Oz. The first is the
original-only Showcase at `2548055`. The middle column is the local build immediately before changing
the default, with both engines available and Photon 0.3.3 selected. The last column uses the C# default.
Sizes are KiB (1,024 bytes). Published totals count every file including declarations and type symbols.
Transfer sizes count actual same-origin response bodies with Brotli quality 11, excluding HTTP headers.
The initial transfer includes the app, local styles, time zone data and other resources loaded on
`/ImageEditor` before selecting an image.

| Metric | Original only | Both, original default | Dnet.Image default |
| --- | ---: | ---: | ---: |
| Published, raw | 14,237.38 | 14,280.53 | 12,296.21 |
| Published, Brotli | 2,117.29 | 2,128.09 | 1,604.14 |
| Main WASM, Brotli | 1,096.42 | 1,106.78 | 1,106.93 |
| Initial transfer, Brotli | 1,499.50 | 1,510.33 | 1,510.44 |
| Original JS and WASM on first open, Brotli | 521.06 | 521.06 | 0 |
| Cumulative with sample image and preload, Brotli | 2,024.75 | 2,035.58 | 1,514.63 |
| Navigation to ready, median ms | 110.20 | 109.35 | 111.75 |
| Navigation to ready, observed range ms | 105.6–112.9 | 106.8–114.9 | 107.6–129.3 |
| Click to first editable canvas, median ms | 23.70 | 24.05 | 23.35 |

From the dual-engine build, the initial transfer grew by 112 bytes. Removing the standalone assets
cut the Brotli publication by 536,528 bytes (24.6%) and avoided 533,567 bytes of background downloads.
Compared with the original-only build, the initial transfer grew by 10.94 KiB and cumulative transfer
fell by 510.12 KiB after opening a picture. The middle half of startup times overlapped across builds.
There is no clear startup speedup on this machine. The editor can display the crop before the original
module finishes downloading, so opening time excludes any remaining background preload.

### Repeating the measurement

Publish each revision with `dotnet publish samples/Dnet.NetWasm.Showcase -c Release -o <empty-directory>`.
Save each directory before switching revisions. The intermediate comparison needs the saved dual-engine
publication. A two-way run only needs the original and the new build. Build the browser tests in Release
to provide Playwright, install its Chromium and run from the repository root with the new build last.

```sh
dotnet build tests/Dnet.NetWasm.BrowserTests -c Release
node tools/e2e/image/startup.mjs artifacts/image/startup/original artifacts/image/startup/before artifacts/image/startup/after
```

The [runner](../../tools/e2e/image/startup.mjs) serves precompressed files on loopback with caching disabled.
One warm-up per build precedes 18 rounds with rotating order, each in a fresh Chromium 149.0.7827.55 process
on macOS ARM64. Browser launch, external fonts and user pauses are excluded. Navigation timing ends at the
Showcase ready attribute set after `app.start()`. Opening ends when the decoded canvas has pixels and the crop
has layout. The runner separately checks the original preload and the sample PNG (4,290 bytes compressed).
`artifacts/image/startup.json` contains all samples and SHA-256 digests of the three main WASM binaries.

## DnetImageLab across all 148 functions (2026-12-11)

[DnetImageLab](../../samples/DnetImageLab/README.md) checks the catalog against the 148 named
functions of Photon 0.3.3 and their managed exports. The previous 72 choices exercised 32 unique functions.
The new batch adds 116 functions. Sampling modes and presets remain selectable as parameters. The three
file encoders are separate image methods and remain available outside the batch.

To reproduce, publish the lab in Release, open it in Chromium, leave the 1672 × 941 Dolomitas image
and five repetitions selected, clear the initial resize row, then choose **Probar las 148 funciones**
and **Exportar CSV**. Chromium 149.0.7827.55 used one warm-up per engine, then five measured pairs with
alternating engine order. The 140 worker functions and eight page functions use the same timing helpers as
the regression suite. Timers exclude input file loading, preview drawing, worker messaging and verification.
Round trips include input setup, the operation and extraction of its result.

| Median per function | Comparable | C# faster | Rust faster | Within 0.1 ms | Median Rust / C# |
|---|---:|---:|---:|---:|---:|
| Operation only | 146 | 110 | 20 | 16 | 1.86× (142 positive pairs) |
| With transfers | 145 | 112 | 20 | 13 | 1.81× (144 positive pairs) |

The last column weights each function equally and excludes zero medians. The 0.1 ms band groups small
absolute differences for display. These are sample-specific observations. The separate editor workflow
above measures the operations and transfers used together in a real export.

| Function and default parameters | Rust operation (ms) | C# operation (ms) | Rust with transfers (ms) | C# with transfers (ms) |
|---|---:|---:|---:|---:|
| `resize` Lanczos3 at 50% | 43.7 | 26.2 | 44.2 | 26.9 |
| `seam_carve` one column | 46.7 | 14.4 | 48.1 | 15.7 |
| `gaussian_blur` radius 3 | 37.1 | 23.3 | 38.1 | 24.2 |
| `blend` soft light | 45.9 | 20.0 | 47.1 | 21.4 |
| `hsluv` hue shift | 854.3 | 353.3 | 855.1 | 354.2 |
| `oil` radius 2 | 750.5 | 152.4 | 751.4 | 153.4 |
| `grayscale` | 1.0 | 1.7 | 2.1 | 2.7 |
| `base64_to_image` PNG | 23.2 | 40.1 | 24.2 | 41.3 |

On the photograph, 144 final outputs matched byte for byte, including the startup text and Base64 file.
For `oil`, 196,860 pixels differed among 343,987 ties. Both engines picked valid winning bins at every
pixel. Rust discards the result of `selective_greyscale`, so only its operation time was comparable.
The original RNG trapped for `add_noise_rand` and `pink_noise`. The lab verified those three C# results
against independent calculations, using a fixed seed for the noise checks outside the timed region.
The transparent 186 × 186 PNG in Chromium and WebKit produced the same breakdown of 144 exact, one
valid tie case and three independent checks. No unexplained differences remained on either fixture.

## DnetImageLab after optimizing the 20 slower round trips (2026-12-11)

The target set is the 20 functions where Rust was faster by more than 0.1 ms with transfers in the
preceding run. The same Chromium version, default parameters, Dolomitas fixture, warm-up, five measured
pairs and comparison rules were used again. The original WASM binary is unchanged.

- The C# implementations use WebAssembly SIMD for saturating channel changes, brightness, pair inversion,
  solarization and grayscale operations. Scalar code handles the tail and platforms without PackedSimd.
  Brightness still skips the last pixel. Gamma uses three independently indexed tables.
- The UTF-8 Base64 overloads avoid passing a large UTF-16 string through the NetWasm bridge.
  TextEncoder runs inside the timed interval. The C# PNG reader inflates non-interlaced RGBA8 rows
  in batches and applies the Average and Paeth predictors across four channels together.
- The bridge copies resident pixels directly into independent JS storage via a synchronous memory view.
  This also affects round trips outside the target set. ImageData reads fill a new managed array
  directly and writes fill the browser-owned destination. The readback and input setup remain timed.

| Median per function | Comparable | C# faster | Rust faster | Within 0.1 ms | Median Rust / C# |
|---|---:|---:|---:|---:|---:|
| Operation only | 146 | 130 | 4 | 12 | 2.15× (142 positive pairs) |
| With transfers | 145 | 135 | 4 | 6 | 1.87× (144 positive pairs) |

All 20 targeted C# round-trip medians fell. The median percentage decrease across these 20 functions
was 59.6%. C# led for 17, gamma fell inside the 0.1 ms band, and Rust still led for PNG decoding from
Base64 and ImageData creation. Small differences can vary with timer precision and browser load.
Two other functions moved from the 0.1 ms band to Rust leads in this run. For `crop_img_browser` Rust
took 1.4 ms and C# 1.7 ms. For `putImageData` Rust took 2.1 ms and C# 2.7 ms.

| Target function | C# before (ms) | C# after (ms) | Rust after (ms) | C# time reduction |
|---|---:|---:|---:|---:|
| `adjust_brightness` | 2.6 | 0.8 | 2.0 | 69.2% |
| `alter_channel` | 1.8 | 0.8 | 1.6 | 55.6% |
| `alter_channels` | 3.0 | 0.8 | 2.5 | 73.3% |
| `alter_green_channel` | 1.7 | 1.0 | 1.8 | 41.2% |
| `base64_to_image` | 41.3 | 31.5 | 23.4 | 23.7% |
| `base64_to_vec` | 6.9 | 5.0 | 5.3 | 27.5% |
| `dec_brightness` | 2.7 | 0.9 | 2.1 | 66.7% |
| `decompose_max` | 3.3 | 1.1 | 1.9 | 66.7% |
| `decompose_min` | 3.2 | 1.0 | 2.2 | 68.8% |
| `desaturate` | 3.2 | 1.1 | 2.4 | 65.6% |
| `gamma_correction` | 2.5 | 1.9 | 2.0 | 24.0% |
| `grayscale` | 2.7 | 1.1 | 1.9 | 59.3% |
| `grayscale_human_corrected` | 3.5 | 1.4 | 3.2 | 60.0% |
| `inc_brightness` | 2.6 | 0.8 | 2.0 | 69.2% |
| `monochrome` | 2.9 | 1.1 | 2.4 | 62.1% |
| `ryo` | 1.8 | 1.1 | 1.7 | 38.9% |
| `solarize` | 2.1 | 0.9 | 2.4 | 57.1% |
| `threshold` | 3.9 | 1.2 | 3.3 | 69.2% |
| `to_image_data` | 0.8 | 0.7 | 0.1 | 12.5% |
| `to_raw_pixels` | 3.0 | 2.5 | 2.8 | 16.7% |

The full batch again produced 144 exact outputs, one validated `oil` tie case and three independent checks.
All 20 targets matched exactly in that run. An additional isolated Chromium check called only the Rust
`to_image_data` function on the same photo. Its ImageData used the WASM memory buffer and differed from
the source in 24 bytes on each of 12 calls. C# retained all input bytes in the separate comparison.
The lab reports a mismatch and identifies the first differing byte if this occurs. Its independent
snapshot costs time but remains valid after the managed image changes.

The separate transfer regression compared both managed builds and Rust in one page with 12 timed
samples per engine on each of 18 cases. Timing changes depended on the input. At 1920 × 1080,
C# PNG round trips fell from 38.25 to 33.75 ms and Base64 extraction from 5.10 to 2.45 ms.
ImageData creation stayed at 0.90 ms on that ramp and 0.10 ms on 512 × 512 noise. JPEG decoding
on the ramp rose from 11.10 to 11.50 ms. The byte checks passed for all three engines.

## DnetImageLab after optimizing the remaining four round trips (2026-12-11)

The comparison used the same Chromium 149.0.7827.55, Release NetWasm AOT, 1672 × 941 Dolomitas
fixture, default parameters, one warm-up per engine and five timed pairs with alternating order.
The original Rust WASM and the 0.1 ms band are unchanged. Timings below are medians in milliseconds.

| Function | Previous C# total | Current C# total | Rust total | C# time reduction |
|---|---:|---:|---:|---:|
| `base64_to_image` PNG | 31.5 | 20.9 | 22.3 | 33.7% |
| `crop_img_browser` 50% | 1.7 | 1.2 | 1.5 | 29.4% |
| `putImageData` | 2.7 | 2.3 | 2.6 | 14.8% |
| `to_image_data` | 0.7 | 0.5 | 0.1 | 28.6% |

| Median per function | Comparable | C# faster | Rust faster | Within 0.1 ms | Median Rust / C# |
|---|---:|---:|---:|---:|---:|
| Operation only | 146 | 133 | 2 | 11 | 2.04× (141 positive pairs) |
| With transfers | 145 | 138 | 1 | 6 | 1.88× (144 positive pairs) |

All four targeted outputs matched exactly. The full batch again had 144 byte-identical results,
one verified tie case in `oil`, and independent checks for `selective_greyscale`, `add_noise_rand`
and `pink_noise`. The two RNG calls still trap in the pinned Rust module. The startup text can
take less than a timer tick. Ratios exclude pairs where either median was zero.

A second run loaded both managed builds and Rust in one Chromium page, with the same pixels
and pre-encoded PNG. It used three warm-ups and 24 timed repetitions per engine per function,
cycling through all six engine orders four times. It compared every output, including warm-ups.

| Function | Previous C# total | Current C# total | Rust total |
|---|---:|---:|---:|
| `base64_to_image` | 29.20 | 20.10 | 23.20 |
| `crop_img_browser` | 1.30 | 1.10 | 1.30 |
| `putImageData` | 2.05 | 1.90 | 1.90 |
| `to_image_data` | 0.70 | 0.55 | 0.10 |

The longer comparison puts `putImageData` level with Rust. Its advantage in the shorter batch
is sensitive to browser load. `to_image_data` still takes an independent snapshot in C#.
The Rust output can alias WASM memory as described above.

The NetWasm host now writes UTF-8 Base64 text directly into the managed input. C# recognizes
the fdeflate codebook used by Photon for non-interlaced RGBA8 PNGs, decodes up to three literals
per lookup and computes Adler-32 with SIMD. The reader validates chunk CRCs, output length,
the final code and Adler-32. Other PNG streams retain the general zlib path. The fast path uses
a 128 KiB lookup table. The lab's managed WASM grew from 821,173 to 826,526 bytes uncompressed.

The browser host combines crop allocation and drawing in one call. Integral crops can use the
canvas bounds for clipping, while fractional crops retain the full source rectangle. Uploads
for both ImageData operations refill a matching resident allocation. Every upload copies all
input pixels inside the round-trip timer. Returned images remain independent after subsequent
uploads or mutations.

## Independent ImageData snapshots in DnetImageLab (2026-12-11)

The NetWasm host copies all RGBA bytes into JavaScript-owned storage. The new overload accepts
one explicitly released output. When the browser supports `transferToFixedLength` and the size
matches, transferring the buffer detaches the released views before the next write. All other
results keep their own pixels. A call without a released output allocates fresh storage.
DnetImageLab defaults to **Reutilizar** and releases only discarded warm-up or intermediate results
within a comparison. **Nueva** measures fresh allocations. The timer includes transfer and copying.

The full run used Release AOT and Chromium 149.0.7827.55 on Dolomitas (1672 × 941), with the
same warm-up, five alternating pairs per function and 0.1 ms band as the previous run.
`to_image_data` matched byte for byte. Its C# median with transfers fell from 0.50 to 0.20 ms
(60%). Rust took 0.10 ms, a difference of one timer tick.

| Median per function | Comparable | C# faster | Rust faster | Within 0.1 ms | Median Rust / C# |
|---|---:|---:|---:|---:|---:|
| Operation only | 146 | 131 | 1 | 14 | 2.08× (141 positive pairs) |
| With transfers | 145 | 134 | 0 | 11 | 1.89× (144 positive pairs) |

Rust led on `gamma_correction` for the operation alone. Across 148 functions, 144 results
matched exactly. The independent checks accepted all differing `oil` pixels as valid ties,
verified `selective_greyscale` by formula and checked both noise functions with fixed seeds.
The pinned Rust build discards the greyscale output and traps on both RNG calls.

A separate Chromium page loaded both C# builds and Rust on the same photo. After four warm-ups,
it ran each of the 24 orders twice, checking every output against the input outside the timers.
These are medians of 48 samples per mode in milliseconds.

| `to_image_data` | Operation only | With transfers |
|---|---:|---:|
| Previous C# | 0.50 | 0.60 |
| C# with fresh storage | 0.40 | 0.50 |
| C# with a released result | 0.10 | 0.20 |
| Rust 0.3.3 | <0.10 | 0.10 |

All three C# paths preserved every input byte in every round. In this isolated run the Rust
view differed from the input on all 52 calls including warm-ups. A repeat checking buffer
identity confirmed that all 52 Rust results shared WASM memory and differed in 24 bytes each.
The Rust timing therefore covers a view whose pixels can change with later WASM allocations.
Chromium and WebKit tests also mutate the input,
managed image and returned copies independently, including after a size change.

The separate transfer suite passed all 18 cases across the three builds. On a 1920 × 1080 ramp,
the C# median with transfers fell from 0.85 to 0.30 ms, with Rust at 0.10 ms. For 512 × 512
noise it fell from 0.10 ms to below timer resolution, as did the Rust measurement.
