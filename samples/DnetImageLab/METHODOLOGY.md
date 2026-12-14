# DnetImageLab measurement protocol

## Question and scope

How long does each of two browser implementations take to perform the same operation on a decoded input and return the result? DnetImageLab compares [photon-rs 0.3.3](https://crates.io/crates/photon-rs/0.3.3) rebuilt for Rust/WASM with `+simd128` and Dnet.Image compiled with NetWasm AOT 0.16.1. Both binaries contain SIMD instructions. Both execute in the same browser session. Keep the two browsers' results separate.

The [reproduction guide](SIMD.md) covers the exact builds and controls. The lab uses the unmodified crate and its Cargo.lock, rustc nightly-2025-01-04 (3f43b1a63), release mode and wasm-bindgen 0.2.95 for the web, with no extra wasm-opt pass. The generated JS matches the [npm release](https://www.npmjs.com/package/@silvia-odwyer/photon/v/0.3.3). The lab ships only the [rebuilt Rust Wasm](reference/photon_rs_bg.wasm), SHA-256 `4767fe3c2c8ab802cc228b49b80f39eb35a97d5ad30fbe10b2fe2e8ca8aa18fd`. The npm Wasm and a matched rebuild with SIMD disabled are separate local controls.

The comparison includes algorithm choices, compiler optimisations, SIMD, memory management and JS bindings. Enabling SIMD does not guarantee vectorisation of every operation. These measurements cannot isolate a programming language effect. They do not measure app startup, the editor workflow or every possible parameter.

The [catalogue](wwwroot/operations.mjs) contains 148 top-level functions. Each has one default configuration in the suite. Some names share algorithms. Defaults include Lanczos3 at 50% for resize, the oceanic filter and PNG for Base64. The three file encoders are methods outside the suite. A worker runs 140 functions. The other eight use the same measurement code on the page. The catalogue order is fixed.

## Inputs and ordering

- The browser decodes the chosen file through createImageBitmap and Canvas. Both adapters start each call from the same unmodified RGBA bytes in that browser. Browser decoders can differ. The second image for compositing is a horizontal reflection. Watermark halves its opacity. Rust prepares the common Base64 fixture before timing.
- The default Dolomitas JPEG is 1672 × 941 and was used during optimisation. The additional 641 × 479 RGBA fixture contains gradients, edges, seeded noise and transparency. Test your own inputs before extrapolating.
- The page runs one unreported warm-up call per available engine per function, C# first. The default ten measured rounds start with Rust on odd rounds and C# on even rounds. Odd round counts leave one extra Rust-first round.
- The number of calls in each measured block is identical for both engines and fixed across rounds. The faster warm-up sets a target of 10 ms, rounded up to whole calls. A zero reading requests 64 calls. The count is capped at 64, at an estimated 100 ms for the slower block, and at an estimated 64 MiB retained for both sets of outputs. The estimate uses the largest input or output buffer. Each cap permits at least one call. These are calibration heuristics. They do not guarantee a maximum elapsed time or peak memory.
- Startup text, to_image_data, selective_greyscale and the two random operations use a single call per round to handle ownership and unavailable results.

## Timing boundaries

[benchmark.mjs](wwwroot/benchmark.mjs) times a continuous block with performance.now(). It records integer nanoseconds converted from milliseconds for reproducible arithmetic. This conversion does not improve clock resolution. The CSV retains the block duration and the normalised duration per call.

**With transfers** includes setup, constructing or uploading images, performing the operation, extracting output, explicit cleanup and small loop costs. **Operation only** sums the inner intervals around the operation on resident inputs, including required interop and encoded return values. Those intervals can remain too short to resolve. Both divide by the number of calls. Each displayed time is the median across rounds. The cards also show the minimum and maximum. Changing the metric recomputes the summary from the same observations.

For the standard in-memory filters, Rust constructs a new PhotonImage from
the source bytes. The managed adapter calls `LoadImageData` with its existing
destination. It overwrites the entire RGBA buffer on every call, allocating
a replacement when the dimensions change. Both uploads occur inside the
transfer timer. Both engines return independent pixel snapshots. The reused
storage can change allocation and garbage collection costs. No transformed
pixels or computed results are shared between calls.

For `putImageData`, the C# adapter uses the same upload helper as the
in-memory filters. It borrows the JS source for a synchronous copy of
every byte into Wasm. Each engine constructs a new canvas and reads back
its pixels inside the transfer timer. The operation timer covers the draw
and required bindings. It excludes both upload and readback.

The CSV records Wasm linear memory capacity in bytes before warm-up, after warm-up and after each timed block. The observations occur outside the timers. The lab reads the exported memory from Rust and observes the managed module during initialization, restoring the browser's instantiation methods before measurements. A missing value indicates an unavailable instance or measurement. The `Context` column identifies the page or worker. The `Photon build` column identifies the Rust variant used for both rows of each pair. Each context reuses its own instances. Memory can grow during earlier operations and remain available for reuse. Never sum per-operation capacities. These snapshots exclude JavaScript, Canvas and other browser resources and cannot establish peak resident memory, live allocations or the amount allocated by a single operation.

The outer timer includes explicit handle release, which the original DnetImageLab timing excluded. Historical numbers are not directly interchangeable with the new ones. GC can affect either interval. Loading modules, decoding the original file, preparing common fixtures, worker messages, validating results and drawing the previews are outside both timers. See [measure.mjs](../../tools/e2e/image/shared/measure.mjs) and [canvas.mjs](../../tools/e2e/image/shared/canvas.mjs).

## Correctness and exceptions

Every measured output is checked after both timed blocks. Each CSV round records a histogram of paired checks on both engine rows. Count this histogram once per round. The first mismatching pair is retained and marks the whole function as a mismatch, even if subsequent calls match. The [comparison](wwwroot/compare.mjs) checks dimensions and bytes for comparable outputs. File comparisons use encoded bytes. The browser only decodes them for the preview.

| Case | What is checked | Ranking |
|---|---|---|
| Deterministic image results | Identical size and RGBA bytes on every call | Eligible if measured reliably |
| oil | An independent neighbourhood check validates different winning bins when intensities tie | Excluded whenever any pair requires the tie rule |
| selective_greyscale | Rust consumes the input without returning pixels. C# is checked against an independent formula | Excluded |
| add_noise_rand and pink_noise | A separate Rust instance probes the random generator. Each measured C# call uses seed 123 and is checked against a JS reference | Excluded even if Rust runs |
| to_image_data | Immediate pixels are checked. Rust may expose a view into reusable WASM memory. C# produces an owned copy and can reuse only a discarded snapshot | Excluded regardless of byte equality |
| run | Startup paragraph text | Excluded |
| Error, missing pair or mismatch | Kept visible for investigation | Excluded |

**Optional JPEG decoding.** The 148-function suite uses PNG for `base64_to_image`. Selecting JPEG manually can expose different pixels. With `+simd128`, Photon’s jpeg-decoder 0.3.1 selects dedicated WebAssembly paths for the inverse transform and colour conversion. The lab keeps its byte-exact rule and excludes mismatches. See the [control check](SIMD.md#optional-jpeg-decoding) for an example.

The [reference checks](../../tools/e2e/image/shared/verification.mjs) give limited evidence about these inputs. Exact results here cannot establish full API parity. In particular, identical bytes on return do not prove equal buffer lifetime.

## Ranking

1. Require exact status, comparable semantics, a complete series and a median block duration of at least 5 ms for **each** engine in the selected metric.
2. Take the absolute difference between the two per-call medians. A gap at most the greater of 0.1 ms and 5% of the smaller median counts as close. Otherwise the lower median wins. The threshold is descriptive. It has no statistical confidence interpretation.
3. Divide the Rust median by the C# median for every eligible function, including close results. Report the median of those ratios and the denominator. A ratio above 1 favours C#. Each exported name has equal weight regardless of execution time or editor usage.
4. As a sensitivity check, the independent script also intersects the functions whose per-call medians are at least 5 ms in both engines and browsers on a given input. It reports this stricter set separately.

## Reproduce the browser measurements

From the repository root, use the SDK from global.json, Node 24, Python 3 and the Playwright browsers pinned by the browser test project. Use an otherwise idle machine. Record the machine, browser builds, operating system and revision. Keep both inputs and the raw export. Run several independent sessions for a publication that needs confidence intervals.

```sh
node tools/check-third-party.mjs
node --test tools/e2e/image/lab/benchmark.test.mjs
dotnet build tests/Dnet.NetWasm.BrowserTests -c Release
dotnet publish samples/DnetImageLab -c Release
python3 tools/e2e/serve_static.py samples/DnetImageLab/bin/Release/net10.0-netwasm/publish 8768
```

In a second terminal, save prior captures before running the commands below. The runner opens fresh headless browsers sequentially at 1366 × 850, selects the English interface, clears history, clicks the real suite button and exports the UI CSV. It records browser metadata, both summaries and SHA-256 hashes of the loaded scripts, binaries and sample image. Set URL_LAB to an alternative lab root ending with a slash if needed. Set IMAGE_REPORT to change the capture directory for both Node commands and pass that directory to the Python audit.

```sh
mkdir -p artifacts/image/review
node tools/e2e/image/lab/fixture.mjs
node tools/e2e/image/lab/run.mjs
python3 tools/e2e/image/lab/analyze.py
```

If a session fails before its export completes, rerun the missing session with
`IMAGE_BATCH=chromium-10-other node tools/e2e/image/lab/run.mjs`, substituting
`webkit-10`, `chromium-10`, `webkit-10-other` or `chromium-10-other` as appropriate.
Keep the same server assets and fixture, preserve the failure log, and run the
audit on all four captures. Document retries alongside the results.

The Python script independently checks coverage, per-round verification counts, the alternating schedule recorded in the CSV, memory page alignment and growth across rounds, duration normalisation, verdicts and summary arithmetic. It writes functions.csv and results.json. It cannot reconstruct pixel equality from the CSV alone. For that, rerun the browser tests and the suite. To analyse an extracted evidence package without the SDK use `python3 analyze.py .` inside its directory.

## Additional validation

After the timed sessions, run `node tools/e2e/image/lab/holdout.mjs` with the same server. It checks all 148 exports with two extra deterministic inputs in both browsers. One uses random RGBA bytes and the other repeats a 31-colour palette with varying alpha. It also checks the PNG Sub and Up filters against independently generated pixel bytes at ten widths. These are correctness tests only. Their timings do not enter the ranking.

Run `node tools/e2e/image/lab/resample-memory.mjs` separately to compare two heights of the same photograph in fresh workers. The 941-row case requires over 3 GiB of addressable Wasm memory for the original module on the tested browsers. Compare the single-call warm-up capacities. The subsequent round can batch different numbers of calls for the two heights.

To compare two revisions, run the audit for each in its own directory, then run `python3 tools/e2e/image/lab/compare_sessions.py BASELINE CANDIDATE`. Supply the two audited directories in chronological order. The script checks the browser versions, machine details, reference build, timing scripts and input hashes. It writes `changes.csv` in the candidate directory with per-call medians including transfers. It reports the median Rust/C# ratios for function names eligible in both browsers and both sessions, then repeats the calculation with the 5 ms per-call restriction. These sets can shrink when a function gets faster. Two separate sessions do not isolate the effect of code changes from differences in system load.

## Comparing managed builds separately

To isolate changes within Dnet.Image, publish the two revisions into separate
directories. These additional tests refresh all managed pixels and compare SHA-256
digests. They do not contribute to any of the 148-function scores.

```sh
ROUNDS=8 node tools/e2e/image/lab/kernels.mjs before/lab after/lab kernels.json
ROUNDS=3 ONLY=hsluv,lch,selective_saturate,oil,gaussian_blur,sharpen,compress node tools/e2e/image/lab/kernels.mjs before/lab after/lab memory.json --4k
node tools/e2e/image/lab/encoders.mjs --jpeg before/lab after/lab jpeg.json
node tools/e2e/image/lab/encoders.mjs --decode-jpeg before/lab after/lab decode-jpeg.json
```

The kernel probe alternates builds after a warm-up and measures a single
round trip with transfers. It uses catalogue defaults and a JPEG round trip
at quality 90 for the additional `compress` case. The 4K mode resizes the
photo to 3840 × 2160 on Canvas and opens fresh pages per operation. It
records linear memory capacity at startup, after warm-up and after each call.
The two codec probes also check against the pinned Rust binary. For the editor
and RGBA16 memory probes see the [core](../../src/Dnet.Image/README.md) and
[worker benchmarks](../../tools/e2e/image-blocks/README.md).

## 4K filter regressions

Run separately from the main suite. Use the same published site for the
Rust comparison. `filters-4k.mjs` opens a fresh worker per operation for the
Dolomitas photograph drawn at 3840 × 2160. It uses the Lab defaults,
checks every measured output, and requires constant C# linear memory
capacity after warm-up. Oil accepts any valid winning bin on the Rust side.
Its timings remain outside the exact-match ranking.

```sh
ROUNDS=10 node tools/e2e/image/lab/filters-4k.mjs
ROUNDS=10 ONLY=gaussian_blur,oil node tools/e2e/image/lab/kernels.mjs before/lab after/lab filters.json --4k --stable
```

The second command alternates two managed publications. `--stable` checks
the second build only. Each page loads its own adapter, whose digest is
included alongside the Wasm digest. Do not mix samples from this probe with
the worker comparison. For Sobel RGBA16, use the separate
[paired worker benchmark](../../tools/e2e/image-blocks/README.md).
