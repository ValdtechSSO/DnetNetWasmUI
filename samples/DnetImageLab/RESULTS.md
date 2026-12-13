# DnetImageLab · browser comparison

13 December 2026 · Apple M5 Pro · arm64 · Darwin 27.0.0 · Playwright headless · Chromium 149.0.7827.55 and WebKit 26.5

The [measurement protocol](METHODOLOGY.md) defines the scope and reproduction steps. The browsers loaded matching JavaScript and WASM assets. The two builds were the published npm Photon 0.3.3 Rust/WASM module and Dnet.Image compiled with NetWasm AOT 0.16.1 from the local working tree. The C# port uses SIMD and different algorithms, bindings and memory strategies. The Rust package has no SIMD. This experiment measures the two implementations as configured. It cannot establish a general advantage for a programming language or predict whole-editor speed.

| Measured WASM | SHA-256 |
|---|---|
| Photon 0.3.3 | `06e9f6b245d53b488244e04dfe30e6731c029526101c6400e6490057fcfbdd04` |
| Dnet.Image (DnetImageLab) | `0e9e76611ea62bdb4072fd41cbddea2abdb69440bdf4415f6fd14a0ecee50d6f` |

These measurements predate the renames to DnetImageLab and Dnet.Image. The hashes identify the original binaries used for this run. The two text drawing operations used the previous lab title in this run.

## Timing with transfers

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 94 | 92 | 0 | 2 | 48 | 6 | 3.096× |
| WebKit · Dolomitas | 114 | 109 | 2 | 3 | 28 | 6 | 3.023× |
| Chromium · RGBA | 92 | 87 | 0 | 5 | 50 | 6 | 3.031× |
| WebKit · RGBA | 68 | 65 | 0 | 3 | 74 | 6 | 3.786× |

## Operation timing

| Browser and input | Eligible | C# lower | Rust lower | Close | Short blocks | Other exclusions | Median Rust/C# |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 68 | 68 | 0 | 0 | 74 | 6 | 5.728× |
| WebKit · Dolomitas | 78 | 76 | 0 | 2 | 64 | 6 | 5.564× |
| Chromium · RGBA | 69 | 69 | 0 | 0 | 73 | 6 | 4.248× |
| WebKit · RGBA | 60 | 56 | 0 | 4 | 82 | 6 | 3.756× |

Each row covers the same 148 exported names. Each measured function starts with one warm-up per available engine followed by ten rounds, alternating order. Each block contains the same number of calls for both engines. One session was run per browser and input, sequentially. Results include all eligible functions, including close timings. A higher Rust/C# ratio favours C#. The median of function ratios weights each name equally.

A function needs exact agreement and a median block of at least 5 ms in both engines for the chosen metric. A difference within 0.1 ms per call or 5% of the smaller median, whichever is larger, counts as close. Short blocks are shown separately. Six functions are outside the ranking for correctness or API reasons. The eligible set can differ by browser and metric. The margins are descriptive and do not imply statistical significance.

## Sensitivity to short calls

Require at least 5 ms **per call** for both engines in both browsers with transfers. Compare exactly the same function names within each row. This is a sensitivity check on a smaller subset.

| Input | Common functions | Chromium Rust/C# | WebKit Rust/C# |
|---|---:|---:|---:|
| Dolomitas 1672 × 941 | 49 | 2.554× | 3.000× |
| Synthetic RGBA 641 × 479 | 16 | 5.420× | 5.406× |

## Correctness

Every suite had 144 byte-exact functions, one valid oil tie case, three separate checks and zero unexpected mismatches or execution errors. The following counts are measured call pairs or separate checks. They exclude warm-up calls. Different batch sizes explain why the counts vary.

| Browser and input | Total checks | Exact | Valid oil ties | Separate checks |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 4,390 | 4,350 | 10 | 30 |
| WebKit · Dolomitas | 4,320 | 4,280 | 10 | 30 |
| Chromium · RGBA | 21,500 | 21,460 | 10 | 30 |
| WebKit · RGBA | 20,350 | 20,310 | 10 | 30 |

The Rust build trapped on `pink_noise` and `add_noise_rand` and discarded the output of `selective_greyscale`. The lab checked the C# results for these three functions against separate references. The 144 exact matches include `run` and `to_image_data`. Both are excluded from the timing ranking because startup work differs and matching bytes on return do not establish equal buffer lifetimes.

## Wasm linear memory

The table shows the largest linear memory capacity observed after a measured block in each context, in MiB. The page and the worker own separate engine instances. Earlier operations can increase the capacity available to later ones. Values include reusable space and exclude the JS heap, Canvas and other browser resources. These observations cannot establish peak resident memory or live allocations.

| Browser and input | Worker Rust | Worker C# | Page Rust | Page C# |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 3345.44 | 64.50 | 27.19 | 53.25 |
| WebKit · Dolomitas | 3345.44 | 64.50 | 27.19 | 53.25 |
| Chromium · RGBA | 308.19 | 37.69 | 6.50 | 13.25 |
| WebKit · RGBA | 308.19 | 37.69 | 6.50 | 10.88 |

The following measurements isolate the warm-up of `resample` at 50% on Dolomitas within each session. The source dimensions strongly affect this operation. See the [separate memory probe](../../tools/e2e/image/lab/resample-memory.mjs) for a way to vary the height.

| Browser and input | Rust before | Rust after | C# before | C# after |
|---|---:|---:|---:|---:|
| Chromium · Dolomitas | 27.12 | 3345.44 | 28.50 | 28.50 |
| WebKit · Dolomitas | 27.12 | 3345.44 | 28.50 | 28.50 |

## Scope

The independent audit verified matching served asset hashes across the four sessions. For standard image filters the C# adapter reuses a matching destination and copies all input pixels each time. The transfer timer includes this copy and extraction of an independent output array.

The four sessions used two inputs on one machine. Both inputs were available during development. Browser clocks, thermal state, garbage collection and system load can affect the measurements. The [measurement protocol](METHODOLOGY.md) explains how to reproduce the runs and verify the exported data.
