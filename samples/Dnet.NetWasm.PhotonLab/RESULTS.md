# Photon Lab · browser comparison

12 December 2026 · Apple M5 Pro · arm64 · Darwin 27.0.0 · Playwright headless · Chromium 149.0.7827.55 and WebKit 26.5

Source revision `787cd6cb05479cb797c6fe0800e15c7ef96cce81`. The [measurement protocol](METHODOLOGY.md) defines the scope and reproduction steps. The browsers loaded matching JavaScript and WASM assets. The two builds were the published npm Photon 0.3.3 Rust/WASM module and Dnet.Photon compiled with NetWasm AOT 0.16.1. The C# port uses SIMD and different algorithms, bindings and memory strategies. The Rust package has no SIMD. This experiment measures the two implementations as configured. It cannot establish a general advantage for a programming language or predict whole-editor speed.

## Timing with transfers

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 104 | 96 | 0 | 8 | 38 | 6 | 1.836× |
| WebKit · Dolomitas | 111 | 100 | 6 | 5 | 31 | 6 | 1.786× |
| Chromium · RGBA | 100 | 81 | 0 | 19 | 42 | 6 | 1.581× |
| WebKit · RGBA | 84 | 59 | 3 | 22 | 58 | 6 | 1.571× |

## Operation timing

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 77 | 71 | 0 | 6 | 65 | 6 | 1.869× |
| WebKit · Dolomitas | 87 | 72 | 9 | 6 | 55 | 6 | 1.846× |
| Chromium · RGBA | 75 | 64 | 0 | 11 | 67 | 6 | 1.567× |
| WebKit · RGBA | 76 | 53 | 5 | 18 | 66 | 6 | 1.558× |

Each row covers the same 148 exported names. Each measured function starts with one warm-up per available engine followed by ten rounds, alternating order. Each block contains the same number of calls for both engines. One session was run per browser and input, sequentially. Results include all eligible functions, including close timings. A higher Rust/C# ratio favours C#. The median of function ratios weights each name equally.

A function needs exact agreement and a median block of at least 5 ms in both engines for the chosen metric. A difference within 0.1 ms per call or 5% of the smaller median, whichever is larger, counts as close. Short blocks are shown separately. Six functions are outside the ranking for correctness or API reasons. The eligible set can differ by browser and metric. The margins are descriptive and do not imply statistical significance.

## Sensitivity to short calls

Require at least 5 ms **per call** for both engines in both browsers with transfers. Compare exactly the same function names within each row. This is a sensitivity check on a smaller subset.

| Input | Common functions | Chromium Rust/C# | WebKit Rust/C# |
|---|---:|---:|---:|
| Dolomitas 1672 × 941 | 63 | 1.841× | 1.786× |
| Synthetic RGBA 641 × 479 | 19 | 2.488× | 2.623× |

## Correctness

Every suite had 144 byte-exact functions, one valid oil tie case, three separate checks and zero unexpected mismatches or execution errors. The following counts are measured call pairs or separate checks. They exclude warm-up calls. Different batch sizes explain why the counts vary.

| Browser and input | Total checks | Exact | Valid oil ties | Separate checks |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 4,110 | 4,070 | 10 | 30 |
| WebKit · Dolomitas | 4,250 | 4,210 | 10 | 30 |
| Chromium · RGBA | 18,160 | 18,120 | 10 | 30 |
| WebKit · RGBA | 17,320 | 17,280 | 10 | 30 |

Rust trapped when probing pink_noise and add_noise_rand and discarded the output of selective_greyscale. Those C# calls were checked against references. The 144 exact functions include the startup text and the immediate bytes of to_image_data. Both are excluded from the timing ranking. An earlier isolated control found that the Rust ImageData could alias WASM memory and change on the next call. The C# snapshots retained their bytes. Immediate parity does not guarantee independent storage.

## Limits and audit trail

The supplied Dolomitas photo was also used for optimisation. The second input is a generated RGBA test pattern. Two inputs and one machine cannot characterise real workload distributions. Browser clocks, thermal state, garbage collection, fixed function order and other machine activity can affect observations. There are no independent session-level confidence intervals. The revised total includes explicit cleanup, so comparisons to prior releases require a new run under the same protocol.

In the accompanying Photon-Lab-evidence.zip archive, the four numbered CSV files contain round-level observations. The corresponding JSON files record browser versions, start and end times in UTC, captured resource digests and UI summaries. functions.csv lists every function and metric including exclusions. results.json includes the sensitivity subsets. Run `python3 analyze.py .` inside the extracted folder to verify the arithmetic independently. The paired check histogram is repeated on both engine rows and counted once. Raw images are not reconstructed by the Python script. Rerun the browser suite to check pixels.

The later UI wording adjustment only changes singular and plural labels. The source archive corresponds to the measured revision. A clean Release build of that archive produced the same C# WASM SHA-256 digest as all four captures.
