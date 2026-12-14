# DnetImageLab · browser comparison

14 December 2026 · Apple M5 Pro · arm64 · Darwin 27.0.0 · Playwright headless · Chromium 149.0.7827.55 and WebKit 26.5

The [measurement protocol](METHODOLOGY.md) defines the scope and reproduction steps. Both measured binaries contain SIMD instructions. Photon 0.3.3 uses the [SIMD rebuild](SIMD.md) of the unmodified Rust crate. Dnet.Image uses NetWasm AOT 0.16.1. Algorithms, bindings and memory strategies can differ. These results describe these implementations on the tested inputs. They cannot establish a general advantage for a programming language or predict whole-editor speed.

| Measured WASM | SHA-256 |
|---|---|
| Photon 0.3.3 +simd128 | `4767fe3c2c8ab802cc228b49b80f39eb35a97d5ad30fbe10b2fe2e8ca8aa18fd` |
| Dnet.Image (DnetImageLab) | `69f5e4deba45c5bcb2e8e9cacce17573b28e65d209d0dd1e2078288ffeed4a56` |

The captures used lab revision `b8f9d6e` with the SIMD rebuild substituted for the npm binary, before the new interface labels and CSV build column. The hashes identify the binaries used for these timings.

## Timing with transfers

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 92 | 90 | 0 | 2 | 50 | 6 | 2.917× |
| WebKit · Dolomitas | 102 | 101 | 0 | 1 | 40 | 6 | 3.557× |
| Chromium · RGBA | 94 | 90 | 0 | 4 | 48 | 6 | 2.876× |
| WebKit · RGBA | 73 | 72 | 0 | 1 | 69 | 6 | 3.786× |

## Operation timing

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 70 | 70 | 0 | 0 | 72 | 6 | 5.487× |
| WebKit · Dolomitas | 76 | 76 | 0 | 0 | 66 | 6 | 4.533× |
| Chromium · RGBA | 63 | 63 | 0 | 0 | 79 | 6 | 4.225× |
| WebKit · RGBA | 62 | 61 | 0 | 1 | 80 | 6 | 3.809× |

Each row covers the same 148 exported names. Each measured function starts with one warm-up per available engine followed by ten rounds, alternating order. Each block contains the same number of calls for both engines. One session was run per browser and input, sequentially. Results include all eligible functions, including close timings. A higher Rust/C# ratio favours C#. The median of function ratios weights each name equally.

A function needs exact agreement and a median block of at least 5 ms in both engines for the chosen metric. A difference within 0.1 ms per call or 5% of the smaller median, whichever is larger, counts as close. Short blocks are shown separately. Six functions are outside the ranking for correctness or API reasons. The eligible set can differ by browser and metric. The margins are descriptive and do not imply statistical significance.

## Sensitivity to short calls

Require at least 5 ms **per call** for both engines in both browsers with transfers. Compare exactly the same function names within each row. This is a sensitivity check on a smaller subset.

| Input | Common functions | Chromium Rust/C# | WebKit Rust/C# |
|---|---:|---:|---:|
| Dolomitas 1672 × 941 | 49 | 2.491× | 3.130× |
| Synthetic RGBA 641 × 479 | 16 | 5.448× | 5.373× |

## Correctness

Every suite had 144 byte-exact functions, one valid oil tie case, three separate checks and zero unexpected mismatches or execution errors. The following counts are measured call pairs or separate checks. They exclude warm-up calls. Different batch sizes explain why the counts vary.

| Browser and input | Total checks | Exact | Valid oil ties | Separate checks |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 4,530 | 4,490 | 10 | 30 |
| WebKit · Dolomitas | 4,430 | 4,390 | 10 | 30 |
| Chromium · RGBA | 20,420 | 20,380 | 10 | 30 |
| WebKit · RGBA | 19,420 | 19,380 | 10 | 30 |

The Rust build trapped on `pink_noise` and `add_noise_rand` and discarded the output of `selective_greyscale`. The lab checked the C# results for these three functions against separate references. The 144 exact matches include `run` and `to_image_data`. Both are excluded from the timing ranking because startup work differs and matching bytes on return do not establish equal buffer lifetimes.

## Wasm linear memory

The table shows the largest linear memory capacity observed after a measured block in each context, in MiB. The page and the worker own separate engine instances. Earlier operations can increase the capacity available to later ones. Values include reusable space and exclude the JS heap, Canvas and other browser resources. These observations cannot establish peak resident memory or live allocations.

| Browser and input | Worker Rust | Worker C# | Page Rust | Page C# |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 3345.44 | 64.50 | 27.19 | 53.25 |
| WebKit · Dolomitas | 3345.44 | 64.50 | 27.19 | 53.25 |
| Chromium · RGBA | 308.19 | 37.69 | 6.50 | 13.25 |
| WebKit · RGBA | 308.19 | 37.69 | 6.50 | 13.19 |

The following measurements isolate the warm-up of `resample` at 50% on Dolomitas within each session. The source dimensions strongly affect this operation. See the [separate memory probe](../../tools/e2e/image/lab/resample-memory.mjs) for a way to vary the height.

| Browser and input | Rust before | Rust after | C# before | C# after |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 27.12 | 3345.44 | 28.50 | 28.50 |
| WebKit · Dolomitas | 27.12 | 3345.44 | 28.50 | 28.50 |

## Scope

The independent audit verified matching served asset hashes across the four sessions. For standard image filters the C# adapter reuses a matching destination and copies all input pixels each time. The transfer timer includes this copy and extraction of an independent output array.

The four sessions used two inputs on one machine. Both inputs were available during development. Browser clocks, thermal state, garbage collection and system load can affect the measurements. The [measurement protocol](METHODOLOGY.md) explains how to reproduce the runs and verify the exported data.
