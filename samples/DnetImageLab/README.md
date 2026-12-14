# DnetImageLab

Standalone side-by-side comparison of [Photon 0.3.3 rebuilt for Rust/WASM with SIMD](SIMD.md) and [Dnet.Image](../../src/Dnet.Image/README.md)
compiled with NetWasm AOT and SIMD. The interface opens in Spanish with a local sample. Choose EN to switch languages without discarding the image or history. Drop a PNG, JPEG or WebP to run on
your own pixels. Files stay in the browser. The lab accepts images up to 32 MiB, 12 megapixels and 16,384 px per side.

## Graphics

Open [Graphics](http://127.0.0.1:8768/graphics.html?lang=en) from the header. Each demo has a direct link
through the `op` query parameter. A separate NetWasm worker loads only on this page.

- `vector` renders an original SVG landscape through Dnet.Image.Vector and Scene. Change the palette,
  sun height, trees and reflections, then save the SVG source or the rendered PNG.
- `animation` samples an eight-second SceneTimeline over a cached landscape. Scrub or pause to save a frame.
  Playback starts paused when the browser requests reduced motion.
- `typography` lays out editable text with Roboto or a local TrueType, WOFF or WOFF2 font with TrueType outlines up to 8 MiB.
  Variable fonts expose their design axes. Reset restores Roboto.
- `gpu` applies contrast, saturation and sepia to the same 960 × 540 sample on every change.
  Drag the divider to compare the original with the filtered pixels. Auto requests WebGPU and
  reports a CPU fallback when necessary. The PNG contains the full filtered image.

The readout shows the last worker call including pixel extraction and GPU readback when applicable.
It excludes module startup, source photo decoding, font file loading, worker messaging and canvas painting.
The first animation frame also builds the background. These interactive timings are separate from the
[comparison methodology](METHODOLOGY.md).

## Documentation

Open **Doc** on any page to search the comparison, graphics demos, RGBA16 operations and the public
C# API of all twelve Dnet.Image packages. Select an operation to run it here or open the other lab in a new tab
with its sample. The lab loads the [generated API reference](../../docs/api/README.md) only when you open Doc.

Open **Doc → Licenses** or the footer link to read and download the local notices for Dnet.Image,
ModernFormats and the rebuilt Rust reference. Keep `graphics/notices/`, `precision/notices/` and `reference/`
when deploying the lab. This software is based in part on the work of the Independent JPEG Group.

## Run locally

```sh
dotnet publish samples/DnetImageLab -c Release
python3 tools/e2e/serve_static.py samples/DnetImageLab/bin/Release/net10.0-netwasm/publish 8768
```

Open [DnetImageLab](http://127.0.0.1:8768/). Dockerfile.showcase also serves this independent publish under
`/netwasm/dnet-image-lab/`. Only this lab and the reference benchmarks need the [pinned module and notices](../../tools/e2e/image/reference/THIRD-PARTY-NOTICES.md).
The editor and the main Showcase keep their C# default.

## Review a comparison

- [Spanish interface](http://127.0.0.1:8768/?lang=es) and [English interface](http://127.0.0.1:8768/?lang=en)
- [Spanish methodology](http://127.0.0.1:8768/?lang=es#method) and [English methodology](http://127.0.0.1:8768/?lang=en#method)
- [Measurement protocol and reproducible capture](METHODOLOGY.md)
- [Browser results and limitations](RESULTS.md)
- [Photon 0.3.3 rebuilt with and without SIMD](SIMD.md) explains the public build, the two local controls and the alternating Rust-only check.

**Compare** runs the selected operation. **Run all 148 functions** uses one default configuration per exported function. The lab checks the names against the original module and the C# exports at startup. The five sampling filters and 22 presets are parameter choices. PNG, JPEG and WebP encoders are additional methods and can be compared individually.

**Side by side** shows both outputs. **Slider** reveals them underneath a movable divider. **Differences** displays the largest absolute channel difference per pixel in magenta, amplified eight times. The preview retains the first failing pair or the last measured output. Encoded files are checked before decoding them for display. Downloads contain the encoded file or a PNG of the canvas.

The two timing modes share a single classification rule across the result cards, history, suite summary and CSV. Switch metrics without rerunning. The table keeps excluded timings visible. The CSV uses English headers and operation labels in both languages and includes the Photon build, individual block times, call counts and verification counts by round. The result cards and CSV also report Wasm linear memory capacity. Page and worker instances are separate. Capacity includes reusable space and can reflect earlier operations. Clearing history clears the records, while reloading the page creates new instances.

## Tests

Run `samples/DnetImageLab/test.sh` with the Playwright browsers installed. The tests cover the scoring rules, AOT builds under the deployment CSP, the two locales, all export names, transparent pixels, additional encoders, per-round validation and output downloads. They also check lazy graphics loading,
SVG and PNG downloads, animation loop continuity, variable font rendering and GPU/CPU pixel parity. A fault injection test uses a separate browser context to verify that an early mismatch cannot disappear.

### JPEG, WebP and PNG export benchmarks

For an interactive run, choose **Encode · JPEG** (quality 95), **Encode · WebP**
(lossless) or **Encode · PNG**, **10** rounds and **With transfers**.
All three exports are additional comparisons outside the 148-function score.
The operation timer includes the return of the encoded file from WASM. The
total also includes loading the same RGBA input into each engine and the
surrounding call overhead. Neither timer includes decoding the source JPEG,
checking the encoded files or drawing the preview.

To compare two Release publications, run the [focused probe](../../tools/e2e/image/lab/encoders.mjs)
from the repository root with Node 24 and the browser test project's Playwright
browsers. Supply the two published directories, each containing `worker.mjs`,
`dolomitas.jpg`, `browser/` and `reference/`.

```bash
for format in jpeg webp png decode-jpeg decode-webp; do
  node tools/e2e/image/lab/encoders.mjs --"$format" artifacts/image/codecs/before artifacts/image/codecs/after
done
```

For the historical byte-exact `--decode-jpeg` probe, use the same npm reference in **both** temporary publish directories. The SIMD rebuild can trigger a [JPEG decode mismatch](SIMD.md#optional-jpeg-decoding), which stops this strict probe. Keep the public lab on the SIMD build.

The decode options time `base64_to_image` on identical files prepared with Rust outside the timers. The total includes Base64 handling and the RGBA download.

The probe uses the published worker and the normal warm-up, alternating order
and scoring rules. Each browser runs the earlier, updated, updated and earlier
builds on fresh pages. The JSON report in the second directory includes both
the individual ten-round sessions and pooled per-call medians. Source and
output hashes are compared within each browser because JPEG decoding can
differ between browsers. Every measured output must match Photon 0.3.3 byte
for byte. Append a file path after the two directories to override the report
path. The original `png.mjs` command still works.

Outside the timed sessions, both builds must match Rust and each other on 54
synthetic images covering transparency, vector tails, repeated bytes, filter
ties and stored DEFLATE block boundaries. JPEG repeats the checks at qualities
1, 20, 40, 60, 75, 85, 90, 95 and 100 (486 files). WebP adds four checks around
the 4,096-pixel run limit and one for long Huffman codes (59 files).

## Sample asset

[Dolomitas.jpg](wwwroot/dolomitas.jpg) was created for this sample with the built-in image generation tool.
The generation prompt was

> A single photorealistic landscape photograph, wide horizontal 16:9 composition, full bleed. Morning in the Italian Dolomites. A majestic rugged jagged pale limestone massif in glowing peach-orange alpenglow dominates the upper center, with dramatic shadow detail, a thin scattering of pale peach wispy clouds in clear light blue sky. Dense layered pine forests, warm yellow larches and rich dark green spruce along both banks. A tranquil deep luminous turquoise alpine lake fills the lower half, mirroring the summit and the golden light. A single vivid vermilion red wood canoe seen from the side at a slight diagonal, empty and floating in the lower right third with its reflection and gentle ripples, about one fifth the image width. Clean photographic realism with fine textures for an image-processing test chart, punchy natural colors, crisp clear light, spectacular depth. No people, no graphics, no border, no text, no watermark, no frame.

## Precision Lab

Follow **RGBA16** in the header or open the [Spanish](http://127.0.0.1:8768/precision.html?lang=es) or [English](http://127.0.0.1:8768/precision.html?lang=en) page. The same publish command builds both modules. This page loads its own NetWasm worker on demand. The original module and Photon 0.3.3 are absent from this page.

The default fixture combines colour, grayscale and transparency ramps. Use a single-frame PNG or classic TIFF to supply your own samples. The browser limit is 16 MiB, 2,097,152 pixels and 8,192 pixels per side. Files are processed locally. The fixture and uploaded images supply raw channel values. Each operation defines its own colour interpretation. The browser previews use RGBA8 while the PNG download retains the actual 16-bit result. The sample counter reports RGB values that would change in a round trip through eight bits.

In the HDR · ICC group, **Measure all 16** runs the [shared C# scenes](Precision/PrecisionScene.cs). JSON contains the browser, source dimensions, operation IDs, warm-up count, calls per round, per-call milliseconds, median, sample counts and output checksum. The checksum covers all RGBA16 bytes in little-endian order. It is a reproducibility aid. The [automated tests](../../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) additionally compare every channel with the same workload on desktop .NET in both Chromium and WebKit.

Run `samples/DnetImageLab/test.sh` to validate both pages. Reports are written to `artifacts/image/medium/{chromium,webkit}.json`. See [measurement results and limits](../../docs/image-extensions.md#precision-lab-and-device-colour) for the scope of these measurements. The original comparison and its 148-operation scores stay separate.


### Advanced group

Open the [Spanish](http://127.0.0.1:8768/precision.html?lang=es&group=advanced) or
[English](http://127.0.0.1:8768/precision.html?lang=en&group=advanced) group directly.
The selector switches between HDR · ICC and Advanced. A loaded file stays selected.
**Sample** restores the group's built-in input. The [13 advanced scenes](Precision/PrecisionAdvanced.cs)
use a tilted scan with lines, registration marks and a central blemish.

Each trial starts from the original full-range samples. The timed operation includes
the pixel copy, algorithm, mask generation or feature overlays and output creation.
Inpainting uses a centred rectangle 1/12 of the width and height, with a minimum
of one pixel per dimension. For a one-pixel image it returns the source. Deskew
reports the detected clockwise angle. The line and corner scenes draw at most 12
lines and 64 corners in red. Morphology uses radius 2. SSIM and PSNR compare the
original RGB against an eight-bit round trip with alpha preserved. JSON includes
the measurements under `analysis` and represents infinite PSNR as `"Infinity"`.
The two gray ICC scenes and CMYK reuse a destination between worker calls.
A pixel snapshot or PNG download remains independent of subsequent conversions.
