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
