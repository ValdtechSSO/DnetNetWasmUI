# MUI X Data Grid vs AG Grid vs TanStack Table vs Infinite Table vs NetWasm AOT — benchmark report

- Run: `local-netwasm-1m` · 2026-12-07T23:42:15.134Z
- MUI X Data Grid 9.19.0 · AG Grid 36.3.0 · TanStack Table 9.3.1 · Infinite Table 11.1.0 · NetWasm AOT 40a5c68 AOT
- 1,000,000 rows (data checksum `1000000:19e5eebe`) × 20 columns, identical data for every grid
- Chrome 149.0.7827.55 · headless · CPU throttling 1× · viewport 1400×1000
- 5 measured runs per grid per scenario (+1 warmup, discarded), interleaved, fresh browser context per run
- Darwin 27.0.0 arm64 · Apple M5 Pro × 18
- Served from http://127.0.0.1:18560/
- Grid body: 757-758 px high, with the same number of rows in view in every grid (to get there, the setup made the boxes taller: MUI X +67 px, Infinite +22 px, NetWasm AOT +31 px)

The "Infinite vs ..." columns compare Infinite Table with one other grid: the ratio of the medians (Infinite / other, so < 1 means Infinite has the lower value), its 95% bootstrap confidence interval, and the grid that does better. A grid is only named when the interval excludes 1; "≈" means no significant difference. When the other grid has zeros among its values (e.g. 0% blank samples) a ratio means nothing, so the difference of the medians (Infinite − other) and its interval are shown instead, and a grid is only named when that interval excludes 0.

# 1,000,000 rows

Scroll range - browsers cap element sizes (Chrome ~16.7M-33.5M px, depending on the version), so a grid has to map the scrollbar onto the rows when the content is taller than that. One that doesn't can't reach its last rows: its scrolling results are for the rows it can reach, and the same wheel gesture goes over fewer rows in it.

| | MUI X | AG Grid | TanStack | Infinite | NetWasm AOT |
|---|---:|---:|---:|---:|---:|
| Last row reachable with the scrollbar | **no** - stops at row 838,860 | yes (1,000,000) | **no** - stops at row 838,860 | yes (1,000,000) | yes (1,000,000) |
| Native scroll range | 33,553,620 px | 31,999,242 px | 33,553,632 px | 31,999,242 px | 3,999,242 px |
| Content px per scrollbar px | 1.000 | 1.250 | 1.000 | 1.250 | 10.002 |

## mount - 1,000,000 rows

Mount the grid with all the rows (data already in memory). "Visible" = from setState to the end of the first frame committed with the whole viewport (first/last visible row and column) showing the right content. "Settled" = until the first frame committed after the grid's last DOM mutation. Memory is the JS heap retained by the grid after GC (heap after mount - heap before mount).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Time to first rows painted (lower is better) | 278 ms (±18.4) | 572 ms (±5.84) | 221 ms (±16.1) | 175 ms (±4.37) | 667 ms (±14.8) | 0.63 × (0.56–0.67) **Infinite** | 0.31 × (0.29–0.31) **Infinite** | 0.79 × (0.70–0.84) **Infinite** | 0.26 × (0.25–0.27) **Infinite** |
| Time until settled (lower is better) | 278 ms (±18.4) | 675 ms (±6.43) | 221 ms (±16.1) | 176 ms (±5.84) | 667 ms (±14.8) | 0.63 × (0.57–0.68) **Infinite** | 0.26 × (0.26–0.28) **Infinite** | 0.80 × (0.70–0.87) **Infinite** | 0.26 × (0.25–0.28) **Infinite** |
| Main thread: scripting (lower is better) | 271 ms (±17.9) | 563 ms (±5.28) | 217 ms (±16.4) | 168 ms (±4.29) | 299 ms (±15.6) | 0.62 × (0.55–0.66) **Infinite** | 0.30 × (0.29–0.31) **Infinite** | 0.77 × (0.68–0.84) **Infinite** | 0.56 × (0.51–0.59) **Infinite** |
| Main thread: layout (lower is better) | 3.47 ms (±1.04) | 3.97 ms (±0.17) | 2.53 ms (±0.99) | 1.38 ms (±0.04) | 4.94 ms (±0.24) | 0.40 × (0.24–0.43) **Infinite** | 0.35 × (0.32–0.37) **Infinite** | 0.54 × (0.29–0.59) **Infinite** | 0.28 × (0.27–0.31) **Infinite** |
| Main thread: style recalc (lower is better) | 1.29 ms (±0.06) | 4.05 ms (±0.16) | 0.50 ms (±0.04) | 2.49 ms (±0.03) | 3.77 ms (±0.05) | 1.93 × (1.77–1.98) **MUI X** | 0.62 × (0.57–0.64) **Infinite** | 4.98 × (4.54–5.39) **TanStack** | 0.66 × (0.65–0.68) **Infinite** |
| Main thread: all tasks (lower is better) | 282 ms (±18.5) | 584 ms (±6.93) | 228 ms (±16.1) | 181 ms (±4.23) | 950 ms (±26.1) | 0.64 × (0.58–0.68) **Infinite** | 0.31 × (0.30–0.32) **Infinite** | 0.79 × (0.72–0.86) **Infinite** | 0.19 × (0.18–0.20) **Infinite** |
| JS heap retained by grid (lower is better) | 145 MB (±0.00) | 213 MB (±0.01) | 287 MB (±0.00) | 89.8 MB (±0.43) | 0.98 MB (±0.00) | 0.62 × (0.62–0.63) **Infinite** | 0.42 × (0.42–0.43) **Infinite** | 0.31 × (0.31–0.32) **Infinite** | 91.3 × (91.3–92.3) **NetWasm AOT** |
| DOM elements in grid (lower is better) | 530 (±0.00) | 637 (±0.00) | 352 (±0.00) | 609 (±0.00) | 2781 (±0.00) | 1.15 × (1.15–1.15) **MUI X** | 0.96 × (0.96–0.96) **Infinite** | 1.73 × (1.73–1.73) **TanStack** | 0.22 × (0.22–0.22) **Infinite** |

