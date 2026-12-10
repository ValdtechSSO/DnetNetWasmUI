# MUI X Data Grid vs AG Grid vs TanStack Table vs Infinite Table vs NetWasm AOT — benchmark report

- Run: `main-4c69d30-pr1` · 2026-12-09T22:57:45.737Z
- MUI X Data Grid 9.19.0 · AG Grid 36.3.0 · TanStack Table 9.3.1 · Infinite Table 12.0.0 · NetWasm AOT 4c69d30 AOT
- 1,000,000 rows (data checksum `1000000:19e5eebe`) × 20 columns, identical data for every grid
- Chrome 149.0.7827.55 · headless · CPU throttling 1× · viewport 1400×1000
- 5 measured runs per grid per scenario (+1 warmup, discarded), interleaved, fresh browser context per run
- Darwin 27.0.0 arm64 · Apple M5 Pro × 18
- Served from http://localhost:18674/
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

> Local memory check (outside timed scenarios). On this Chromium build the PR undercounts NetWasm: 275.71 MiB reported, including 350.69 MiB of linear WASM and a −75.44 MiB backing-store adjustment. A separate five-run control measured 351.16 MiB by adding the raw backing-store and JS heap changes to the final WASM size. A 16-to-24 MiB WASM growth did not register in CDP backingStorageSize, while a 16 MiB ArrayBuffer did. These figures describe post-GC grid memory, not process RSS. [Readings and methodology](comparacion.md#comprobación-independiente-en-chromium-149).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Time to first rows painted (lower is better) | 266 ms (±6.66) | 566 ms (±3.16) | 211 ms (±9.29) | 169 ms (±2.38) | 63.0 ms (±0.27) | 0.64 × (0.60–0.65) **Infinite** | 0.30 × (0.29–0.31) **Infinite** | 0.80 × (0.73–0.82) **Infinite** | 2.68 × (2.65–2.74) **NetWasm AOT** |
| Time until settled (lower is better) | 266 ms (±6.66) | 669 ms (±3.33) | 211 ms (±9.29) | 176 ms (±3.77) | 63.0 ms (±0.27) | 0.66 × (0.63–0.68) **Infinite** | 0.26 × (0.26–0.27) **Infinite** | 0.83 × (0.76–0.86) **Infinite** | 2.80 × (2.71–2.88) **NetWasm AOT** |
| Main thread: scripting (lower is better) | 260 ms (±6.62) | 557 ms (±3.17) | 207 ms (±9.35) | 165 ms (±2.42) | 190 ms (±0.49) | 0.64 × (0.60–0.65) **Infinite** | 0.30 × (0.29–0.30) **Infinite** | 0.80 × (0.73–0.82) **Infinite** | 0.87 × (0.86–0.89) **Infinite** |
| Main thread: layout (lower is better) | 3.38 ms (±0.07) | 3.83 ms (±0.04) | 2.44 ms (±0.06) | 1.41 ms (±0.05) | 4.21 ms (±0.07) | 0.42 × (0.40–0.44) **Infinite** | 0.37 × (0.35–0.38) **Infinite** | 0.58 × (0.55–0.60) **Infinite** | 0.33 × (0.32–0.35) **Infinite** |
| Main thread: style recalc (lower is better) | 1.25 ms (±0.02) | 3.98 ms (±0.06) | 0.48 ms (±0.02) | 2.52 ms (±0.03) | 3.97 ms (±0.09) | 2.02 × (1.95–2.05) **MUI X** | 0.63 × (0.62–0.65) **Infinite** | 5.27 × (5.05–5.72) **TanStack** | 0.64 × (0.62–0.66) **Infinite** |
| Main thread: all tasks (lower is better) | 270 ms (±6.80) | 577 ms (±3.42) | 214 ms (±11.8) | 177 ms (±2.44) | 249 ms (±0.46) | 0.66 × (0.62–0.67) **Infinite** | 0.31 × (0.30–0.31) **Infinite** | 0.83 × (0.74–0.84) **Infinite** | 0.71 × (0.70–0.72) **Infinite** |
| Memory retained by grid: total (lower is better) | 145 MB (±0.00) | 214 MB (±0.01) | 302 MB (±0.00) | 89.8 MB (±0.00) | 276 MB (±0.00) | 0.62 × (0.62–0.62) **Infinite** | 0.42 × (0.42–0.42) **Infinite** | 0.30 × (0.30–0.30) **Infinite** | 0.33 × (0.33–0.33) **Infinite** |
| JS heap retained by grid (lower is better) | 145 MB (±0.00) | 213 MB (±0.01) | 287 MB (±0.00) | 89.8 MB (±0.00) | 0.46 MB (±0.00) | 0.62 × (0.62–0.62) **Infinite** | 0.42 × (0.42–0.42) **Infinite** | 0.31 × (0.31–0.31) **Infinite** | 196 × (196–196) **NetWasm AOT** |
| ArrayBuffers retained by grid (lower is better) | 0.03 MB (±0.00) | 0.13 MB (±0.00) | 15.3 MB (±0.00) | 0.00 MB (±0.00) | -75.4 MB (±0.00) | 0.12 × (0.12–0.13) **Infinite** | 0.03 × (0.03–0.03) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | +75.4 (+75.4 to +75.4) **NetWasm AOT** |
| WebAssembly memory (lower is better) | 0.00 MB (±0.00) | 0.00 MB (±0.00) | 0.00 MB (±0.00) | 0.00 MB (±0.00) | 351 MB (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| DOM elements in grid (lower is better) | 530 (±0.00) | 637 (±0.00) | 352 (±0.00) | 609 (±0.00) | 1435 (±0.00) | 1.15 × (1.15–1.15) **MUI X** | 0.96 × (0.96–0.96) **Infinite** | 1.73 × (1.73–1.73) **TanStack** | 0.42 × (0.42–0.42) **Infinite** |

## sort-string - 1,000,000 rows

Click the "code" column header (string column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 2078 ms (±160) | 2005 ms (±149) | 2959 ms (±229) | 870 ms (±78.2) | 262 ms (±8.00) | 0.42 × (0.36–0.50) **Infinite** | 0.43 × (0.37–0.52) **Infinite** | 0.29 × (0.25–0.35) **Infinite** | 3.32 × (3.15–3.95) **NetWasm AOT** |
| Ascending: click to settled (lower is better) | 2078 ms (±160) | 2005 ms (±149) | 2959 ms (±229) | 875 ms (±77.9) | 262 ms (±8.00) | 0.42 × (0.36–0.50) **Infinite** | 0.44 × (0.38–0.52) **Infinite** | 0.30 × (0.26–0.35) **Infinite** | 3.34 × (3.16–3.96) **NetWasm AOT** |
| Descending: click to sorted rows painted (lower is better) | 2188 ms (±298) | 2126 ms (±254) | 2961 ms (±147) | 949 ms (±47.5) | 60.9 ms (±4.23) | 0.43 × (0.33–0.47) **Infinite** | 0.45 × (0.36–0.49) **Infinite** | 0.32 × (0.30–0.36) **Infinite** | 15.6 × (15.2–19.0) **NetWasm AOT** |
| Descending: click to settled (lower is better) | 2188 ms (±298) | 2126 ms (±254) | 2961 ms (±147) | 949 ms (±47.5) | 60.9 ms (±4.23) | 0.43 × (0.33–0.47) **Infinite** | 0.45 × (0.36–0.49) **Infinite** | 0.32 × (0.30–0.36) **Infinite** | 15.6 × (15.2–19.0) **NetWasm AOT** |
| Ascending: main thread scripting (lower is better) | 2071 ms (±160) | 1999 ms (±149) | 2956 ms (±229) | 863 ms (±77.6) | 254 ms (±7.76) | 0.42 × (0.35–0.50) **Infinite** | 0.43 × (0.37–0.51) **Infinite** | 0.29 × (0.25–0.35) **Infinite** | 3.40 × (3.22–4.04) **NetWasm AOT** |
| Descending: main thread scripting (lower is better) | 2185 ms (±298) | 2122 ms (±253) | 2958 ms (±147) | 945 ms (±46.3) | 53.0 ms (±3.77) | 0.43 × (0.33–0.47) **Infinite** | 0.45 × (0.36–0.49) **Infinite** | 0.32 × (0.30–0.35) **Infinite** | 17.8 × (17.5–21.8) **NetWasm AOT** |

## sort-number - 1,000,000 rows

Click the "salary" column header (number column, unique-ish values) - first click sorts ascending (cold), second click descending. Measured from pointerdown to the end of the first frame committed with all visible rows sorted (and each row consistent: its cells belong to the same data row).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ascending: click to sorted rows painted (lower is better) | 781 ms (±4.18) | 1568 ms (±12.3) | 1980 ms (±188) | 223 ms (±8.10) | 172 ms (±0.86) | 0.29 × (0.27–0.30) **Infinite** | 0.14 × (0.14–0.15) **Infinite** | 0.11 × (0.09–0.12) **Infinite** | 1.30 × (1.24–1.36) **NetWasm AOT** |
| Ascending: click to settled (lower is better) | 781 ms (±4.18) | 1568 ms (±12.3) | 1980 ms (±188) | 228 ms (±9.76) | 172 ms (±0.86) | 0.29 × (0.29–0.31) **Infinite** | 0.15 × (0.14–0.16) **Infinite** | 0.12 × (0.10–0.12) **Infinite** | 1.33 × (1.31–1.44) **NetWasm AOT** |
| Descending: click to sorted rows painted (lower is better) | 1051 ms (±11.6) | 1577 ms (±177) | 1948 ms (±93.3) | 226 ms (±11.0) | 89.7 ms (±12.1) | 0.22 × (0.20–0.22) **Infinite** | 0.14 × (0.12–0.15) **Infinite** | 0.12 × (0.10–0.12) **Infinite** | 2.52 × (2.27–3.46) **NetWasm AOT** |
| Descending: click to settled (lower is better) | 1051 ms (±11.6) | 1577 ms (±177) | 1948 ms (±93.3) | 226 ms (±11.0) | 89.7 ms (±12.1) | 0.22 × (0.20–0.22) **Infinite** | 0.14 × (0.12–0.15) **Infinite** | 0.12 × (0.10–0.12) **Infinite** | 2.52 × (2.27–3.46) **NetWasm AOT** |
| Ascending: main thread scripting (lower is better) | 774 ms (±4.40) | 1561 ms (±12.0) | 1976 ms (±189) | 214 ms (±4.06) | 164 ms (±1.07) | 0.28 × (0.27–0.28) **Infinite** | 0.14 × (0.13–0.14) **Infinite** | 0.11 × (0.09–0.11) **Infinite** | 1.31 × (1.27–1.34) **NetWasm AOT** |
| Descending: main thread scripting (lower is better) | 1047 ms (±11.7) | 1572 ms (±177) | 1944 ms (±93.4) | 218 ms (±12.1) | 81.9 ms (±12.0) | 0.21 × (0.19–0.21) **Infinite** | 0.14 × (0.11–0.14) **Infinite** | 0.11 × (0.10–0.12) **Infinite** | 2.66 × (2.35–3.77) **NetWasm AOT** |

## scroll-jump - 1,000,000 rows

Programmatic jumps to 10 far-away scroll positions (like dragging the scrollbar thumb). Measured from setting scrollTop to the end of the first frame committed with the first and last visible rows showing the right content, at the right position.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Jump to rows painted (median of jumps) (lower is better) | 13.6 ms (±2.31) | 20.9 ms (±4.38) | 10.4 ms (±1.50) | 23.8 ms (±4.26) | 10.3 ms (±3.06) | 1.74 × (1.09–2.24) **MUI X** | 1.13 × (0.68–1.52) ≈ | 2.28 × (1.53–3.03) **TanStack** | 2.31 × (1.06–2.41) **NetWasm AOT** |
| Jump to rows painted (worst jump) (lower is better) | 17.2 ms (±2.69) | 29.0 ms (±8.67) | 12.1 ms (±1.95) | 26.1 ms (±4.42) | 15.9 ms (±2.94) | 1.52 × (1.07–2.16) **MUI X** | 0.90 × (0.47–1.12) ≈ | 2.15 × (1.46–2.89) **TanStack** | 1.64 × (1.15–2.38) **NetWasm AOT** |
| Jump to settled (median of jumps) (lower is better) | 13.6 ms (±2.31) | 20.9 ms (±4.38) | 10.4 ms (±1.50) | 23.8 ms (±4.26) | 10.3 ms (±3.06) | 1.74 × (1.09–2.24) **MUI X** | 1.13 × (0.68–1.52) ≈ | 2.28 × (1.53–3.03) **TanStack** | 2.31 × (1.06–2.41) **NetWasm AOT** |
| Main thread scripting (all jumps) (lower is better) | 98.7 ms (±14.0) | 155 ms (±32.4) | 72.5 ms (±10.4) | 142 ms (±25.4) | 48.8 ms (±7.77) | 1.44 × (0.99–1.83) ≈ | 0.92 × (0.52–1.12) ≈ | 1.97 × (1.35–2.65) **TanStack** | 2.92 × (1.74–3.48) **NetWasm AOT** |

## scroll-vertical - 1,000,000 rows

Wheel-scroll down 24000px at 8000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 99.5 % (±0.12) | 58.6 % (±0.20) | 99.7 % (±0.00) | 99.7 % (±0.00) | 99.4 % (±0.00) | 1.00 × (1.00–1.00) ≈ | 1.70 × (1.70–1.71) **Infinite** | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) **Infinite** |
| Frames presented without main-thread update (lower is better) | 0.55 % (±0.12) | 41.4 % (±0.20) | 0.28 % (±0.00) | 0.28 % (±0.00) | 0.56 % (±0.00) | 0.50 × (0.50–1.01) ≈ | 0.01 × (0.01–0.01) **Infinite** | 1.00 × (0.99–1.01) ≈ | 0.50 × (0.49–0.50) **Infinite** |
| Frames dropped (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread frame rate (rAF) (higher is better) | 59.7 fps (±0.15) | 59.7 fps (±0.00) | 60.0 fps (±0.00) | 60.0 fps (±0.00) | 60.0 fps (±0.00) | 1.01 × (1.00–1.01) ≈ | 1.01 × (1.01–1.01) **Infinite** | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ |
| p95 rAF frame interval (lower is better) | 16.8 ms (±0.04) | 16.7 ms (±0.05) | 16.7 ms (±0.05) | 16.7 ms (±0.05) | 16.7 ms (±0.00) | 0.99 × (0.99–1.00) ≈ | 1.00 × (0.99–1.01) ≈ | 1.00 × (0.99–1.01) ≈ | 1.00 × (1.00–1.01) ≈ |
| Worst rAF frame interval (lower is better) | 33.3 ms (±7.40) | 33.3 ms (±0.04) | 16.8 ms (±0.00) | 16.8 ms (±0.00) | 16.8 ms (±0.00) | 0.50 × (0.50–1.00) ≈ | 0.50 × (0.50–0.50) **Infinite** | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ |
| rAF intervals > 25ms (lower is better) | 0.54 % (±0.24) | 0.54 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | -0.54 (-0.54 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 300 ms (±4.06) | 455 ms (±23.2) | 279 ms (±18.6) | 363 ms (±11.6) | 189 ms (±1.08) | 1.21 × (1.19–1.30) **MUI X** | 0.80 × (0.77–0.88) **Infinite** | 1.30 × (1.22–1.47) **TanStack** | 1.92 × (1.88–2.04) **NetWasm AOT** |
| Main thread: layout (lower is better) | 31.9 ms (±0.99) | 45.6 ms (±3.20) | 64.2 ms (±8.76) | 36.8 ms (±1.24) | 89.8 ms (±2.31) | 1.15 × (1.12–1.24) **MUI X** | 0.81 × (0.71–0.87) **Infinite** | 0.57 × (0.47–0.67) **Infinite** | 0.41 × (0.40–0.44) **Infinite** |
| Main thread: style recalc (lower is better) | 19.1 ms (±1.08) | 119 ms (±2.14) | 66.6 ms (±4.38) | 104 ms (±3.28) | 26.1 ms (±1.06) | 5.41 × (4.97–5.83) **MUI X** | 0.87 × (0.84–0.92) **Infinite** | 1.55 × (1.38–1.67) **TanStack** | 3.97 × (3.71–4.18) **NetWasm AOT** |
| Main thread: all tasks (lower is better) | 703 ms (±15.1) | 908 ms (±19.8) | 737 ms (±45.4) | 742 ms (±22.7) | 861 ms (±7.93) | 1.05 × (1.04–1.13) **MUI X** | 0.82 × (0.80–0.87) **Infinite** | 1.01 × (0.95–1.13) ≈ | 0.86 × (0.85–0.92) **Infinite** |

## scroll-horizontal - 1,000,000 rows

Wheel-scroll right/left over all columns, 4 sweeps at 4000px/s (Input.synthesizeScrollGesture - real input pipeline, same gesture for every grid). Frame outcomes come from Chrome's compositor (PipelineReporter): "partial" = frame shown without the main thread's update, "dropped" = no new frame. rAF frame intervals and Long Animation Frames come from the page.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frames fully presented (higher is better) | 98.3 % (±0.39) | 98.2 % (±0.02) | 70.1 % (±0.41) | 98.3 % (±0.01) | 100 % (±0.00) | 1.00 × (1.00–1.01) ≈ | 1.00 × (1.00–1.00) **Infinite** | 1.40 × (1.39–1.42) **Infinite** | 0.98 × (0.98–0.98) **NetWasm AOT** |
| Frames presented without main-thread update (lower is better) | 1.75 % (±0.39) | 1.78 % (±0.02) | 29.9 % (±0.41) | 1.73 % (±0.01) | 0.00 % (±0.00) | 0.99 × (0.66–1.02) ≈ | 0.97 × (0.96–0.99) **Infinite** | 0.06 × (0.06–0.06) **Infinite** | +1.73 (+1.73 to +1.75) **NetWasm AOT** |
| Frames dropped (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread frame rate (rAF) (higher is better) | 60.0 fps (±0.21) | 60.0 fps (±0.00) | 60.0 fps (±0.00) | 60.0 fps (±0.00) | 60.0 fps (±0.00) | 1.00 × (1.00–1.01) ≈ | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) **Infinite** |
| p95 rAF frame interval (lower is better) | 16.8 ms (±0.04) | 16.8 ms (±0.05) | 16.7 ms (±0.04) | 16.7 ms (±0.05) | 16.7 ms (±0.05) | 0.99 × (0.99–1.00) ≈ | 0.99 × (0.99–1.00) ≈ | 1.00 × (0.99–1.01) ≈ | 1.00 × (0.99–1.01) ≈ |
| Worst rAF frame interval (lower is better) | 16.8 ms (±7.38) | 16.8 ms (±0.00) | 16.8 ms (±0.00) | 16.8 ms (±0.00) | 16.8 ms (±0.00) | 1.00 × (0.50–1.00) ≈ | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) **Infinite** |
| rAF intervals > 25ms (lower is better) | 0.00 % (±0.36) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (-0.81 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Long animation frames: total blocking (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ |
| Main thread: scripting (lower is better) | 278 ms (±9.46) | 219 ms (±5.39) | 170 ms (±25.8) | 130 ms (±4.01) | 127 ms (±3.38) | 0.47 × (0.45–0.50) **Infinite** | 0.59 × (0.57–0.62) **Infinite** | 0.76 × (0.69–1.01) ≈ | 1.02 × (0.97–1.07) ≈ |
| Main thread: layout (lower is better) | 30.6 ms (±0.85) | 37.6 ms (±1.07) | 37.7 ms (±7.10) | 7.83 ms (±0.22) | 59.1 ms (±2.63) | 0.26 × (0.24–0.26) **Infinite** | 0.21 × (0.20–0.22) **Infinite** | 0.21 × (0.17–0.26) **Infinite** | 0.13 × (0.12–0.14) **Infinite** |
| Main thread: style recalc (lower is better) | 10.5 ms (±0.36) | 25.2 ms (±0.64) | 13.1 ms (±2.22) | 39.4 ms (±1.02) | 30.8 ms (±4.33) | 3.75 × (3.56–3.91) **MUI X** | 1.57 × (1.50–1.62) **AG Grid** | 3.01 × (2.61–3.96) **TanStack** | 1.28 × (1.02–1.36) **NetWasm AOT** |
| Main thread: all tasks (lower is better) | 446 ms (±15.7) | 430 ms (±10.3) | 372 ms (±52.4) | 349 ms (±12.0) | 468 ms (±2.82) | 0.78 × (0.74–0.83) **Infinite** | 0.81 × (0.78–0.86) **Infinite** | 0.94 × (0.83–1.16) ≈ | 0.75 × (0.72–0.79) **Infinite** |

## correctness-vertical - 1,000,000 rows

Same kind of vertical wheel gesture, faster (20000px/s). After every painted frame, samples points across the body and checks the cell there is the one that should be there for the current scroll position: "blank" = no cell, "wrong" = a cell for another row/column (stale content, or position lagging behind the scroll). This is the main thread's view of the frame; it reads layout, so it is never combined with the timing passes.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Blank samples (lower is better) | 0.00 % (±0.00) | 1.82 % (±0.91) | 2.56 % (±0.49) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ |
| Wrong/stale samples (lower is better) | 0.00 % (±0.00) | 0.00 % (±0.00) | 0.00 % (±0.00) | 47.4 % (±0.39) | 0.00 % (±0.00) | +47.4 (+47.1 to +48.0) **MUI X** | +47.4 (+47.1 to +48.0) **AG Grid** | +47.4 (+47.1 to +48.0) **TanStack** | +47.4 (+47.1 to +48.0) **NetWasm AOT** |
| Frames with any blank/wrong sample (lower is better) | 0.00 % (±0.00) | 9.09 % (±4.57) | 12.8 % (±2.43) | 91.1 % (±0.64) | 0.00 % (±0.00) | +91.1 (+91.1 to +92.3) **MUI X** | 10.0 × (4.68–10.3) **AG Grid** | 7.11 × (6.46–10.3) **TanStack** | +91.1 (+91.1 to +92.3) **NetWasm AOT** |
| Worst frame: correct samples (higher is better) | 100 % (±0.00) | 80.0 % (±0.00) | 80.0 % (±0.00) | 25.3 % (±10.6) | 100 % (±0.00) | 0.25 × (0.03–0.29) **MUI X** | 0.32 × (0.04–0.37) **AG Grid** | 0.32 × (0.04–0.37) **TanStack** | 0.25 × (0.03–0.29) **NetWasm AOT** |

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
| Captured frames with blank rows (lower is better) | 66.2 % (±2.60) | 5.41 % (±3.75) | 62.2 % (±1.28) | 0.00 % (±0.00) | 0.00 % (±1.21) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 (-2.70 to 0.00) ≈ |
| Blank body area (avg over frames) (lower is better) | 6.99 % (±0.68) | 0.80 % (±0.76) | 5.68 % (±0.36) | 0.00 % (±0.00) | 0.00 % (±0.12) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 (-0.22 to 0.00) ≈ |
| Worst frame: blank rows (lower is better) | 7.00 rows (±4.27) | 7.00 rows (±2.88) | 3.00 rows (±1.10) | 0.00 rows (±0.00) | 0.00 rows (±1.41) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 (-3.00 to 0.00) ≈ |
| Captured frames (higher is better) | 74.0 (±0.00) | 74.0 (±0.00) | 74.0 (±0.45) | 74.0 (±0.00) | 74.0 (±0.00) | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.00) ≈ | 1.00 × (1.00–1.01) ≈ | 1.00 × (1.00–1.00) ≈ |

## updates-low - 1,000,000 rows

Live updates, low frequency. The grid shows the rows in the order of the data. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 229 ms (±11.5) | 63.6 ms (±8.39) | 178 ms (±23.0) | 147 ms (±14.9) | 12.0 ms (±2.64) | 0.64 × (0.61–0.79) **Infinite** | 2.32 × (2.29–3.30) **AG Grid** | 0.83 × (0.66–1.02) ≈ | 12.3 × (9.42–16.0) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 253 ms (±18.3) | 64.3 ms (±1.19) | 234 ms (±21.7) | 163 ms (±38.4) | 16.6 ms (±2.37) | 0.64 × (0.58–0.98) **Infinite** | 2.53 × (2.42–3.85) **AG Grid** | 0.70 × (0.58–1.06) ≈ | 9.77 × (9.27–14.9) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 229 ms (±11.5) | 63.6 ms (±8.39) | 178 ms (±23.0) | 147 ms (±14.9) | 12.0 ms (±2.64) | 0.64 × (0.61–0.79) **Infinite** | 2.32 × (2.29–3.30) **AG Grid** | 0.83 × (0.66–1.02) ≈ | 12.3 × (9.42–16.0) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.16 ms (±0.04) | 1.32 ms (±0.03) | 1.36 ms (±0.09) | 1.00 ms (±0.06) | 2.81 ms (±0.67) | 0.86 × (0.80–0.96) **Infinite** | 0.76 × (0.75–0.85) **Infinite** | 0.73 × (0.65–0.83) **Infinite** | 0.35 × (0.24–0.40) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.48 ms (±0.05) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.46 ms (±0.11) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1161 ms (±36.8) | 354 ms (±25.6) | 938 ms (±80.9) | 751 ms (±95.1) | 71.2 ms (±12.8) | 0.65 × (0.62–0.83) **Infinite** | 2.12 × (2.08–2.72) **AG Grid** | 0.80 × (0.68–1.03) ≈ | 10.6 × (8.90–14.6) **NetWasm AOT** |

## updates-low-sorted - 1,000,000 rows

Live updates, low frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 892 ms (±38.7) | 2055 ms (±181) | 2327 ms (±139) | 238 ms (±9.43) | 20.4 ms (±4.32) | 0.27 × (0.25–0.29) **Infinite** | 0.12 × (0.10–0.13) **Infinite** | 0.10 × (0.09–0.11) **Infinite** | 11.7 × (9.86–16.2) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 926 ms (±80.4) | 2437 ms (±225) | 2391 ms (±362) | 279 ms (±17.7) | 25.3 ms (±3.29) | 0.30 × (0.26–0.32) **Infinite** | 0.11 × (0.10–0.14) **Infinite** | 0.12 × (0.09–0.12) **Infinite** | 11.0 × (9.88–15.4) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 892 ms (±38.7) | 2055 ms (±181) | 2327 ms (±139) | 238 ms (±9.43) | 20.4 ms (±4.32) | 0.27 × (0.25–0.29) **Infinite** | 0.12 × (0.10–0.13) **Infinite** | 0.10 × (0.09–0.11) **Infinite** | 11.7 × (9.86–16.2) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.96 ms (±0.04) | 1.97 ms (±0.06) | 2.33 ms (±0.12) | 2.95 ms (±0.15) | 6.06 ms (±1.21) | 1.50 × (1.44–1.63) **MUI X** | 1.50 × (1.44–1.63) **AG Grid** | 1.27 × (1.13–1.37) **TanStack** | 0.49 × (0.44–0.74) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 1.81 ms (±0.04) | 3.06 ms (±0.11) | 1.65 ms (±0.07) | 0.00 ms (±0.00) | 2.56 ms (±0.49) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 4473 ms (±215) | 10945 ms (±958) | 11322 ms (±957) | 1239 ms (±54.5) | 110 ms (±20.3) | 0.28 × (0.25–0.30) **Infinite** | 0.11 × (0.10–0.13) **Infinite** | 0.11 × (0.10–0.12) **Infinite** | 11.2 × (9.82–15.7) **NetWasm AOT** |

## updates-low-filtered - 1,000,000 rows

Live updates, low frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 335 ms (±31.7) | 129 ms (±6.13) | 498 ms (±9.82) | 131 ms (±5.39) | 17.7 ms (±3.85) | 0.39 × (0.33–0.42) **Infinite** | 1.02 × (0.95–1.14) ≈ | 0.26 × (0.25–0.28) **Infinite** | 7.44 × (6.94–12.6) **NetWasm AOT** |
| Update to rows painted (worst update) (lower is better) | 356 ms (±42.2) | 136 ms (±7.27) | 565 ms (±18.4) | 161 ms (±6.51) | 19.2 ms (±3.53) | 0.45 × (0.36–0.46) **Infinite** | 1.18 × (1.08–1.30) **AG Grid** | 0.28 × (0.26–0.30) **Infinite** | 8.39 × (7.36–12.2) **NetWasm AOT** |
| Update to settled (median of updates) (lower is better) | 335 ms (±31.7) | 129 ms (±6.13) | 498 ms (±9.82) | 131 ms (±5.77) | 17.7 ms (±3.85) | 0.39 × (0.33–0.42) **Infinite** | 1.02 × (0.95–1.14) ≈ | 0.26 × (0.25–0.28) **Infinite** | 7.44 × (6.94–12.6) **NetWasm AOT** |
| Main thread: layout (all updates) (lower is better) | 1.76 ms (±0.13) | 1.71 ms (±0.06) | 1.45 ms (±0.06) | 1.48 ms (±0.05) | 4.35 ms (±1.04) | 0.84 × (0.76–0.92) **Infinite** | 0.87 × (0.82–0.92) **Infinite** | 1.03 × (0.96–1.09) ≈ | 0.34 × (0.32–0.61) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.87 ms (±0.05) | 0.74 ms (±0.03) | 0.46 ms (±0.02) | 0.12 ms (±0.01) | 0.74 ms (±0.20) | 0.14 × (0.13–0.15) **Infinite** | 0.16 × (0.15–0.17) **Infinite** | 0.26 × (0.24–0.28) **Infinite** | 0.16 × (0.13–0.27) **Infinite** |
| Main thread: all tasks (all updates) (lower is better) | 1669 ms (±156) | 644 ms (±32.9) | 2448 ms (±49.1) | 695 ms (±22.2) | 90.5 ms (±19.9) | 0.42 × (0.34–0.42) **Infinite** | 1.08 × (0.99–1.15) ≈ | 0.28 × (0.27–0.29) **Infinite** | 7.68 × (6.95–12.4) **NetWasm AOT** |

## updates-low-grouped - 1,000,000 rows

Live updates, low frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. 5 updates of 1,000 random rows each, one at a time: each update is sent 500 ms after the previous one is painted. An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. Measured from sending the update to the end of the first frame committed with the viewport showing it (the right rows, with the new values, in the right order).

| Metric | TanStack median (sd) | Infinite median (sd) | Infinite vs TanStack |
|---|---:|---:|---:|
| Update to rows painted (median of updates) (lower is better) | 649 ms (±6.38) | 372 ms (±6.77) | 0.57 × (0.56–0.59) **Infinite** |
| Update to rows painted (worst update) (lower is better) | 780 ms (±26.3) | 392 ms (±20.6) | 0.50 × (0.47–0.56) **Infinite** |
| Update to settled (median of updates) (lower is better) | 649 ms (±6.38) | 372 ms (±6.77) | 0.57 × (0.56–0.59) **Infinite** |
| Main thread: layout (all updates) (lower is better) | 0.75 ms (±0.01) | 0.65 ms (±0.01) | 0.86 × (0.84–0.89) **Infinite** |
| Main thread: style recalc (all updates) (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (all updates) (lower is better) | 3489 ms (±40.3) | 1965 ms (±47.9) | 0.56 × (0.55–0.59) **Infinite** |

## updates-high - 1,000,000 rows

Live updates, high frequency. The grid shows the rows in the order of the data. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 356 ms (±25.5) | 46.8 ms (±15.6) | 349 ms (±49.8) | 269 ms (±72.9) | 19.7 ms (±6.98) | 0.75 × (0.47–1.03) ≈ | 5.74 × (3.07–7.81) **AG Grid** | 0.77 × (0.48–1.05) ≈ | 13.6 × (8.50–40.1) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 235 ms (±41.7) | 32.0 ms (±1.85) | 201 ms (±6.28) | 137 ms (±32.7) | 16.3 ms (±0.97) | 0.59 × (0.42–0.81) **Infinite** | 4.29 × (3.58–5.91) **AG Grid** | 0.68 × (0.57–0.94) **Infinite** | 8.43 × (7.02–12.4) **NetWasm AOT** |
| Frames committed per second (higher is better) | 7.82 fps (±1.04) | 29.7 fps (±1.19) | 5.52 fps (±0.08) | 13.7 fps (±2.44) | 60.0 fps (±0.04) | 1.74 × (1.26–2.46) **Infinite** | 0.46 × (0.33–0.52) **AG Grid** | 2.47 × (1.79–2.78) **Infinite** | 0.23 × (0.17–0.26) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 264 ms (±48.8) | 37.5 ms (±1.86) | 254 ms (±9.25) | 159 ms (±38.6) | 23.8 ms (±0.92) | 0.60 × (0.43–0.86) **Infinite** | 4.25 × (3.73–6.08) **AG Grid** | 0.63 × (0.55–0.90) **Infinite** | 6.70 × (5.88–9.59) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 288 ms (±42.4) | 95.5 ms (±7.46) | 267 ms (±9.24) | 175 ms (±38.7) | 25.7 ms (±0.89) | 0.61 × (0.46–0.87) **Infinite** | 1.83 × (1.69–2.66) **AG Grid** | 0.65 × (0.61–0.94) **Infinite** | 6.79 × (6.29–9.79) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 3060 ms (±138) | 6.34 ms (±4.30) | 3106 ms (±40.0) | 2642 ms (±315) | 0.00 ms (±0.00) | 0.86 × (0.76–1.03) ≈ | 417 × (185–622) **AG Grid** | 0.85 × (0.78–1.01) ≈ | +2642 (+2417 to +3142) **NetWasm AOT** |
| Main thread: layout (lower is better) | 2.55 ms (±0.20) | 27.7 ms (±1.55) | 5.84 ms (±0.12) | 5.71 ms (±0.59) | 105 ms (±3.62) | 2.24 × (1.87–2.70) **MUI X** | 0.21 × (0.17–0.22) **Infinite** | 0.98 × (0.82–1.07) ≈ | 0.05 × (0.05–0.06) **Infinite** |
| Main thread: style recalc (lower is better) | 0.85 ms (±0.09) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 16.0 ms (±2.04) | 0.00 × (0.00–0.00) **Infinite** | 0.00 (0.00 to 0.00) ≈ | 0.00 (0.00 to 0.00) ≈ | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 4336 ms (±25.6) | 4014 ms (±12.2) | 4330 ms (±52.0) | 4249 ms (±72.8) | 972 ms (±23.6) | 0.98 × (0.96–1.00) ≈ | 1.06 × (1.03–1.08) **AG Grid** | 0.98 × (0.96–1.00) ≈ | 4.37 × (4.18–4.49) **NetWasm AOT** |

## updates-high-sorted - 1,000,000 rows

Live updates, high frequency. The grid shows sorted by salary, highest first - the updates change the salaries, so rows move. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1241 ms (±306) | 2281 ms (±341) | 2688 ms (±377) | 299 ms (±49.1) | 18.9 ms (±6.74) | 0.24 × (0.16–0.28) **Infinite** | 0.13 × (0.10–0.15) **Infinite** | 0.11 × (0.08–0.13) **Infinite** | 15.8 × (9.89–41.1) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 848 ms (±68.5) | 1950 ms (±139) | 2153 ms (±126) | 201 ms (±18.7) | 15.6 ms (±0.76) | 0.24 × (0.20–0.28) **Infinite** | 0.10 × (0.09–0.12) **Infinite** | 0.09 × (0.08–0.11) **Infinite** | 12.9 × (12.3–15.6) **NetWasm AOT** |
| Frames committed per second (higher is better) | 1.72 fps (±0.17) | 0.48 fps (±0.02) | 0.45 fps (±0.02) | 8.17 fps (±0.68) | 59.9 fps (±0.18) | 4.74 × (4.39–5.99) **Infinite** | 17.1 × (15.9–19.1) **Infinite** | 18.2 × (16.9–21.0) **Infinite** | 0.14 × (0.13–0.15) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 951 ms (±74.3) | 3844 ms (±242) | 2341 ms (±129) | 237 ms (±27.4) | 24.2 ms (±0.51) | 0.25 × (0.21–0.30) **Infinite** | 0.06 × (0.05–0.07) **Infinite** | 0.10 × (0.09–0.12) **Infinite** | 9.80 × (9.12–11.6) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 960 ms (±88.0) | 4015 ms (±260) | 2359 ms (±127) | 250 ms (±35.1) | 26.4 ms (±1.06) | 0.26 × (0.22–0.34) **Infinite** | 0.06 × (0.05–0.08) **Infinite** | 0.11 × (0.10–0.14) **Infinite** | 9.44 × (8.77–12.4) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 4887 ms (±307) | 6042 ms (±340) | 6511 ms (±377) | 3223 ms (±90.2) | 0.00 ms (±0.00) | 0.66 × (0.58–0.69) **Infinite** | 0.53 × (0.47–0.56) **Infinite** | 0.50 × (0.44–0.52) **Infinite** | +3223 (+3153 to +3370) **NetWasm AOT** |
| Main thread: layout (lower is better) | 1.56 ms (±0.06) | 1.28 ms (±0.04) | 1.74 ms (±0.05) | 10.1 ms (±0.29) | 123 ms (±3.24) | 6.46 × (5.93–6.80) **MUI X** | 7.90 × (7.57–8.32) **AG Grid** | 5.79 × (5.59–6.10) **TanStack** | 0.08 × (0.08–0.09) **Infinite** |
| Main thread: style recalc (lower is better) | 1.31 ms (±0.04) | 1.68 ms (±0.06) | 1.09 ms (±0.02) | 0.00 ms (±0.00) | 37.1 ms (±1.58) | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** | 0.00 × (0.00–0.00) **Infinite** |
| Main thread: all tasks (lower is better) | 5222 ms (±306) | 6255 ms (±341) | 6670 ms (±377) | 4279 ms (±49.5) | 1366 ms (±101) | 0.82 × (0.73–0.84) **Infinite** | 0.68 × (0.61–0.69) **Infinite** | 0.64 × (0.57–0.65) **Infinite** | 3.13 × (2.71–3.22) **NetWasm AOT** |

## updates-high-filtered - 1,000,000 rows

Live updates, high frequency. The grid shows filtered to a salary of at least 115,000 (about half of the rows) - the updates change the salaries, so rows go in and out of the filter. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | MUI X median (sd) | AG Grid median (sd) | TanStack median (sd) | Infinite median (sd) | NetWasm AOT median (sd) | Infinite vs MUI X | Infinite vs AG Grid | Infinite vs TanStack | Infinite vs NetWasm AOT |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 598 ms (±153) | 134 ms (±24.3) | 762 ms (±213) | 206 ms (±40.5) | 19.6 ms (±1.56) | 0.35 × (0.25–0.68) **Infinite** | 1.54 × (1.07–2.10) **AG Grid** | 0.27 × (0.19–0.48) **Infinite** | 10.5 × (7.69–12.9) **NetWasm AOT** |
| Update delay, p95 (lower is better) | 311 ms (±10.5) | 91.3 ms (±6.61) | 513 ms (±24.1) | 105 ms (±8.72) | 15.9 ms (±0.49) | 0.34 × (0.30–0.37) **Infinite** | 1.15 × (1.01–1.27) **AG Grid** | 0.21 × (0.18–0.23) **Infinite** | 6.62 × (5.78–7.16) **NetWasm AOT** |
| Frames committed per second (higher is better) | 4.81 fps (±0.13) | 10.4 fps (±0.57) | 1.99 fps (±0.09) | 16.2 fps (±1.51) | 60.0 fps (±0.02) | 3.37 × (3.00–3.85) **Infinite** | 1.55 × (1.38–1.79) **Infinite** | 8.13 × (7.22–9.29) **Infinite** | 0.27 × (0.24–0.31) **NetWasm AOT** |
| Gap between frames, p95 (lower is better) | 358 ms (±22.7) | 109 ms (±8.38) | 594 ms (±32.5) | 130 ms (±10.1) | 22.7 ms (±0.89) | 0.36 × (0.31–0.38) **Infinite** | 1.19 × (1.02–1.31) **AG Grid** | 0.22 × (0.18–0.23) **Infinite** | 5.73 × (4.92–6.05) **NetWasm AOT** |
| Longest gap between frames (lower is better) | 430 ms (±10.0) | 200 ms (±7.02) | 619 ms (±44.0) | 160 ms (±7.35) | 25.9 ms (±1.45) | 0.37 × (0.34–0.39) **Infinite** | 0.80 × (0.73–0.84) **Infinite** | 0.26 × (0.23–0.28) **Infinite** | 6.18 × (5.68–6.96) **NetWasm AOT** |
| Long tasks: total blocking time (lower is better) | 3737 ms (±128) | 1898 ms (±127) | 4280 ms (±203) | 2254 ms (±119) | 0.00 ms (±0.00) | 0.60 × (0.55–0.64) **Infinite** | 1.19 × (1.04–1.22) **AG Grid** | 0.53 × (0.47–0.57) **Infinite** | +2254 (+2060 to +2325) **NetWasm AOT** |
| Main thread: layout (lower is better) | 3.89 ms (±0.14) | 10.6 ms (±0.18) | 2.66 ms (±0.14) | 8.51 ms (±0.30) | 104 ms (±3.77) | 2.19 × (2.09–2.35) **MUI X** | 0.80 × (0.77–0.84) **Infinite** | 3.20 × (3.02–3.53) **TanStack** | 0.08 × (0.08–0.09) **Infinite** |
| Main thread: style recalc (lower is better) | 1.34 ms (±0.06) | 2.05 ms (±0.18) | 0.70 ms (±0.06) | 0.68 ms (±0.03) | 15.6 ms (±2.05) | 0.51 × (0.47–0.54) **Infinite** | 0.33 × (0.29–0.36) **Infinite** | 0.98 × (0.92–1.14) ≈ | 0.04 × (0.04–0.06) **Infinite** |
| Main thread: all tasks (lower is better) | 4579 ms (±153) | 4108 ms (±24.1) | 4750 ms (±214) | 4206 ms (±43.7) | 979 ms (±56.1) | 0.92 × (0.90–0.98) **Infinite** | 1.02 × (1.00–1.03) **AG Grid** | 0.89 × (0.85–0.95) **Infinite** | 4.30 × (3.83–4.39) **NetWasm AOT** |

## updates-high-grouped - 1,000,000 rows

Live updates, high frequency. The grid shows grouped by department (10 collapsed groups), with the sum of the salaries of each group - the updates change the salaries, so the sums change. A feed of 50 updates a second, of 100 random rows each, for 4 s (200 updates). An update changes salary, bonus, hours, score (by up to ±1%) in new copies of the rows: random rows, plus all the rows in the viewport, so that every update changes what is on screen. Every grid gets the same updates, through the API it documents for changing rows. The page hands the grid the updates once per animation frame: all the ones that arrived since the previous frame, as one update - so a grid that keeps the main thread busy gets them later, and more at once. "Lag at the end" = from the arrival of the last update to the end of the first frame committed with the viewport showing it. "Update delay" = from the arrival of an update to the frame that hands it to the grid. Frames, gaps and blocking time come from the trace, from the first update until the last one is painted: the frames the main thread committed, and the part over 50 ms of every task.

| Metric | TanStack median (sd) | Infinite median (sd) | Infinite vs TanStack |
|---|---:|---:|---:|
| Lag at the end: last update to painted (lower is better) | 1160 ms (±216) | 612 ms (±118) | 0.53 × (0.38–0.73) **Infinite** |
| Update delay, p95 (lower is better) | 807 ms (±107) | 379 ms (±36.4) | 0.47 × (0.39–0.56) **Infinite** |
| Frames committed per second (higher is better) | 1.31 fps (±0.10) | 4.38 fps (±0.57) | 3.35 × (2.72–3.79) **Infinite** |
| Gap between frames, p95 (lower is better) | 897 ms (±123) | 448 ms (±43.4) | 0.50 × (0.41–0.59) **Infinite** |
| Longest gap between frames (lower is better) | 905 ms (±151) | 477 ms (±57.4) | 0.53 × (0.40–0.64) **Infinite** |
| Long tasks: total blocking time (lower is better) | 4834 ms (±215) | 3997 ms (±96.9) | 0.83 × (0.79–0.88) **Infinite** |
| Main thread: layout (lower is better) | 1.12 ms (±0.06) | 1.53 ms (±0.07) | 1.36 × (1.25–1.51) **TanStack** |
| Main thread: style recalc (lower is better) | 0.00 ms (±0.00) | 0.00 ms (±0.00) | 0.00 (0.00 to 0.00) ≈ |
| Main thread: all tasks (lower is better) | 5141 ms (±216) | 4596 ms (±118) | 0.89 × (0.84–0.94) **Infinite** |
