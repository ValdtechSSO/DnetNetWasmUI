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

## Comparison with the earlier C# build

The earlier session used revision `787cd6cb05479cb797c6fe0800e15c7ef96cce81` on the same machine and browser versions. The timing scripts, images and Rust build had identical hashes. The UI had received a wording correction to plural labels between sessions. The Lab's uncompressed C# WASM module grew from 807,271 to 812,423 bytes (+0.64%). The new code uses SIMD for RGBA convolution, channel operations and PNG Sub/Up reconstruction. Perceptual colour conversion uses a lookup table with a fallback near rounding boundaries and a 64 KiB cache per LCH or HSLuv call for images with at least 4,096 pixels. The cache is empty at the start of each call. Base64 conversion itself is unchanged.

**Fixed sets including transfers.** Each row includes only functions that passed the specified 5 ms threshold in both engines, both browsers and both sessions. Call refers to the median block divided by its call count. Each column gives the median Rust/C# time ratio. The different thresholds answer different questions. A faster function can leave a set by falling below its threshold.

| Input | Threshold | Names | Chromium prior | Chromium new | WebKit prior | WebKit new |
|---|---|---:|---:|---:|---:|---:|
| Dolomitas | Block | 93 | 1.841× | 2.544× | 1.800× | 2.773× |
| Dolomitas | Call | 49 | 1.930× | 2.400× | 1.869× | 2.727× |
| RGBA | Block | 73 | 1.542× | 3.168× | 1.571× | 3.444× |
| RGBA | Call | 18 | 2.505× | 4.081× | 2.636× | 4.275× |

**Selected C# medians on Dolomitas, in ms per call including transfers.** These examples illustrate the affected paths and include Base64 as a control. The separate sessions may differ in clock resolution, batch sizes, system load and thermal state. Small changes should be treated as inconclusive. The PNG change targets reconstruction of Sub and Up scanlines. On Dolomitas, C# base64_to_image was slower in Chromium and unchanged in WebKit compared to the earlier session. The measurements do not show an overall PNG decoding speedup. The complete base64_to_image path includes Base64 conversion, inflation, other filters and transfers. Its time can vary even when the affected code is unchanged. The full changes.csv also lists short blocks and excluded functions for inspection.

| Function | Chromium prior | Chromium new | WebKit prior | WebKit new |
|---|---:|---:|---:|---:|
| `box_blur` | 11.20 | 3.60 | 18.00 | 4.00 |
| `sharpen` | 23.90 | 2.47 | 22.50 | 2.50 |
| `noise_reduction` | 23.80 | 3.18 | 22.50 | 3.00 |
| `edge_one` | 24.00 | 8.20 | 22.50 | 8.00 |
| `selective_hue_rotate` | 72.90 | 73.90 | 72.00 | 71.00 |
| `selective_saturate` | 143.90 | 95.30 | 139.00 | 91.00 |
| `lighten_hsluv` | 335.90 | 228.90 | 326.50 | 213.00 |
| `desaturate_lch` | 166.85 | 91.35 | 168.50 | 76.00 |
| `base64_to_image` | 20.80 | 22.50 | 23.00 | 23.00 |
| `base64_to_vec` | 2.17 | 2.82 | 3.67 | 4.00 |

The evidence archive includes the earlier logs under `baseline/`. To repeat the fixed-set calculation after extraction, run `python3 analyze.py baseline`, `python3 analyze.py .` and `python3 compare_sessions.py baseline .`.

## Correctness

Every suite had 144 byte-exact functions, one valid oil tie case, three separate checks and zero unexpected mismatches or execution errors. The following counts are measured call pairs or separate checks. They exclude warm-up calls. Different batch sizes explain why the counts vary.

| Browser and input | Total checks | Exact | Valid oil ties | Separate checks |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 4,320 | 4,280 | 10 | 30 |
| WebKit · Dolomitas | 4,400 | 4,360 | 10 | 30 |
| Chromium · RGBA | 20,200 | 20,160 | 10 | 30 |
| WebKit · RGBA | 17,800 | 17,760 | 10 | 30 |

Rust trapped when probing pink_noise and add_noise_rand and discarded the output of selective_greyscale. Those C# calls were checked against references. The 144 exact functions include the startup text and the immediate bytes of to_image_data. Both are excluded from the timing ranking. An earlier isolated control found that the Rust ImageData could alias WASM memory and change on the next call. The C# snapshots retained their bytes. Immediate parity does not guarantee independent storage.

## Additional correctness checks

After timing, both browsers ran the same 148 functions on a seeded random RGBA image (317 × 203) and a 31-colour image with varying alpha (253 × 191). Each produced 144 exact matches, one valid oil tie and the same three separate checks. Both decoders reproduced the original pixels on ten independently constructed PNGs per browser, including partial SIMD vectors and a row spanning the inflate batch transition. See holdout.jsonl in the evidence archive. These checks do not contribute timing samples.

## Limits and audit trail

Both timed inputs were available during development. A preliminary build showed a WebKit slowdown on selective_hue_rotate. After caching the exact sRGB value of a clipped channel, all four sessions were repeated on the updated binary. Only these final sessions appear in the new columns and primary results. The second input is a generated RGBA test pattern. Two inputs and one machine cannot characterise real workload distributions. Browser clocks, thermal state, garbage collection, fixed function order and other machine activity can affect observations. There are no independent session-level confidence intervals. Both reported sessions include explicit cleanup in the total metric.

In the evidence archive, the four numbered CSV files contain round-level observations. The corresponding JSON files record browser versions, start and end times in UTC, captured resource digests and UI summaries. functions.csv lists every function and metric including exclusions. results.json includes the sensitivity subsets. Run `python3 analyze.py .` inside the extracted folder to verify the arithmetic independently. The paired check histogram is repeated on both engine rows and counted once. Raw images are not reconstructed by the Python script. Rerun the browser suite to check pixels.
