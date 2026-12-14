# Optional Dnet.Image packages

All eleven extensions reference [Dnet.Image](../src/Dnet.Image/README.md). Scene adds Drawing and Typography. Vector uses Scene, Drawing and Typography. Pdf uses Scene and Typography. Animation, Gpu and Gpu.Native use Scene. Gpu targets NetWasm. Gpu.Native targets .NET 10 desktop and brings in Brew.Wgpu with platform-specific binaries. The remaining packages target .NET 10 and can also be used from NetWasm. The core references none of the extensions. The comparison page of DnetImageLab uses the core alone. The editor bundles a separate worker that uses the core and Advanced. Its optional [layer panel](../src/Dnet.NetWasm.ImageEditor/README.md#layers) loads Scene, Drawing, Typography and Vector in a separate page module when the user adds a layer. The [precision page](../samples/DnetImageLab/README.md#precision-lab) loads a separate AOT module with Advanced, Drawing, Typography, ModernFormats and ColorManagement. The extension previews are built locally and are outside the NuGet.org publishing workflow.

| Package | Current scope |
|---|---|
| [Dnet.Image.Advanced](../src/Dnet.Image.Advanced/README.md) | RGBA8 and RGBA16 restoration, feature detection, adaptive equalization, morphology, PSNR, SSIM and block processing of raw rasters and PNG |
| [Dnet.Image.Animation](../src/Dnet.Image.Animation/README.md) | Keyframed scene transforms, cubic timing, looping and a Lottie player for 2D shapes, gradients, masks, text and precompositions. |
| [Dnet.Image.Drawing](../src/Dnet.Image.Drawing/README.md) | RGBA8 and RGBA16 shapes, Bézier curves, SVG path data, gradients, patterns, shadows, transforms, clipping, masks and layers |
| [Dnet.Image.Typography](../src/Dnet.Image.Typography/README.md) | RGBA8 and RGBA16 text, variable TrueType fonts, WOFF and WOFF2, COLR v0 and static v1 paints, Unicode variation sequences, mixed Latin, Hebrew and Arabic text, GSUB ligatures, GPOS pairs and mark anchors, measurement, word wrapping, styled spans, spacing, justification, fallback and truncation |
| [Dnet.Image.ModernFormats](../src/Dnet.Image.ModernFormats/README.md) | AVIF, HEIC, JPEG XL, WebP and 16-bit PNG, APNG and TIFF codecs, RGBA16 channels, greyscale, noise, text, effects, presets, colour and layer compositing, geometry, resizing, convolution, photo adjustments, floating-point PQ and HLG editing, three tone mappers, animation, embedded metadata, signature detection and JPEG XL containers. |
| [Dnet.Image.ColorManagement](../src/Dnet.Image.ColorManagement/README.md) | RGBA8 and RGBA16 ICC v2/v4 RGB matrix, gray and CMYK, LUTs, rendering intents, black point compensation, profiled JPEG input and tagged image export. |
| [Dnet.Image.Scene](../src/Dnet.Image.Scene/README.md) | Record, serialize and replay drawings with nested clips, gradients, text and images. Reuse layers and redraw dirty regions. |
| [Dnet.Image.Vector](../src/Dnet.Image.Vector/README.md) | Static SVG, compound selectors, symbols, text spans, gradients, patterns, clip paths, masks, filter graphs, boolean fills, curve-preserving contours, arc-length sampling, dashed strokes, nested SVG viewports and scene interchange. |
| [Dnet.Image.Pdf](../src/Dnet.Image.Pdf/README.md) | Write multipage vector and image PDFs with selectable text, glyph subsets, gradients, transparency, RGB ICC, hierarchical bookmarks, internal links and metadata. |
| [Dnet.Image.Gpu.Native](../src/Dnet.Image.Gpu.Native/README.md) | Desktop Metal, Vulkan and Direct3D 12 compute, cached pipelines, resident RGBA8 surfaces, scene rendering and regional readback. |
| [Dnet.Image.Gpu](../src/Dnet.Image.Gpu/README.md) | Resident WebGPU surfaces, cached textures, partial readback, programmable WGSL, RGB lookup, erosion, dilation, Canvas presentation, bicubic resize, affine transforms, blend modes and scene rasterization on NetWasm. |

## Build and verify

Run these commands from the repository root in Bash. The last two commands require the browser test project's Playwright Chromium and WebKit installations.

```bash
feed="$PWD/artifacts/image/extensions/packages"
for project in src/Dnet.Image src/Dnet.Image.{Advanced,Drawing,Typography,ModernFormats,ColorManagement,Scene,Animation,Vector,Pdf,Gpu,Gpu.Native}; do
    dotnet pack "$project" -c Release -o "$feed"
done
tools/check-image-extensions.sh "$feed"
tools/e2e/image-addons/run.sh -p:ImageFeed="$feed" -p:RestorePackagesPath="$(mktemp -d)"
tools/e2e/image-extensions/run.sh
```

The package check runs a separate .NET consumer for each desktop extension with a fresh package cache. The image-addons test loads Animation, Scene, Vector, Pdf and Gpu together from NuGet, compares CPU and WebGPU results in Chromium, forces CPU fallback in WebKit and writes sample PDFs under `artifacts/image-addons`. Run `python3 tools/e2e/image-addons/check-pdf.py` for independent PDF validation with qpdf, pypdf, pypdfium2 and Pillow. Omit both properties to run from project references. The image-extensions AOT check exercises the five precision packages together. It renders the same [640 × 360 scene](../tools/e2e/image-extensions/DrawingScene.cs) on .NET and in Chromium and WebKit, comparing every returned RGBA byte with the desktop result. For each browser the test saves a PNG and JSON report in `artifacts/image/drawing`. It discards three warm-up calls and records the median of 15 calls. Each call includes scene construction, path parsing, drawing, snapshot copies and transfer to JavaScript. Loading the module, encoding the PNG and presenting the image are outside the timed section.

For an independent check of international text, set `DNET_IMAGE_RTL_TTF` to paths to DejaVu Sans and Noto Sans Arabic separated by the platform path separator. Run `tools/e2e/image-addons/run.sh`, then `python3 tools/e2e/image-addons/check-shaping.py` in the same environment. Set `HARFBUZZ_LIBRARY` if the local HarfBuzz shared library is outside the system search path. The browser test compares glyph IDs, source ranges and mixed-direction RGBA output with .NET. The Python check compares single-direction glyph IDs with HarfBuzz. It does not evaluate line breaking, visual order across scripts or exact font metrics. The fonts and HarfBuzz are external test inputs and are never packaged.

### Native GPU checks

The [native harness](../tools/e2e/image-native/Program.cs) checks the selected API, input ownership, disposal, rollback after a shader compilation error, partial readback and 37 exact RGBA8 comparisons. Pick the appropriate command on a supported host. Use a matching graphics driver. The [manual workflow](../.github/workflows/image-native.yml) also accepts software adapters for functional checks.

```bash
dotnet run --project tools/e2e/image-native -c Release -- metal --benchmark
dotnet run --project tools/e2e/image-native -c Release -- vulkan --benchmark
dotnet run --project tools/e2e/image-native -c Release -- d3d12 --benchmark
```

For package testing pass `-p:ImageFeed="$feed" -p:RestorePackagesPath="$(mktemp -d)"` before the double dash. On a headless Linux machine with Mesa, use `vulkan --allow-software` instead of the benchmark. Use `VK_DRIVER_FILES=/missing` with `vulkan --expect-fallback` to check a missing driver. Explicit API requests must fail in that case and Auto must report its CPU fallback.

The 2026-12-14 Release run on Apple M5 Pro used Metal. Each 3840 × 2160 frame applied contrast (112), saturation (126), sepia (75) and a 512 × 512 screen blend with opacity 192. Inputs were seeded RGBA8. Each path used its own previous frame. The order rotated over two warm-ups and seven timed rounds. GPU measurements used an open device, excluded pipeline compilation and included full readback. The resident path reused its input and scratch buffers. Comparisons ran outside the timed interval. All nine frames matched the managed reference byte for byte.

| Desktop path | Median | Range |
|---|---:|---:|
| Managed .NET CPU | 261.98 ms | 220.07–278.70 ms |
| Metal upload, dispatch and readback | 16.12 ms | 15.33–36.28 ms |
| Resident Metal with full readback | 10.15 ms | 8.04–13.15 ms |

Final RGBA SHA-256 was `BEBA7211CD75C27ADA28E98B2C0F01C2F7B535C9199664D107472208A918DE88`. This is a desktop workload. The browser check below uses a different harness. Linux ARM64 Vulkan ran the functional checks with Mesa llvmpipe. Windows x64 and ARM64 were cross-published. Direct3D 12 execution still requires Windows.

The raw Dnet.Image.Gpu.Native DLL measured 75,264 bytes. Brew.Wgpu added 124,416 managed bytes and a native binary of 2,206,384 bytes on macOS ARM64, 3,347,208 on Linux ARM64, 3,621,888 on Windows x64 and 3,230,208 on Windows ARM64. These numbers exclude existing Dnet.Image dependencies. Use a runtime-specific publish to select a single library. No desktop runtime ships in the browser app.

### Web fonts, animation, SVG and PDF checks

Run `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~ImageMediumTests` to check the four extensions. The [test cases](../tests/Dnet.NetWasm.UnitTests/ImageMediumTests.cs) use generated OpenType tables, compressed fonts and small deterministic scenes. The [AOT checks](../tests/Dnet.NetWasm.BrowserTests/ImageAddonBrowserTests.cs) compare both compressed wrappers of a COLR v1 glyph with the desktop TrueType render. To include real transformed web fonts, set `DNET_IMAGE_WEBFONT` to the common path without suffix for matching .ttf, .woff and .woff2 files before running the add-on harness. The optional test compares a sample of twelve supported characters against the desktop TTF. The [PDF checker](../tools/e2e/image-addons/check-pdf.py) verifies the outline tree, internal destination, ICC stream, soft mask and rendered colours in both browser outputs.

Release sizes on 2026-12-14, measured before and after the extension changes. Values are uncompressed file bytes. The browser builds link only the functionality reachable from each entry point. The DLL rows describe individual assemblies and exclude dependencies.

| File | Before | After | Change |
|---|---:|---:|---:|
| Dnet.Image.dll | 262,656 | 262,656 | 0 |
| Dnet.Image.Typography.dll | 75,264 | 94,208 | +18,944 |
| Dnet.Image.Animation.dll | 24,576 | 31,744 | +7,168 |
| Dnet.Image.Vector.dll | 80,384 | 87,552 | +7,168 |
| Dnet.Image.Pdf.dll | 37,376 | 42,496 | +5,120 |
| DnetImageLab.wasm | 432,617 | 432,617 | 0 |
| ImageGraphics.wasm | 2,019,330 | 2,358,730 | +339,400 |
| ImagePrecision.wasm | 605,327 | 623,449 | +18,122 |
| Dnet.Image.Worker.wasm | 159,355 | 159,355 | 0 |
| Dnet.Image.EditorLayers.wasm | 1,901,601 | 2,015,032 | +113,431 |

Publish `samples/DnetImageLab` and `samples/Dnet.NetWasm.Showcase` in Release to inspect the separate files. The Lab opens Graphics and Precision on demand. The editor loads EditorLayers when using overlays and project files. The synthetic ImageAddons test module also includes additional exported tests and is excluded from the application sizes.

### Reproduce the 4K graphics check

After publishing the image-addons harness, run `node tools/e2e/image-addons/measure-graphics.mjs`. The script writes `artifacts/image-addons/graphics4k.json`. Each case opens a fresh 3840 × 2160 NetWasm session, performs two warm-ups and records seven frames. The reported time is the per-frame median. The final full-frame hashes must agree across the implementations in each workload.

- The scene moves a 192 × 128 overlay by 32 pixels. Both paths use the retained frame. The full redraw invalidates the entire viewport. The partial redraw invalidates 224 × 128 pixels. Neither path copies the frame for presentation.
- The image pipeline applies contrast, saturation and sepia followed by a 512 × 512 screen blend. Each frame uses the preceding result. CPU and WebGPU roundtrip return a complete frame. Both resident paths upload once during setup and reuse the overlay texture. One downloads a 512 × 512 patch per frame and the other downloads the full frame. Final verification reads the whole image outside timing.
- The memory readings describe WebAssembly linear memory capacity and the maximum logical size of explicitly allocated WebGPU buffers and textures through the timed frames. These are separate measures. They exclude JavaScript heap, driver overhead, staging allocations and the final verification readback. The Chromium harness requests SwiftShader and records the reported adapter. WebKit runs CPU and scene cases.

For a physical adapter run `node tools/e2e/image-addons/measure-graphics.mjs --hardware`. It launches full Chromium, requests Metal on macOS, rejects unreported and known software adapters and writes `artifacts/image-addons/graphics4k-hardware.json`. Check the recorded adapter before reporting results. The default harness remains available for SwiftShader and WebKit.

### Local 4K measurements on 2026-12-14

Chromium 149.0.7827.55 reported `apple metal-3`. Both versions used the same protocol and scene inputs. The two scene cases produced the same final RGBA hash before and after the raster changes. All four filter paths also agreed on the final hash.

| Scene | Previous median | Current median | Previous WASM capacity | Current WASM capacity |
|---|---:|---:|---:|---:|
| Full redraw | 105.9 ms | 7.4 ms | 178.2 MiB | 87.1 MiB |
| Dirty rectangle | 0.9 ms | 0.4 ms | 84.6 MiB | 83.3 MiB |

| Filter path | Median | Pixels read back per frame |
|---|---:|---:|
| Managed CPU | 158.5 ms | Full image in managed memory |
| GPU round trip | 31.8 ms | 8,294,400 |
| Resident GPU with full readback | 9.8 ms | 8,294,400 |
| Resident GPU with region readback | 5.1 ms | 262,144 |

These measurements describe the harness on this machine. The editor uses different kernels and adds Canvas presentation. The region case transfers fewer pixels. WebAssembly capacity excludes GPU memory, browser memory and driver overhead.

### Bounded decoder tests

Run `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~ImagePriorityTests`. The [seeded tests](../tests/Dnet.NetWasm.UnitTests/ImagePriorityTests.cs) exercise 64 truncations and 192 bit mutations per input across 11 core containers and three modern formats. They check decoded pixel and frame bounds as well as controlled errors. The suite also checks the lab photograph against an undersized pixel budget and roundtrips it through PNG. This is a finite regression corpus.

The [typography scene](../tools/e2e/image-extensions/TypographyScene.cs) uses the same dimensions, byte comparison and timing protocol. It passes the existing Roboto TTF to NetWasm from JavaScript before warm-up. The timed calls include paragraph layout, glyph decoding, rasterization, compositing and RGBA transfer. Reports and PNGs go to `artifacts/image/typography`. To test a different TrueType file with Spanish glyphs, set `DNET_IMAGE_TEST_TTF` to an absolute path before running the browser check. Custom results go to the `custom` subdirectory. The font stays outside the published module.

The [colour test](../tools/e2e/image-extensions/ColorScene.cs) starts with a 640 × 360 sRGB gradient with a varying alpha band. The input is reused. Each call parses the source profile, constructs a transform, converts the pixels and returns either RGBA or an ICC-tagged PNG to JavaScript. The test decodes the PNG outside the timed section and checks every RGBA byte and the full Display P3 profile against .NET. The reports use the same warm-up and sampling protocol in `artifacts/image/colour` and `artifacts/image/colour/png`. To measure module size with conversion alone, publish the harness separately with `-p:ImageIncludeColorExport=false`. The browser tests use the default build with both exports.

To try the packages from a separate .NET 10 project, use the same local feed or a directory containing the extracted `.nupkg` files.

```bash
dotnet add package Dnet.Image.Drawing --source "$feed" --prerelease
dotnet add package Dnet.Image.Typography --source "$feed" --prerelease
```

```csharp
using Dnet.Image;
using Dnet.Image.Drawing;
using Dnet.Image.Typography;

var canvas = new DrawingCanvas(640, 320);
canvas.FillRectangle(0, 0, 640, 320, new Rgba(21, 33, 54, 255));
var caption = Paragraph.Render("Morning light\n07:30", 640, 46,
    new Rgba(255, 241, 211, 255), TextAlignment.Center, lineGap: 8);
canvas.DrawImage(caption, 0, (320 - caption.Height) / 2);
byte[] png = canvas.Snapshot().GetBytes();
```

## Modern image decoding and encoding

The following measurements cover the earlier codec builds. See [the latest comparison](#progressive-jpeg-webp-and-icc-editing) for the current bundle and 4K results.

The [managed codecs](../src/Dnet.Image.ModernFormats/README.md) are optional. Use `ModernImage.Decode` and `ModernImage.Encode` for mixed formats or the format-specific methods for smaller AOT builds. The editor and DnetImageLab do not reference the extension. The measured core assembly stayed at 213,504 bytes. The two DnetImageLab builds had the same SHA-256 and measured 399,732 bytes each, or 167,814 bytes with Brotli quality 11.

### Reference pixels

The [conformance runner](../tools/image-modern-conformance.cs) checks the encoded files and reference buffers against the upstream manifest's SHA-256 values. It decodes the valid AVIF, HEIC and JPEG XL fixtures, checks the frame counts and oriented dimensions, and compares every channel of every output frame. It applies the reference orientation independently and rounds 16-bit samples to the nearest 8-bit value. The first table covers RGBA8 output. The high-precision comparison below uses the original 16-bit references.

| Format | Files | Byte-exact files | Files differing by at most 1 level |
|---|---:|---:|---:|
| AVIF | 189 | 185 | 4 |
| HEIC | 125 | 119 | 6 |
| JPEG XL | 54 | 44 | 10 |
| Total | 368 | 348 | 20 |

The largest absolute channel difference across 596 frames was 1 out of 255. The references come from the [pinned corpus](https://github.com/meziantou/Meziantou.Framework/tree/e8fb38de476f63e24f38eba1afc49fc71d5206a4/tests/Meziantou.Framework.Imaging.Fixtures) with per-file provenance and decoder details. The adaptation and fixtures share an upstream project. The references are independent of this Dnet.Image build. The 20 small files included here (13 original fixtures and seven additional high-precision cases) are CC0-1.0 test images generated by Meziantou.Framework.Imaging contributors. Their original paths and checksums are listed in [third-party.json](../third-party.json).

To repeat the full check with SDK 11 and .NET 10, use a fresh checkout for the corpus. Ordinary unit and browser tests need only the included fixtures.

```bash
upstream="$(mktemp -d)"
git clone --filter=blob:none --no-checkout https://github.com/meziantou/Meziantou.Framework.git "$upstream"
fixtures=tests/Meziantou.Framework.Imaging.Fixtures
git -C "$upstream" sparse-checkout set "$fixtures/avif" "$fixtures/heic" "$fixtures/jxl"
git -C "$upstream" checkout --detach e8fb38de476f63e24f38eba1afc49fc71d5206a4
dotnet run --file tools/image-modern-conformance.cs -c Release -- "$upstream/$fixtures"
```

### Browser measurements

The RGBA8 browser test compares all 20 frames of the 13 original files against desktop .NET. Chromium 149.0.7827.55 and WebKit 26.5 returned identical RGBA bytes on this run. Each measurement includes the encoded input transfer, decoding, copying every frame into a contiguous byte array and transferring it to JavaScript. Loading the module, base64 conversion, verification and canvas display are excluded. The test discards three warm-up calls and takes the median of 15 batches of 32 calls, dividing each batch duration by 32 to handle coarse browser clocks. Per-file JSON reports go to `artifacts/image/modern`.

| Fixture | Dimensions | Chromium ms per call | WebKit ms per call |
|---|---:|---:|---:|
| lossless-rgb8-64x64.avif | 64 × 64 | 0.316 | 0.250 |
| lossless-rgb8-64x64.heic | 64 × 64 | 0.269 | 0.250 |
| lossless-groups.jxl | 140 × 132 | 0.862 | 0.719 |

These are small, synthetic inputs of different sizes. The times describe warm calls on one machine and do not predict large-photo latency or rank the codecs.

### Browser encoding and independent decoding

The encoder test starts from the same 64 × 64 RGB fixture for all formats, then sets the alpha channel to the pixel index modulo 256. Each browser makes three warm-up calls and records the median of 15 batches of four exports, divided by four. A call transfers RGBA to NetWasm, creates a document, encodes it with effort 2 and returns the file to JavaScript. File verification, module startup and base64 conversion are outside the timed interval. These are small-image measurements. They do not predict the cost of exporting a full-resolution photograph.

| Format | Mode | File bytes | Chromium ms per export | WebKit ms per export | Independent mean absolute RGB error |
|---|---|---:|---:|---:|---:|
| AVIF | Lossless | 1,796 | 6.200 | 5.250 | 0 |
| AVIF | Quality 85 | 1,067 | 4.925 | 4.250 | 1.105 |
| HEIC | Lossless | 7,815 | 2.600 | 2.750 | 0 |
| HEIC | Quality 85 | 3,134 | 2.375 | 2.750 | 1.018 |
| JPEG XL | Lossless | 2,617 | 0.225 | 0.250 | 0 |
| JPEG XL | Quality 85 | 883 | 0.400 | 0.500 | 1.233 |

All twelve browser files matched their respective .NET encodings byte for byte. The independent check decoded AVIF and HEIC with FFmpeg and JPEG XL with macOS ImageIO. It recovered every RGBA byte for the lossless cases and every alpha byte for quality 85. The error column is the mean absolute difference per RGB channel on the 0–255 scale. Codec quality settings are not perceptually equivalent. The animation and metadata checks separately transcode the three-frame JPEG XL and tagged AVIF fixtures into each format in both browsers, then check the resulting documents on .NET.

Run `tools/e2e/image-extensions/run.sh` first. The browser test writes files and raw timing samples under `artifacts/image/encode`. To verify the exports independently, run `node tools/e2e/image-extensions/check-exports.mjs` with FFmpeg supporting AV1, HEVC and JPEG XL. On macOS, the script can use ImageIO via `sips` when FFmpeg lacks JPEG XL. These programs are test tools only.

### High precision and HDR

`ModernImage.Decode16` returns straight RGBA16 samples with the source transfer curve. `ModernImage.Encode16` can write 10- and 12-bit AVIF and HEIC and 10-, 12- and 16-bit JPEG XL. The [package guide](../src/Dnet.Image.ModernFormats/README.md#high-precision-and-hdr) describes depth selection, metadata limits and the optional PQ and HLG preview. The core uses RGBA8. For high-precision photo adjustments, keep the document in this optional package.

The conformance run compared all 99 frames from the 75 files with RGBA16LE references. Of those files, 58 matched exactly and 17 differed by at most one level out of 65,535 per channel. Rounding the RGBA16 output to RGBA8 reproduced the original decoder output on all 596 frames of the 368 files. These are sample comparisons. They do not measure the perceived quality of tone mapping.

The high-precision browser check uses seven extra fixtures and the existing 10-bit AVIF. Both browsers matched desktop .NET for all 13 decoded frames, all eight encoded files and the first-frame previews of the four PQ or HLG inputs. The times below cover input transfer, decoding all frames and returning RGBA16 bytes to JavaScript. They exclude preview generation and encoding. Each value is the median of 15 batches of 32 calls after three warm-ups. These small fixtures are sensitive to browser clock resolution.

| Fixture | Dimensions | Frames | Source bits | Chromium ms per call | WebKit ms per call |
|---|---:|---:|---:|---:|---:|
| color-rec2100-pq.jxl | 9 × 7 | 1 | 16 | 0.037 | 0.062 |
| hdr-mastering-display.avif | 8 × 8 | 1 | 10 | 0.044 | 0.062 |
| lossless-444-ictcp-hlg-12bit.avif | 6 × 8 | 1 | 12 | 0.038 | 0.062 |
| lossless-rgba12.heic | 7 × 6 | 1 | 12 | 0.066 | 0.062 |
| lossless-rgba16.jxl | 8 × 8 | 1 | 16 | 0.031 | 0.031 |
| sequence-444-10bit.heics | 64 × 64 | 3 | 10 | 0.544 | 0.531 |
| sequence-alpha-10bit.avif | 8 × 8 | 4 | 10 | 0.125 | 0.156 |
| lossless-rgba10.avif | 8 × 8 | 1 | 10 | 0.047 | 0.062 |

After running the browser tests, use `node tools/e2e/image-extensions/check-hdr.mjs` to verify four still exports per browser against the upstream RGBA16LE SHA-256 digests. This run used FFmpeg for the native 10-bit AVIF and 12-bit HEIC colour and alpha planes, and ImageIO for the two 16-bit JPEG XL files including Rec. 2100 PQ. All eight decoded images matched their reference digests. Files and timing samples are in `artifacts/image/hdr`.

### Photographic processing in RGBA16

The [seven adjustments](../src/Dnet.Image.ModernFormats/README.md#photographic-adjustments-on-rgba16) operate on a `ImageDocument16` without conversion to RGBA8. The [browser scene](../tools/e2e/image-extensions/Photography16Scene.cs) reuses a synthetic 642 × 362 source with a transparent border and varying alpha. Each call crops to 640 × 360, applies −0.5 stops, temperature +15, automatic white balance, levels and a blue curve, then computes an RGB and luma histogram. The timer includes returning 1,843,200 pixel bytes and 1,048,576 histogram bytes to JavaScript. Source generation, module startup, validation, encoding and display are excluded.

After three warm-ups, the test records 15 calls and compares the last result byte for byte with desktop .NET. Run `tools/e2e/image-extensions/run.sh` and inspect `artifacts/image/photo16/{13,16,18}/{chromium,webkit}.json`. These are warm medians on one machine using a synthetic input, with no claim about large photographs.

| Transfer | Chromium 149 median ms | WebKit 26.5 median ms | Differing bytes against .NET in either browser |
|---|---:|---:|---:|
| sRGB | 8.1 | 7 | 0 |
| PQ | 4.4 | 4 | 0 |
| HLG | 6.3 | 5 | 0 |

For PQ, the first gain operation computes the linear-light thresholds between adjacent output codes and caches 65,535 doubles (524,280 bytes). Subsequent adjustments walk the thresholds in increasing order. The [unit test](../tests/Dnet.NetWasm.UnitTests/ImagePhotography16Tests.cs) compares all 65,536 inputs to the direct ST 2084 equations at −16, −0.5, +0.25, +1 and +16 stops. The earlier implementation evaluated the inverse transfer per table entry and took 13.1 ms in Chromium and 12 ms in WebKit for this scene. These measurements exclude the one-time setup cost.

### Geometry, resizing and convolution in RGBA16

The [spatial methods](../src/Dnet.Image.ModernFormats/README.md#geometry-resizing-and-convolution-in-rgba16) operate on full-range 16-bit samples. The [unit tests](../tests/Dnet.NetWasm.UnitTests/ImageSpatial16Tests.cs) compare separable Lanczos3 against a direct two-dimensional reference, Gaussian blur against six direct passes and the other 16 convolution operations against the RGBA8 core on expanded samples. The latter comparison allows a one-level difference after reduction to eight bits. A separate test checks that a filtered PQ animation retains all RGBA16 values through JPEG XL export and reloading. These tests do not establish parity with a 16-bit Rust implementation.

The [spatial scene](../tools/e2e/image-extensions/Spatial16Scene.cs) returns dimensions and samples for 36 outputs from a 23 × 17 crop, including all five resize kernels, fractional rotation, shears, seam carving and all 17 convolution filters. Both browsers matched desktop .NET for every byte. The four timed cases below each start from the same unmodified synthetic 640 × 360 PQ image. They include allocation, processing and copying RGBA16 to JavaScript. Source creation, codec I/O, tone mapping, display and comparison are outside the timer.

| Operation | Output | Chromium 149 median ms | WebKit 26.5 median ms |
|---|---|---:|---:|
| Lanczos3 | 320 × 180 | 4.3 | 4 |
| Clockwise 90° rotation | 360 × 640 | 0.344 | 0.313 |
| Sharpen | 640 × 360 | 1.4 | 1 |
| Gaussian blur, radius 4 | 640 × 360 | 6.2 | 6 |

Run `tools/e2e/image-extensions/run.sh` to recreate the reports in `artifacts/image/spatial16/{0,1,2,3,4}`. Folder 0 contains the combined parity case. Folders 1–4 correspond to the table rows in order. The test discards three calls and records the median of 15 samples. Rotation uses 16 calls per sample divided by 16 to reduce clock quantization. The other cases use one call per sample. WebKit's single-call measurements have millisecond resolution. These local measurements do not predict large-photo latency.

### Colour and layer composition in RGBA16

The [package guide](../src/Dnet.Image.ModernFormats/README.md#colour-spaces-and-compositing-in-rgba16) describes 26 colour operations, six selective adjustments and 15 blend modes, plus watermark and gradient support. Selection uses full-precision Lab distances. Selective hue rotation takes degrees and uses normalized samples by default. To reproduce the original unscaled sRGB convention, pass `useOriginalScale: true`.

The [colour tests](../tests/Dnet.NetWasm.UnitTests/ImageColour16Tests.cs) compare expanded sRGB samples to the core with a tolerance of one 8-bit level after reduction. They also check adjacent 16-bit codes, primary luminance and gamut limits for BT.709, BT.2020 and Display P3, all 65,536 neutral PQ inputs at two lightness settings, and a JPEG XL animation after colour adjustment and blending. These checks cover selected inputs and independent numerical properties. They do not establish equivalence to a 16-bit Rust implementation.

The [browser scene](../tools/e2e/image-extensions/Colour16Scene.cs) returns 53 separate RGBA16 results on a 17 × 13 test image as one 93,704-byte buffer. All bytes matched desktop .NET in both browsers. Six timed cases use a shared 640 × 360 synthetic gradient with varying alpha. Each call processes the unmodified source and returns 1,843,200 bytes to JavaScript. The timer includes allocation and transfer, excluding source generation, module loading, file codecs, display and comparison. Values are medians of 15 individual calls following three warm-ups on one machine. They do not predict large-photo latency.

| Operation | Input | Chromium 149 median ms | WebKit 26.5 median ms |
|---|---|---:|---:|
| HSL hue rotation, 45° | sRGB | 2.4 | 2 |
| LCh hue rotation, 45° | sRGB | 20.1 | 18 |
| HSLuv lightening, 0.15 | sRGB | 19.1 | 19 |
| Selective saturation, 0.3 | sRGB | 10.3 | 10 |
| Soft light with a mirrored layer | sRGB | 3.7 | 3 |
| LCh hue rotation, 45° | BT.2020 PQ | 22.9 | 22 |

The first PQ colour conversion builds a 43,618-byte index into the existing half-code threshold table. The index narrows the search by exponent and nine mantissa bits. Exact thresholds determine the final code. The same warm PQ benchmark using the direct transfer equations took 27.4 ms in Chromium and 26 ms in WebKit. Run `tools/e2e/image-extensions/run.sh` to recreate the reports under `artifacts/image/colour16`. Folder 0 holds the combined comparison. Folders 1–6 correspond to the table rows in order.

### Effects and filters in RGBA16

The [effects scene](../tools/e2e/image-extensions/Effects16Scene.cs) exercises the [25 effects and 17 filter methods](../src/Dnet.Image.ModernFormats/README.md#effects-and-filters-in-rgba16) on a 17 × 13 image. It calls 16 dedicated filter methods and tests the dispatcher with 22 recognised names and one unknown name. All 64 outputs (113,152 bytes) matched desktop .NET in both browsers. The five larger cases also matched byte for byte.

The [unit tests](../tests/Dnet.NetWasm.UnitTests/ImageEffects16Tests.cs) expand a seeded RGBA8 image by multiplying each sample by 257 and compare compatible operations with Dnet.Image after reducing the result. Alpha must match exactly. Operations that copy or invert pixels also require exact RGB matches. The tests allow one to three byte levels where rounding, gradient precision or multiple operations affect the result. Separate checks cover low-bit error diffusion, gradient endpoints, saturation, a freshly recomputed oil histogram at every pixel and a lossless PQ animation round trip. Photon 0.3.3 uses RGBA8, so the 16-bit timings below measure C# only.

| Operation on 640 × 360 PQ | Chromium 149 median ms | WebKit 26.5 median ms |
|---|---:|---:|
| Firenze | 3.3 | 3 |
| DuotoneLilac | 0.656 | 0.563 |
| Dither(10) | 2.4 | 3 |
| FrostedGlass | 1.9 | 2 |
| Oil(2, 20) | 9.8 | 9 |

Each call starts from the same synthetic gradient with varying alpha. Timings include allocation, processing and copying 1,843,200 bytes to JavaScript. They exclude loading, input generation, codecs, display and comparison. After three warm-up calls, the test records 15 samples. DuotoneLilac uses batches of 16 calls divided by 16 to improve timer resolution. The other rows use one call per sample. These local medians describe one image size and machine. Run `tools/e2e/image-extensions/run.sh` to recreate the reports in `artifacts/image/effects16`. Folder 0 contains the combined comparison and folders 1–5 follow the table order.

### Channels, greyscale, noise and text in RGBA16

The [catalogue check](../tools/e2e/image-extensions/check-catalog.mjs) maps [DnetImageLab's 148 names](../samples/DnetImageLab/wwwroot/operations.mjs) to the generated API. Run `node tools/e2e/image-extensions/check-catalog.mjs` after regenerating the API. It checks entry-point coverage only.

| Scope | Count | Implementation |
|---|---:|---|
| Image processing | 138 | Methods on `ImageDocument16`, including 12 basic channel operations, 13 monochrome operations, two noise effects and two text methods in this update |
| Browser pixel transfers and transformations | 7 | `ImageBrowser16` exchanges unsigned 16-bit samples with the host. Its crop accepts in-bounds integer coordinates. The original fractional Canvas crop remains available in the core. |
| Base64 image decoding | 1 | `ModernImage.Base64ToImage16` accepts AVIF, HEIC and JPEG XL. The original PNG, JPEG and WebP route produces RGBA8. |
| Depth-independent helpers | 2 | The core supplies the DOM startup message and Base64-to-bytes conversion. |

The [unit tests](../tests/Dnet.NetWasm.UnitTests/ImageRemaining16Tests.cs) compare all 29 new pixel operations with the 8-bit core on a seeded 67 × 31 image expanded by 257. Channel operations, min/max, channel extraction and threshold must match exactly after reduction. For arithmetic that rounds at a different precision, the allowed difference is one byte level. Alpha must match exactly except for additive noise and antialiased text. Separate assertions check single-code differences, saturation, repeated channel indices, alpha, noise consumption order, text coverage, decode limits and an animated PQ JPEG XL round trip. The original Photon WASM accepts RGBA8, so the 16-bit comparisons below use desktop .NET as the reference.

The [NetWasm scene](../tools/e2e/image-extensions/Remaining16Scene.cs) returns all 29 outputs for a 67 × 31 crop as 481,864 bytes. Chromium and WebKit matched desktop .NET byte for byte on this buffer and on all 29 full-size outputs. The [browser tests](../tests/Dnet.NetWasm.BrowserTests/ImageExtensionBrowserTests.cs) also compare Base64 and binary decoding of eight fixtures. The [JavaScript host](../tools/e2e/image-extensions/open.mjs) keeps independent `Uint16Array` snapshots and checks clipping, transparent padding, cropping and low-bit preservation across the WebAssembly boundary. These checks cover unsigned backing storage. Drawing to a display canvas can change the samples.

| Operation on 640 × 360 PQ | Chromium 149 median ms | WebKit 26.5 median ms |
|---|---:|---:|
| `AlterChannel` | 0.344 | 0.250 |
| `AlterRedChannel` | 0.331 | 0.312 |
| `AlterGreenChannel` | 0.337 | 0.312 |
| `AlterBlueChannel` | 0.337 | 0.250 |
| `AlterTwoChannels` | 0.569 | 0.562 |
| `AlterChannels` | 0.569 | 0.562 |
| `RemoveChannel` | 0.338 | 0.312 |
| `RemoveRedChannel` | 0.337 | 0.312 |
| `RemoveGreenChannel` | 0.331 | 0.250 |
| `RemoveBlueChannel` | 0.338 | 0.250 |
| `SwapChannels` | 0.425 | 0.375 |
| `Invert` | 0.269 | 0.375 |
| `Monochrome` | 0.588 | 0.625 |
| `Grayscale` | 0.581 | 0.562 |
| `Sepia` | 0.587 | 0.562 |
| `GrayscaleHumanCorrected` | 0.637 | 0.625 |
| `Desaturate` | 0.675 | 0.688 |
| `DecomposeMin` | 0.688 | 0.625 |
| `DecomposeMax` | 0.694 | 0.625 |
| `GrayscaleShades` | 0.725 | 0.625 |
| `RGrayscale` | 0.381 | 0.312 |
| `GGrayscale` | 0.400 | 0.375 |
| `BGrayscale` | 0.387 | 0.312 |
| `SingleChannelGrayscale` | 0.387 | 0.312 |
| `Threshold` | 0.781 | 0.688 |
| `AddNoiseRand` | 1.394 | 1.250 |
| `PinkNoise` | 2.688 | 1.812 |
| `DrawText` | 0.225 | 0.188 |
| `DrawTextWithBorder` | 0.269 | 0.250 |

Each call uses the original synthetic gradient with varying alpha. The two noise operations restart the same seeded sequence on every call. Text uses the short string “Ág Ω” and includes left-edge clipping for plain text. The timer includes allocation, processing and copying 1,843,200 RGBA16 bytes to JavaScript. It excludes compilation, initial font loading, input generation, codecs, display and comparison. Each row is the median of 15 batches of 16 calls, divided by 16, after three warm-up calls. The digits show the batch calculation and do not imply microsecond clock accuracy. These results describe a single machine. Run `tools/e2e/image-extensions/run.sh` to recreate the reports in `artifacts/image/remaining16`. Folder 0 holds the combined comparison and folders 1–29 follow the table order.

### Lossless PNG, APNG and TIFF in RGBA16

The [raster API](../src/Dnet.Image.ModernFormats/README.md#png-apng-and-tiff-in-rgba16) uses `ImageDocument16.Load` and `Encode(ImageFileFormat)`. The original `ImageDocument` continues to use RGBA8. The [unit tests](../tests/Dnet.NetWasm.UnitTests/ImageRaster16Tests.cs) exercise adjacent codes, transparent RGB, transparency keys, Adam7, APNG poster exclusion, over blending and both background and previous disposal. They also cover frame timing, TIFF in both byte orders, planar associated alpha, orientation, metadata, malformed data and resource limits.

The [source scene](../tools/e2e/image-extensions/Raster16Scene.cs) generates a deterministic 320 × 180 RGBA16 ramp with varying alpha. PNG uses one still. APNG contains two frames at 1/24 and 1/12 second with three plays. TIFF contains two untimed pages. Both [browser runs](../tests/Dnet.NetWasm.BrowserTests/ImageExtensionBrowserTests.cs) matched desktop .NET for every encoded byte and every decoded sample. The reverse test starts with three independent FFmpeg 9.0.1 files containing a 3 × 3 ramp and compares the decoded samples against the formula in .NET and both browsers.

| Document | File bytes | Chromium 149 encode ms | Chromium decode ms | WebKit 26.5 encode ms | WebKit decode ms |
|---|---:|---:|---:|---:|---:|
| PNG, one image | 346,881 | 4.15 | 1.70 | 3.50 | 2.00 |
| APNG, two frames | 694,175 | 7.75 | 3.30 | 7.50 | 3.50 |
| TIFF, two pages | 921,900 | 0.106 | 0.131 | 0.063 | 0.125 |

Each value is the median time per **whole document** over 15 batches after three warm-up calls. PNG and APNG use two calls per batch. TIFF uses 16 to improve timer resolution. The encode timer includes allocation, encoding and file transfer to JavaScript. The decode timer includes file transfer to WASM, decoding, packing all frames and returning the RGBA16 bytes. Source creation, module load, validation, disk I/O and display are outside the timed region. TIFF output is uncompressed. The PNG and APNG timings cover this encoder's own DEFLATE stream. Other encoders, image content, dimensions and machines can give different results.

Run the following commands with FFmpeg on the path. The second command [decodes the browser outputs](../tools/e2e/image-extensions/check-raster16.mjs) using FFmpeg independently of Dnet.Image. For TIFF, the script selects each page by changing the first-directory pointer in a private copy and truncating its directory chain. Pixel data is untouched. All 4,608,000 RGBA16LE bytes across the six outputs matched the original samples. The raw timing reports, samples and files are under `artifacts/image/raster16`.

```bash
tools/e2e/image-extensions/run.sh
node tools/e2e/image-extensions/check-raster16.mjs
```

### RGBA16 ICC conversion

[ColorManagement](../src/Dnet.Image.ColorManagement/README.md#rgba16-conversion) prepares the transform. [ModernFormats](../src/Dnet.Image.ModernFormats/README.md#icc-conversion-on-rgba16) applies it to every frame through the core `IIccTransform16` interface. Neither extension requires the other. The code uses full-resolution curves and media-relative D50 matrices. It clips out-of-gamut channels, converts RGB under transparent pixels and preserves straight alpha. The supported profiles are RGB matrix profiles with monotonic channel curves. PQ and HLG require separate tone mapping.

The [scene](../tools/e2e/image-extensions/Icc16Scene.cs) applies every ordered pair of sRGB, Display P3, linear sRGB, A98 RGB and Rec. 2020 to a 17 × 17 × 17 RGB grid with varying alpha. This includes five identity transforms. Folder 0 contains the grid results from a single call, excluded from the timing table. The other folders contain 640 × 360 conversions of a synthetic full-range gradient. Profile indices in the files follow the order listed above.

- Chromium and WebKit matched desktop .NET byte for byte on the grid, all four document conversions and the tagged 16-bit PNG. The decoded PNG also matched the converted samples and ICC bytes.
- The [independent calculation](../tools/e2e/image-extensions/check-icc16.mjs) reads the actual profile columns, solves the D50 equations by Cramer's rule and evaluates the inverse transfer functions analytically. All 368,475 RGB channel values and 122,825 alpha values per browser matched exactly. The script allows one RGB code for rounding.
- The optional [macOS ColorSync check](../tools/e2e/image-extensions/check-icc16.m) uses the same profile bytes, relative colorimetry, best quality, no black point compensation and 32-bit floating-point RGB. It clips and rounds the result to 16 bits. Of the 294,780 non-identity RGB values, 260,673 matched exactly. Mean absolute error was 0.1165 codes and maximum error was 6 out of 65,535. Rec. 2020 conversions differed by at most one code after switching the built-in profile to an equivalent type 4 curve with zero offsets. ColorSync had interpreted the earlier type 3 curve as display gamma 2.4. The optional check fails above eight RGB codes or on any alpha change.

| Folder and operation | Chromium 149.0.7827.55, ms | WebKit 26.5, ms |
|---|---:|---:|
| 1 · sRGB → Display P3, reused transform | 15.3 | 14 |
| 2 · sRGB → Display P3, parse ICC and prepare transform each call | 15.4 | 14 |
| 3 · Display P3 → sRGB, reused transform | 13.2 | 13 |
| 4 · sRGB → Rec. 2020, reused transform | 12.8 | 12 |
| 5 · sRGB → Display P3 and encode tagged PNG, reused transform | 34.6 | 30 |

Release AOT on macOS arm64. Each median covers 15 individual calls after three warm-ups. Calls include document allocation and copying 1,843,200 RGBA16 bytes or 1,455,524 PNG bytes to JavaScript. Source generation, module startup, Base64 transport to the test process and validation are outside the timer. The reverse case starts with the P3 conversion of the gradient. WebKit reported whole milliseconds. These measurements do not establish a speedup for transform reuse. A reused built-in transform avoids rebuilding about 1.03 MiB of lookup tables per call.

Run `tools/e2e/image-extensions/run.sh` to recreate the browser reports and run the independent calculation. To repeat the reference checks on those reports, use the following commands. Only the ColorSync check requires macOS and the Apple SDK.

```bash
node tools/e2e/image-extensions/check-icc16.mjs
dir=artifacts/image/icc16
xcrun clang -fobjc-arc -framework Foundation -framework ColorSync \
    tools/e2e/image-extensions/check-icc16.m -o "$dir/check-icc16"
(cd "$dir" && ./check-icc16 > colorsync.csv)
```

### AOT size

The same extension harness was published with NetWasm compiler 0.16.1 and different reachable codec entry points. The `None` build retains signature detection and JPEG XL box handling. The full build also exposes document transcoding. Brotli values measure only the WASM file, compressed at quality 11.

| ImageModernCodec | Decode WASM bytes | Decode Brotli bytes | Decode + encode WASM bytes | Decode + encode Brotli bytes | Extra Brotli bytes for encoding |
|---|---:|---:|---:|---:|---:|
| None | 413,725 | 171,564 | 413,725 | 171,564 | 0 |
| Avif | 1,303,330 | 420,031 | 1,600,002 | 494,816 | 74,785 |
| Heic | 1,074,703 | 336,744 | 1,291,706 | 389,037 | 52,293 |
| JpegXl | 907,677 | 301,646 | 1,174,491 | 366,887 | 65,241 |
| All (RGBA8) | 2,012,632 | 604,593 | 2,721,930 | 777,976 | 173,383 |

The table above excludes the high-precision entry points. The following measurements were recorded when adding the high-precision codecs, before introducing the photographic processing scene.

| All codecs and extensions | WASM bytes | Brotli bytes | Extra Brotli bytes over previous build |
|---|---:|---:|---:|
| Previous RGBA8 build | 2,713,215 | 776,581 | — |
| RGBA8 entry points | 2,721,930 | 777,976 | +1,395 |
| RGBA8, RGBA16 and HDR | 2,734,181 | 781,022 | +4,441 |

Exposing the high-precision entry points adds 3,046 Brotli bytes over the RGBA8 build in this table. The optional ModernFormats NuGet package grew from 736,939 to 744,626 bytes.

The earlier photographic processing measurement used two builds before adding spatial operations. The toggle controls only the scene export in the test module. The difference includes the benchmark code and data transfer.

| All extensions | WASM bytes | Brotli bytes |
|---|---:|---:|
| HDR without the photography scene | 2,734,181 | 780,760 |
| HDR with the photography scene | 2,747,627 | 783,956 |
| Increase | 13,446 | 3,196 |

The photographic processing release measured 750,422 bytes for the ModernFormats NuGet package. To omit that scene, publish with `-p:ImageIncludePhotography16=false`.

The earlier spatial builds used the same source and all the previous scenes. The only difference is the spatial scene export, so the increase includes the test harness and transfer code. The scene exercises all spatial operations together. A consumer using only a single method may retain less code.

| All extensions | WASM bytes | Brotli bytes |
|---|---:|---:|
| Without spatial scene | 2,748,917 | 784,719 |
| With spatial scene | 2,773,342 | 790,560 |
| Increase | 24,425 | 5,841 |

The spatial release of ModernFormats measured 760,351 bytes (+9,929). The core DLL remained at 213,504 bytes. The DnetImageLab WASM file kept its SHA-256 and its 167,814-byte Brotli size.

```bash
for spatial in false true; do
    out="$PWD/artifacts/image/spatial16/site-$spatial"
    dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
        -p:ImageIncludeCompat=false -p:ImageIncludeIcc16=false -p:ImageIncludeRaster16=false -p:ImageIncludeRemaining16=false -p:ImageIncludeEffects16=false -p:ImageIncludeColour16=false -p:ImageIncludeSpatial16="$spatial" -o "$out"
    node -e 'const b = require("node:fs").readFileSync(process.argv[1]); console.log(b.length, require("node:zlib").brotliCompressSync(b).length)' \
        "$out/browser/ImageExtensions.wasm"
done
```

The earlier colour comparison used two builds with all previous scenes enabled. The difference includes the benchmark code and data transfer. The 16-bit colour API is in the optional package only.

| All extensions | WASM bytes | Brotli bytes |
|---|---:|---:|
| Without the colour scene | 2,773,355 | 790,703 |
| With the colour scene | 2,804,893 | 798,888 |
| Increase | 31,538 | 8,185 |

The colour release of ModernFormats measured 770,210 bytes (+9,859). The core DLL remained at 213,504 bytes. The DnetImageLab WASM file kept its SHA-256 and its 167,814-byte Brotli size.

```bash
for colour in false true; do
    out="$PWD/artifacts/image/colour16/site-$colour"
    dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
        -p:ImageIncludeCompat=false -p:ImageIncludeIcc16=false -p:ImageIncludeRaster16=false -p:ImageIncludeRemaining16=false -p:ImageIncludeEffects16=false -p:ImageIncludeColour16="$colour" -o "$out"
    node -e 'const b = require("node:fs").readFileSync(process.argv[1]); console.log(b.length, require("node:zlib").brotliCompressSync(b).length)' \
        "$out/browser/ImageExtensions.wasm"
done
```

The earlier effects measurement used two builds of the same revision. Only the effects export changes, so the difference covers all 42 methods together with their test scene and transfer code. An application using fewer methods may retain less code.

| All extensions | WASM bytes | Brotli bytes |
|---|---:|---:|
| Without the effects scene | 2,804,893 | 798,976 |
| With the effects scene | 2,835,375 | 805,492 |
| Increase | 30,482 | 6,516 |

The ModernFormats preview package grew by 8,527 bytes to 778,737 bytes. The core DLL stayed at 213,504 bytes. DnetImageLab retained its previous WASM SHA-256, with 399,732 bytes before compression and 167,814 bytes after Brotli.

```bash
for effects in false true; do
    out="$PWD/artifacts/image/effects16/site-$effects"
    dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
        -p:ImageIncludeCompat=false -p:ImageIncludeIcc16=false -p:ImageIncludeRaster16=false -p:ImageIncludeRemaining16=false -p:ImageIncludeEffects16="$effects" -o "$out"
    node -e 'const b = require("node:fs").readFileSync(process.argv[1]); console.log(b.length, require("node:zlib").brotliCompressSync(b).length)' \
        "$out/browser/ImageExtensions.wasm"
done
```

Two earlier publications isolated the channels, greyscale, noise, text, Base64 and browser exports. Both include the earlier scenes and the typography package. The increase includes benchmark and transfer code. An application without typography may also need the packed Roboto data when it first uses text. The table measures the WASM file alone. The sample JavaScript host is 1,739 bytes (583 bytes with Brotli) and is present in both publications.

| All extensions | WASM bytes | Brotli bytes |
|---|---:|---:|
| Without the new exports | 2,835,352 | 805,966 |
| With the channels, greyscale, noise, text and browser exports | 2,860,527 | 811,895 |
| Increase | 25,175 | 5,929 |

The previous published module was 805,492 bytes compressed. Comparing that artifact with the current full module gives an increase of 6,403 bytes, including changes to shared code and build metadata. The ModernFormats preview package grew from 778,737 to 785,004 bytes (+6,267). Sharing the glyph layout increased the core DLL from 213,504 to 214,016 bytes. DnetImageLab still references only the core. Its WASM changed from 399,732 to 399,746 bytes (+14), or from 167,814 to 168,168 bytes with Brotli (+354).

```bash
for remaining in false true; do
    out="$PWD/artifacts/image/remaining16/site-$remaining"
    dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
        -p:ImageIncludeCompat=false -p:ImageIncludeIcc16=false -p:ImageIncludeRaster16=false -p:ImageIncludeRemaining16="$remaining" -o "$out"
    node -e 'const b = require("node:fs").readFileSync(process.argv[1]); console.log(b.length, require("node:zlib").brotliCompressSync(b).length)' \
        "$out/browser/ImageExtensions.wasm"
done
```

Two fresh NetWasm publications isolate the PNG, APNG and TIFF scene. All previous exports are enabled in both builds. The difference includes codecs, reachable shared helpers, the synthetic input and the export wrappers. This measures the test application, not the size of every consumer.

| All extensions | WASM bytes | Brotli bytes |
|---|---:|---:|
| Without the raster scene | 2,859,736 | 811,999 |
| With the raster scene | 2,954,576 | 835,142 |
| Increase | 94,840 | 23,143 |

The ModernFormats preview package grew by 5,991 bytes to 790,995 bytes. Shared container parsing and TIFF sample handling increased the core DLL by 2,048 bytes to 216,064 bytes. The separately published DnetImageLab module retained the previous SHA-256, with 399,746 bytes before compression and 168,168 bytes after Brotli.

```bash
for raster in false true; do
    out="$PWD/artifacts/image/raster16/site-$raster"
    dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
        -p:ImageIncludeCompat=false -p:ImageIncludeIcc16=false -p:ImageIncludeRaster16="$raster" -o "$out"
    node -e 'const b = require("node:fs").readFileSync(process.argv[1]); console.log(b.length, require("node:zlib").brotliCompressSync(b).length)' \
        "$out/browser/ImageExtensions.wasm"
done
```

The following pair of builds uses the same revision and retains all earlier scenes. Enabling the ICC16 export also retains the synthetic scene, the profile grid and the transfer wrapper. The difference measures this application with and without the entry point.

| All extensions | WASM bytes | Brotli 11 bytes |
|---|---:|---:|
| Without the ICC16 scene | 2,957,294 | 835,359 |
| With the ICC16 scene | 2,971,439 | 838,356 |
| Increase | 14,145 | 2,997 |

Compared with the archived raster release, the full module grew by 16,863 bytes raw and 3,214 bytes compressed (+0.38%). This comparison includes shared profile reader changes. The core DLL grew by 512 bytes to 216,576 bytes. The local ColorManagement package grew by 2,698 bytes to 23,978 and ModernFormats by 641 bytes to 791,636. The core-only DnetImageLab WASM retained the same SHA-256, 399,746 bytes raw and 168,168 with Brotli.

```bash
for icc in false true; do
    out="$PWD/artifacts/image/icc16/site-$icc"
    dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
        -p:ImageIncludeCompat=false -p:ImageIncludeIcc16="$icc" -o "$out"
    node -e 'const b = require("node:fs").readFileSync(process.argv[1]); console.log(b.length, require("node:zlib").brotliCompressSync(b).length)' \
        "$out/browser/ImageExtensions.wasm"
done
```

The following loop measures the RGBA8 variants separately.

```bash
for codec in None Avif Heic JpegXl All; do
    for readOnly in true false; do
        out="$PWD/artifacts/image/hdr/$codec-$readOnly"
        dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
            -p:ImageIncludeHdr=false -p:ImageModernCodec="$codec" -p:ImageModernDecodeOnly="$readOnly" -o "$out"
        node -e 'const b = require("node:fs").readFileSync(process.argv[1]); console.log(b.length, require("node:zlib").brotliCompressSync(b).length)' \
            "$out/browser/ImageExtensions.wasm"
    done
done
```

## Progressive JPEG, WebP and ICC editing

The core JPEG reader now accepts Huffman-coded progressive and multi-scan sequential files. [ModernFormats](../src/Dnet.Image.ModernFormats/README.md#lossy-and-lossless-webp) adds a VP8 encoder and VP8/VP8L decoder. Each codec runs in managed code. The optional module keeps the general WebP implementation out of core-only applications. Calling `ModernImage.Decode` or `ModernImage.Encode` makes every supported RGBA8 codec reachable. Use the named entry points when bundle size matters.

[Browser tests](../tests/Dnet.NetWasm.BrowserTests/ImageExtensionBrowserTests.cs) decode 17 libjpeg-turbo files per engine. They cover sequential, progressive, restart intervals, separate component scans, five sampling patterns, grayscale, RGB, CMYK and YCCK. Two Chromium WebP inputs exercise opaque and compressed-alpha frames across a VP8 decoding window boundary. Each browser also encodes a third WebP with alpha at quality 87. The native browser decoder reads that output. The colour channels are lossy. The tests check exact alpha and the decoded RGBA arrays against desktop .NET.

| Independent decoder | Outputs across both browsers | Highest per-file RGB mean absolute error | Largest channel difference | Alpha differences |
|---|---:|---:|---:|---:|
| libjpeg-turbo 3.2.1 djpeg | 34 | 0.207 or less | 3 / 255 | 0 |
| FFmpeg 9.0.1 WebP | 6 | 0.496 or less | 7 / 255 | 0 |

Differences are measured on the same encoded input. The table measures decoder agreement, separately from compression distortion. The [reference script](../tools/e2e/image-extensions/check-compat.mjs) writes per-file results under `artifacts/image/high/interop`. The [unit tests](../tests/Dnet.NetWasm.UnitTests/ImageCompatibilityTests.cs) also cover animation timing, ICC and XMP, alpha, malformed scans, bitstream truncation and limits. These measurements use the core approximation for four-component JPEG. The optional profile-aware decoder is tested separately.

The [ICC scene](../tools/e2e/image-extensions/Icc16Scene.cs) applies a combined exposure, temperature and levels change, automatic white balance, LCh hue rotation, HSLuv saturation, selective lightening and a gradient on the full 17³ grid. The RGBA16 output matched .NET exactly for each of the five built-in profiles in both browsers. [Unit tests](../tests/Dnet.NetWasm.UnitTests/ImageColorManagementTests.cs) independently check D65 luminance, channel-specific curves and agreement with separately rounded adjustments across all 65,536 codes, including CICP PQ and HLG inputs without ICC.

Run the extension browser tests above before the reference script. The fixtures are synthetic and checked in. Regeneration is optional and requires libjpeg-turbo and the browser test project's Playwright Chromium. Set `IMAGE_CMYK_GENERATOR` to an executable built from [make-cmyk.c](../tools/e2e/image-extensions/make-cmyk.c) with libjpeg if regenerating the four-component cases.

```bash
node tools/e2e/image-extensions/check-compat.mjs
# Optional fixture regeneration
node tools/e2e/image-extensions/make-compat-fixtures.mjs
```

### 4K RGBA16 performance

The [4K harness](../tools/e2e/image-extensions/UltraHdScene.cs) uses a deterministic 3840 × 2160 RGBA16 frame. Release NetWasm AOT 0.16.1 ran on macOS arm64 with Chromium 149.0.7827.55 and WebKit 26.5. Each cell reports the pooled median of 18 calls from two runs in opposite build orders. Each operation and build uses a fresh page, two warm-ups and nine timed calls per run. The input stays in WASM. The timer includes allocation and processing and excludes startup, input generation, hashing, UI and pixel transfer to JavaScript. Browser clock precision and machine load limit the interpretation of small differences.

| Operation | Chromium before | Chromium after | WebKit before | WebKit after |
|---|---:|---:|---:|---:|
| Saturating RGB offsets | 13.9 ms | 1.7 ms | 14 ms | 2 ms |
| Invert RGB | 2.9 ms | 1.7 ms | 3 ms | 2 ms |
| Exposure, temperature and levels | 50.75 ms | 20.7 ms | 50 ms | 20 ms |

The first two operations use 128-bit WebAssembly SIMD with scalar tails. The third compares `Exposure(-0.5).Temperature(15).Levels(128, 65000, 1.1)` with `AdjustPhoto(-0.5, 15, 128, 65000, 1.1)`. The composed lookup tables keep the exact order of clipping and rounding. Each 4K output hash matched the previous build and a separate scalar JavaScript implementation. The combined path avoids two intermediate frames of 66,355,200 bytes each. The module's linear memory capacity after the measured calls went from 401,735,680 to 203,161,600 bytes in both browsers. This is allocated WASM capacity, distinct from live heap size or total browser memory.

Build the browser tests in Release first to install the Playwright package used by the script. Supply a second published directory to compare two builds. The [measurement script](../tools/e2e/image-extensions/measure-4k.mjs) verifies each hash against the scalar reference and stores the samples in `4k.json` in the last directory.

```bash
out="$PWD/artifacts/image/high/current"
dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release \
    -p:ImageUltraHd=true -o "$out"
node tools/e2e/image-extensions/measure-4k.mjs "$out"
```

### Size after the compatibility changes

| Published WASM | Before | After | Before Brotli 11 | After Brotli 11 | Brotli increase |
|---|---:|---:|---:|---:|---:|
| Core-only DnetImageLab | 399,746 | 406,052 | 168,168 | 170,041 | 1,873 |
| Full extension harness | 2,971,439 | 3,360,451 | 838,356 | 926,293 | 87,937 |

Sizes are bytes of the WASM file only. The comparison uses the archived ICC16 builds. The full harness includes all codecs and new test exports. With `-p:ImageModernCodec=WebP`, the harness measures 795,316 bytes raw and 260,135 bytes with Brotli, including the other non-modern scenes. Package sizes are 176,684 bytes for Dnet.Image, 863,288 for ModernFormats and 20,607 for ColorManagement. The two optional packages share an internal matrix and curve reader in the core. Neither requires the other.

## Precision Lab and device colour

The [precision page](../samples/DnetImageLab/README.md#precision-lab) runs a separate C# module. The [desktop and browser tests](../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) share the same [scene code](../samples/DnetImageLab/Precision/PrecisionScene.cs). The 384 × 216 fixture contains full-range colour ramps, a gray strip and a varying alpha strip. Chromium and WebKit each matched desktop .NET in all 5,059,584 returned channel samples across 16 scenes. This checks execution consistency. The [unit tests](../tests/Dnet.NetWasm.UnitTests/ImagePrecisionTests.cs) check numerical expectations independently. The [extension tests](../tests/Dnet.NetWasm.BrowserTests/ImageExtensionBrowserTests.cs) additionally check profiled gray, CMYK and YCCK JPEGs, supplied TrueType positioning, 16-bit shadows and HLG-to-PQ output.

This workload has no Rust timing column. Photon 0.3.3 has no corresponding RGBA16 API. The original 148-function comparison retains its own inputs and scoring rules.

### Reproduce

Run the [lab test script](../samples/DnetImageLab/test.sh) first. With the published lab running on port 8768, use Node 24 and the browser test project's Playwright browsers for the second command. Set `URL_LAB` to an alternative lab URL ending in a slash as needed.

```bash
samples/DnetImageLab/test.sh
node tools/e2e/image/lab/precision.mjs
```

[The larger fixture](../tools/e2e/image/lab/precision.mjs) generates a 1920 × 1080 RGBA16 PNG in Node and loads it through the file picker. An independent FNV-1a checksum covers its original little-endian samples. The test checks the PNG round trip against that checksum and compares the 16 output checksums between browsers. Only the smaller fixture receives a full desktop comparison. Both runs write per-round timings to `artifacts/image/medium`.

### Measurements

Release NetWasm AOT 0.16.1 on macOS arm64 with Chromium 149.0.7827.55 and WebKit 26.5. Values are median milliseconds per call from nine timed rounds after two warm-ups. Each operation starts from the same raw codes. A worker times the synchronous export and allocations, excluding startup, source decoding, profile preparation, output transfer, drawing the preview and hashing. Fast operations use blocks of up to 64 calls, additionally capped by output pixel count. Times are normalized by the reported block size. The PNG operation itself includes encoding and decoding. The resize operation halves each dimension. These are local observations subject to timer precision, system load and garbage collection.

| Operation | Chromium 384 × 216 | WebKit 384 × 216 | Chromium 1080p | WebKit 1080p |
|---|---:|---:|---:|---:|
| PQ → Reinhard | 3.05 | 3 | 80.9 | 64 |
| PQ → ACES fit | 3.25 | 3 | 90 | 68 |
| PQ → Hable | 3.45 | 3 | 91.9 | 85 |
| HLG → exposure, white balance and Hable | 4.7 | 5 | 124.4 | 121 |
| Perceptual Display P3 → sRGB | 5.4 | 5 | 122.1 | 123 |
| sRGB → linear gray → sRGB | 4.9 | 4 | 121.7 | 102 |
| Gray with black point compensation | 6.8 | 6 | 178.1 | 147 |
| Synthetic 4D CMYK → sRGB | 27.4 | 25 | 641.2 | 645 |
| Gradient and stroke | 1.6 | 1 | 32 | 22 |
| Roboto text | 0.129 | 0.25 | 2.6 | 2.5 |
| Exposure, temperature and levels | 3.9 | 4 | 8.7 | 9 |
| Contrast curve | 0.42 | 0.297 | 4.9 | 5 |
| Gaussian blur | 2.7 | 2.5 | 58.5 | 66 |
| Invert RGB | 0.02 | 0.016 | 0.425 | 0.5 |
| Lanczos3 at half size | 1.95 | 2 | 44.1 | 56 |
| PNG round trip | 6.3 | 6 | 129.5 | 161 |

### Size

The core-only WASM of the Rust comparison changed from 406,052 to 406,053 bytes. Brotli quality 11 changed from 170,041 to 170,057 bytes. Chromium requested the same 31 distinct resources on initial load. The estimated cold payload including both engines, scripts, styles and sample went from 1,704,745 to 1,704,880 bytes, an increase of 135 bytes. This counts resource bodies with Brotli 11 on compressible assets larger than 1 KiB. It excludes HTTP headers and cache effects.

The precision page requests 22 resources totaling an estimated 269,005 bytes compressed. Its only WASM is 526,959 bytes raw or 202,818 bytes compressed. The full extension test host, including the additional test exports, went from 3,360,451 to 3,405,928 bytes raw and from 926,293 to 938,421 bytes compressed. The test host is separate from both pages.

| Local NuGet package | Previous bytes | Current bytes | Change |
|---|---:|---:|---:|
| Dnet.Image | 176,684 | 177,981 | +1,297 |
| ColorManagement | 20,607 | 29,383 | +8,776 |
| Drawing | 24,878 | 28,659 | +3,781 |
| Typography | 28,944 | 31,973 | +3,029 |
| ModernFormats | 863,288 | 865,877 | +2,589 |

### Independent checks and limits

The existing independent RGB grid checks 368,475 channel values per engine with zero differences. A separate local comparison used macOS ColorSync at best quality, 16-bit integer channels, relative colorimetry and black compensation disabled. Source values were 4,096 evenly spaced gray codes or a 9⁴ CMYK grid. For the reverse comparison both engines received the same RGB output from Dnet.Image. The profiles were the system Generic Gray Gamma 2.2 and Generic CMYK profiles and the Dnet.Image sRGB profile. Values below are channel errors on a scale of 0 to 65,535.

| Conversion | Mean absolute error | Maximum absolute error |
|---|---:|---:|
| Gray to sRGB | 0.59 | 6 |
| sRGB to gray | 0.76 | 7 |
| CMYK to sRGB | 187.42 | 3,723 |
| sRGB to CMYK | 315.43 | 1,306 |

The CMYK device path differs measurably from ColorSync. These results cover a single printer profile and do not establish print-proof accuracy. The [ICC package](../src/Dnet.Image.ColorManagement/README.md#device-profiles-luts-and-black-points) describes its supported LUTs, rendering fallbacks and black point model. The lab's synthetic ink fixture is for interpolation checks. The [HDR](../src/Dnet.Image.ModernFormats/README.md#floating-point-hdr-editing), [drawing](../src/Dnet.Image.Drawing/README.md#drawing-on-rgba16) and [typography](../src/Dnet.Image.Typography/README.md#high-precision-text-and-opentype-pairs) packages describe the transfer, sampling and shaping limits.

## Advanced processing, SIMD and memory

The optional [Advanced package](../src/Dnet.Image.Advanced/README.md) handles
direct RGBA8 and RGBA16 input. [Restoration and analysis](../src/Dnet.Image.Advanced/VISION.md)
describes the algorithms, input limits and working storage.
[Block processing](../src/Dnet.Image.Advanced/STREAMING.md) covers raw rasters, PNG, single-scan JPEG, static VP8L and uncompressed TIFF.
The editor and the original 148-function comparison still reference only the core.

Measurements below used Release NetWasm AOT 0.16.1 on macOS arm64 with Chromium
149.0.7827.55 and WebKit 26.5. All comparisons are against the preceding
C# implementation or the full-document C# path. Photon 0.3.3 has no RGBA16
equivalent. Times are local medians in milliseconds. Browser load, compiler
version, image content and clock precision affect them.

### 4K filters and 1080p CMYK

| RGBA16 operation | Chromium before | Chromium after | WebKit before | WebKit after |
|---|---:|---:|---:|---:|
| Remove green below 31023 | 5.10 | 2.00 | 6 | 2 |
| Swap red and blue | 11.05 | 1.85 | 11 | 2 |
| Gray from green | 9.40 | 1.95 | 8 | 2 |
| Desaturate | 22.30 | 3.40 | 25.5 | 4 |
| Sharpen | 53.30 | 5.40 | 56.5 | 8 |
| Gaussian blur, radius 5 | 267.85 | 154.30 | 228.5 | 174 |
| Sobel magnitude | 363.90 | 100.90 | 340 | 97 |
| Minimum channel | 21.85 | 2.95 | 20 | 3 |
| Maximum channel | 23.00 | 3.45 | 20.5 | 3 |
| Laplace | 54.85 | 6.70 | 57 | 8 |
| Synthetic CMYK to sRGB, 1080p | 539.65 | 152.30 | 514 | 142 |

The [filter harness](../tools/e2e/image-extensions/measure-4k.mjs) measures
3840 × 2160 images in fresh pages. It pools two runs in opposite build orders,
each with two warm-ups and nine timed calls. Each call includes processing
and allocation. Setup, readback and hashing are outside the timer. Every
32-bit output hash matched the previous implementation in both engines.
[Separate tests](../tests/Dnet.NetWasm.UnitTests/ImageFilterPerformanceTests.cs)
check full arrays against separable reference passes and individual Sobel axes
with constant and varying alpha. Channel operations and axial stencils use
WebAssembly SIMD with scalar tails. Gaussian blur uses a rolling window and
Sobel combines both axes in one pass. Final WASM linear memory capacity
dropped from 400,490,496 to 201,588,736 bytes for blur and from 400,293,888
to 200,802,304 bytes for Sobel.

The [CMYK measurement](../tools/e2e/image-extensions/measure-icc.mjs) uses
scene 7 on the same 1920 × 1080 ramp. Two dedicated workers alternate first
position over two warm-ups and ten measured rounds. This includes conversion
and output handling. The old path copied the converted array into a frame.
The new worker reuses the destination. Preparation, transfer and hashing
are outside the timer. All four outputs have SHA-256
`80118772f520eb9c5a5b65f7b441104445dafaa4bc5008d0c985d162d707dca5`.
Final linear capacity dropped from 115,474,432 to 93,454,336 bytes.
The synthetic profile has a small grid. Expanded grids are limited to
256 KiB each. Larger LUTs use packed storage and can show different speedups
or regressions. Rechecking the macOS gray and CMYK grids reproduced the
previous samples exactly, including the existing differences from ColorSync.

A separate [end-to-end lab run](../tools/e2e/image/lab/precision.mjs)
also matched the archived 1080p output hashes for all 16 HDR · ICC group
scenes in each browser. It used the regular lab worker with nine rounds.
The table above uses the alternating-build probe for CMYK, which controls
run order and records memory capacity.

### PNG transcode in blocks

The [desktop fixture](../tools/e2e/image-memory/Program.cs) is a 3840 × 2160
RGBA16 gradient with varying alpha. All cases read the same 30,259,247-byte
PNG from memory. The two buffered paths were decoded and compared with all
33,177,600 input samples in each runtime. The document output was 30,259,247
bytes and the streamed output was 30,272,214 bytes. The last case runs the
streaming encoder and discards its output to isolate the cost of processing.
It does not include disk or network I/O.

| Path | Chromium ms | WebKit ms | Final WASM capacity, bytes | .NET 10.0.9 ms | Managed bytes allocated |
|---|---:|---:|---:|---:|---:|
| Full document to byte array | 582.2 | 546 | 420,151,296 | 453.0 | 315,175,336 |
| Eight-row blocks to byte array | 968.9 | 615 | 222,756,864 | 651.3 | 97,903,312 |
| Eight-row blocks to Stream.Null | 977.0 | 618 | 61,407,232 | 626.4 | 462,240 |

One warm-up and five calls per path. The [browser probe](../tools/e2e/image-memory/measure.mjs)
starts each path on a separate page with 61,407,232 bytes of WASM memory
after input transfer. Both engines had the same final capacities before
verification. Linear capacity includes reusable space and differs from peak
resident memory and live object size. Desktop values measure cumulative
allocations per call on the current thread. The desktop benchmark rotates
order and collects outside the timer. The streaming route trades throughput
for lower memory use on this image. Prefer the document API when enough
memory is available and speed is the priority. Streaming PNG accepts
non-interlaced RGBA stills at the requested depth.

### Advanced parity and size

[AdvancedScene](../tools/e2e/image-extensions/AdvancedScene.cs) exercises 12
operations at both depths on a synthetic 160 × 96 image. The two engines matched
desktop .NET byte for byte in all 24 cases, including feature coordinates,
in-memory PNG and raw output. Comparison metrics are rounded to seven decimal
places for this check. [Independent tests](../tests/Dnet.NetWasm.UnitTests/ImageAdvancedTests.cs)
cover the clipped CDF, tile interpolation, exact morphology and direct 2D
Gaussian SSIM. Browser timings use two warm-ups and seven batches with the
same batch length for each operation on both engines. Results in
`artifacts/image/extensions/advanced` include per-call times, batch lengths
and mismatch counts. The timer includes input copies and result creation,
excluding the transfer of the finished array to JavaScript.

The [Advanced group](../samples/DnetImageLab/README.md#advanced-group)
adds 13 interactive cases. On the built-in 384 × 216 scan, both browsers
matched desktop output hashes in all cases. They detected a 5.4° skew.
An eight-bit round trip of this sample gave 58.93 dB RGB PSNR and 0.99954551
luma SSIM. These metrics describe this sample and this particular quantization.

| WASM module | Earlier raw bytes | Updated raw bytes | Earlier Brotli 11 | Updated Brotli 11 | Compressed change |
|---|---:|---:|---:|---:|---:|
| Main DnetImageLab | 406,053 | 406,011 | 170,057 | 170,084 | +27 |
| Optional precision page | 526,959 | 570,751 | 202,818 | 215,972 | +13,154 |
| Full extension harness, advanced exports off vs on | 3,411,737 | 3,475,338 | 940,194 | 956,367 | +16,173 |

The first two rows compare archived and current builds. The last row uses
the same current build with `ImageIncludeAdvanced=false` and the default
setting. It includes the test fixtures and streaming code. Sizes exclude JS,
HTML and other assets. The local NuGet sizes are 178,000 bytes for the core
(previously 177,981), 39,066 for Advanced, 31,472 for ColorManagement and
867,191 for ModernFormats. Packaging metadata can vary slightly across builds.

### Reproducing the measurements

Build the browser tests in Release and install their Playwright engines first.
Use Node 24. Run from the repository root in Bash. For before/after timings,
supply archived publications of the preceding libraries with the same test
entry points in `before4k` and `before/lab`. The two filter commands write
the raw measurements to `filters4k.json` in the last directory supplied.
The other commands require only the current implementation.

```bash
out="$PWD/artifacts/image/perf"
mkdir -p "$out/stream"
ext=tools/e2e/image-extensions
dotnet publish "$ext/ImageExtensions.csproj" -c Release -p:ImageUltraHd=true -o "$out/after4k"
dotnet publish samples/DnetImageLab -c Release -o "$out/after/lab"
node "$ext/measure-4k.mjs" --filters "$out/before4k" "$out/after4k"
node "$ext/measure-4k.mjs" --filters "$out/after4k" "$out/before4k"
node "$ext/measure-icc.mjs" "$out/before/lab" "$out/after/lab"

dotnet run -c Release --project tools/e2e/image-memory
dotnet run -c Release --project tools/e2e/image-memory -- --fixture "$out/stream/gradient.png"
dotnet publish "$ext/ImageExtensions.csproj" -c Release -p:ImageIncludeMemory=true \
    -p:ImageIncludeCompat=false -o "$out/memory"
node tools/e2e/image-memory/measure.mjs "$out/memory" "$out/stream/gradient.png"
dotnet publish "$ext/ImageExtensions.csproj" -c Release -p:ImageIncludeAdvanced=false -o "$out/without"
dotnet publish "$ext/ImageExtensions.csproj" -c Release -o "$out/full"
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~Image
tools/e2e/image-extensions/run.sh
samples/DnetImageLab/test.sh
```

## Fused adjustments, streaming codecs and worker measurements

[Reproduce these runs](../tools/e2e/image-blocks/README.md) with Release NetWasm AOT
0.16.1 and Playwright. [ImagePipeline8](../src/Dnet.Image.Advanced/STREAMING.md)
and [ImagePipeline16](../src/Dnet.Image.ModernFormats/README.md) preserve
rounding at each stage. The optional [worker module](../src/Dnet.Image.Parallel/README.md)
ships separately. The production worker Wasm file measured 108,662 bytes uncompressed
on this build, excluding JavaScript. The editor does not import it.

The table reports 3840 × 2160 medians in milliseconds for five measured calls
after two warmups. Each pair starts with the C# reference, followed by the new
path. The 1920 × 1080 run used nine measured calls. Both runs compared all 29
variants across Chromium 149.0.7827.55 and WebKit 26.5 on macOS arm64. The
five pipeline stages are exposure, temperature, levels, channel offsets and invert.
Configuration and worker startup are separate from steady-state measurements.

| Operation | Chromium ms | WebKit ms | Chromium final Wasm MiB | WebKit final Wasm MiB |
| --- | ---: | ---: | ---: | ---: |
| Five RGBA8 edits → fused | 28.5 → 15.2 | 19 → 11 | 127 → 127 | 127 → 127 |
| Five RGBA16 edits → fused | 70.4 → 18.0 | 51 → 14 | 506.75 → 190.31 | 443.44 → 190.31 |
| JPEG full → buffered bands | 303.8 → 341.7 | 295 → 308 | 118.25 → 39 | 118.25 → 39 |
| WebP full → fixed literals | 154.1 → 167.5 | 160 → 181 | 227.94 → 119.88 | 227.94 → 119.88 |
| WebP full → adaptive blocks | 154.1 → 601.0 | 160 → 499 | 227.94 → 188.94 | 227.94 → 188.94 |
| TIFF8 full → buffered blocks | 74.5 → 13.4 | 63 → 12 | 285.19 → 221.88 | 285.19 → 221.88 |
| TIFF16 full → buffered blocks | 19 → 17.5 | 18 → 17 | 443.44 → 443.44 | 443.44 → 443.44 |
| Gaussian radius 5, scalar → two workers | 121.8 → 48.3 | 117 → 41 | 128.50 → 131.88 | 128.50 → 131.88 |
| Global Sobel, scalar → two workers | 92.2 → 28.4 | 85 → 24 | 128.13 → 129.50 | 128.13 → 129.50 |
| Synthetic CMYK to sRGB, scalar → two workers | 692.7 → 355.6 | 684 → 344 | 114.81 → 118.63 | 114.81 → 118.63 |
| Display P3 to sRGB, scalar → two workers | 398.1 → 206.7 | 385 → 204 | 67.75 → 72.13 | 67.75 → 72.13 |

The comparison includes worker transfers and reassembly. One SIMD worker took
79.6/73 ms for Gaussian and 42.4/39 ms for Sobel in Chromium/WebKit. The same
experiment on ICC took 715.5/698 ms for CMYK and 410.1/407 ms for Display P3.
The default build keeps scalar ICC arithmetic. Build from source with
`-p:ImageIccSimd=true` to test the vectorized alternatives. The CMYK profile
is synthetic and cannot predict performance on a specific printer profile.

Memory is the capacity of WebAssembly linear memory after the last measured
call, summed across workers in each pool. It includes reserved pages and
input storage. It excludes JavaScript arrays and browser process memory.
All worker pools held the same capacity after the first and last calls.
TIFF16 buffered output reached the same capacity as the full path after
repetition. Writing TIFF16 directly to a discard sink reduced capacity to
127.06 MiB on Chromium. A real destination adds its own buffering and I/O.

JPEG is lossy. The reference decodes and re-encodes with the same quality.
The output bytes matched for JPEG, both TIFF depths and adaptive WebP.
The fixed-literal WebP matched in RGBA, including hidden colours, and grew
from 22,586,160 to 33,177,698 bytes. Adaptive encoding used a pre-sized
in-memory scratch stream in these tests. File-backed scratch can reduce
memory usage at the cost of extra I/O. See [format boundaries](../src/Dnet.Image.Advanced/STREAMING.md)
before choosing a streaming path. No Rust timings are included in this run.
