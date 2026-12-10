# MUI X Data Grid vs AG Grid vs TanStack Table vs Infinite Table vs NetWasm AOT — benchmark report

- Run: `grouped-full-31a7232` · 2026-12-10T00:34:01.099Z
- MUI X Data Grid 9.19.0 · AG Grid 36.3.0 · TanStack Table 9.3.1 · Infinite Table 12.0.0 · NetWasm AOT 31a7232 AOT
- 1,000,000 rows (data checksum `1000000:19e5eebe`) × 20 columns, identical data for every grid
- Chrome 149.0.7827.55 · headless · CPU throttling 1× · viewport 1400×1000
- 5 measured runs per grid per scenario (+1 warmup, discarded), interleaved, fresh browser context per run
- Darwin 27.0.0 arm64 · Apple M5 Pro × 18
- Served from http://localhost:18763/
- Grid body: 757-758 px high, with the same number of rows in view in every grid (to get there, the setup made the boxes taller: MUI X +67 px, Infinite +22 px, NetWasm AOT +31 px)

The "Infinite vs ..." columns compare Infinite Table with one other grid: the ratio of the medians (Infinite / other, so < 1 means Infinite has the lower value), its 95% bootstrap confidence interval, and the grid that does better. A grid is only named when the interval excludes 1; "≈" means no significant difference. When the other grid has zeros among its values (e.g. 0% blank samples) a ratio means nothing, so the difference of the medians (Infinite − other) and its interval are shown instead, and a grid is only named when that interval excludes 0.

# 1,000,000 rows

Scroll range - browsers cap element sizes (Chrome ~16.7M-33.5M px, depending on the version), so a grid has to map the scrollbar onto the rows when the content is taller than that. One that doesn't can't reach its last rows: its scrolling results are for the rows it can reach, and the same wheel gesture goes over fewer rows in it.

| | MUI X | AG Grid | TanStack | Infinite | NetWasm AOT |
|---|---:|---:|---:|---:|---:|
| Last row reachable with the scrollbar | **no** - stops at row 838,860 | yes (1,000,000) | **no** - stops at row 838,860 | yes (1,000,000) | yes (1,000,000) |
| Native scroll range | 33,553,620 px | 31,999,242 px | 33,553,632 px | 31,999,242 px | 3,999,242 px |
| Content px per scrollbar px | 1.000 | 1.250 | 1.000 | 1.250 | 10.002 |

## updates-low-grouped - 1,000,000 rows

Live updates, low frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 684 ms (±27.1) | 416 ms (±6.44) | 13.2 ms (±0.57) | 0.61 × (0.56–0.62) **Infinite** | 31.6 × (30.0–33.5) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 838 ms (±51.7) | 441 ms (±31.8) | 18.9 ms (±2.71) | 0.53 × (0.47–0.61) **Infinite** | 23.4 × (21.6–30.0) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 684 ms (±27.1) | 416 ms (±6.44) | 13.2 ms (±0.57) | 0.61 × (0.56–0.62) **Infinite** | 31.6 × (30.0–33.5) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 0.78 ms (±0.01) | 0.68 ms (±0.01) | 1.54 ms (±0.09) | 0.87 × (0.85–0.90) **Infinite** | 0.44 × (0.40–0.48) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (all updates) (lower is better) | 3718 ms (±70.6) | 2188 ms (±64.9) | 67.1 ms (±3.42) | 0.59 × (0.56–0.61) **Infinite** | 32.6 × (30.2–34.2) **NetWasm AOT** |

## updates-high-grouped - 1,000,000 rows

Live updates, high frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1113 ms (±28.3) | 507 ms (±190) | 10.3 ms (±1.10) | 0.46 × (0.39–0.75) **Infinite** | 49.1 × (42.3–93.0) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 738 ms (±14.1) | 379 ms (±1.75) | 7.51 ms (±0.39) | 0.51 × (0.50–0.52) **Infinite** | 50.5 × (45.7–51.2) **NetWasm AOT** |
| Frames committed per second (higher is better) | 1.37 fps (±0.01) | 4.38 fps (±0.36) | 120 fps (±0.03) | 3.19 × (2.80–3.41) **Infinite** | 0.04 × (0.03–0.04) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 845 ms (±31.7) | 442 ms (±7.63) | 13.3 ms (±0.45) | 0.52 × (0.49–0.54) **Infinite** | 33.1 × (31.9–34.9) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 861 ms (±47.6) | 483 ms (±13.6) | 14.8 ms (±0.73) | 0.56 × (0.51–0.58) **Infinite** | 32.7 × (30.9–36.1) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 4737 ms (±28.4) | 3910 ms (±161) | 0.00 ms (±0.00) | 0.83 × (0.81–0.88) **Infinite** | +3910 (+3841 to +4178) **NetWasm AOT** |
| Main thread: layout (lower is better) | 1.08 ms (±0.02) | 1.42 ms (±0.10) | 62.9 ms (±1.23) | 1.31 × (1.27–1.48) **TanStack** | 0.02 × (0.02–0.03) **Infinite** |
| Main thread: style recalc (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (lower is better) | 5094 ms (±28.2) | 4545 ms (±161) | 794 ms (±8.04) | 0.89 × (0.88–0.95) **Infinite** | 5.72 × (5.64–6.12) **NetWasm AOT** |
