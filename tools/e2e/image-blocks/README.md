# Dnet.Image block and worker measurements

Build the browser test project in Release and install its Playwright Chromium
and WebKit builds first. Run from the repository root.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~Image
dotnet build tests/Dnet.NetWasm.BrowserTests -c Release
ROUNDS=9 tools/e2e/image-blocks/run.sh
WIDTH=3840 HEIGHT=2160 ROUNDS=5 REPORT=4k.json node tools/e2e/image-blocks/measure.mjs
node tools/e2e/image-blocks/report.mjs
```

The runner writes JSON and the reporting script checks cross-browser hashes and writes Markdown in `artifacts/image/blocks`. Pass a different output
directory as the first argument of either command. Use `ONLY=jpeg,webp` to
select named scenarios. Each browser uses a new page per operation. The fixture
generator runs outside timing. Two warmups precede measured rounds. The starting
variant rotates each round. Each sample covers a complete call, with host setup,
hashing and validation outside the timer. The report includes all samples,
median milliseconds, initial setup milliseconds and SHA-256 digests.

## What is compared

- **Pipelines** use a deterministic 8-bit gradient with seeded noise and a
  full-range 16-bit ramp. Exposure, temperature, levels, offsets and invert run in
  that order. Both paths preserve the original frame and produce independent output.
  The reusable chain is built once. Its configuration time is separate. All RGBA
  bytes, including alpha and low bits, must match sequential C# calls.
- **Codecs** start with the same encoded input in memory. All paths include
  decoding, the same prepared adjustments and encoding. JPEG uses quality 87.
  Full-frame and buffered streaming return an independent byte array. TIFF
  reserves the unchanged input size in the collecting stream. The adaptive WebP
  case includes a pre-sized in-memory scratch stream. The sink discards the
  encoded output to isolate working memory and is checked by replaying the
  same encoder into a collecting stream after measurement. It measures no disk I/O.
  JPEG, TIFF and adaptive WebP must match the full-frame bytes. Fixed-code WebP
  must match decoded RGBA exactly. The browser also opens each WebP and checks
  dimensions. The two WebP encodings have different sizes.
- **Workers** compare one worker with the scalar kernels, one with SIMD enabled
  including experimental ICC, and two with production settings. All three builds
  use the same dispatch code, transfer protocol and reusable buffers. The scalar
  switch disables only the kernels under test. Times include slicing, overlap,
  postMessage transfers, processing and reassembly. They exclude pool and profile
  initialization. Gaussian uses radius 5. The ICC inputs are the synthetic
  DnetImageLab CMYK profile and Display P3, both targeting sRGB. Worker outputs
  must match the scalar SHA-256 hash. Additional checks exercise small dimensions,
  odd rows, varying and constant alpha, a large blur radius and pool disposal.
  The spatial checks also use a nonzero byte offset and retain an earlier
  output while mutating a later one to check ownership across transfers.

## RGBA8 chains and previews

```sh
dotnet publish samples/DnetImageLab -c Release -o artifacts/image/rgba8/lab
dotnet publish src/Dnet.Image.Parallel -c Release -o artifacts/image/rgba8/parallel
ROUNDS=4 node tools/e2e/image-blocks/rgba8.mjs artifacts/image/rgba8/lab artifacts/image/rgba8/parallel artifacts/image/rgba8/results.json --4k
```

Omit `--4k` for the native Dolomitas dimensions. A serial Lab instance and a
two-worker pool process the same decoded bytes. Each uploads once, runs the
specified steps, and returns independent bytes. Timings include transfers and
assembly. Pool startup is recorded separately. After one warmup, order
alternates and SHA-256 is checked outside each timed interval. The page
instance persists across operations. A new pool per scenario allows isolated
worker capacities. A separate three-worker check compares small, odd and
transparent inputs and preview rows to full-frame output. It exercises
offsets, overlapping neighbourhoods, invalid requests, cancellation and ownership.
It also verifies the 17 presets, colour aliases, fused byte mappings, latest-preview policy and idle
worker reclamation. The pointwise timing runs six channel transforms in
order against the same six calls in a serial Lab instance.
These results are independent of the public Rust comparison.

The default probe above fixes the pool at two workers. Use
`WORKERS=auto` to test the adaptive policy, or a numeric value from 1 to 8.
A warm-up includes any extra worker launches and is recorded separately as
`firstMs`. Initial pool creation is recorded as `setup`. Append `--shared`
to serve the page with cross-origin isolation headers and supply a shared
input populated before timing. The report marks unsupported browsers.
The test also compares rectangular tiles, corner pixels and single-column
requests with the corresponding serial pixels. It aborts a pending request
and immediately submits a replacement to the same pool.
In 4K auto mode it also checks three large odd-sized rectangles against
the corresponding serial output after a blur, Oil and inversion. These
exercise both the first and last clipped margins of split strips. The
`splitChecks` field counts these extra comparisons separately. With ordinary transfers the
probe repeats each crop with `compact: true`, verifies the earlier output
again and checks the number and size of input transfers. The full-chain
`compactTransfer` is the sum of last input buffer sizes in bytes.

## Compare two worker revisions

For a separate paired measurement, use a fresh directory with production
worker publications under `before/` and `after/` and a single ImageBlocks
fixture generator under `bench/`. Both worker pools use two workers. Their
order alternates each round. The default scalar comparison above remains
a separate check. Use an even number of rounds for equal first positions.

```sh
WIDTH=1920 HEIGHT=1080 ROUNDS=4 REPORT=paired.json node tools/e2e/image-blocks/measure.mjs artifacts/image/paired --paired
WIDTH=3840 HEIGHT=2160 ROUNDS=4 REPORT=paired-4k.json node tools/e2e/image-blocks/measure.mjs artifacts/image/paired --paired
```

## Cold worker startup

```sh
node tools/e2e/image-blocks/cold.mjs "$root/before/parallel" "$root/final/parallel" "$root/pool-cold.json"
node tools/e2e/image-memory/cold.mjs "$root/before/editor" "$root/final/editor" "$root/cold.json"
```

Use Release publications of Dnet.Image.Parallel and ImageBench respectively.
Both scripts serve files over loopback HTTP with caching disabled. They open a
fresh browser context per observation, discard the first pair and alternate
order over twelve measured pairs. The browser process stays open. These are
cold page loads on a local server. Network latency and browser launch costs
will differ in production.

The pool test times import through readiness of one or four fixed workers
and through the first 64 × 64 LCh result. It checks SHA-256 after timing.
The request list includes repeated downloads. Use the unique file hashes to
compute a separate per-file deployment cost. The editor script measures
its own worker independently from the parallel library.

## Interleaved RGBA8 pools

Publish both versions of Dnet.Image.Parallel under `before/parallel` and
`final/parallel`. Put the current Lab publication under `final/lab`. The
first command produces the serial reference digests. The second runs ten
alternating rounds in the same page after one cold call per version.

```sh
root=artifacts/image/paired
WORKERS=auto ROUNDS=4 node tools/e2e/image-blocks/rgba8.mjs "$root/final/lab" "$root/final/parallel" "$root/final/auto.json" --4k
node tools/e2e/image-blocks/pools.mjs "$root"
```

In `pools.json`, index zero is the previous publication and index one is
the current one. The cold call includes opening the pool. Each full frame
must match the serial SHA-256. Previews must match the central 128 rows.
The instrumentation counts pixel jobs and sums outgoing input transfers
in the first call. The last transfer size per worker estimates reusable
JavaScript buffer space separately from WASM capacity. Neither quantity
measures total process memory.

## Memory and scope

Memory values are **WebAssembly linear memory capacity in bytes**, sampled
after input setup, after the first invocation and after the last timed call.
The worker measurement sums all instances in one pool. Wasm memory grows in
pages and does not shrink with garbage collection. It includes reserved space,
managed inputs and outputs, and excludes the browser process, JavaScript arrays,
the generator and other variants. It is neither live allocations nor peak RSS.
No worker capacity growth after the first equal-size frame is allowed by this test.

These are comparisons against the corresponding Dnet.Image implementation.
They do not measure Rust, editor startup, real printer profiles or arbitrary
compressed formats. Timing varies with hardware, thermal state and browser version.
