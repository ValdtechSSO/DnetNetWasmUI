# MUI X Data Grid vs AG Grid vs TanStack Table vs Infinite Table vs NetWasm AOT — benchmark report

- Run: `full-1666607-20261210` · 2026-12-10T00:48:46.916Z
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

## mount - 1,000,000 rows

Mount the grid with all the rows (data already in memory). "Visible" = from setState to the end of the first frame committed with the whole viewport (first/last visible row and column) showing the right content. "Settled" = until the first frame committed after the grid's last DOM mutation. Memory = what the grid retains after GC: the JS heap and the ArrayBuffers it adds (after mount - before mount), plus all of the page's WebAssembly memory - nothing but a grid would use WebAssembly on these pages, so it is all the grid's, rows it copied before the mount included.

> The upstream formula reports 275.71 MiB for NetWasm, including 350.69 MiB of linear WASM and a -75.44 MiB adjustment to backing storage. On this Chromium build the raw V8 backing-store counter stayed stable when a test WASM memory grew by 8 MiB. Five separate post-GC controls gave a median of 351.16 MiB using final WASM capacity plus the changes in JS heap and raw backing storage. Process RSS is a separate metric. [Control readings](full-1666607-20261210/memory-diagnostics.json).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Time to first rows painted (lower is better) | 280 ms (±18.9) | 570 ms (±6.58) | 212 ms (±23.5) | 172 ms (±4.73) | 64.7 ms (±2.67) | 0.62 × (0.54–0.65) **Infinite** | 0.30 × (0.29–0.31) **Infinite** | 0.81 × (0.65–0.84) **Infinite** | 2.66 × (2.49–2.81) **NetWasm AOT** |
| Time until settled (lower is better) | 280 ms (±18.9) | 672 ms (±6.82) | 212 ms (±23.5) | 179 ms (±4.53) | 64.7 ms (±2.67) | 0.64 × (0.56–0.67) **Infinite** | 0.27 × (0.25–0.27) **Infinite** | 0.84 × (0.68–0.87) **Infinite** | 2.77 × (2.58–2.87) **NetWasm AOT** |
| Main thread: scripting (lower is better) | 273 ms (±18.7) | 560 ms (±6.29) | 208 ms (±22.0) | 168 ms (±4.69) | 174 ms (±8.46) | 0.62 × (0.54–0.65) **Infinite** | 0.30 × (0.29–0.31) **Infinite** | 0.81 × (0.66–0.84) **Infinite** | 0.97 × (0.92–1.05) ≈ |
| Main thread: layout (lower is better) | 3.48 ms (±0.19) | 3.93 ms (±0.21) | 2.36 ms (±1.34) | 1.40 ms (±0.05) | 4.32 ms (±0.62) | 0.40 × (0.37–0.43) **Infinite** | 0.36 × (0.33–0.38) **Infinite** | 0.59 × (0.26–0.63) **Infinite** | 0.32 × (0.24–0.35) **Infinite** |
| Main thread: style recalc (lower is better) | 1.30 ms (±0.05) | 3.97 ms (±0.22) | 0.47 ms (±0.03) | 2.44 ms (±0.08) | 4.03 ms (±0.17) | 1.88 × (1.78–2.02) **MUI X** | 0.61 × (0.56–0.67) **Infinite** | 5.24 × (4.54–5.61) **TanStack** | 0.61 × (0.56–0.65) **Infinite** |
| Main thread: all tasks (lower is better) | 283 ms (±18.8) | 580 ms (±7.00) | 215 ms (±28.0) | 179 ms (±4.69) | 239 ms (±10.2) | 0.63 × (0.56–0.67) **Infinite** | 0.31 × (0.30–0.32) **Infinite** | 0.83 × (0.65–0.86) **Infinite** | 0.75 × (0.73–0.82) **Infinite** |
| Memory retained by grid: total (lower is better) | 145 MB (±0.00) | 214 MB (±0.02) | 302 MB (±0.00) | 89.8 MB (±0.00) | 276 MB (±0.00) | 0.62 × (0.62–0.62) **Infinite** | 0.42 × (0.42–0.42) **Infinite** | 0.30 × (0.30–0.30) **Infinite** | 0.33 × (0.33–0.33) **Infinite** |
| JS heap retained by grid (lower is better) | 145 MB (±0.00) | 213 MB (±0.02) | 287 MB (±0.00) | 89.8 MB (±0.00) | 0.46 MB (±0.00) | 0.62 × (0.62–0.62) **Infinite** | 0.42 × (0.42–0.42) **Infinite** | 0.31 × (0.31–0.31) **Infinite** | 195 × (195–196) **NetWasm AOT** |
| ArrayBuffers retained by grid (lower is better) | 0.03 MB (±0.00) | 0.13 MB (±0.00) | 15.3 MB (±0.00) | 0.00 MB (±0.00) | -75.4 MB (±0.00) | 0.12 × (0.12–0.13) **Infinite** | 0.03 × (0.03–0.03) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | +75.4 (+75.4 to +75.4) **NetWasm AOT** |
| WebAssembly memory (lower is better) | 0.00 MB (±0.00) | 0.00 MB (±0.00) | 0.00 MB (±0.00) | 0.00 MB (±0.00) | 351 MB (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| DOM elements in grid (lower is better) | 530 (±0.00) | 637 (±0.00) | 352 (±0.00) | 609 (±0.00) | 1435 (±0.00) | 1.15 × (1.15–1.15) **MUI X** | 0.96 × (0.96–0.96) **Infinite** | 1.73 × (1.73–1.73) **TanStack** | 0.42 × (0.42–0.42) **Infinite** |

## sort-string - 1,000,000 rows

Click the "code" column header (string column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 2331 ms (±88.4) | 2038 ms (±72.2) | 3019 ms (±40.6) | 880 ms (±40.0) | 261 ms (±2.34) | 0.38 × (0.37–0.42) **Infinite** | 0.43 × (0.40–0.47) **Infinite** | 0.29 × (0.28–0.31) **Infinite** | 3.37 × (3.29–3.64) **NetWasm AOT** |
| Ascending: click to settled (lower is better) | 2331 ms (±88.4) | 2038 ms (±72.2) | 3019 ms (±40.6) | 886 ms (±40.6) | 261 ms (±2.34) | 0.38 × (0.37–0.42) **Infinite** | 0.43 × (0.40–0.47) **Infinite** | 0.29 × (0.28–0.32) **Infinite** | 3.39 × (3.30–3.66) **NetWasm AOT** |
| Descending: click to sorted rows painted (lower is better) | 2419 ms (±201) | 2153 ms (±94.7) | 2971 ms (±186) | 1009 ms (±42.0) | 77.2 ms (±9.20) | 0.42 × (0.37–0.45) **Infinite** | 0.47 × (0.42–0.48) **Infinite** | 0.34 × (0.29–0.35) **Infinite** | 13.1 × (11.5–16.3) **NetWasm AOT** |
| Descending: click to settled (lower is better) | 2419 ms (±201) | 2153 ms (±94.7) | 2971 ms (±186) | 1009 ms (±42.0) | 77.2 ms (±9.20) | 0.42 × (0.37–0.45) **Infinite** | 0.47 × (0.42–0.48) **Infinite** | 0.34 × (0.29–0.35) **Infinite** | 13.1 × (11.5–16.3) **NetWasm AOT** |
| Ascending: main thread scripting (lower is better) | 2325 ms (±88.6) | 2032 ms (±71.6) | 3016 ms (±40.8) | 874 ms (±39.1) | 253 ms (±2.33) | 0.38 × (0.36–0.41) **Infinite** | 0.43 × (0.40–0.46) **Infinite** | 0.29 × (0.28–0.31) **Infinite** | 3.46 × (3.37–3.72) **NetWasm AOT** |
| Descending: main thread scripting (lower is better) | 2416 ms (±201) | 2149 ms (±94.6) | 2968 ms (±186) | 1005 ms (±42.6) | 68.8 ms (±9.28) | 0.42 × (0.36–0.45) **Infinite** | 0.47 × (0.42–0.48) **Infinite** | 0.34 × (0.29–0.35) **Infinite** | 14.6 × (12.6–18.6) **NetWasm AOT** |

## sort-number - 1,000,000 rows

Click the "salary" column header (number column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 1048 ms (±86.5) | 1790 ms (±112) | 2337 ms (±145) | 244 ms (±48.7) | 168 ms (±7.41) | 0.23 × (0.21–0.34) **Infinite** | 0.14 × (0.12–0.20) **Infinite** | 0.10 × (0.09–0.15) **Infinite** | 1.45 × (1.36–2.10) **NetWasm AOT** |
| Ascending: click to settled (lower is better) | 1048 ms (±86.5) | 1790 ms (±112) | 2337 ms (±145) | 249 ms (±48.8) | 168 ms (±7.41) | 0.24 × (0.21–0.34) **Infinite** | 0.14 × (0.12–0.20) **Infinite** | 0.11 × (0.09–0.15) **Infinite** | 1.49 × (1.37–2.12) **NetWasm AOT** |
| Descending: click to sorted rows painted (lower is better) | 1276 ms (±122) | 1782 ms (±133) | 2358 ms (±356) | 248 ms (±39.4) | 52.4 ms (±6.76) | 0.19 × (0.16–0.26) **Infinite** | 0.14 × (0.12–0.18) **Infinite** | 0.10 × (0.08–0.14) **Infinite** | 4.73 × (3.68–6.29) **NetWasm AOT** |
| Descending: click to settled (lower is better) | 1276 ms (±122) | 1782 ms (±133) | 2358 ms (±356) | 248 ms (±39.4) | 52.4 ms (±6.76) | 0.19 × (0.16–0.26) **Infinite** | 0.14 × (0.12–0.18) **Infinite** | 0.10 × (0.08–0.14) **Infinite** | 4.73 × (3.68–6.29) **NetWasm AOT** |
| Ascending: main thread scripting (lower is better) | 1041 ms (±87.2) | 1783 ms (±113) | 2334 ms (±145) | 238 ms (±47.6) | 160 ms (±7.25) | 0.23 × (0.20–0.33) **Infinite** | 0.13 × (0.12–0.19) **Infinite** | 0.10 × (0.09–0.15) **Infinite** | 1.49 × (1.39–2.15) **NetWasm AOT** |
| Descending: main thread scripting (lower is better) | 1273 ms (±122) | 1778 ms (±132) | 2355 ms (±356) | 241 ms (±37.3) | 45.1 ms (±6.63) | 0.19 × (0.16–0.25) **Infinite** | 0.14 × (0.12–0.18) **Infinite** | 0.10 × (0.08–0.14) **Infinite** | 5.35 × (4.06–7.11) **NetWasm AOT** |

## scroll-jump - 1,000,000 rows

Programmatic jumps to 10 far-away scroll positions (like dragging the scrollbar thumb). Measured from setting scrollTop to the end of the first frame committed with the first and last visible rows showing the right content, at the right position.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Jump to rows painted (median of jumps) (lower is better) | 14.3 ms (±0.76) | 21.9 ms (±0.78) | 9.49 ms (±1.45) | 22.5 ms (±0.89) | 14.4 ms (±0.57) | 1.57 × (1.43–1.67) **MUI X** | 1.03 × (0.96–1.10) ≈ | 2.37 × (2.11–3.36) **TanStack** | 1.57 × (1.46–1.69) **NetWasm AOT** |
| Jump to rows painted (worst jump) (lower is better) | 17.1 ms (±0.38) | 27.0 ms (±3.77) | 11.7 ms (±1.38) | 26.3 ms (±0.93) | 15.7 ms (±0.45) | 1.54 × (1.43–1.58) **MUI X** | 0.97 × (0.81–1.09) ≈ | 2.24 × (2.07–2.96) **TanStack** | 1.68 × (1.56–1.72) **NetWasm AOT** |
| Jump to settled (median of jumps) (lower is better) | 14.3 ms (±0.76) | 21.9 ms (±0.78) | 9.49 ms (±1.45) | 22.5 ms (±0.89) | 14.4 ms (±0.57) | 1.57 × (1.43–1.67) **MUI X** | 1.03 × (0.96–1.10) ≈ | 2.37 × (2.11–3.36) **TanStack** | 1.57 × (1.46–1.69) **NetWasm AOT** |
| Main thread scripting (all jumps) (lower is better) | 101 ms (±2.40) | 163 ms (±9.36) | 62.6 ms (±8.96) | 136 ms (±3.54) | 52.7 ms (±2.02) | 1.35 × (1.29–1.40) **MUI X** | 0.83 × (0.79–0.92) **Infinite** | 2.17 × (2.06–3.11) **TanStack** | 2.58 × (2.44–2.71) **NetWasm AOT** |

## scroll-vertical - 1,000,000 rows

Wheel-scroll down 24000px at 8000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 99.2 % (±0.76) | 58.8 % (±15.7) | 99.2 % (±0.91) | 99.7 % (±0.12) | 98.6 % (±0.88) | 1.01 × (1.00–1.02) **Infinite** | 1.70 × (1.06–1.70) **Infinite** | 1.01 × (1.00–1.02) ≈ | 1.01 × (1.00–1.03) **Infinite** |
| Frames presented without main-thread update (lower is better) | 0.69 % (±0.77) | 41.1 % (±15.7) | 0.69 % (±0.92) | 0.28 % (±0.12) | 1.42 % (±0.88) | 0.40 × (0.12–0.67) **Infinite** | 0.01 × (0.00–0.05) **Infinite** | 0.40 × (0.08–1.99) ≈ | 0.19 × (0.08–0.49) **Infinite** |
| Frames dropped (lower is better) | 0.00 % (±0.12) | 0.14 % (±0.10) | 0.00 % (±0.06) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-0.28 to 0.00) ≈ | -0.14 (-0.23 to 0.00) ≈ | 0.00 (-0.14 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread frame rate (rAF) (higher is better) | 120 fps (±0.26) | 119 fps (±0.40) | 120 fps (±0.32) | 120 fps (±0.28) | 119 fps (±0.28) | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.01) ≈ | 1.00 × (0.99–1.00) ≈ | 1.01 × (1.00–1.01) **Infinite** |
| p95 rAF frame interval (lower is better) | 9.70 ms (±0.05) | 9.80 ms (±0.23) | 9.77 ms (±0.09) | 9.80 ms (±0.08) | 9.90 ms (±0.09) | 1.01 × (0.99–1.02) ≈ | 1.00 × (0.96–1.02) ≈ | 1.00 × (0.98–1.01) ≈ | 0.99 × (0.98–1.01) ≈ |
| Worst rAF frame interval (lower is better) | 16.5 ms (±5.62) | 16.7 ms (±5.32) | 10.4 ms (±2.85) | 16.7 ms (±3.65) | 16.8 ms (±0.47) | 1.01 × (0.61–1.64) ≈ | 1.00 × (0.61–1.62) ≈ | 1.61 × (0.98–1.67) ≈ | 0.99 × (0.60–1.04) ≈ |
| rAF intervals > 25ms (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.12) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (-0.27 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 429 ms (±14.2) | 593 ms (±34.5) | 323 ms (±16.9) | 455 ms (±16.1) | 277 ms (±4.15) | 1.06 × (0.99–1.12) ≈ | 0.77 × (0.71–0.82) **Infinite** | 1.41 × (1.32–1.57) **TanStack** | 1.64 × (1.54–1.69) **NetWasm AOT** |
| Main thread: layout (lower is better) | 42.3 ms (±1.98) | 77.6 ms (±2.38) | 63.9 ms (±7.92) | 48.1 ms (±1.13) | 155 ms (±4.18) | 1.14 × (1.07–1.21) **MUI X** | 0.62 × (0.60–0.65) **Infinite** | 0.75 × (0.60–0.79) **Infinite** | 0.31 × (0.30–0.32) **Infinite** |
| Main thread: style recalc (lower is better) | 28.4 ms (±1.19) | 200 ms (±8.73) | 68.7 ms (±3.42) | 118 ms (±3.54) | 40.6 ms (±2.33) | 4.14 × (3.94–4.40) **MUI X** | 0.59 × (0.56–0.64) **Infinite** | 1.71 × (1.57–1.78) **TanStack** | 2.90 × (2.63–3.01) **NetWasm AOT** |
| Main thread: all tasks (lower is better) | 1048 ms (±34.6) | 1356 ms (±53.5) | 813 ms (±40.6) | 1033 ms (±26.2) | 1405 ms (±24.2) | 0.99 × (0.94–1.04) ≈ | 0.76 × (0.73–0.81) **Infinite** | 1.27 × (1.18–1.35) **TanStack** | 0.74 × (0.70–0.75) **Infinite** |

## scroll-horizontal - 1,000,000 rows

Wheel-scroll right/left over all columns, 4 sweeps at 4000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 97.5 % (±0.49) | 97.9 % (±1.00) | 80.9 % (±0.61) | 99.1 % (±0.68) | 77.9 % (±19.2) | 1.02 × (1.00–1.02) **Infinite** | 1.01 × (1.00–1.04) ≈ | 1.23 × (1.21–1.24) **Infinite** | 1.27 × (1.00–1.96) ≈ |
| Frames presented without main-thread update (lower is better) | 2.01 % (±0.50) | 1.83 % (±0.88) | 18.6 % (±0.32) | 0.88 % (±0.69) | 21.5 % (±19.1) | 0.44 × (0.33–1.22) ≈ | 0.48 × (0.24–1.53) ≈ | 0.05 × (0.05–0.13) **Infinite** | -20.6 (-47.7 to +0.88) ≈ |
| Frames dropped (lower is better) | 0.22 % (±0.58) | 0.46 % (±0.16) | 0.35 % (±0.46) | 0.00 % (±0.10) | 0.59 % (±0.19) | -0.22 (-1.38 to 0.00) ≈ | 0.00 × (0.00–0.48) **Infinite** | -0.35 (-1.07 to 0.00) ≈ | 0.00 × (0.00–0.37) **Infinite** |
| Main thread frame rate (rAF) (higher is better) | 118 fps (±0.61) | 117 fps (±1.71) | 118 fps (±1.25) | 120 fps (±0.27) | 120 fps (±0.04) | 1.02 × (1.01–1.03) **Infinite** | 1.02 × (1.01–1.05) **Infinite** | 1.02 × (1.00–1.03) **Infinite** | 1.00 × (1.00–1.00) ≈ |
| p95 rAF frame interval (lower is better) | 10.0 ms (±0.18) | 10.1 ms (±1.35) | 9.90 ms (±0.09) | 10.00 ms (±0.19) | 9.70 ms (±0.16) | 1.00 × (0.97–1.03) ≈ | 0.99 × (0.76–1.01) ≈ | 1.01 × (0.97–1.02) ≈ | 1.03 × (0.97–1.04) ≈ |
| Worst rAF frame interval (lower is better) | 24.6 ms (±4.16) | 16.8 ms (±0.43) | 17.0 ms (±0.99) | 10.3 ms (±3.77) | 10.3 ms (±0.13) | 0.42 × (0.39–0.76) **Infinite** | 0.61 × (0.58–1.11) ≈ | 0.61 × (0.58–1.10) ≈ | 1.00 × (0.98–1.82) ≈ |
| rAF intervals > 25ms (lower is better) | 0.00 % (±0.23) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-0.42 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 290 ms (±11.6) | 189 ms (±14.4) | 138 ms (±10.1) | 112 ms (±5.59) | 137 ms (±34.3) | 0.39 × (0.37–0.44) **Infinite** | 0.59 × (0.53–0.68) **Infinite** | 0.82 × (0.77–0.95) **Infinite** | 0.82 × (0.54–0.95) **Infinite** |
| Main thread: layout (lower is better) | 22.3 ms (±2.39) | 35.6 ms (±2.52) | 29.2 ms (±2.68) | 5.84 ms (±0.39) | 51.0 ms (±5.19) | 0.26 × (0.21–0.29) **Infinite** | 0.16 × (0.14–0.18) **Infinite** | 0.20 × (0.17–0.22) **Infinite** | 0.11 × (0.11–0.15) **Infinite** |
| Main thread: style recalc (lower is better) | 7.86 ms (±0.67) | 22.6 ms (±1.52) | 9.92 ms (±0.77) | 39.8 ms (±1.99) | 42.3 ms (±4.25) | 5.07 × (4.20–5.34) **MUI X** | 1.76 × (1.57–1.88) **AG Grid** | 4.01 × (3.60–4.44) **TanStack** | 0.94 × (0.79–1.04) ≈ |
| Main thread: all tasks (lower is better) | 477 ms (±22.1) | 419 ms (±30.4) | 323 ms (±19.5) | 400 ms (±6.55) | 545 ms (±20.3) | 0.84 × (0.80–0.91) **Infinite** | 0.95 × (0.86–1.03) ≈ | 1.24 × (1.16–1.37) **TanStack** | 0.73 × (0.68–0.75) **Infinite** |

## correctness-vertical - 1,000,000 rows

Same kind of vertical wheel gesture, faster (20000px/s). After every painted frame, samples points across the body and checks the cell there is the one that should be there for the current scroll position: "blank" = no cell, "wrong" = a cell for another row/column (stale content, or position lagging behind the scroll). This is the main thread's view of the frame; it reads layout, so it is never combined with the timing passes.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Blank samples (lower is better) | 0.00 % (±0.00) | 1.64 % (±0.60) | 2.65 % (±0.78) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ |
| Wrong/stale samples (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 23.6 % (±0.27) | 0.00 % (±0.00) | +23.6 (+23.1 to +23.8) **MUI X** | +23.6 (+23.1 to +23.8) **AG Grid** | +23.6 (+23.1 to +23.8) **TanStack** | +23.6 (+23.1 to +23.8) **NetWasm AOT** |
| Frames with any blank/wrong sample (lower is better) | 0.00 % (±0.00) | 8.22 % (±3.02) | 13.2 % (±3.92) | 94.6 % (±0.56) | 0.00 % (±0.00) | +94.6 (+93.4 to +94.7) **MUI X** | 11.5 × (6.62–14.2) **AG Grid** | 7.14 × (4.99–11.1) **TanStack** | +94.6 (+93.4 to +94.7) **NetWasm AOT** |
| Worst frame: correct samples (higher is better) | 100 % (±0.00) | 80.0 % (±0.00) | 80.0 % (±0.00) | 54.7 % (±8.05) | 100 % (±0.00) | 0.55 × (0.39–0.59) **MUI X** | 0.68 × (0.49–0.74) **AG Grid** | 0.68 × (0.49–0.74) **TanStack** | 0.55 × (0.39–0.59) **NetWasm AOT** |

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
| Captured frames with blank rows (lower is better) | 1.75 % (±0.48) | 0.00 % (±0.00) | 0.00 % (±1.17) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (-2.61 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Blank body area (avg over frames) (lower is better) | 0.28 % (±0.28) | 0.00 % (±0.00) | 0.00 % (±0.15) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (-0.33 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Worst frame: blank rows (lower is better) | 5.00 rows (±3.51) | 0.00 rows (±0.00) | 0.00 rows (±2.24) | 0.00 rows (±0.00) | 0.00 rows (±0.00) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (-5.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Captured frames (higher is better) | 114 (±0.00) | 114 (±0.89) | 115 (±0.84) | 115 (±1.10) | 114 (±1.10) | 1.01 × (0.99–1.02) ≈ | 1.01 × (0.99–1.02) ≈ | 1.00 × (0.98–1.01) ≈ | 1.01 × (0.99–1.02) ≈ |

## updates-low - 1,000,000 rows

Live updates, low frequency. The grid shows the rows in the order of the data. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 310 ms (±30.9) | 49.1 ms (±5.77) | 185 ms (±24.2) | 180 ms (±25.2) | 11.4 ms (±2.88) | 0.58 × (0.55–0.75) **Infinite** | 3.66 × (2.94–4.76) **AG Grid** | 0.97 × (0.76–1.26) ≈ | 15.7 × (10.8–19.2) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 340 ms (±40.0) | 51.6 ms (±6.22) | 243 ms (±10.7) | 209 ms (±41.2) | 16.8 ms (±4.67) | 0.62 × (0.52–0.84) **Infinite** | 4.06 × (3.22–5.56) **AG Grid** | 0.86 × (0.73–1.18) ≈ | 12.4 × (9.43–18.8) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 310 ms (±30.9) | 49.1 ms (±5.77) | 185 ms (±24.2) | 180 ms (±25.2) | 11.4 ms (±2.88) | 0.58 × (0.55–0.75) **Infinite** | 3.66 × (2.94–4.76) **AG Grid** | 0.97 × (0.76–1.26) ≈ | 15.7 × (10.8–19.2) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.26 ms (±0.04) | 1.35 ms (±0.04) | 1.46 ms (±0.09) | 1.08 ms (±0.06) | 3.24 ms (±0.83) | 0.86 × (0.80–0.92) **Infinite** | 0.80 × (0.75–0.88) **Infinite** | 0.74 × (0.65–0.79) **Infinite** | 0.33 × (0.24–0.45) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.51 ms (±0.02) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.56 ms (±0.15) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1563 ms (±142) | 295 ms (±28.2) | 992 ms (±95.9) | 921 ms (±134) | 63.9 ms (±12.9) | 0.59 × (0.55–0.77) **Infinite** | 3.12 × (2.62–4.06) **AG Grid** | 0.93 × (0.77–1.21) ≈ | 14.4 × (10.9–17.6) **NetWasm AOT** |

## updates-low-sorted - 1,000,000 rows

Live updates, low frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 964 ms (±12.7) | 2290 ms (±15.9) | 2539 ms (±48.8) | 263 ms (±7.14) | 21.1 ms (±1.11) | 0.27 × (0.27–0.29) **Infinite** | 0.11 × (0.11–0.12) **Infinite** | 0.10 × (0.10–0.11) **Infinite** | 12.5 × (11.6–13.6) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 1000 ms (±14.6) | 2319 ms (±50.8) | 2733 ms (±54.5) | 290 ms (±13.2) | 24.5 ms (±3.09) | 0.29 × (0.28–0.31) **Infinite** | 0.13 × (0.12–0.13) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 11.8 × (9.32–12.6) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 964 ms (±12.7) | 2290 ms (±15.9) | 2539 ms (±48.8) | 263 ms (±7.14) | 21.1 ms (±1.11) | 0.27 × (0.27–0.29) **Infinite** | 0.11 × (0.11–0.12) **Infinite** | 0.10 × (0.10–0.11) **Infinite** | 12.5 × (11.6–13.6) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 2.03 ms (±0.04) | 1.96 ms (±0.04) | 2.42 ms (±0.03) | 3.03 ms (±0.09) | 5.70 ms (±0.43) | 1.49 × (1.42–1.55) **MUI X** | 1.55 × (1.47–1.59) **AG Grid** | 1.25 × (1.19–1.29) **TanStack** | 0.53 × (0.48–0.59) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 1.79 ms (±0.03) | 3.15 ms (±0.04) | 1.68 ms (±0.02) | 0.00 ms (±0.00) | 2.46 ms (±0.13) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 4842 ms (±44.1) | 11340 ms (±91.2) | 12636 ms (±232) | 1355 ms (±27.5) | 113 ms (±2.64) | 0.28 × (0.28–0.29) **Infinite** | 0.12 × (0.12–0.12) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 12.0 × (11.8–12.8) **NetWasm AOT** |

## updates-low-filtered - 1,000,000 rows

Live updates, low frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 333 ms (±4.45) | 132 ms (±3.88) | 532 ms (±8.28) | 140 ms (±2.03) | 16.8 ms (±0.94) | 0.42 × (0.41–0.43) **Infinite** | 1.06 × (1.02–1.11) **AG Grid** | 0.26 × (0.26–0.27) **Infinite** | 8.33 × (7.57–8.77) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 366 ms (±5.36) | 136 ms (±2.31) | 606 ms (±34.4) | 167 ms (±1.02) | 21.2 ms (±1.59) | 0.46 × (0.45–0.47) **Infinite** | 1.23 × (1.19–1.25) **AG Grid** | 0.28 × (0.27–0.31) **Infinite** | 7.91 × (7.36–9.00) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 333 ms (±4.45) | 132 ms (±3.88) | 532 ms (±8.28) | 141 ms (±1.99) | 16.8 ms (±0.94) | 0.42 × (0.41–0.43) **Infinite** | 1.07 × (1.03–1.11) **AG Grid** | 0.26 × (0.26–0.27) **Infinite** | 8.38 × (7.62–8.83) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.75 ms (±0.03) | 1.79 ms (±0.03) | 1.50 ms (±0.04) | 1.51 ms (±0.03) | 3.85 ms (±0.28) | 0.87 × (0.83–0.89) **Infinite** | 0.84 × (0.83–0.88) **Infinite** | 1.01 × (0.98–1.06) ≈ | 0.39 × (0.35–0.42) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.86 ms (±0.06) | 0.77 ms (±0.02) | 0.47 ms (±0.01) | 0.13 ms (±0.01) | 0.68 ms (±0.14) | 0.15 × (0.14–0.16) **Infinite** | 0.17 × (0.16–0.18) **Infinite** | 0.27 × (0.26–0.29) **Infinite** | 0.19 × (0.13–0.21) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1709 ms (±12.0) | 672 ms (±5.41) | 2596 ms (±48.5) | 735 ms (±6.82) | 85.5 ms (±4.09) | 0.43 × (0.42–0.44) **Infinite** | 1.09 × (1.08–1.11) **AG Grid** | 0.28 × (0.28–0.29) **Infinite** | 8.59 × (7.87–8.90) **NetWasm AOT** |

## updates-low-grouped - 1,000,000 rows

Live updates, low frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 689 ms (±11.4) | 409 ms (±2.91) | 12.5 ms (±0.71) | 0.59 × (0.58–0.60) **Infinite** | 32.7 × (32.3–36.8) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 798 ms (±12.0) | 431 ms (±8.76) | 13.1 ms (±0.30) | 0.54 × (0.53–0.56) **Infinite** | 32.9 × (31.4–34.0) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 689 ms (±11.4) | 409 ms (±2.91) | 12.5 ms (±0.71) | 0.59 × (0.58–0.60) **Infinite** | 32.7 × (32.3–36.8) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 0.78 ms (±0.02) | 0.68 ms (±0.03) | 1.77 ms (±0.12) | 0.87 × (0.83–0.92) **Infinite** | 0.38 × (0.35–0.43) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (all updates) (lower is better) | 3628 ms (±25.2) | 2145 ms (±49.1) | 64.4 ms (±2.75) | 0.59 × (0.57–0.60) **Infinite** | 33.3 × (30.9–35.1) **NetWasm AOT** |

## updates-high - 1,000,000 rows

Live updates, high frequency. The grid shows the rows in the order of the data. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 429 ms (±95.4) | 47.5 ms (±4.89) | 221 ms (±104) | 212 ms (±35.5) | 10.9 ms (±1.04) | 0.49 × (0.31–0.66) **Infinite** | 4.45 × (2.99–4.83) **AG Grid** | 0.96 × (0.42–1.11) ≈ | 19.4 × (13.0–21.0) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 286 ms (±21.5) | 32.3 ms (±0.70) | 211 ms (±11.0) | 136 ms (±7.74) | 7.01 ms (±0.69) | 0.47 × (0.42–0.54) **Infinite** | 4.20 × (3.95–4.55) **AG Grid** | 0.64 × (0.59–0.71) **Infinite** | 19.4 × (16.2–21.3) **NetWasm AOT** |
| Frames committed per second (higher is better) | 6.51 fps (±0.32) | 29.0 fps (±0.66) | 5.25 fps (±0.12) | 13.6 fps (±0.65) | 120 fps (±0.03) | 2.09 × (1.88–2.21) **Infinite** | 0.47 × (0.42–0.49) **AG Grid** | 2.59 × (2.34–2.72) **Infinite** | 0.11 × (0.10–0.12) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 322 ms (±30.1) | 36.9 ms (±0.77) | 267 ms (±7.53) | 164 ms (±12.1) | 13.7 ms (±0.52) | 0.51 × (0.42–0.56) **Infinite** | 4.45 × (4.11–4.83) **AG Grid** | 0.61 × (0.57–0.69) **Infinite** | 12.0 × (10.9–13.0) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 368 ms (±41.9) | 92.1 ms (±5.26) | 275 ms (±34.2) | 185 ms (±19.6) | 15.3 ms (±0.92) | 0.50 × (0.43–0.64) **Infinite** | 2.01 × (1.80–2.42) **AG Grid** | 0.67 × (0.53–0.81) **Infinite** | 12.1 × (10.9–14.5) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 3336 ms (±94.8) | 8.15 ms (±5.60) | 3128 ms (±76.7) | 2603 ms (±61.5) | 0.00 ms (±0.00) | 0.78 × (0.75–0.83) **Infinite** | 319 × (147–624) **AG Grid** | 0.83 × (0.80–0.88) **Infinite** | +2603 (+2562 to +2697) **NetWasm AOT** |
| Main thread: layout (lower is better) | 2.29 ms (±0.04) | 28.0 ms (±0.51) | 5.79 ms (±2.15) | 5.62 ms (±0.23) | 101 ms (±1.64) | 2.45 × (2.34–2.59) **MUI X** | 0.20 × (0.19–0.21) **Infinite** | 0.97 × (0.53–1.03) ≈ | 0.06 × (0.05–0.06) **Infinite** |
| Main thread: style recalc (lower is better) | 0.79 ms (±0.01) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 16.2 ms (±0.14) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 4409 ms (±92.5) | 4013 ms (±4.85) | 4202 ms (±108) | 4192 ms (±35.2) | 1001 ms (±27.0) | 0.95 × (0.92–0.97) **Infinite** | 1.04 × (1.03–1.05) **AG Grid** | 1.00 × (0.94–1.00) ≈ | 4.19 × (4.04–4.35) **NetWasm AOT** |

## updates-high-sorted - 1,000,000 rows

Live updates, high frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1469 ms (±46.4) | 2765 ms (±153) | 3303 ms (±189) | 438 ms (±58.0) | 13.6 ms (±1.23) | 0.30 × (0.23–0.33) **Infinite** | 0.16 × (0.12–0.17) **Infinite** | 0.13 × (0.10–0.15) **Infinite** | 32.3 × (25.0–37.7) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 903 ms (±13.3) | 2140 ms (±46.9) | 2412 ms (±126) | 229 ms (±6.28) | 7.20 ms (±0.71) | 0.25 × (0.24–0.26) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 0.09 × (0.09–0.10) **Infinite** | 31.8 × (26.6–33.7) **NetWasm AOT** |
| Frames committed per second (higher is better) | 1.66 fps (±0.08) | 0.44 fps (±0.01) | 0.41 fps (±0.01) | 7.62 fps (±0.22) | 120 fps (±0.34) | 4.60 × (4.15–4.71) **Infinite** | 17.1 × (16.2–18.0) **Infinite** | 18.5 × (17.5–19.5) **Infinite** | 0.06 × (0.06–0.07) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 1014 ms (±12.6) | 4158 ms (±88.5) | 2608 ms (±111) | 262 ms (±8.33) | 16.5 ms (±0.06) | 0.26 × (0.25–0.27) **Infinite** | 0.06 × (0.06–0.07) **Infinite** | 0.10 × (0.09–0.11) **Infinite** | 15.9 × (15.3–16.5) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 1020 ms (±20.5) | 4361 ms (±91.3) | 2625 ms (±120) | 291 ms (±13.4) | 18.1 ms (±1.79) | 0.29 × (0.26–0.29) **Infinite** | 0.07 × (0.06–0.07) **Infinite** | 0.11 × (0.10–0.11) **Infinite** | 16.0 × (13.2–16.5) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 5113 ms (±46.2) | 6524 ms (±154) | 7125 ms (±189) | 3410 ms (±55.7) | 0.00 ms (±0.00) | 0.67 × (0.65–0.68) **Infinite** | 0.52 × (0.50–0.53) **Infinite** | 0.48 × (0.45–0.49) **Infinite** | +3410 (+3344 to +3473) **NetWasm AOT** |
| Main thread: layout (lower is better) | 1.57 ms (±0.01) | 1.30 ms (±0.04) | 1.77 ms (±0.03) | 9.92 ms (±0.19) | 136 ms (±2.28) | 6.32 × (6.16–6.49) **MUI X** | 7.63 × (7.21–7.92) **AG Grid** | 5.60 × (5.47–5.81) **TanStack** | 0.07 × (0.07–0.07) **Infinite** |
| Main thread: style recalc (lower is better) | 1.34 ms (±0.09) | 1.69 ms (±0.02) | 1.12 ms (±0.03) | 0.00 ms (±0.00) | 42.8 ms (±0.83) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 5450 ms (±46.4) | 6738 ms (±153) | 7284 ms (±189) | 4419 ms (±57.4) | 1470 ms (±86.1) | 0.81 × (0.79–0.82) **Infinite** | 0.66 × (0.62–0.66) **Infinite** | 0.61 × (0.58–0.62) **Infinite** | 3.01 × (2.66–3.03) **NetWasm AOT** |

## updates-high-filtered - 1,000,000 rows

Live updates, high frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 425 ms (±26.0) | 163 ms (±32.5) | 624 ms (±9.65) | 148 ms (±35.5) | 11.0 ms (±0.58) | 0.35 × (0.26–0.46) **Infinite** | 0.91 × (0.63–1.50) ≈ | 0.24 × (0.18–0.31) **Infinite** | 13.4 × (9.98–17.7) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 315 ms (±2.37) | 96.1 ms (±2.90) | 523 ms (±12.4) | 104 ms (±1.15) | 7.60 ms (±0.48) | 0.33 × (0.32–0.33) **Infinite** | 1.08 × (1.06–1.14) **AG Grid** | 0.20 × (0.19–0.20) **Infinite** | 13.7 × (12.8–14.8) **NetWasm AOT** |
| Frames committed per second (higher is better) | 4.77 fps (±0.03) | 10.1 fps (±0.08) | 1.96 fps (±0.00) | 17.5 fps (±0.30) | 120 fps (±0.02) | 3.67 × (3.58–3.73) **Infinite** | 1.72 × (1.68–1.76) **Infinite** | 8.94 × (8.72–9.10) **Infinite** | 0.15 × (0.14–0.15) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 373 ms (±6.82) | 104 ms (±0.64) | 610 ms (±8.00) | 121 ms (±2.82) | 14.0 ms (±0.51) | 0.33 × (0.32–0.34) **Infinite** | 1.17 × (1.13–1.20) **AG Grid** | 0.20 × (0.19–0.21) **Infinite** | 8.67 × (7.97–8.89) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 442 ms (±17.4) | 205 ms (±4.69) | 630 ms (±9.33) | 164 ms (±1.42) | 15.5 ms (±0.43) | 0.37 × (0.36–0.40) **Infinite** | 0.80 × (0.78–0.82) **Infinite** | 0.26 × (0.25–0.27) **Infinite** | 10.6 × (10.2–10.9) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 3648 ms (±26.6) | 1967 ms (±31.6) | 4142 ms (±9.70) | 2177 ms (±15.4) | 0.00 ms (±0.00) | 0.60 × (0.59–0.61) **Infinite** | 1.11 × (1.09–1.14) **AG Grid** | 0.53 × (0.52–0.53) **Infinite** | +2177 (+2160 to +2197) **NetWasm AOT** |
| Main thread: layout (lower is better) | 3.66 ms (±0.12) | 11.1 ms (±0.16) | 2.55 ms (±0.04) | 8.21 ms (±0.06) | 101 ms (±1.02) | 2.25 × (2.15–2.32) **MUI X** | 0.74 × (0.73–0.76) **Infinite** | 3.22 × (3.13–3.26) **TanStack** | 0.08 × (0.08–0.08) **Infinite** |
| Main thread: style recalc (lower is better) | 1.36 ms (±0.02) | 2.26 ms (±0.14) | 0.67 ms (±0.05) | 0.62 ms (±0.02) | 16.1 ms (±0.29) | 0.46 × (0.45–0.49) **Infinite** | 0.28 × (0.27–0.32) **Infinite** | 0.93 × (0.91–1.09) ≈ | 0.04 × (0.04–0.04) **Infinite** |
| Main thread: all tasks (lower is better) | 4406 ms (±25.8) | 4136 ms (±31.4) | 4605 ms (±10.7) | 4129 ms (±35.5) | 1047 ms (±4.68) | 0.94 × (0.93–0.95) **Infinite** | 1.00 × (0.99–1.02) ≈ | 0.90 × (0.89–0.91) **Infinite** | 3.94 × (3.89–3.99) **NetWasm AOT** |

## updates-high-grouped - 1,000,000 rows

Live updates, high frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1022 ms (±35.1) | 688 ms (±58.2) | 10.5 ms (±2.05) | 0.67 × (0.62–0.76) **Infinite** | 65.5 × (50.0–82.6) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 719 ms (±10.2) | 375 ms (±8.46) | 8.70 ms (±0.39) | 0.52 × (0.49–0.53) **Infinite** | 43.1 × (41.2–46.3) **NetWasm AOT** |
| Frames committed per second (higher is better) | 1.40 fps (±0.01) | 4.63 fps (±0.18) | 120 fps (±0.06) | 3.31 × (3.06–3.40) **Infinite** | 0.04 × (0.04–0.04) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 820 ms (±13.9) | 424 ms (±19.9) | 13.0 ms (±0.08) | 0.52 × (0.50–0.56) **Infinite** | 32.6 × (31.5–35.5) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 837 ms (±18.6) | 454 ms (±24.4) | 14.2 ms (±0.14) | 0.54 × (0.51–0.58) **Infinite** | 32.0 × (29.9–34.2) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 4647 ms (±35.1) | 4041 ms (±58.2) | 0.00 ms (±0.00) | 0.87 × (0.86–0.89) **Infinite** | +4041 (+3992 to +4121) **NetWasm AOT** |
| Main thread: layout (lower is better) | 1.05 ms (±0.01) | 1.51 ms (±0.03) | 88.1 ms (±1.70) | 1.44 × (1.42–1.49) **TanStack** | 0.02 × (0.02–0.02) **Infinite** |
| Main thread: style recalc (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (lower is better) | 5003 ms (±35.1) | 4670 ms (±57.3) | 628 ms (±10.3) | 0.93 × (0.92–0.95) **Infinite** | 7.43 × (7.20–7.59) **NetWasm AOT** |
