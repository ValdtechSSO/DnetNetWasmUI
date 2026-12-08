# MUI X Data Grid vs AG Grid vs TanStack Table vs Infinite Table vs NetWasm AOT — benchmark report

- Run: `main-b81c367` · 2026-12-08T22:56:23.892Z
- MUI X Data Grid 9.19.0 · AG Grid 36.3.0 · TanStack Table 9.3.1 · Infinite Table 11.1.0 · NetWasm AOT b81c367 AOT
- 1,000,000 rows (data checksum `1000000:19e5eebe`) × 20 columns, identical data for every grid
- Chrome 149.0.7827.55 · headless · CPU throttling 1× · viewport 1400×1000
- 5 measured runs per grid per scenario (+1 warmup, discarded), interleaved, fresh browser context per run
- Darwin 27.0.0 arm64 · Apple M5 Pro × 18
- Served from http://localhost:18564/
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
| Time to first rows painted (lower is better) | 264 ms (±19.8) | 563 ms (±4.75) | 220 ms (±6.19) | 165 ms (±11.1) | 63.4 ms (±1.80) | 0.63 × (0.54–0.68) **Infinite** | 0.29 × (0.28–0.32) **Infinite** | 0.75 × (0.70–0.84) **Infinite** | 2.60 × (2.34–2.83) **NetWasm AOT** |
| Time until settled (lower is better) | 264 ms (±19.8) | 666 ms (±4.79) | 220 ms (±6.19) | 168 ms (±13.2) | 63.4 ms (±1.80) | 0.64 × (0.55–0.71) **Infinite** | 0.25 × (0.24–0.28) **Infinite** | 0.76 × (0.72–0.88) **Infinite** | 2.65 × (2.41–2.95) **NetWasm AOT** |
| Main thread: scripting (lower is better) | 257 ms (±19.5) | 554 ms (±4.29) | 216 ms (±6.21) | 161 ms (±10.9) | 180 ms (±5.37) | 0.63 × (0.54–0.68) **Infinite** | 0.29 × (0.27–0.32) **Infinite** | 0.74 × (0.70–0.84) **Infinite** | 0.89 × (0.82–0.97) **Infinite** |
| Main thread: layout (lower is better) | 3.44 ms (±0.15) | 3.79 ms (±0.02) | 2.37 ms (±0.04) | 1.41 ms (±0.03) | 4.37 ms (±0.22) | 0.41 × (0.39–0.43) **Infinite** | 0.37 × (0.36–0.38) **Infinite** | 0.60 × (0.58–0.61) **Infinite** | 0.32 × (0.31–0.35) **Infinite** |
| Main thread: style recalc (lower is better) | 1.25 ms (±0.05) | 3.73 ms (±0.07) | 0.46 ms (±0.01) | 2.57 ms (±0.06) | 3.98 ms (±0.17) | 2.06 × (1.91–2.13) **MUI X** | 0.69 × (0.66–0.70) **Infinite** | 5.55 × (5.16–5.68) **TanStack** | 0.65 × (0.61–0.69) **Infinite** |
| Main thread: all tasks (lower is better) | 268 ms (±19.4) | 570 ms (±3.90) | 223 ms (±7.29) | 172 ms (±10.6) | 243 ms (±6.93) | 0.64 × (0.56–0.70) **Infinite** | 0.30 × (0.29–0.33) **Infinite** | 0.77 × (0.72–0.86) **Infinite** | 0.71 × (0.67–0.77) **Infinite** |
| JS heap retained by grid (lower is better) | 145 MB (±0.00) | 213 MB (±0.01) | 287 MB (±0.00) | 89.8 MB (±0.00) | 0.46 MB (±0.00) | 0.62 × (0.62–0.62) **Infinite** | 0.42 × (0.42–0.42) **Infinite** | 0.31 × (0.31–0.31) **Infinite** | 196 × (196–197) **NetWasm AOT** |
| DOM elements in grid (lower is better) | 530 (±0.00) | 637 (±0.00) | 352 (±0.00) | 609 (±0.00) | 1435 (±0.00) | 1.15 × (1.15–1.15) **MUI X** | 0.96 × (0.96–0.96) **Infinite** | 1.73 × (1.73–1.73) **TanStack** | 0.42 × (0.42–0.42) **Infinite** |

## sort-string - 1,000,000 rows

