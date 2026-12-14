# Photon 0.3.3 with and without SIMD

[DnetImageLab](README.md) uses the **simd** rebuild below in its [public comparison](https://datalnet.com/netwasm/dnet-image-lab/). Both it and Dnet.Image contain SIMD instructions. See the [latest results](RESULTS.md) for the two-engine comparison. The local experiment also runs the npm release and a matched rebuild with SIMD disabled. Neither control is downloaded by the public lab.

## Measurements on 14 December 2026

Apple M5 Pro, arm64, Darwin 27.0.0. Playwright headless Chromium 149.0.7827.55 and WebKit 26.5. Lab revision b8f9d6e. Dolomitas is the default 1672 × 941 photograph. RGBA is the 641 × 479 synthetic fixture with transparency. Each browser, image and build combination ran once. Ten rounds per function are samples within that session.

### What changed when Rust enabled SIMD?

The alternating Rust-only check compared 142 functions directly. All 142 returned identical pixels or bytes on every paired call in all four sessions. Each row below uses only functions that cleared the timing floor. Negative percentages mean less time with SIMD. Close timings stay in the median.

| Browser and input | Metric | Ranked | SIMD lower | Control lower | Close | Median change | ≥5 ms/call | Change at ≥5 ms/call |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | Transfers included | 136 | 25 | 8 | 103 | 0.00% | 90 | 0.00% |
| WebKit · Dolomitas | Transfers included | 141 | 34 | 15 | 92 | 0.00% | 90 | 0.00% |
| Chromium · RGBA | Transfers included | 124 | 20 | 3 | 101 | 0.00% | 40 | +0.14% |
| WebKit · RGBA | Transfers included | 118 | 20 | 4 | 94 | 0.00% | 40 | 0.00% |
| Chromium · Dolomitas | Operation only | 104 | 20 | 4 | 80 | 0.00% | 87 | 0.00% |
| WebKit · Dolomitas | Operation only | 128 | 31 | 10 | 87 | 0.00% | 87 | 0.00% |
| Chromium · RGBA | Operation only | 96 | 20 | 2 | 74 | 0.00% | 40 | +0.32% |
| WebKit · RGBA | Operation only | 101 | 25 | 6 | 70 | 0.00% | 40 | 0.00% |

The median change with transfers was zero to the displayed precision on both inputs in both browsers. Some individual changes were large. On Dolomitas, sharpen fell from 25.2 to 18.9 ms in Chromium and from 21 to 19 ms in WebKit. Conversely, frosted_glass rose from 77.1 to 147.3 ms and from 77 to 148 ms respectively. The Lab defaults to Lanczos3 for resize. Its time fell from 42.45 to 35.5 ms in Chromium and from 34 to 31.5 ms in WebKit.

### DnetImageLab scores with transfers

All 12 runs completed 148 functions with 144 byte-exact results, one valid oil tie and three separate checks. Both Rust noise operations trapped in the isolated availability probe and selective_greyscale does not return the consumed pixels. The lab checked these three C# outputs independently. There were no unexpected mismatches or execution errors. The two other ranking exclusions were run and to_image_data.

| Browser and input | Rust build | Ranked | C# lower | Rust lower | Close | Below floor | Median Rust/C# |
|---|---|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | npm | 90 | 88 | 0 | 2 | 52 | 3.104× |
| Chromium · Dolomitas | control | 89 | 87 | 1 | 1 | 53 | 3.068× |
| Chromium · Dolomitas | simd | 92 | 90 | 0 | 2 | 50 | 2.917× |
| WebKit · Dolomitas | npm | 104 | 100 | 1 | 3 | 38 | 3.295× |
| WebKit · Dolomitas | control | 99 | 96 | 1 | 2 | 43 | 3.042× |
| WebKit · Dolomitas | simd | 102 | 101 | 0 | 1 | 40 | 3.557× |
| Chromium · RGBA | npm | 92 | 87 | 0 | 5 | 50 | 2.997× |
| Chromium · RGBA | control | 88 | 84 | 0 | 4 | 54 | 3.120× |
| Chromium · RGBA | simd | 94 | 90 | 0 | 4 | 48 | 2.876× |
| WebKit · RGBA | npm | 69 | 66 | 0 | 3 | 73 | 3.786× |
| WebKit · RGBA | control | 70 | 67 | 0 | 3 | 72 | 3.693× |
| WebKit · RGBA | simd | 73 | 72 | 0 | 1 | 69 | 3.786× |

### Matched functions across the three lab sessions

Eligible function sets vary, so comparing the medians in the previous table directly can be misleading. The table below holds the function set fixed across npm, control and SIMD for a given browser and input. Both percentage columns compare the SIMD session to the control session, including transfers. The C# binary was unchanged. Its variation illustrates why the alternating Rust-only check is useful.

| Browser and input | Common | npm / C# | Control / C# | SIMD / C# | Rust time change | C# time change |
|---|---:|---:|---:|---:|---:|---:|
| Chromium · Dolomitas | 88 | 3.104× | 3.027× | 2.980× | -1.51% | -0.34% |
| WebKit · Dolomitas | 94 | 3.413× | 3.299× | 3.557× | -7.21% | -7.69% |
| Chromium · RGBA | 85 | 3.179× | 3.143× | 3.027× | +2.32% | +7.20% |
| WebKit · RGBA | 61 | 3.600× | 3.600× | 3.786× | 0.00% | 0.00% |

### Measured modules

The two Rust rebuilds reproduced byte for byte from a second clean extraction on this machine. The SIMD module is 41,498 bytes (2.21%) larger than the scalar control. The original npm binary differs from the control, so the control is the baseline for attributing changes to the compiler flag.

| Module | Bytes | Static vector instructions | SHA-256 |
|---|---:|---:|---|
| npm | 1,880,773 | 0 | `06e9f6b245d53b488244e04dfe30e6731c029526101c6400e6490057fcfbdd04` |
| control | 1,878,555 | 0 | `e5adef307a5404952e0301b24b784a3282d981e2de117e174917b8a65c901618` |
| simd | 1,920,053 | 12,417 | `4767fe3c2c8ab802cc228b49b80f39eb35a97d5ad30fbe10b2fe2e8ca8aa18fd` |
| net | 432,617 | 1,916 | `69f5e4deba45c5bcb2e8e9cacce17573b28e65d209d0dd1e2078288ffeed4a56` |

## Optional JPEG decoding

The default suite uses PNG for `base64_to_image`. To test the JPEG option separately, load [blazor-logo.png](../Dnet.NetWasm.Showcase/wwwroot/img/blazor-logo.png), select `base64_to_image`, then JPEG and the difference view. On Chromium and WebKit the SIMD rebuild differed from Dnet.Image on 1,101 of 34,596 pixels, with a maximum absolute channel difference of 3/255. The matched Rust build without SIMD agreed exactly with Dnet.Image. The JPEG **encoder** produced identical files on this input.

The locked jpeg-decoder 0.3.1 dependency selects WebAssembly SIMD implementations of its inverse transform and colour conversion at compile time. The lab reports a mismatch and excludes the measurement whenever the outputs differ. The [browser test](../../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) checks this fixture in both browsers. The observed difference is specific to this input and does not define a tolerance.

## Reproduce

Use the repository's .NET SDK, Node 24, Python 3.11+, rustup, curl, shasum and the Playwright browsers for the browser test project. Install wasm-bindgen CLI 0.2.95 (the [official binary](https://github.com/wasm-bindgen/wasm-bindgen/releases/tag/0.2.95) reports commit 3a8da7cb8). Make `wasm-tools` available on PATH or set `WASM_TOOLS` to the executable from NetWasm.HostTools 0.16.1.

```bash
rustup toolchain install nightly-2025-01-04 --profile minimal --target wasm32-unknown-unknown
dotnet build tests/Dnet.NetWasm.BrowserTests -c Release
dotnet publish samples/DnetImageLab -c Release
lab=tools/e2e/image/lab
work=artifacts/image/simd
bash "$lab/build_simd.sh" "$work/builds"
python3 -B "$lab/run_simd.py" samples/DnetImageLab/bin/Release/net10.0-netwasm/publish \
  "$work/builds" "$work/report"
```

Choose a fresh output directory for each experiment. After an interruption append `--resume` to the Python command to reuse completed captures. The runner checks binary and asset hashes and re-audits the browser exports. To repeat only the offline analysis use `python3 -B tools/e2e/image/lab/compare_simd.py artifacts/image/simd/report`. Run the paired analysis tests with `python3 -B tools/e2e/image/lab/test_simd.py`.

## What changes

- **npm** is the unchanged [published Photon module](../../tools/e2e/image/reference/THIRD-PARTY-NOTICES.md). Its producer metadata identifies rustc 1.86.0-nightly (3f43b1a63) and wasm-bindgen 0.2.95.
- **control** and **simd** use the [same crate](https://crates.io/crates/photon-rs/0.3.3) and its original Cargo.lock. The [build script](../../tools/e2e/image/lab/build_simd.sh) checks the source archive, builds the release library for wasm32-unknown-unknown with the same compiler and generates web bindings. The only change between the two builds is `-C target-feature=-simd128` versus `-C target-feature=+simd128`. Neither build runs an extra wasm-opt pass. No hand-written SIMD, new algorithms or dependency updates were added. Enabling SIMD allows compiler vectorization and can activate existing SIMD paths in dependencies. It cannot guarantee that any given function uses it.
- **Dnet.Image** uses the same NetWasm AOT module in all sessions. The runner validates all modules, repeats validation with SIMD disabled, counts vector instructions in disassembled Wasm and compares the generated Rust JS with the npm adapter byte for byte. Static instruction counts do not measure executed instructions.
- Each run uses a temporary copy of the same publish. The runner swaps the Rust Wasm file and sets the matching build label for the interface and CSV. The [runner](../../tools/e2e/image/lab/run_simd.py) opens fresh browsers sequentially, clicks the actual 148-function suite and exports the UI CSV. For Dolomitas the order is control, SIMD, npm in Chromium and the reverse in WebKit. For synthetic RGBA it is SIMD, control, npm in Chromium and the reverse in WebKit.

## Reading the data

Use the [normal lab protocol](METHODOLOGY.md) for per-session rankings and exceptions. Each session has ten rounds with alternating engine order. The warm-up calibrates the number of calls per block independently in each session. The two engines always use the same number within a session. The primary metric includes transfers. Kernel-only measurements are separate.

The [paired analysis](../../tools/e2e/image/lab/compare_simd.py) preserves all 148 names in `paired.csv`. For each browser, image and metric it calculates the following aggregates in `paired.json`.

- **Common** uses the intersection of eligible functions in all three sessions, including close results. Each session's Rust/C# ratio uses that same set of functions.
- **Rust time change** is the median of 100 × (SIMD Rust ms per call / control Rust ms per call − 1) across the same functions. A negative change means that Rust took less time. Comparing to npm also includes differences from rebuilding. The separate C# change uses the same sessions to give context on timing variation.
- **Rust 5 ms per call** checks functions where Rust took at least 5 ms per call in all three sessions regardless of how quickly C# ran. This excludes non-exact outputs, startup and to_image_data. This stricter Rust timing floor can include names omitted by the two-engine ranking.

One session per combination of browser, input and binary cannot separate small effects from clock resolution, JIT compilation, thermal changes, garbage collection and machine load. The comparison measures these implementations on these inputs.

## Alternating Rust-only check

To reduce between-session drift, run this additional check **after** the twelve lab captures. It compares the two recompilations to each other on a single page in each browser and input. It never uses the npm binary or C# for timing.

```bash
node "$lab/rust_pair.mjs" samples/DnetImageLab/bin/Release/net10.0-netwasm/publish \
  "$work/builds" "$work/report"
python3 -B "$lab/compare_simd.py" "$work/report"
```

The [paired probe](../../tools/e2e/image/lab/rust_pair.mjs) verifies hashes against the UI captures. It reuses the lab's default arguments, measurement adapters, fixture builder and calibration. Two independent Rust instances share decoded pixels. One warm-up precedes ten rounds with control first on odd rounds and SIMD first on even rounds. Each round uses the same calls per block on both builds. Dimensions and bytes must match for every call. In this supplementary probe all calls execute on the page, including operations that usually run in the lab worker.

This check covers the 142 deterministic functions with comparable outputs. The original 148-function UI runs cover the additional six cases (startup, ImageData ownership, oil ties, selective grayscale and two noise functions). The usual 5 ms block floor and close rule apply to the two Rust builds. A second summary requires at least 5 ms per call on both. The median change is computed from each function's two per-call medians, independently of the C# rankings. See `direct.json`, `direct.csv` and the individual `*-rust-pair.json` files for the results and paired block timings in nanoseconds.
