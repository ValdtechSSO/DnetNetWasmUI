# Dnet.Image.Parallel

An optional NetWasm module for processing RGBA8 and 16-bit pixel buffers with dedicated
module workers. It is separate from the editor and its Lanczos worker. Apps
that do not import the module do not download it. No shared memory is required.

```sh
dotnet publish src/Dnet.Image.Parallel/Dnet.Image.Parallel.csproj -c Release -o artifacts/parallel
```

Serve the output directory over HTTP, including the `browser` subdirectory.
Use JavaScript and WebAssembly MIME types for `.mjs` and `.wasm`. Allow
same-origin module workers in the host's content security policy.
Publish bundles the worker entry point and SDK imports into `browser/worker.mjs`.
Keep the adjacent manifest, adapter and Wasm files for SDK validation. The
original module entry remains available for direct imports.

## Adaptive scheduling and cancellation

Calling `openImagePool()` selects `workers: "auto"`. The first job starts
all required workers concurrently. The page prepares input strips during
startup and dispatches each strip once its worker is ready. A fixed-size
pool waits for all its workers before opening. Each worker reuses its initialized
NetWasm module, private memory and buffers between jobs. Workers have
separate instances. The SDK loads and verifies its artifacts in each worker.

For interactive editing, use `openImagePool({ prewarm: 4, idleMs: 30000 })`
to start up to four workers progressively during idle time. The default
preload count is zero. After 30 seconds of inactivity an adaptive pool
retires extra workers and releases the remaining slot's transfer buffer.
Set `idleMs: 0` to retain the whole pool until disposal. A numeric
`workers` setting from 1 to 8 uses a fixed pool. Inspect `workerCount`
for the current size and `lastWorkerCount` for the last selection.

The adaptive scheduler selects 1, 2, 4 or 8 workers. The first split
starts at 750,000 pixels for colour, Oil and ICC, or 1.5 million for
Gaussian and Sobel. It counts up to four passes per chain and doubles
the weight for expensive preview tiles. Four and eight workers require
four and eight times that threshold. Large neighbourhoods and the number
of reported logical cores further limit concurrency. For sufficiently tall RGBA8 chains covering at least seven million pixels,
each worker receives one strip and processes it in two successive tiles.
The two tiles share the neighbourhood at the seam and use the same WASM
image storage. The worker preserves any halo bytes that the first tile
would overwrite before the second tile loads them. Ordinary transport
holds one transferable strip per worker until reuse or idle retirement.
Shared transport can read overlapping rows directly from the source.

For a smaller JavaScript working set, call
`run8(steps, rgba, w, h, { compact: true })`. Large adaptive jobs then
reuse one smaller transferable buffer per worker across two messages.
This trades another round trip for less retained JavaScript memory.
The option has no effect on fixed pools, shared sources or unsplit jobs.

Use `run8(steps, rgba, w, h, { latest: true })` to supersede the pending
job on a pool dedicated to previews. The new request is validated first.
By default a second request rejects while the pool is busy.

Pass an `AbortSignal` using `{ signal }` in the last options object of
`run8` or after the radius in `run`. To supersede a preview, abort its
controller or call `filters.cancel()` before submitting the next request.
Cancellation rejects pending work with `AbortError`, terminates busy
workers and allows the pool to replace them on demand. Do not write to the
source while the operation is pending.

## RGBA8 filters and preview rows

The optional pool accepts 73 Photon operation names, including the colour aliases and all 17 filter presets.

```js
import { openImagePool } from "./parallel.mjs";

const filters = await openImagePool({ workers: 2 });
const steps = [
    ["gaussian_blur", 3],
    ["oil", 2, 55],
    ["lch", "lighten", 0.25],
    ["selective_saturate", 124, 124, 124, 0.25]
];
try {
    const preview = await filters.run8(steps, rgba, width, height, { firstRow: 100, rowCount: 128 });
    const full = await filters.run8(steps, rgba, width, height);
    // preview matches full.subarray(100 * width * 4, 228 * width * 4).
} finally {
    filters.close();
}
```

Supply the whole straight RGBA8 frame as a `Uint8Array`. The output is a new,
tightly packed rectangle. Supply `firstColumn` and `columnCount` alongside
`firstRow` and `rowCount` to request a tile. The origin defaults to (0, 0)
and the extent defaults to the remaining image. Neighbourhood filters add
overlap on both axes. Coordinates are zero-based.
The example requires at least 228 rows. A pool accepts one request at a time
across both APIs. Close the pool when done to release the worker instances.

| Step | Arguments after the name |
| --- | --- |
| `invert`, `solarize`, `sepia` | None |
| `grayscale`, `grayscale_human_corrected`, `desaturate` | None |
| `r_grayscale`, `g_grayscale`, `b_grayscale`, `decompose_min`, `decompose_max` | None |
| `alter_channels` | Three signed RGB offsets from −255 through 255 |
| `alter_red_channel`, `alter_green_channel`, `alter_blue_channel` | One signed offset from −255 through 255 |
| `tint` | Three RGB bytes |
| `adjust_contrast` | Finite contrast value |
| `gaussian_blur` | Nonnegative integer radius |
| `oil` | Positive integer radius, intensity. Both axes must have at least two pixels |
| `adjust_brightness` | One signed offset from −255 through 255 |
| `inc_brightness`, `dec_brightness` | One unsigned byte |
| `gamma_correction` | Three finite RGB exponents |
| `mix_with_colour` | Three RGB bytes followed by opacity |
| `monochrome`, `monochrome_tint`, `duotone_tint` | Three RGB bytes |
| `duotone` | Two RGB triples |
| `filter` | One case-sensitive preset name, with the original mauve fallback |
| `neue`, `lix`, `ryo`, `lofi`, `pastel_pink`, `golden`, `cali`, `dramatic`, `firenze`, `obsidian` | None |
| `duotone_violette`, `duotone_horizon`, `duotone_lilac`, `duotone_ochre` | None |
| `hsl`, `hsv`, `hsluv`, `lch` | Mode and amount. Use `shift_hue` in turns or `lighten`, `darken`, `saturate`, `desaturate` with a relative amount |
| `selective_hue_rotate` | Reference R, G, B and degrees |
| `selective_lighten`, `selective_saturate`, `selective_desaturate` | Reference R, G, B and relative amount |
| `selective_color_convert` | Reference R, G, B, replacement R, G, B and fraction |
| `selective_greyscale` | Reference R, G, B |

