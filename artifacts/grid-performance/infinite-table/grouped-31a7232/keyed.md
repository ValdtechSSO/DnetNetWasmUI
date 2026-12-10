# MUI X Data Grid vs AG Grid vs TanStack Table vs Infinite Table vs NetWasm AOT — benchmark report

- Run: `grouped-keyed-31a7232` · 2026-12-10T00:27:35.332Z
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
| Update to rows painted (median of updates) (lower is better) | 687 ms (±29.5) | 427 ms (±12.9) | 11.5 ms (±2.13) | 0.62 × (0.57–0.64) **Infinite** | 37.0 × (34.2–60.2) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 901 ms (±69.8) | 434 ms (±29.9) | 13.6 ms (±4.20) | 0.48 × (0.44–0.56) **Infinite** | 32.1 × (20.7–39.4) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 687 ms (±29.5) | 427 ms (±12.9) | 11.5 ms (±2.13) | 0.62 × (0.57–0.64) **Infinite** | 37.0 × (34.2–60.2) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 0.79 ms (±0.02) | 0.68 ms (±0.02) | 1.55 ms (±0.18) | 0.87 × (0.82–0.91) **Infinite** | 0.44 × (0.41–0.59) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (all updates) (lower is better) | 3761 ms (±94.1) | 2175 ms (±56.9) | 61.6 ms (±8.41) | 0.58 × (0.56–0.60) **Infinite** | 35.3 × (33.9–50.2) **NetWasm AOT** |

## updates-high-grouped - 1,000,000 rows

Live updates, high frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1175 ms (±139) | 805 ms (±209) | 7.95 ms (±1.47) | 0.69 × (0.36–0.76) **Infinite** | 101 × (46.5–112) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 760 ms (±31.8) | 376 ms (±14.1) | 7.50 ms (±0.57) | 0.50 × (0.46–0.53) **Infinite** | 50.2 × (43.7–54.0) **NetWasm AOT** |
| Frames committed per second (higher is better) | 1.36 fps (±0.04) | 4.13 fps (±0.26) | 120 fps (±0.04) | 3.04 × (2.97–3.46) **Infinite** | 0.03 × (0.03–0.04) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 892 ms (±48.1) | 446 ms (±29.0) | 12.6 ms (±0.52) | 0.50 × (0.47–0.56) **Infinite** | 35.4 × (33.9–39.9) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 918 ms (±65.8) | 479 ms (±29.6) | 13.5 ms (±0.53) | 0.52 × (0.47–0.58) **Infinite** | 35.4 × (32.6–38.7) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 4799 ms (±139) | 4156 ms (±192) | 0.00 ms (±0.00) | 0.87 × (0.79–0.89) **Infinite** | +4156 (+3849 to +4270) **NetWasm AOT** |
| Main thread: layout (lower is better) | 1.07 ms (±0.03) | 1.51 ms (±0.03) | 80.2 ms (±4.95) | 1.41 × (1.32–1.43) **TanStack** | 0.02 × (0.02–0.02) **Infinite** |
| Main thread: style recalc (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (lower is better) | 5156 ms (±139) | 4790 ms (±193) | 605 ms (±31.1) | 0.93 × (0.86–0.95) **Infinite** | 7.92 × (7.40–8.96) **NetWasm AOT** |