Click the "code" column header (string column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 2629 ms (±282) | 2221 ms (±225) | 3490 ms (±567) | 1020 ms (±160) | 267 ms (±16.1) | 0.39 × (0.32–0.50) **Infinite** | 0.46 × (0.36–0.56) **Infinite** | 0.29 × (0.22–0.40) **Infinite** | 3.82 × (3.28–4.62) **NetWasm AOT** |
| Ascending: click to settled (lower is better) | 2629 ms (±282) | 2221 ms (±225) | 3490 ms (±567) | 1022 ms (±159) | 267 ms (±16.1) | 0.39 × (0.33–0.50) **Infinite** | 0.46 × (0.37–0.56) **Infinite** | 0.29 × (0.22–0.40) **Infinite** | 3.83 × (3.31–4.64) **NetWasm AOT** |
| Descending: click to sorted rows painted (lower is better) | 2656 ms (±377) | 2558 ms (±189) | 3359 ms (±551) | 1035 ms (±161) | 56.8 ms (±4.58) | 0.39 × (0.33–0.50) **Infinite** | 0.40 × (0.36–0.53) **Infinite** | 0.31 × (0.25–0.42) **Infinite** | 18.2 × (15.8–23.8) **NetWasm AOT** |
| Descending: click to settled (lower is better) | 2656 ms (±377) | 2558 ms (±189) | 3359 ms (±551) | 1035 ms (±161) | 56.8 ms (±4.58) | 0.39 × (0.33–0.50) **Infinite** | 0.40 × (0.36–0.53) **Infinite** | 0.31 × (0.25–0.42) **Infinite** | 18.2 × (15.8–23.8) **NetWasm AOT** |
| Ascending: main thread scripting (lower is better) | 2623 ms (±282) | 2215 ms (±224) | 3486 ms (±566) | 1011 ms (±160) | 259 ms (±15.5) | 0.39 × (0.32–0.50) **Infinite** | 0.46 × (0.36–0.55) **Infinite** | 0.29 × (0.22–0.40) **Infinite** | 3.91 × (3.37–4.74) **NetWasm AOT** |
| Descending: main thread scripting (lower is better) | 2653 ms (±377) | 2554 ms (±188) | 3356 ms (±550) | 1027 ms (±161) | 48.5 ms (±3.59) | 0.39 × (0.32–0.50) **Infinite** | 0.40 × (0.36–0.52) **Infinite** | 0.31 × (0.25–0.42) **Infinite** | 21.2 × (18.6–27.5) **NetWasm AOT** |

## sort-number - 1,000,000 rows

Click the "salary" column header (number column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 1036 ms (±15.1) | 1940 ms (±92.2) | 2524 ms (±70.6) | 243 ms (±8.70) | 164 ms (±3.29) | 0.23 × (0.23–0.25) **Infinite** | 0.13 × (0.11–0.13) **Infinite** | 0.10 × (0.09–0.10) **Infinite** | 1.48 × (1.44–1.59) **NetWasm AOT** |
| Ascending: click to settled (lower is better) | 1036 ms (±15.1) | 1940 ms (±92.2) | 2524 ms (±70.6) | 247 ms (±7.74) | 164 ms (±3.29) | 0.24 × (0.24–0.26) **Infinite** | 0.13 × (0.12–0.14) **Infinite** | 0.10 × (0.09–0.10) **Infinite** | 1.50 × (1.47–1.61) **NetWasm AOT** |
| Descending: click to sorted rows painted (lower is better) | 1342 ms (±22.4) | 1914 ms (±83.9) | 2470 ms (±130) | 232 ms (±12.7) | 50.9 ms (±0.85) | 0.17 × (0.17–0.19) **Infinite** | 0.12 × (0.11–0.13) **Infinite** | 0.09 × (0.08–0.10) **Infinite** | 4.57 × (4.41–5.07) **NetWasm AOT** |
| Descending: click to settled (lower is better) | 1342 ms (±22.4) | 1914 ms (±83.9) | 2470 ms (±130) | 232 ms (±12.7) | 50.9 ms (±0.85) | 0.17 × (0.17–0.19) **Infinite** | 0.12 × (0.11–0.13) **Infinite** | 0.09 × (0.08–0.10) **Infinite** | 4.57 × (4.41–5.07) **NetWasm AOT** |
| Ascending: main thread scripting (lower is better) | 1031 ms (±15.0) | 1934 ms (±92.0) | 2521 ms (±70.6) | 235 ms (±8.48) | 157 ms (±3.09) | 0.23 × (0.22–0.24) **Infinite** | 0.12 × (0.11–0.13) **Infinite** | 0.09 × (0.09–0.10) **Infinite** | 1.50 × (1.46–1.61) **NetWasm AOT** |
| Descending: main thread scripting (lower is better) | 1339 ms (±22.4) | 1910 ms (±83.7) | 2468 ms (±130) | 225 ms (±12.7) | 43.5 ms (±0.59) | 0.17 × (0.16–0.19) **Infinite** | 0.12 × (0.11–0.13) **Infinite** | 0.09 × (0.08–0.10) **Infinite** | 5.16 × (5.02–5.76) **NetWasm AOT** |

## scroll-jump - 1,000,000 rows

Programmatic jumps to 10 far-away scroll positions (like dragging the scrollbar thumb). Measured from setting scrollTop to the end of the first frame committed with the first and last visible rows showing the right content, at the right position.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Jump to rows painted (median of jumps) (lower is better) | 7.09 ms (±0.25) | 11.9 ms (±0.55) | 4.56 ms (±0.07) | 13.0 ms (±0.29) | 7.24 ms (±0.15) | 1.83 × (1.70–1.91) **MUI X** | 1.09 × (1.01–1.14) **AG Grid** | 2.84 × (2.77–2.97) **TanStack** | 1.79 × (1.74–1.87) **NetWasm AOT** |
| Jump to rows painted (worst jump) (lower is better) | 12.9 ms (±0.28) | 21.0 ms (±1.03) | 8.42 ms (±0.23) | 16.9 ms (±0.57) | 8.43 ms (±0.29) | 1.32 × (1.24–1.37) **MUI X** | 0.81 × (0.76–0.88) **Infinite** | 2.01 × (1.89–2.12) **TanStack** | 2.01 × (1.88–2.10) **NetWasm AOT** |
| Jump to settled (median of jumps) (lower is better) | 7.09 ms (±0.25) | 11.9 ms (±0.55) | 4.56 ms (±0.07) | 13.0 ms (±0.29) | 7.24 ms (±0.15) | 1.83 × (1.70–1.91) **MUI X** | 1.09 × (1.01–1.14) **AG Grid** | 2.84 × (2.77–2.97) **TanStack** | 1.79 × (1.74–1.87) **NetWasm AOT** |
| Main thread scripting (all jumps) (lower is better) | 53.7 ms (±1.71) | 93.8 ms (±5.82) | 29.5 ms (±1.11) | 78.4 ms (±2.26) | 25.4 ms (±0.37) | 1.46 × (1.38–1.55) **MUI X** | 0.84 × (0.78–0.92) **Infinite** | 2.65 × (2.56–2.84) **TanStack** | 3.09 × (3.02–3.27) **NetWasm AOT** |

## scroll-vertical - 1,000,000 rows

Wheel-scroll down 24000px at 8000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 99.4 % (±0.24) | 59.2 % (±9.33) | 99.3 % (±0.39) | 99.9 % (±0.06) | 98.9 % (±0.38) | 1.00 × (1.00–1.01) **Infinite** | 1.69 × (1.29–1.70) **Infinite** | 1.01 × (1.00–1.01) **Infinite** | 1.01 × (1.01–1.01) **Infinite** |
| Frames presented without main-thread update (lower is better) | 0.55 % (±0.24) | 40.8 % (±9.42) | 0.55 % (±0.39) | 0.14 % (±0.00) | 1.12 % (±0.35) | 0.25 × (0.12–0.25) **Infinite** | 0.00 × (0.00–0.01) **Infinite** | 0.25 × (0.11–0.50) **Infinite** | 0.12 × (0.10–0.20) **Infinite** |
| Frames dropped (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.10) | 0.00 % (±0.06) | 0.00 % (±0.06) | 0.00 % (±0.06) | 0.00 (0.00 to +0.14) ≈ | 0.00 (-0.18 to +0.14) ≈ | 0.00 (-0.14 to +0.14) ≈ | 0.00 (-0.14 to +0.14) ≈ |
| Main thread frame rate (rAF) (higher is better) | 119 fps (±1.10) | 120 fps (±0.54) | 120 fps (±1.21) | 120 fps (±0.61) | 119 fps (±1.34) | 1.01 × (0.99–1.02) ≈ | 1.00 × (1.00–1.01) ≈ | 1.00 × (0.98–1.01) ≈ | 1.01 × (0.99–1.02) ≈ |
| p95 rAF frame interval (lower is better) | 8.70 ms (±0.18) | 8.70 ms (±0.15) | 8.90 ms (±0.15) | 8.84 ms (±0.27) | 8.70 ms (±0.24) | 1.02 × (0.96–1.06) ≈ | 1.02 × (0.98–1.06) ≈ | 0.99 × (0.96–1.03) ≈ | 1.02 × (0.95–1.06) ≈ |
| Worst rAF frame interval (lower is better) | 24.9 ms (±3.78) | 16.7 ms (±3.33) | 16.7 ms (±4.67) | 9.70 ms (±3.23) | 16.8 ms (±0.16) | 0.39 × (0.37–0.67) **Infinite** | 0.58 × (0.56–1.03) ≈ | 0.58 × (0.38–1.04) ≈ | 0.58 × (0.55–0.99) **Infinite** |
| rAF intervals > 25ms (lower is better) | 0.00 % (±0.15) | 0.00 % (±0.00) | 0.00 % (±0.12) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-0.27 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (-0.27 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 345 ms (±8.29) | 527 ms (±16.7) | 350 ms (±10.4) | 393 ms (±2.99) | 258 ms (±2.83) | 1.14 × (1.10–1.18) **MUI X** | 0.75 × (0.71–0.78) **Infinite** | 1.12 × (1.08–1.16) **TanStack** | 1.52 × (1.50–1.54) **NetWasm AOT** |
| Main thread: layout (lower is better) | 33.4 ms (±1.14) | 59.8 ms (±1.40) | 64.8 ms (±1.53) | 39.8 ms (±0.27) | 133 ms (±2.43) | 1.19 × (1.13–1.23) **MUI X** | 0.67 × (0.65–0.70) **Infinite** | 0.61 × (0.60–0.64) **Infinite** | 0.30 × (0.29–0.31) **Infinite** |
| Main thread: style recalc (lower is better) | 20.0 ms (±0.51) | 176 ms (±5.90) | 58.5 ms (±1.93) | 104 ms (±0.64) | 31.1 ms (±1.18) | 5.21 × (4.96–5.30) **MUI X** | 0.59 × (0.55–0.60) **Infinite** | 1.78 × (1.75–1.91) **TanStack** | 3.34 × (3.14–3.47) **NetWasm AOT** |
| Main thread: all tasks (lower is better) | 899 ms (±12.6) | 1182 ms (±26.1) | 867 ms (±17.1) | 885 ms (±7.65) | 1300 ms (±14.1) | 0.98 × (0.97–1.00) ≈ | 0.75 × (0.73–0.78) **Infinite** | 1.02 × (0.98–1.04) ≈ | 0.68 × (0.67–0.69) **Infinite** |

## scroll-horizontal - 1,000,000 rows

Wheel-scroll right/left over all columns, 4 sweeps at 4000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 97.7 % (±0.20) | 97.4 % (±0.42) | 77.7 % (±0.54) | 98.7 % (±0.25) | 59.7 % (±6.19) | 1.01 × (1.01–1.01) **Infinite** | 1.01 × (1.01–1.02) **Infinite** | 1.27 × (1.26–1.28) **Infinite** | 1.65 × (1.43–1.87) **Infinite** |
| Frames presented without main-thread update (lower is better) | 2.02 % (±0.23) | 2.59 % (±0.42) | 22.3 % (±0.54) | 1.11 % (±0.29) | 39.5 % (±6.30) | 0.55 × (0.39–0.78) **Infinite** | 0.43 × (0.32–0.60) **Infinite** | 0.05 × (0.04–0.07) **Infinite** | 0.03 × (0.02–0.04) **Infinite** |
| Frames dropped (lower is better) | 0.00 % (±0.20) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.20) | 0.93 % (±0.35) | 0.00 (-0.45 to +0.44) ≈ | 0.00 (0.00 to +0.44) ≈ | 0.00 (0.00 to +0.44) ≈ | 0.00 × (0.00–0.48) **Infinite** |
| Main thread frame rate (rAF) (higher is better) | 117 fps (±0.66) | 117 fps (±1.09) | 115 fps (±0.65) | 120 fps (±0.41) | 120 fps (±0.90) | 1.03 × (1.02–1.03) **Infinite** | 1.03 × (1.01–1.04) **Infinite** | 1.05 × (1.04–1.06) **Infinite** | 1.00 × (0.98–1.00) ≈ |
| p95 rAF frame interval (lower is better) | 9.10 ms (±0.21) | 9.20 ms (±0.04) | 13.8 ms (±3.28) | 9.00 ms (±0.09) | 8.70 ms (±0.22) | 0.99 × (0.95–1.02) ≈ | 0.98 × (0.96–0.99) **Infinite** | 0.65 × (0.56–0.97) **Infinite** | 1.03 × (1.00–1.07) ≈ |
| Worst rAF frame interval (lower is better) | 25.4 ms (±3.49) | 17.2 ms (±0.29) | 17.4 ms (±0.05) | 10.5 ms (±3.84) | 9.30 ms (±0.05) | 0.41 × (0.36–0.67) **Infinite** | 0.61 × (0.53–0.98) **Infinite** | 0.60 × (0.53–0.96) **Infinite** | 1.13 × (0.99–1.80) ≈ |
| rAF intervals > 25ms (lower is better) | 0.42 % (±0.36) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | -0.42 (-0.87 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 296 ms (±8.56) | 205 ms (±8.03) | 180 ms (±5.34) | 131 ms (±3.07) | 129 ms (±4.74) | 0.44 × (0.43–0.47) **Infinite** | 0.64 × (0.60–0.67) **Infinite** | 0.73 × (0.70–0.77) **Infinite** | 1.02 × (0.99–1.10) ≈ |
| Main thread: layout (lower is better) | 31.3 ms (±1.40) | 36.9 ms (±1.48) | 41.5 ms (±1.19) | 7.51 ms (±0.28) | 54.8 ms (±2.47) | 0.24 × (0.22–0.26) **Infinite** | 0.20 × (0.19–0.22) **Infinite** | 0.18 × (0.17–0.19) **Infinite** | 0.14 × (0.13–0.15) **Infinite** |
| Main thread: style recalc (lower is better) | 11.0 ms (±0.45) | 23.5 ms (±1.21) | 14.0 ms (±0.34) | 38.8 ms (±0.98) | 30.9 ms (±0.72) | 3.54 × (3.34–3.84) **MUI X** | 1.65 × (1.49–1.73) **AG Grid** | 2.77 × (2.62–2.86) **TanStack** | 1.26 × (1.19–1.27) **NetWasm AOT** |
| Main thread: all tasks (lower is better) | 499 ms (±19.0) | 427 ms (±17.0) | 410 ms (±6.68) | 429 ms (±8.64) | 560 ms (±13.8) | 0.86 × (0.83–0.94) **Infinite** | 1.00 × (0.93–1.04) ≈ | 1.05 × (1.01–1.08) **TanStack** | 0.77 × (0.74–0.81) **Infinite** |

## correctness-vertical - 1,000,000 rows

Same kind of vertical wheel gesture, faster (20000px/s). After every painted frame, samples points across the body and checks the cell there is the one that should be there for the current scroll position: "blank" = no cell, "wrong" = a cell for another row/column (stale content, or position lagging behind the scroll). This is the main thread's view of the frame; it reads layout, so it is never combined with the timing passes.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Blank samples (lower is better) | 0.00 % (±0.00) | 2.30 % (±0.47) | 2.93 % (±0.54) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ |
| Wrong/stale samples (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 23.5 % (±0.52) | 0.00 % (±0.00) | +23.5 (+22.9 to +24.3) **MUI X** | +23.5 (+22.9 to +24.3) **AG Grid** | +23.5 (+22.9 to +24.3) **TanStack** | +23.5 (+22.9 to +24.3) **NetWasm AOT** |
| Frames with any blank/wrong sample (lower is better) | 0.00 % (±0.00) | 11.5 % (±2.36) | 14.7 % (±2.70) | 92.6 % (±0.95) | 0.00 % (±0.00) | +92.6 (+91.5 to +94.0) **MUI X** | 8.06 × (6.52–11.2) **AG Grid** | 6.31 × (5.63–9.38) **TanStack** | +92.6 (+91.5 to +94.0) **NetWasm AOT** |
| Worst frame: correct samples (higher is better) | 100 % (±0.00) | 80.0 % (±0.00) | 80.0 % (±0.00) | 56.8 % (±22.8) | 100 % (±0.00) | 0.57 × (0.04–0.57) **MUI X** | 0.71 × (0.05–0.71) **AG Grid** | 0.71 × (0.05–0.71) **TanStack** | 0.57 × (0.04–0.57) **NetWasm AOT** |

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
| Captured frames with blank rows (lower is better) | 0.00 % (±0.79) | 0.00 % (±0.48) | 0.88 % (±0.74) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-1.77 to 0.00) ≈ | 0.00 (-0.87 to 0.00) ≈ | -0.88 (-1.77 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Blank body area (avg over frames) (lower is better) | 0.00 % (±0.26) | 0.00 % (±0.03) | 0.05 % (±0.11) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-0.57 to 0.00) ≈ | 0.00 (-0.05 to 0.00) ≈ | -0.05 (-0.24 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Worst frame: blank rows (lower is better) | 0.00 rows (±3.58) | 0.00 rows (±0.55) | 1.00 rows (±2.05) | 0.00 rows (±0.00) | 0.00 rows (±0.00) | 0.00 (-8.00 to 0.00) ≈ | 0.00 (-1.00 to 0.00) ≈ | -1.00 (-4.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Captured frames (higher is better) | 115 (±0.89) | 115 (±1.22) | 113 (±0.89) | 114 (±1.41) | 115 (±1.64) | 0.99 × (0.97–1.01) ≈ | 0.99 × (0.97–1.01) ≈ | 1.01 × (0.99–1.03) ≈ | 0.99 × (0.97–1.02) ≈ |

## updates-low - 1,000,000 rows

Live updates, low frequency. The grid shows the rows in the order of the data. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 218 ms (±8.42) | 63.3 ms (±1.00) | 183 ms (±3.52) | 147 ms (±1.36) | 16.7 ms (±0.54) | 0.67 × (0.64–0.70) **Infinite** | 2.32 × (2.25–2.34) **AG Grid** | 0.80 × (0.78–0.83) **Infinite** | 8.79 × (8.38–9.12) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 245 ms (±1.76) | 65.9 ms (±0.81) | 238 ms (±6.41) | 165 ms (±1.70) | 19.5 ms (±1.72) | 0.67 × (0.67–0.68) **Infinite** | 2.50 × (2.46–2.55) **AG Grid** | 0.69 × (0.67–0.72) **Infinite** | 8.47 × (7.43–9.36) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 218 ms (±8.42) | 63.3 ms (±1.00) | 183 ms (±3.52) | 147 ms (±1.36) | 16.7 ms (±0.54) | 0.67 × (0.64–0.70) **Infinite** | 2.32 × (2.25–2.34) **AG Grid** | 0.80 × (0.78–0.83) **Infinite** | 8.79 × (8.38–9.12) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.16 ms (±0.02) | 1.29 ms (±0.05) | 1.32 ms (±0.01) | 1.01 ms (±0.01) | 4.32 ms (±0.21) | 0.87 × (0.83–0.88) **Infinite** | 0.79 × (0.73–0.80) **Infinite** | 0.76 × (0.75–0.77) **Infinite** | 0.23 × (0.22–0.24) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.55 ms (±0.05) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.75 ms (±0.04) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1121 ms (±17.0) | 355 ms (±3.09) | 972 ms (±8.39) | 749 ms (±4.60) | 87.7 ms (±2.98) | 0.67 × (0.65–0.68) **Infinite** | 2.11 × (2.08–2.13) **AG Grid** | 0.77 × (0.76–0.78) **Infinite** | 8.54 × (8.06–8.77) **NetWasm AOT** |

## updates-low-sorted - 1,000,000 rows

Live updates, low frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 867 ms (±24.2) | 2066 ms (±22.5) | 2197 ms (±42.0) | 232 ms (±2.94) | 23.8 ms (±0.71) | 0.27 × (0.25–0.27) **Infinite** | 0.11 × (0.11–0.11) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 9.76 × (9.65–10.5) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 907 ms (±18.0) | 2086 ms (±80.9) | 2326 ms (±70.9) | 251 ms (±6.80) | 25.1 ms (±1.20) | 0.28 × (0.27–0.29) **Infinite** | 0.12 × (0.11–0.13) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 10.0 × (9.23–10.6) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 867 ms (±24.2) | 2066 ms (±22.5) | 2197 ms (±42.0) | 232 ms (±2.94) | 23.8 ms (±0.71) | 0.27 × (0.25–0.27) **Infinite** | 0.11 × (0.11–0.11) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 9.76 × (9.65–10.5) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.94 ms (±0.06) | 1.90 ms (±0.04) | 2.36 ms (±0.02) | 2.95 ms (±0.02) | 6.27 ms (±0.33) | 1.52 × (1.46–1.56) **MUI X** | 1.55 × (1.52–1.59) **AG Grid** | 1.25 × (1.23–1.26) **TanStack** | 0.47 × (0.44–0.50) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 1.83 ms (±0.07) | 3.01 ms (±0.10) | 1.66 ms (±0.04) | 0.00 ms (±0.00) | 2.62 ms (±0.11) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 4385 ms (±79.4) | 10205 ms (±259) | 11000 ms (±149) | 1198 ms (±12.4) | 120 ms (±6.31) | 0.27 × (0.26–0.28) **Infinite** | 0.12 × (0.11–0.12) **Infinite** | 0.11 × (0.11–0.11) **Infinite** | 9.98 × (9.54–11.0) **NetWasm AOT** |

## updates-low-filtered - 1,000,000 rows

Live updates, low frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 318 ms (±1.93) | 129 ms (±1.73) | 520 ms (±11.6) | 131 ms (±1.39) | 17.7 ms (±1.23) | 0.41 × (0.41–0.42) **Infinite** | 1.02 × (1.00–1.04) **AG Grid** | 0.25 × (0.25–0.26) **Infinite** | 7.41 × (7.19–8.63) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 349 ms (±3.34) | 134 ms (±1.43) | 555 ms (±16.8) | 162 ms (±1.24) | 21.4 ms (±0.89) | 0.46 × (0.46–0.47) **Infinite** | 1.21 × (1.19–1.23) **AG Grid** | 0.29 × (0.29–0.31) **Infinite** | 7.57 × (7.43–8.28) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 318 ms (±1.93) | 129 ms (±1.73) | 520 ms (±11.6) | 131 ms (±1.14) | 17.7 ms (±1.23) | 0.41 × (0.41–0.42) **Infinite** | 1.02 × (1.00–1.04) **AG Grid** | 0.25 × (0.25–0.26) **Infinite** | 7.41 × (7.19–8.63) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.58 ms (±0.02) | 1.68 ms (±0.03) | 1.42 ms (±0.02) | 1.47 ms (±0.03) | 4.16 ms (±0.41) | 0.93 × (0.90–0.95) **Infinite** | 0.87 × (0.84–0.89) **Infinite** | 1.04 × (1.00–1.07) **TanStack** | 0.35 × (0.30–0.38) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.84 ms (±0.06) | 0.71 ms (±0.03) | 0.45 ms (±0.00) | 0.12 ms (±0.01) | 0.80 ms (±0.09) | 0.15 × (0.14–0.17) **Infinite** | 0.17 × (0.16–0.19) **Infinite** | 0.27 × (0.26–0.29) **Infinite** | 0.15 × (0.13–0.17) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1633 ms (±5.62) | 660 ms (±7.47) | 2453 ms (±51.9) | 698 ms (±7.24) | 94.1 ms (±7.28) | 0.43 × (0.42–0.43) **Infinite** | 1.06 × (1.03–1.07) **AG Grid** | 0.28 × (0.28–0.30) **Infinite** | 7.42 × (7.02–8.48) **NetWasm AOT** |

## updates-low-grouped - 1,000,000 rows

Live updates, low frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | TanStack median (sd) | Infinite median (sd) | Infinite vs TanStack |
|---|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 650 ms (±2.96) | 361 ms (±3.62) | 0.56 × (0.55–0.57) **Infinite** |
| Update to rows painted (worst update) (lower is better) | 763 ms (±49.2) | 394 ms (±9.62) | 0.52 × (0.45–0.54) **Infinite** |
| Update to settled (median of updates) (lower is better) | 650 ms (±2.96) | 361 ms (±3.62) | 0.56 × (0.55–0.57) **Infinite** |
| Main thread: layout (all updates) (lower is better) | 0.76 ms (±0.01) | 0.65 ms (±0.03) | 0.85 × (0.83–0.93) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (all updates) (lower is better) | 3462 ms (±47.0) | 1928 ms (±14.7) | 0.56 × (0.54–0.56) **Infinite** |

## updates-high - 1,000,000 rows

Live updates, high frequency. The grid shows the rows in the order of the data. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 329 ms (±19.6) | 57.1 ms (±10.1) | 342 ms (±42.0) | 166 ms (±25.7) | 10.4 ms (±1.22) | 0.50 × (0.42–0.61) **Infinite** | 2.91 × (2.18–3.94) **AG Grid** | 0.49 × (0.38–0.61) **Infinite** | 16.0 × (12.8–19.3) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 224 ms (±3.65) | 31.4 ms (±0.58) | 193 ms (±7.69) | 110 ms (±3.11) | 7.90 ms (±0.41) | 0.49 × (0.48–0.51) **Infinite** | 3.49 × (3.38–3.66) **AG Grid** | 0.57 × (0.53–0.60) **Infinite** | 13.9 × (13.0–15.1) **NetWasm AOT** |
| Frames committed per second (higher is better) | 7.91 fps (±0.10) | 29.9 fps (±0.54) | 5.58 fps (±0.15) | 15.8 fps (±0.36) | 120 fps (±0.09) | 2.00 × (1.95–2.09) **Infinite** | 0.53 × (0.52–0.56) **AG Grid** | 2.84 × (2.70–2.96) **Infinite** | 0.13 × (0.13–0.14) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 257 ms (±9.21) | 35.3 ms (±0.80) | 246 ms (±1.62) | 137 ms (±2.12) | 14.2 ms (±0.35) | 0.53 × (0.50–0.55) **Infinite** | 3.87 × (3.75–3.99) **AG Grid** | 0.56 × (0.55–0.57) **Infinite** | 9.66 × (9.40–10.0) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 284 ms (±4.22) | 96.8 ms (±3.16) | 257 ms (±3.05) | 162 ms (±1.69) | 15.8 ms (±0.31) | 0.57 × (0.55–0.57) **Infinite** | 1.67 × (1.62–1.78) **AG Grid** | 0.63 × (0.61–0.64) **Infinite** | 10.2 × (10.0–10.6) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 3024 ms (±27.1) | 10.8 ms (±4.08) | 3098 ms (±42.0) | 2315 ms (±20.4) | 0.00 ms (±0.00) | 0.77 × (0.76–0.78) **Infinite** | 214 × (178–871) **AG Grid** | 0.75 × (0.74–0.77) **Infinite** | +2315 (+2308 to +2356) **NetWasm AOT** |
| Main thread: layout (lower is better) | 2.51 ms (±0.05) | 26.4 ms (±0.32) | 5.77 ms (±0.05) | 6.06 ms (±0.06) | 95.2 ms (±1.77) | 2.42 × (2.34–2.47) **MUI X** | 0.23 × (0.22–0.23) **Infinite** | 1.05 × (1.04–1.07) **TanStack** | 0.06 × (0.06–0.07) **Infinite** |
| Main thread: style recalc (lower is better) | 0.86 ms (±0.02) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 10.3 ms (±0.54) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 4310 ms (±19.6) | 4028 ms (±9.18) | 4323 ms (±40.7) | 4148 ms (±25.6) | 1004 ms (±11.6) | 0.96 × (0.96–0.97) **Infinite** | 1.03 × (1.02–1.04) **AG Grid** | 0.96 × (0.95–0.97) **Infinite** | 4.13 × (4.04–4.17) **NetWasm AOT** |

## updates-high-sorted - 1,000,000 rows

Live updates, high frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1183 ms (±46.8) | 2305 ms (±100) | 2597 ms (±113) | 277 ms (±80.0) | 11.4 ms (±1.24) | 0.23 × (0.19–0.37) **Infinite** | 0.12 × (0.10–0.19) **Infinite** | 0.11 × (0.09–0.17) **Infinite** | 24.3 × (20.2–38.5) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 848 ms (±10.0) | 1936 ms (±46.2) | 2162 ms (±73.9) | 200 ms (±3.90) | 7.20 ms (±0.54) | 0.24 × (0.23–0.24) **Infinite** | 0.10 × (0.10–0.11) **Infinite** | 0.09 × (0.09–0.10) **Infinite** | 27.8 × (25.0–29.9) **NetWasm AOT** |
| Frames committed per second (higher is better) | 1.74 fps (±0.10) | 0.48 fps (±0.01) | 0.46 fps (±0.01) | 8.83 fps (±0.45) | 119 fps (±0.28) | 5.06 × (4.51–5.32) **Infinite** | 18.5 × (17.0–19.7) **Infinite** | 19.4 × (17.8–20.6) **Infinite** | 0.07 × (0.07–0.08) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 953 ms (±11.7) | 3831 ms (±64.2) | 2343 ms (±77.4) | 232 ms (±6.02) | 16.2 ms (±0.24) | 0.24 × (0.24–0.25) **Infinite** | 0.06 × (0.06–0.06) **Infinite** | 0.10 × (0.09–0.10) **Infinite** | 14.3 × (13.9–14.9) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 963 ms (±11.2) | 4015 ms (±75.0) | 2362 ms (±80.8) | 248 ms (±10.3) | 21.2 ms (±1.48) | 0.26 × (0.25–0.28) **Infinite** | 0.06 × (0.06–0.07) **Infinite** | 0.10 × (0.10–0.11) **Infinite** | 11.7 × (10.5–12.8) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 4825 ms (±46.1) | 6067 ms (±98.7) | 6420 ms (±113) | 3197 ms (±59.1) | 0.00 ms (±0.00) | 0.66 × (0.65–0.69) **Infinite** | 0.53 × (0.51–0.54) **Infinite** | 0.50 × (0.48–0.51) **Infinite** | +3197 (+3152 to +3306) **NetWasm AOT** |
| Main thread: layout (lower is better) | 1.53 ms (±0.05) | 1.24 ms (±0.06) | 1.70 ms (±0.03) | 10.1 ms (±0.22) | 124 ms (±1.02) | 6.58 × (6.25–6.89) **MUI X** | 8.11 × (7.36–8.49) **AG Grid** | 5.92 × (5.89–6.20) **TanStack** | 0.08 × (0.08–0.08) **Infinite** |
| Main thread: style recalc (lower is better) | 1.31 ms (±0.03) | 1.70 ms (±0.10) | 1.06 ms (±0.03) | 0.00 ms (±0.00) | 37.8 ms (±0.40) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 5164 ms (±46.9) | 6279 ms (±101) | 6579 ms (±113) | 4258 ms (±80.4) | 1379 ms (±8.98) | 0.82 × (0.81–0.86) **Infinite** | 0.68 × (0.66–0.70) **Infinite** | 0.65 × (0.63–0.67) **Infinite** | 3.09 × (3.05–3.21) **NetWasm AOT** |

## updates-high-filtered - 1,000,000 rows

Live updates, high frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 571 ms (±107) | 139 ms (±28.3) | 967 ms (±206) | 144 ms (±26.5) | 10.4 ms (±2.50) | 0.25 × (0.24–0.42) **Infinite** | 1.04 × (0.76–1.46) ≈ | 0.15 × (0.14–0.28) **Infinite** | 13.9 × (11.1–22.6) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 307 ms (±2.78) | 91.1 ms (±2.12) | 505 ms (±14.1) | 96.6 ms (±1.76) | 7.70 ms (±0.29) | 0.31 × (0.31–0.32) **Infinite** | 1.06 × (1.04–1.11) **AG Grid** | 0.19 × (0.19–0.20) **Infinite** | 12.5 × (12.1–13.3) **NetWasm AOT** |
| Frames committed per second (higher is better) | 4.86 fps (±0.12) | 10.5 fps (±0.14) | 2.21 fps (±0.13) | 16.7 fps (±0.81) | 120 fps (±0.17) | 3.44 × (3.29–3.79) **Infinite** | 1.60 × (1.57–1.76) **Infinite** | 7.58 × (7.31–8.35) **Infinite** | 0.14 × (0.14–0.15) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 356 ms (±4.66) | 102 ms (±1.79) | 592 ms (±11.7) | 116 ms (±3.21) | 14.3 ms (±0.38) | 0.33 × (0.31–0.34) **Infinite** | 1.13 × (1.09–1.18) **AG Grid** | 0.20 × (0.19–0.20) **Infinite** | 8.13 × (7.83–8.46) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 410 ms (±8.95) | 199 ms (±2.41) | 598 ms (±9.06) | 161 ms (±2.52) | 16.4 ms (±1.65) | 0.39 × (0.38–0.41) **Infinite** | 0.81 × (0.78–0.82) **Infinite** | 0.27 × (0.26–0.27) **Infinite** | 9.81 × (8.01–9.99) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 3711 ms (±69.8) | 1890 ms (±23.6) | 4435 ms (±180) | 2048 ms (±26.2) | 0.00 ms (±0.00) | 0.55 × (0.55–0.57) **Infinite** | 1.08 × (1.05–1.11) **AG Grid** | 0.46 × (0.46–0.51) **Infinite** | +2048 (+2042 to +2105) **NetWasm AOT** |
| Main thread: layout (lower is better) | 3.86 ms (±0.14) | 10.6 ms (±0.24) | 2.62 ms (±0.16) | 8.34 ms (±0.51) | 97.1 ms (±1.65) | 2.16 × (2.10–2.45) **MUI X** | 0.79 × (0.76–0.90) **Infinite** | 3.18 × (3.06–3.63) **TanStack** | 0.09 × (0.08–0.10) **Infinite** |
| Main thread: style recalc (lower is better) | 1.37 ms (±0.03) | 2.02 ms (±0.06) | 0.59 ms (±0.05) | 0.60 ms (±0.04) | 11.0 ms (±0.51) | 0.44 × (0.41–0.48) **Infinite** | 0.30 × (0.27–0.33) **Infinite** | 1.01 × (0.89–1.11) ≈ | 0.05 × (0.05–0.06) **Infinite** |
| Main thread: all tasks (lower is better) | 4552 ms (±106) | 4112 ms (±25.4) | 4948 ms (±206) | 4126 ms (±41.8) | 1056 ms (±12.9) | 0.91 × (0.90–0.95) **Infinite** | 1.00 × (0.99–1.02) ≈ | 0.83 × (0.83–0.92) **Infinite** | 3.91 × (3.88–4.03) **NetWasm AOT** |

## updates-high-grouped - 1,000,000 rows

Live updates, high frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | TanStack median (sd) | Infinite median (sd) | Infinite vs TanStack |
|---|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 822 ms (±14.1) | 370 ms (±125) | 0.45 × (0.44–0.78) **Infinite** |
| Update delay, p95 (lower is better) | 687 ms (±2.44) | 349 ms (±9.81) | 0.51 × (0.49–0.53) **Infinite** |
| Frames committed per second (higher is better) | 1.46 fps (±0.00) | 5.06 fps (±0.21) | 3.47 × (3.33–3.71) **Infinite** |
| Gap between frames, p95 (lower is better) | 786 ms (±1.12) | 412 ms (±12.6) | 0.52 × (0.49–0.54) **Infinite** |
| Longest gap between frames (lower is better) | 798 ms (±2.65) | 444 ms (±27.7) | 0.56 × (0.49–0.58) **Infinite** |
| Long tasks: total blocking time (lower is better) | 4446 ms (±14.0) | 3720 ms (±108) | 0.84 × (0.84–0.89) **Infinite** |
| Main thread: layout (lower is better) | 1.01 ms (±0.05) | 1.47 ms (±0.05) | 1.46 × (1.31–1.55) **TanStack** |
| Main thread: style recalc (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (lower is better) | 4803 ms (±14.1) | 4354 ms (±125) | 0.91 × (0.90–0.96) **Infinite** |