## sort-string - 1,000,000 rows

Click the "code" column header (string column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 2237 ms (±157) | 2232 ms (±67.0) | 3070 ms (±88.9) | 929 ms (±44.7) | 1788 ms (±41.8) | 0.42 × (0.36–0.44) **Infinite** | 0.42 × (0.38–0.44) **Infinite** | 0.30 × (0.27–0.31) **Infinite** | 0.52 × (0.47–0.54) **Infinite** |
| Ascending: click to settled (lower is better) | 2237 ms (±157) | 2232 ms (±67.0) | 3070 ms (±88.9) | 936 ms (±44.7) | 1788 ms (±41.8) | 0.42 × (0.36–0.44) **Infinite** | 0.42 × (0.38–0.45) **Infinite** | 0.31 × (0.28–0.32) **Infinite** | 0.52 × (0.48–0.55) **Infinite** |
| Descending: click to sorted rows painted (lower is better) | 2388 ms (±109) | 2152 ms (±99.8) | 3105 ms (±84.1) | 1017 ms (±50.2) | 1788 ms (±17.7) | 0.43 × (0.39–0.45) **Infinite** | 0.47 × (0.42–0.49) **Infinite** | 0.33 × (0.30–0.34) **Infinite** | 0.57 × (0.52–0.59) **Infinite** |
| Descending: click to settled (lower is better) | 2388 ms (±109) | 2152 ms (±99.8) | 3105 ms (±84.1) | 1017 ms (±50.2) | 1788 ms (±17.7) | 0.43 × (0.39–0.45) **Infinite** | 0.47 × (0.42–0.49) **Infinite** | 0.33 × (0.30–0.34) **Infinite** | 0.57 × (0.52–0.59) **Infinite** |
| Ascending: main thread scripting (lower is better) | 2230 ms (±156) | 2225 ms (±67.1) | 3066 ms (±89.0) | 923 ms (±44.4) | 1776 ms (±41.7) | 0.41 × (0.36–0.44) **Infinite** | 0.41 × (0.38–0.44) **Infinite** | 0.30 × (0.27–0.31) **Infinite** | 0.52 × (0.48–0.54) **Infinite** |
| Descending: main thread scripting (lower is better) | 2385 ms (±109) | 2148 ms (±99.9) | 3101 ms (±84.3) | 1012 ms (±50.2) | 1777 ms (±17.7) | 0.42 × (0.39–0.45) **Infinite** | 0.47 × (0.42–0.49) **Infinite** | 0.33 × (0.30–0.34) **Infinite** | 0.57 × (0.52–0.59) **Infinite** |

## sort-number - 1,000,000 rows

Click the "salary" column header (number column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 950 ms (±76.2) | 1816 ms (±49.4) | 2329 ms (±76.1) | 245 ms (±24.0) | 1290 ms (±12.0) | 0.26 × (0.22–0.31) **Infinite** | 0.13 × (0.13–0.16) **Infinite** | 0.11 × (0.10–0.13) **Infinite** | 0.19 × (0.18–0.23) **Infinite** |
| Ascending: click to settled (lower is better) | 950 ms (±76.2) | 1816 ms (±49.4) | 2329 ms (±76.1) | 252 ms (±22.5) | 1290 ms (±12.0) | 0.27 × (0.23–0.31) **Infinite** | 0.14 × (0.13–0.16) **Infinite** | 0.11 × (0.10–0.13) **Infinite** | 0.20 × (0.18–0.23) **Infinite** |
| Descending: click to sorted rows painted (lower is better) | 1235 ms (±88.6) | 1845 ms (±77.4) | 2407 ms (±64.4) | 255 ms (±8.40) | 1570 ms (±15.4) | 0.21 × (0.18–0.21) **Infinite** | 0.14 × (0.13–0.15) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 0.16 × (0.15–0.17) **Infinite** |
| Descending: click to settled (lower is better) | 1235 ms (±88.6) | 1845 ms (±77.4) | 2407 ms (±64.4) | 255 ms (±8.40) | 1570 ms (±15.4) | 0.21 × (0.18–0.21) **Infinite** | 0.14 × (0.13–0.15) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 0.16 × (0.15–0.17) **Infinite** |
| Ascending: main thread scripting (lower is better) | 944 ms (±76.5) | 1810 ms (±48.8) | 2325 ms (±76.2) | 239 ms (±24.4) | 1277 ms (±11.7) | 0.25 × (0.22–0.30) **Infinite** | 0.13 × (0.13–0.16) **Infinite** | 0.10 × (0.10–0.12) **Infinite** | 0.19 × (0.18–0.23) **Infinite** |
| Descending: main thread scripting (lower is better) | 1232 ms (±88.4) | 1841 ms (±77.3) | 2404 ms (±64.6) | 252 ms (±8.10) | 1558 ms (±15.7) | 0.20 × (0.18–0.21) **Infinite** | 0.14 × (0.13–0.14) **Infinite** | 0.10 × (0.10–0.11) **Infinite** | 0.16 × (0.15–0.17) **Infinite** |

## scroll-jump - 1,000,000 rows

Programmatic jumps to 10 far-away scroll positions (like dragging the scrollbar thumb). Measured from setting scrollTop to the end of the first frame committed with the first and last visible rows showing the right content, at the right position.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Jump to rows painted (median of jumps) (lower is better) | 12.7 ms (±1.03) | 20.2 ms (±2.95) | 8.95 ms (±0.48) | 21.0 ms (±2.49) | 33.5 ms (±3.18) | 1.66 × (1.36–1.84) **MUI X** | 1.04 × (0.87–1.34) ≈ | 2.34 × (1.87–2.61) **TanStack** | 0.63 × (0.51–0.70) **Infinite** |
| Jump to rows painted (worst jump) (lower is better) | 14.7 ms (±1.01) | 26.8 ms (±2.97) | 10.9 ms (±0.84) | 25.3 ms (±4.76) | 42.2 ms (±2.26) | 1.72 × (1.42–2.30) **MUI X** | 0.94 × (0.78–1.26) ≈ | 2.31 × (1.92–3.10) **TanStack** | 0.60 × (0.50–0.80) **Infinite** |
| Jump to settled (median of jumps) (lower is better) | 12.7 ms (±1.03) | 20.2 ms (±2.95) | 8.95 ms (±0.48) | 21.0 ms (±2.49) | 33.5 ms (±3.18) | 1.66 × (1.36–1.84) **MUI X** | 1.04 × (0.87–1.34) ≈ | 2.34 × (1.87–2.61) **TanStack** | 0.63 × (0.51–0.70) **Infinite** |
| Main thread scripting (all jumps) (lower is better) | 93.1 ms (±6.72) | 147 ms (±21.2) | 61.8 ms (±2.97) | 128 ms (±11.6) | 232 ms (±19.6) | 1.38 × (1.19–1.53) **MUI X** | 0.87 × (0.72–1.09) ≈ | 2.08 × (1.74–2.30) **TanStack** | 0.55 × (0.47–0.61) **Infinite** |

## scroll-vertical - 1,000,000 rows

Wheel-scroll down 24000px at 8000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 99.6 % (±0.12) | 58.8 % (±0.23) | 99.9 % (±0.08) | 99.9 % (±0.00) | 71.5 % (±1.17) | 1.00 × (1.00–1.00) **Infinite** | 1.70 × (1.69–1.70) **Infinite** | 1.00 × (1.00–1.00) **Infinite** | 1.40 × (1.39–1.44) **Infinite** |
| Frames presented without main-thread update (lower is better) | 0.28 % (±0.12) | 41.2 % (±0.23) | 0.14 % (±0.08) | 0.14 % (±0.00) | 28.5 % (±0.61) | 0.50 × (0.25–0.50) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 1.00 × (0.50–1.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Frames dropped (lower is better) | 0.00 % (±0.06) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.81) | 0.00 (-0.14 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (-1.81 to 0.00) ≈ |
| Main thread frame rate (rAF) (higher is better) | 120 fps (±0.23) | 119 fps (±0.36) | 120 fps (±0.15) | 120 fps (±0.01) | 96.5 fps (±1.33) | 1.00 × (1.00–1.01) **Infinite** | 1.01 × (1.00–1.01) ≈ | 1.00 × (1.00–1.00) ≈ | 1.24 × (1.24–1.27) **Infinite** |
| p95 rAF frame interval (lower is better) | 8.90 ms (±0.12) | 9.00 ms (±0.11) | 9.00 ms (±0.07) | 9.00 ms (±0.03) | 16.7 ms (±0.33) | 1.01 × (0.99–1.02) ≈ | 1.00 × (0.99–1.02) ≈ | 1.00 × (0.99–1.01) ≈ | 0.54 × (0.52–0.54) **Infinite** |
| Worst rAF frame interval (lower is better) | 16.7 ms (±5.38) | 16.7 ms (±4.19) | 9.40 ms (±3.23) | 9.30 ms (±0.00) | 25.7 ms (±4.60) | 0.56 × (0.38–1.00) ≈ | 0.56 × (0.53–1.01) ≈ | 0.99 × (0.56–1.00) ≈ | 0.36 × (0.28–0.38) **Infinite** |
| rAF intervals > 25ms (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.34 % (±0.81) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | -0.34 (-2.06 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 412 ms (±13.9) | 606 ms (±21.5) | 290 ms (±16.7) | 436 ms (±10.8) | 664 ms (±27.8) | 1.06 × (1.03–1.12) **MUI X** | 0.72 × (0.69–0.76) **Infinite** | 1.51 × (1.37–1.60) **TanStack** | 0.66 × (0.61–0.69) **Infinite** |
| Main thread: layout (lower is better) | 40.6 ms (±1.74) | 77.1 ms (±2.81) | 62.4 ms (±3.25) | 47.6 ms (±1.21) | 80.3 ms (±2.26) | 1.17 × (1.13–1.27) **MUI X** | 0.62 × (0.58–0.64) **Infinite** | 0.76 × (0.73–0.86) **Infinite** | 0.59 × (0.57–0.62) **Infinite** |
| Main thread: style recalc (lower is better) | 28.4 ms (±1.98) | 193 ms (±7.50) | 69.3 ms (±3.81) | 114 ms (±2.97) | 35.1 ms (±0.63) | 4.03 × (3.89–4.63) **MUI X** | 0.59 × (0.54–0.61) **Infinite** | 1.65 × (1.58–1.83) **TanStack** | 3.26 × (3.14–3.35) **NetWasm AOT** |
| Main thread: all tasks (lower is better) | 999 ms (±26.4) | 1339 ms (±36.3) | 784 ms (±35.4) | 1009 ms (±25.0) | 1152 ms (±33.5) | 1.01 × (0.98–1.05) ≈ | 0.75 × (0.71–0.78) **Infinite** | 1.29 × (1.22–1.38) **TanStack** | 0.88 × (0.83–0.91) **Infinite** |

## scroll-horizontal - 1,000,000 rows

Wheel-scroll right/left over all columns, 4 sweeps at 4000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 98.4 % (±0.12) | 98.9 % (±0.35) | 81.1 % (±0.36) | 99.1 % (±0.11) | 45.8 % (±0.06) | 1.01 × (1.00–1.01) **Infinite** | 1.00 × (1.00–1.01) **Infinite** | 1.22 × (1.21–1.23) **Infinite** | 2.16 × (2.16–2.17) **Infinite** |
| Frames presented without main-thread update (lower is better) | 1.58 % (±0.18) | 1.13 % (±0.35) | 18.8 % (±0.23) | 0.89 % (±0.01) | 43.4 % (±0.14) | 0.56 × (0.50–0.66) **Infinite** | 0.79 × (0.49–0.98) **Infinite** | 0.05 × (0.05–0.05) **Infinite** | 0.02 × (0.02–0.02) **Infinite** |
| Frames dropped (lower is better) | 0.00 % (±0.10) | 0.00 % (±0.00) | 0.00 % (±0.19) | 0.00 % (±0.10) | 10.8 % (±0.09) | 0.00 (-0.23 to +0.22) ≈ | 0.00 (0.00 to +0.22) ≈ | 0.00 (-0.36 to +0.22) ≈ | 0.00 × (0.00–0.02) **Infinite** |
| Main thread frame rate (rAF) (higher is better) | 118 fps (±0.26) | 119 fps (±0.56) | 119 fps (±0.46) | 120 fps (±0.23) | 99.8 fps (±0.19) | 1.01 × (1.01–1.02) **Infinite** | 1.00 × (1.00–1.01) ≈ | 1.01 × (1.00–1.01) ≈ | 1.20 × (1.20–1.20) **Infinite** |
| p95 rAF frame interval (lower is better) | 9.00 ms (±0.16) | 9.00 ms (±0.08) | 9.00 ms (±0.05) | 9.00 ms (±0.08) | 16.7 ms (±0.04) | 1.00 × (0.99–1.03) ≈ | 1.00 × (0.99–1.02) ≈ | 1.00 × (0.99–1.01) ≈ | 0.54 × (0.53–0.54) **Infinite** |
| Worst rAF frame interval (lower is better) | 17.2 ms (±3.53) | 16.7 ms (±3.19) | 16.9 ms (±3.37) | 9.40 ms (±3.30) | 17.6 ms (±0.23) | 0.55 × (0.38–0.97) **Infinite** | 0.56 × (0.55–1.00) ≈ | 0.56 × (0.54–1.00) ≈ | 0.53 × (0.52–0.95) **Infinite** |
| rAF intervals > 25ms (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 281 ms (±12.2) | 175 ms (±7.41) | 144 ms (±5.43) | 107 ms (±4.04) | 1071 ms (±3.26) | 0.38 × (0.35–0.41) **Infinite** | 0.61 × (0.56–0.65) **Infinite** | 0.74 × (0.71–0.81) **Infinite** | 0.10 × (0.10–0.11) **Infinite** |
| Main thread: layout (lower is better) | 21.4 ms (±0.59) | 33.4 ms (±1.08) | 31.1 ms (±1.05) | 5.27 ms (±0.31) | 0.00 ms (±0.00) | 0.25 × (0.23–0.26) **Infinite** | 0.16 × (0.15–0.17) **Infinite** | 0.17 × (0.15–0.18) **Infinite** | +5.27 (+4.96 to +5.67) **NetWasm AOT** |
| Main thread: style recalc (lower is better) | 7.66 ms (±0.29) | 21.0 ms (±0.39) | 10.3 ms (±0.63) | 36.4 ms (±1.52) | 470 ms (±3.83) | 4.76 × (4.48–5.15) **MUI X** | 1.74 × (1.63–1.83) **AG Grid** | 3.53 × (3.24–3.84) **TanStack** | 0.08 × (0.07–0.08) **Infinite** |
| Main thread: all tasks (lower is better) | 442 ms (±14.1) | 390 ms (±12.8) | 335 ms (±10.4) | 364 ms (±12.7) | 1876 ms (±3.86) | 0.82 × (0.80–0.89) **Infinite** | 0.93 × (0.87–1.00) ≈ | 1.09 × (1.05–1.17) **TanStack** | 0.19 × (0.19–0.21) **Infinite** |

## correctness-vertical - 1,000,000 rows

Same kind of vertical wheel gesture, faster (20000px/s). After every painted frame, samples points across the body and checks the cell there is the one that should be there for the current scroll position: "blank" = no cell, "wrong" = a cell for another row/column (stale content, or position lagging behind the scroll). This is the main thread's view of the frame; it reads layout, so it is never combined with the timing passes.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Blank samples (lower is better) | 0.00 % (±0.00) | 2.55 % (±0.63) | 2.89 % (±0.45) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ |
| Wrong/stale samples (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 23.5 % (±1.53) | 0.00 % (±0.00) | +23.5 (+23.4 to +26.8) **MUI X** | +23.5 (+23.4 to +26.8) **AG Grid** | +23.5 (+23.4 to +26.8) **TanStack** | +23.5 (+23.4 to +26.8) **NetWasm AOT** |
| Frames with any blank/wrong sample (lower is better) | 0.00 % (±0.00) | 12.8 % (±3.14) | 14.5 % (±2.23) | 93.6 % (±0.70) | 0.00 % (±0.00) | +93.6 (+92.6 to +94.0) **MUI X** | 7.34 × (5.81–11.9) **AG Grid** | 6.46 × (5.85–8.89) **TanStack** | +93.6 (+92.6 to +94.0) **NetWasm AOT** |
| Worst frame: correct samples (higher is better) | 100 % (±0.00) | 80.0 % (±0.00) | 80.0 % (±0.00) | 38.9 % (±12.7) | 100 % (±0.00) | 0.39 × (0.11–0.40) **MUI X** | 0.49 × (0.13–0.50) **AG Grid** | 0.49 × (0.13–0.50) **TanStack** | 0.39 × (0.11–0.40) **NetWasm AOT** |

## correctness-horizontal - 1,000,000 rows

Same kind of horizontal wheel gesture. After every painted frame, samples points across the body and checks the cell there is the one that should be there for the current scroll position: "blank" = no cell, "wrong" = a cell for another row/column (stale content, or position lagging behind the scroll). This is the main thread's view of the frame; it reads layout, so it is never combined with the timing passes.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Blank samples (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Wrong/stale samples (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Frames with any blank/wrong sample (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Worst frame: correct samples (higher is better) | 100 % (±0.00) | 100 % (±0.00) | 100 % (±0.00) | 100 % (±0.00) | 100 % (±0.00) | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ |

## visual-blank-vertical - 1,000,000 rows

Fast vertical wheel gesture (20000px/s) while recording what the compositor actually displays (CDP screencast). Each frame is checked for blank areas: vertical runs of the body with no text where rows should be. Unlike the correctness probe, this also catches the compositor scrolling ahead of the main thread. Screencast capture skips frames under load and adds overhead - compare the grids, not absolute numbers.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Captured frames with blank rows (lower is better) | 0.00 % (±0.47) | 0.00 % (±0.00) | 0.00 % (±0.39) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-0.86 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (-0.87 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Blank body area (avg over frames) (lower is better) | 0.00 % (±0.08) | 0.00 % (±0.00) | 0.00 % (±0.06) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-0.14 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (-0.14 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Worst frame: blank rows (lower is better) | 0.00 rows (±1.64) | 0.00 rows (±0.00) | 0.00 rows (±1.34) | 0.00 rows (±0.00) | 0.00 rows (±0.00) | 0.00 (-3.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (-3.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Captured frames (higher is better) | 116 (±0.45) | 116 (±1.41) | 115 (±0.84) | 115 (±1.14) | 116 (±0.55) | 0.99 × (0.98–1.01) ≈ | 0.99 × (0.97–1.01) ≈ | 1.00 × (0.99–1.02) ≈ | 0.99 × (0.98–1.01) ≈ |

## updates-low - 1,000,000 rows

Live updates, low frequency. The grid shows the rows in the order of the data. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 316 ms (±17.8) | 47.8 ms (±1.50) | 201 ms (±6.73) | 204 ms (±13.6) | 419 ms (±6.98) | 0.65 × (0.57–0.69) **Infinite** | 4.26 × (3.82–4.56) **AG Grid** | 1.02 × (0.92–1.11) ≈ | 0.49 × (0.44–0.52) **Infinite** |
| Update to rows painted (worst update) (lower is better) | 376 ms (±11.9) | 53.3 ms (±3.30) | 255 ms (±5.44) | 215 ms (±19.8) | 474 ms (±15.8) | 0.57 × (0.51–0.65) **Infinite** | 4.03 × (3.60–4.76) **AG Grid** | 0.84 × (0.75–0.95) **Infinite** | 0.45 × (0.41–0.51) **Infinite** |
| Update to settled (median of updates) (lower is better) | 316 ms (±17.8) | 47.8 ms (±1.50) | 201 ms (±6.73) | 204 ms (±13.6) | 419 ms (±6.98) | 0.65 × (0.57–0.69) **Infinite** | 4.26 × (3.82–4.56) **AG Grid** | 1.02 × (0.92–1.11) ≈ | 0.49 × (0.44–0.52) **Infinite** |
| Main thread: layout (all updates) (lower is better) | 1.25 ms (±0.09) | 1.36 ms (±0.05) | 1.60 ms (±0.44) | 1.15 ms (±0.09) | 19.3 ms (±0.58) | 0.92 × (0.80–1.02) ≈ | 0.85 × (0.77–0.98) **Infinite** | 0.72 × (0.46–0.83) **Infinite** | 0.06 × (0.05–0.07) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.52 ms (±0.02) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 12.5 ms (±0.36) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1644 ms (±75.8) | 292 ms (±3.25) | 1052 ms (±14.7) | 995 ms (±71.5) | 4437 ms (±53.4) | 0.61 × (0.55–0.69) **Infinite** | 3.40 × (3.14–3.69) **AG Grid** | 0.95 × (0.87–1.04) ≈ | 0.22 × (0.21–0.24) **Infinite** |

## updates-low-sorted - 1,000,000 rows

Live updates, low frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 1147 ms (±38.4) | 2768 ms (±81.5) | 3098 ms (±89.2) | 323 ms (±15.4) | 1725 ms (±23.7) | 0.28 × (0.26–0.30) **Infinite** | 0.12 × (0.11–0.12) **Infinite** | 0.10 × (0.10–0.11) **Infinite** | 0.19 × (0.17–0.20) **Infinite** |
| Update to rows painted (worst update) (lower is better) | 1292 ms (±63.7) | 2951 ms (±122) | 3312 ms (±96.0) | 383 ms (±34.3) | 1765 ms (±30.8) | 0.30 × (0.25–0.33) **Infinite** | 0.13 × (0.11–0.14) **Infinite** | 0.12 × (0.10–0.12) **Infinite** | 0.22 × (0.18–0.23) **Infinite** |
| Update to settled (median of updates) (lower is better) | 1147 ms (±38.4) | 2768 ms (±81.5) | 3098 ms (±89.2) | 323 ms (±15.4) | 1725 ms (±23.7) | 0.28 × (0.26–0.30) **Infinite** | 0.12 × (0.11–0.12) **Infinite** | 0.10 × (0.10–0.11) **Infinite** | 0.19 × (0.17–0.20) **Infinite** |
| Main thread: layout (all updates) (lower is better) | 2.17 ms (±0.08) | 2.04 ms (±0.09) | 2.54 ms (±0.12) | 3.40 ms (±0.16) | 21.0 ms (±0.87) | 1.57 × (1.42–1.65) **MUI X** | 1.66 × (1.51–1.72) **AG Grid** | 1.34 × (1.19–1.39) **TanStack** | 0.16 × (0.15–0.17) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 1.81 ms (±0.04) | 3.40 ms (±0.10) | 1.76 ms (±0.04) | 0.00 ms (±0.00) | 13.4 ms (±0.36) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 5778 ms (±226) | 13909 ms (±418) | 15430 ms (±531) | 1632 ms (±79.9) | 13303 ms (±235) | 0.28 × (0.26–0.30) **Infinite** | 0.12 × (0.11–0.13) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 0.12 × (0.11–0.13) **Infinite** |

## updates-low-filtered - 1,000,000 rows

Live updates, low frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack |
|---|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 330 ms (±11.0) | 131 ms (±0.95) | 538 ms (±15.7) | 135 ms (±3.02) | 0.41 × (0.38–0.42) **Infinite** | 1.03 × (1.01–1.07) **AG Grid** | 0.25 × (0.24–0.26) **Infinite** |
| Update to rows painted (worst update) (lower is better) | 358 ms (±5.56) | 135 ms (±2.57) | 584 ms (±13.1) | 161 ms (±4.75) | 0.45 × (0.44–0.48) **Infinite** | 1.19 × (1.17–1.27) **AG Grid** | 0.28 × (0.27–0.29) **Infinite** |
| Update to settled (median of updates) (lower is better) | 330 ms (±11.0) | 131 ms (±0.95) | 538 ms (±15.7) | 136 ms (±3.23) | 0.41 × (0.39–0.43) **Infinite** | 1.04 × (1.01–1.07) **AG Grid** | 0.25 × (0.24–0.26) **Infinite** |
| Main thread: layout (all updates) (lower is better) | 1.74 ms (±0.02) | 1.75 ms (±0.04) | 1.46 ms (±0.03) | 1.49 ms (±0.05) | 0.85 × (0.84–0.91) **Infinite** | 0.85 × (0.81–0.91) **Infinite** | 1.02 × (0.99–1.08) ≈ |
| Main thread: style recalc (all updates) (lower is better) | 0.84 ms (±0.04) | 0.79 ms (±0.03) | 0.47 ms (±0.01) | 0.13 ms (±0.00) | 0.16 × (0.14–0.17) **Infinite** | 0.17 × (0.16–0.18) **Infinite** | 0.28 × (0.27–0.30) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1681 ms (±16.3) | 673 ms (±9.35) | 2559 ms (±57.2) | 713 ms (±10.2) | 0.42 × (0.42–0.43) **Infinite** | 1.06 × (1.04–1.09) **AG Grid** | 0.28 × (0.27–0.29) **Infinite** |

## updates-low-grouped - 1,000,000 rows

Live updates, low frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | TanStack median (sd) | Infinite median (sd) | Infinite vs TanStack |
|---|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 820 ms (±45.0) | 487 ms (±15.1) | 0.59 × (0.53–0.62) **Infinite** |
| Update to rows painted (worst update) (lower is better) | 1101 ms (±65.0) | 519 ms (±34.5) | 0.47 × (0.45–0.54) **Infinite** |
| Update to settled (median of updates) (lower is better) | 820 ms (±45.0) | 487 ms (±15.1) | 0.59 × (0.53–0.62) **Infinite** |
| Main thread: layout (all updates) (lower is better) | 0.86 ms (±0.17) | 0.74 ms (±0.06) | 0.86 × (0.60–0.99) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (all updates) (lower is better) | 4357 ms (±158) | 2484 ms (±112) | 0.57 × (0.54–0.62) **Infinite** |

## updates-high - 1,000,000 rows

Live updates, high frequency. The grid shows the rows in the order of the data. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 519 ms (±71.7) | 64.7 ms (±6.26) | 340 ms (±79.3) | 326 ms (±64.7) | 580 ms (±410) | 0.63 × (0.39–0.71) **Infinite** | 5.04 × (3.15–6.13) **AG Grid** | 0.96 × (0.60–1.51) ≈ | 0.56 × (0.23–0.72) **Infinite** |
| Update delay, p95 (lower is better) | 436 ms (±25.2) | 36.1 ms (±2.31) | 244 ms (±33.1) | 202 ms (±10.8) | 936 ms (±37.4) | 0.46 × (0.42–0.51) **Infinite** | 5.61 × (5.12–6.14) **AG Grid** | 0.83 × (0.66–0.91) **Infinite** | 0.22 × (0.20–0.24) **Infinite** |
| Frames committed per second (higher is better) | 4.66 fps (±0.32) | 25.9 fps (±0.84) | 4.57 fps (±0.25) | 8.84 fps (±0.54) | 1.12 fps (±0.03) | 1.90 × (1.74–2.19) **Infinite** | 0.34 × (0.32–0.38) **AG Grid** | 1.94 × (1.82–2.18) **Infinite** | 7.87 × (7.53–8.71) **Infinite** |
| Gap between frames, p95 (lower is better) | 481 ms (±30.6) | 43.0 ms (±1.14) | 299 ms (±43.9) | 231 ms (±14.4) | 1439 ms (±64.5) | 0.48 × (0.44–0.54) **Infinite** | 5.37 × (5.15–6.02) **AG Grid** | 0.77 × (0.61–0.87) **Infinite** | 0.16 × (0.15–0.18) **Infinite** |
| Longest gap between frames (lower is better) | 570 ms (±79.3) | 86.0 ms (±3.57) | 359 ms (±26.0) | 271 ms (±21.1) | 1556 ms (±65.2) | 0.48 × (0.41–0.59) **Infinite** | 3.15 × (2.83–3.40) **AG Grid** | 0.75 × (0.64–0.84) **Infinite** | 0.17 × (0.16–0.19) **Infinite** |
| Long tasks: total blocking time (lower is better) | 3728 ms (±91.0) | 7.74 ms (±4.66) | 3295 ms (±40.8) | 3207 ms (±66.7) | 4260 ms (±383) | 0.86 × (0.83–0.88) **Infinite** | 414 × (193–533) **AG Grid** | 0.97 × (0.94–1.00) **Infinite** | 0.75 × (0.64–0.78) **Infinite** |
| Main thread: layout (lower is better) | 1.83 ms (±0.12) | 29.7 ms (±0.37) | 5.66 ms (±0.18) | 4.77 ms (±0.61) | 22.0 ms (±2.39) | 2.62 × (2.32–3.29) **MUI X** | 0.16 × (0.15–0.20) **Infinite** | 0.84 × (0.78–1.06) ≈ | 0.22 × (0.18–0.27) **Infinite** |
| Main thread: style recalc (lower is better) | 0.64 ms (±0.01) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 14.9 ms (±1.72) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 4499 ms (±71.7) | 4029 ms (±7.19) | 4321 ms (±80.7) | 4306 ms (±63.6) | 5035 ms (±406) | 0.96 × (0.93–0.97) **Infinite** | 1.07 × (1.04–1.08) **AG Grid** | 1.00 × (0.97–1.03) ≈ | 0.86 × (0.74–0.88) **Infinite** |

## updates-high-sorted - 1,000,000 rows

Live updates, high frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1890 ms (±738) | 3396 ms (±374) | 4435 ms (±661) | 342 ms (±59.8) | 2949 ms (±701) | 0.18 × (0.11–0.27) **Infinite** | 0.10 × (0.08–0.13) **Infinite** | 0.08 × (0.06–0.12) **Infinite** | 0.12 × (0.07–0.15) **Infinite** |
| Update delay, p95 (lower is better) | 1086 ms (±250) | 2395 ms (±126) | 2771 ms (±253) | 238 ms (±43.7) | 2338 ms (±286) | 0.22 × (0.16–0.31) **Infinite** | 0.10 × (0.09–0.13) **Infinite** | 0.09 × (0.08–0.12) **Infinite** | 0.10 × (0.08–0.13) **Infinite** |
| Frames committed per second (higher is better) | 1.33 fps (±0.28) | 0.41 fps (±0.02) | 0.36 fps (±0.03) | 7.03 fps (±1.00) | 0.29 fps (±0.03) | 5.29 × (3.62–7.19) **Infinite** | 17.3 × (13.4–19.4) **Infinite** | 19.7 × (14.0–21.6) **Infinite** | 24.4 × (19.1–30.2) **Infinite** |
| Gap between frames, p95 (lower is better) | 1208 ms (±259) | 4618 ms (±214) | 2938 ms (±247) | 279 ms (±41.1) | 4122 ms (±425) | 0.23 × (0.17–0.30) **Infinite** | 0.06 × (0.05–0.08) **Infinite** | 0.09 × (0.08–0.12) **Infinite** | 0.07 × (0.05–0.09) **Infinite** |
| Longest gap between frames (lower is better) | 1225 ms (±261) | 4855 ms (±223) | 2953 ms (±251) | 302 ms (±48.4) | 4197 ms (±433) | 0.25 × (0.18–0.35) **Infinite** | 0.06 × (0.06–0.08) **Infinite** | 0.10 × (0.09–0.14) **Infinite** | 0.07 × (0.06–0.09) **Infinite** |
| Long tasks: total blocking time (lower is better) | 5540 ms (±737) | 7156 ms (±373) | 8257 ms (±661) | 3405 ms (±112) | 6779 ms (±701) | 0.61 × (0.51–0.69) **Infinite** | 0.48 × (0.43–0.51) **Infinite** | 0.41 × (0.40–0.48) **Infinite** | 0.50 × (0.42–0.53) **Infinite** |
| Main thread: layout (lower is better) | 1.64 ms (±0.14) | 1.29 ms (±0.04) | 1.81 ms (±0.07) | 9.35 ms (±0.67) | 8.96 ms (±1.31) | 5.71 × (5.03–6.63) **MUI X** | 7.24 × (6.61–7.95) **AG Grid** | 5.15 × (4.73–5.71) **TanStack** | 1.04 × (0.79–1.15) ≈ |
| Main thread: style recalc (lower is better) | 1.30 ms (±0.10) | 1.76 ms (±0.06) | 1.12 ms (±0.09) | 0.00 ms (±0.00) | 5.67 ms (±0.69) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 5871 ms (±738) | 7370 ms (±374) | 8415 ms (±661) | 4324 ms (±59.7) | 6930 ms (±700) | 0.74 × (0.62–0.82) **Infinite** | 0.59 × (0.54–0.60) **Infinite** | 0.51 × (0.50–0.60) **Infinite** | 0.62 × (0.52–0.64) **Infinite** |

## updates-high-filtered - 1,000,000 rows

Live updates, high frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack |
|---|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 420 ms (±24.6) | 138 ms (±38.4) | 695 ms (±61.8) | 145 ms (±28.1) | 0.35 × (0.27–0.45) **Infinite** | 1.05 × (0.70–1.42) ≈ | 0.21 × (0.17–0.27) **Infinite** |
| Update delay, p95 (lower is better) | 318 ms (±4.96) | 92.1 ms (±3.21) | 525 ms (±31.8) | 103 ms (±1.26) | 0.33 × (0.32–0.33) **Infinite** | 1.12 × (1.05–1.14) **AG Grid** | 0.20 × (0.17–0.20) **Infinite** |
| Frames committed per second (higher is better) | 4.77 fps (±0.03) | 10.2 fps (±0.30) | 1.93 fps (±0.12) | 16.8 fps (±0.45) | 3.53 × (3.49–3.71) **Infinite** | 1.65 × (1.64–1.76) **Infinite** | 8.75 × (7.71–9.21) **Infinite** |
| Gap between frames, p95 (lower is better) | 374 ms (±5.07) | 104 ms (±3.23) | 598 ms (±46.8) | 120 ms (±4.31) | 0.32 × (0.31–0.34) **Infinite** | 1.15 × (1.08–1.23) **AG Grid** | 0.20 × (0.17–0.21) **Infinite** |
| Longest gap between frames (lower is better) | 426 ms (±32.6) | 197 ms (±6.84) | 620 ms (±83.1) | 163 ms (±0.56) | 0.38 × (0.33–0.40) **Infinite** | 0.83 × (0.78–0.86) **Infinite** | 0.26 × (0.20–0.27) **Infinite** |
| Long tasks: total blocking time (lower is better) | 3642 ms (±24.1) | 1943 ms (±79.8) | 4214 ms (±61.4) | 2191 ms (±13.2) | 0.60 × (0.60–0.61) **Infinite** | 1.13 × (1.04–1.15) **AG Grid** | 0.52 × (0.51–0.53) **Infinite** |
| Main thread: layout (lower is better) | 3.74 ms (±0.15) | 10.6 ms (±0.22) | 2.50 ms (±0.07) | 8.20 ms (±0.11) | 2.19 × (2.15–2.39) **MUI X** | 0.77 × (0.76–0.81) **Infinite** | 3.27 × (3.13–3.36) **TanStack** |
| Main thread: style recalc (lower is better) | 1.38 ms (±0.05) | 2.09 ms (±0.04) | 0.64 ms (±0.07) | 0.60 ms (±0.02) | 0.44 × (0.41–0.46) **Infinite** | 0.29 × (0.27–0.30) **Infinite** | 0.93 × (0.82–1.09) ≈ |
| Main thread: all tasks (lower is better) | 4400 ms (±24.6) | 4111 ms (±36.7) | 4678 ms (±63.7) | 4127 ms (±28.4) | 0.94 × (0.93–0.95) **Infinite** | 1.00 × (0.99–1.01) ≈ | 0.88 × (0.87–0.90) **Infinite** |

## updates-high-grouped - 1,000,000 rows

Live updates, high frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | TanStack median (sd) | Infinite median (sd) | Infinite vs TanStack |
|---|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 994 ms (±28.3) | 615 ms (±110) | 0.62 × (0.56–0.85) **Infinite** |
| Update delay, p95 (lower is better) | 722 ms (±8.41) | 366 ms (±4.50) | 0.51 × (0.50–0.52) **Infinite** |
| Frames committed per second (higher is better) | 1.41 fps (±0.01) | 4.63 fps (±0.12) | 3.29 × (3.22–3.41) **Infinite** |
| Gap between frames, p95 (lower is better) | 812 ms (±10.4) | 419 ms (±16.0) | 0.52 × (0.50–0.55) **Infinite** |
| Longest gap between frames (lower is better) | 814 ms (±12.3) | 462 ms (±14.4) | 0.57 × (0.55–0.60) **Infinite** |
| Long tasks: total blocking time (lower is better) | 4619 ms (±28.1) | 3966 ms (±110) | 0.86 × (0.85–0.91) **Infinite** |
| Main thread: layout (lower is better) | 1.05 ms (±0.02) | 1.53 ms (±0.03) | 1.45 × (1.40–1.50) **TanStack** |
| Main thread: style recalc (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (lower is better) | 4975 ms (±28.4) | 4596 ms (±109) | 0.92 × (0.91–0.97) **Infinite** |
