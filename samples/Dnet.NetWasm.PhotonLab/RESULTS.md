# Photon Lab · browser comparison

12 December 2026 · Apple M5 Pro · arm64 · Darwin 27.0.0 · Playwright headless · Chromium 149.0.7827.55 and WebKit 26.5

Source revision `84db967a85a2498a318f2ff24e00babf06c2a2cd`. The [measurement protocol](METHODOLOGY.md) defines the scope and reproduction steps. The browsers loaded matching JavaScript and WASM assets. The two builds were the published npm Photon 0.3.3 Rust/WASM module and Dnet.Photon compiled with NetWasm AOT 0.16.1. The C# port uses SIMD and different algorithms, bindings and memory strategies. The Rust package has no SIMD. This experiment measures the two implementations as configured. It cannot establish a general advantage for a programming language or predict whole-editor speed.

## Timing with transfers

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 100 | 97 | 0 | 3 | 42 | 6 | 2.526× |
| WebKit · Dolomitas | 123 | 118 | 1 | 4 | 19 | 6 | 2.727× |
| Chromium · RGBA | 94 | 85 | 0 | 9 | 48 | 6 | 2.528× |
| WebKit · RGBA | 85 | 77 | 0 | 8 | 57 | 6 | 3.000× |

## Operation timing

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 75 | 75 | 0 | 0 | 67 | 6 | 3.259× |
| WebKit · Dolomitas | 79 | 71 | 4 | 4 | 63 | 6 | 3.583× |
| Chromium · RGBA | 73 | 68 | 0 | 5 | 69 | 6 | 3.265× |
| WebKit · RGBA | 72 | 65 | 0 | 7 | 70 | 6 | 2.800× |

Each row covers the same 148 exported names. Each measured function starts with one warm-up per available engine followed by ten rounds, alternating order. Each block contains the same number of calls for both engines. One session was run per browser and input, sequentially. Results include all eligible functions, including close timings. A higher Rust/C# ratio favours C#. The median of function ratios weights each name equally.

A function needs exact agreement and a median block of at least 5 ms in both engines for the chosen metric. A difference within 0.1 ms per call or 5% of the smaller median, whichever is larger, counts as close. Short blocks are shown separately. Six functions are outside the ranking for correctness or API reasons. The eligible set can differ by browser and metric. The margins are descriptive and do not imply statistical significance.

## Sensitivity to short calls

Require at least 5 ms **per call** for both engines in both browsers with transfers. Compare exactly the same function names within each row. This is a sensitivity check on a smaller subset.

| Input | Common functions | Chromium Rust/C# | WebKit Rust/C# |
|---|---:|---:|---:|
| Dolomitas 1672 × 941 | 49 | 2.400× | 2.727× |
| Synthetic RGBA 641 × 479 | 18 | 4.081× | 4.275× |

## Correctness

Every suite had 144 byte-exact functions, one valid oil tie case, three separate checks and zero unexpected mismatches or execution errors. The following counts are measured call pairs or separate checks. They exclude warm-up calls. Different batch sizes explain why the counts vary.

| Browser and input | Total checks | Exact | Valid oil ties | Separate checks |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 4,320 | 4,280 | 10 | 30 |
| WebKit · Dolomitas | 4,400 | 4,360 | 10 | 30 |
| Chromium · RGBA | 20,200 | 20,160 | 10 | 30 |
| WebKit · RGBA | 17,800 | 17,760 | 10 | 30 |

The Rust build trapped on `pink_noise` and `add_noise_rand` and discarded the output of `selective_greyscale`. The lab checked the C# results for these three functions against separate references. The 144 exact matches include `run` and `to_image_data`. Both are excluded from the timing ranking because startup work differs and matching bytes on return do not establish equal buffer lifetimes.

## Scope

The four sessions used two inputs on one machine. Both inputs were available during development. Browser clocks, thermal state, garbage collection and system load can affect the measurements. The [measurement protocol](METHODOLOGY.md) explains how to reproduce the runs and verify the exported data.