Each of the four spaces also accepts one-amount names with the prefixes
`hue_rotate_`, `saturate_`, `desaturate_`, `lighten_` and `darken_`.
For example, `["hue_rotate_hsluv", 0.25]` rotates by one quarter turn.

Compatible adjacent operations such as inversion, gamma, channel offsets,
tint and contrast compose into a four-channel lookup table. This preserves intermediate
rounding and alpha changes. Other steps flush that table first.

RGB colours use individual bytes. Each worker loads each band once and
applies the steps in order to the same mutable image, including the usual
8-bit rounding between steps. Only the requested output rows come back.
The band overlap adds three effective radii for each Gaussian and one
radius for each Oil. An extra row above internal bands preserves Oil's
exclusion of row zero. Brightness and Firenze include a guard so that only
the final pixel of the whole frame receives Photon's end-of-image treatment. Workers reuse matching band dimensions and scratch
buffers. Each active worker has its own memory, including its colour table.
Measure the transfer and startup costs for your workload before enabling
multiple workers, especially for small previews.

### Optional shared transport

On an isolated page (`crossOriginIsolated`) with shared memory available,
use a `Uint8Array` backed by a `SharedArrayBuffer` and set `shared: true`
in the options of `run8`. The output is a fresh shared array. Workers
read overlapping sections of the same input and write disjoint output
rows. The page can use the result after the promise resolves. Each worker
still copies its band into private WASM memory. For a narrow shared input the worker copies each requested row directly
into the corresponding Wasm tile, skipping the unrelated columns. Ordinary transferable buffers remain the default.
Shared mode rejects requests without isolation or shared input.

## 16-bit filters and profiles

```js
import { openImagePool } from "./parallel.mjs";

const filters = await openImagePool({ workers: 2 });
try {
    const blurred = await filters.run("gaussian", rgbaBytes, width, height, 5);
    const edges = await filters.run("sobel", blurred, width, height);
    // Consume edges before releasing application-owned buffers.
} finally {
    filters.close();
}
```

Use a two-byte-aligned `Uint8Array` of four little-endian 16-bit samples per
pixel. Input remains owned by the caller. Each returned buffer is independent.
Use straight RGBA for Gaussian, Sobel and the RGB matrix conversion. For ICC,
prepare a pool with `profiles: [sourceIccBytes, destinationIccBytes]` using
two `Uint8Array` values.

| Operation | Input | Result |
| --- | --- | --- |
| `gaussian` | RGBA16 and optional integer radius, 5 by default | RGBA16 with original alpha |
| `sobel` | RGBA16 | Global Sobel magnitude including Photon alpha restoration |
| `rgb` | RGBA16 and RGB matrix profiles | RGBA16, media-relative, alpha unchanged |
| `cmyk` | CMYK16 and CMYK to RGB profiles | RGB16, three samples per pixel |

A pool accepts one frame at a time. Reuse it for successive frames and close it
on disposal. Closing rejects pending work. A worker error shuts down the pool.
Select one to eight workers. The image limit is 32,768 per side and 64 Mi pixels,
subject to the browser's memory budget. Each worker retains the input band and
reuses its scratch space. CMYK conversion reads four samples and writes
three into the same private strip. The unused tail stays private. Gaussian writes back after capturing each horizontal
row in a ring. Sobel places the output two rows before the input, replacing each
source row only after its last use. The dispatcher supplies the global alpha
mask so the worker can finish each output row in one pass.

Gaussian bands overlap by three effective radii for the three box passes.
Sobel uses one row of overlap. Before splitting Sobel, the dispatcher checks
both directional alpha responses across the entire frame, stopping once both
are present. The main thread does this scan and assembles the result. Each
worker copies its private input band into Wasm. Gaussian, Sobel and ICC reuse
the transfer buffer for the result when the dispatcher assembles several
bands. A single worker returning a shorter RGB result allocates an exact-sized
buffer for it. The dispatcher reads
only the output view and assembles independent results. The input supplied
by the application stays attached and unchanged. Small images may use fewer bands than the configured worker count.

Gaussian uses SIMD for vertical means with divisors up to 255. Larger radii
and odd tails use the exact scalar implementation. SIMD Sobel retains two
columns of signed differences and weighted sums for each next pixel. Both
axes are clipped before computing the magnitude in binary64. ICC vectorization is opt-in via `-p:ImageIccSimd=true` when building
from source. The default uses scalar ICC kernels in parallel because a single
SIMD worker was slower on the test profiles. See the [benchmark](../../tools/e2e/image-blocks/README.md).
