# Dnet.Photon

Dnet.Photon is an independent C# port in progress of Photon 0.3.3 for .NET 10 and NetWasm AOT. The library operates on tightly packed RGBA8 pixels and has no package dependencies.

```csharp
using Dnet.Photon;

var image = new PhotonImage(new byte[] { 240, 16, 8, 128 }, 1, 1);
Channels.AlterRedChannel(image, 32);
ColourSpaces.HueRotateHsl(image, 0.25f);
Channels.SelectiveSaturate(image, new Rgb(128, 255, 0), 0.2f);
var enlarged = Transform.Resize(image, 2, 1, SamplingFilter.Lanczos3);
byte[] png = enlarged.GetBytes();
byte[] jpeg = enlarged.GetBytesJpeg(95);
byte[] webp = enlarged.GetBytesWebP();
```

The constructor copies its input. `PhotonImage.TakeOwnership(bytes, width, height)` validates the same dimensions and adopts an existing RGBA array. Use this only for an exclusively owned buffer such as the result of a copying JS import. The caller must relinquish the array. Use the constructor for shared or pooled storage.

Channel operations, colour adjustments, convolutions, filters, both flips and all effects except `SolarizeRetImg` modify the image. Other transformations return an independent image or canvas. The C# API checks the pixel-buffer length and dimensions when constructing an image.

## Port coverage

The reference is the published Rust crate at commit `685f5b155b36c5611c08ca678bb78ddbab3edbac` and the repository's pinned `@silvia-odwyer/photon@0.3.3` WASM binary. The table counts the 148 named top-level image and browser functions in the shipped JS module. Types, their members and native-only functions are tracked separately. [Rust sources at the pinned revision](https://github.com/silvia-odwyer/photon/tree/685f5b155b36c5611c08ca678bb78ddbab3edbac/crate/src)

| Photon module | Browser functions | Implemented in C# |
| --- | ---: | --- |
| Channels | 18 | All 18, including selective hue rotation, colour conversion, lightening, saturation, desaturation and greyscale. |
| Convolution | 17 | All 17, including the 15 spatial kernels, global Sobel and Gaussian blur. |
| Transform | 16 | All 16, including crop, both flips, five padding variants, both shears, rotation, seam carving, resampling, resize with five filters and both Canvas operations. |
| Colour spaces | 26 | All 26, including HSL, HSV, LCh and HSLuv, the five named adjustments per space, RGB gamma and colour mixing. |
| Effects | 25 | All 25, including offsets, brightness, contrast, strips, oil, frosted glass, dithering and duotone. |
| Filters | 17 | All 17, including the dispatcher for 22 named presets. |
| Monochrome | 13 | All 13, including channel extraction, tinting, shade conversion and thresholding. |
| Multiple images | 4 | Watermark, blend, gradient creation and gradient application. |
| Noise | 2 | Random offset and pink noise. The shipped WASM traps on both in Chromium. |
| Text | 2 | White text and offset bordered text using the same embedded Roboto font. |
| Core and browser helpers | 8 | Two Base64 methods and six DOM, Canvas and ImageData operations. Image decoding has profile limits below. |

`PhotonImage` supports raw pixels, dimensions and encoding. PNG and lossless WebP preserve RGBA. Baseline JPEG uses 4:4:4 sampling, ignores alpha and clamps quality to 1–100. The editor composites onto white before JPEG export. Empty images cannot be encoded. JPEG dimensions are limited to 65535 per axis and WebP to 16384. All 148 top-level browser functions have a C# entry point. Full format coverage, native file and byte APIs and Rust-only operations such as `replace_background` and `fade` remain outside this count. The default `services.AddDnetImageEditor()` registration uses Dnet.Photon.

## Composition, text and browser helpers

- `Monochrome.Apply(image, 10, 87, 255)` adds a tint to the integer mean. Channel grayscale and shade conversion force opaque alpha. Sepia retains the original blue channel.
- `Multiple.Watermark` clips signed offsets. `Multiple.Blend` accepts a second image at least as large as the first, the 15 case-insensitive modes, and the space, underscore and joined spellings of hard and soft light. Unknown modes use overlay with the input order reversed relative to explicit overlay.
- `Text.DrawText` rasterizes Roboto Regular directly from the pinned font. The renderer accepts sizes from 0 to 4096 pixels and signed positions. `Text.DrawTextWithBorder` places the white glyphs ten pixels to the right and ten pixels above the four-pixel black dilation.
- `Noise.AddNoiseRand` and `Noise.PinkNoise` use `Random.Shared` by default. Pass a `Func<double>` returning uniform samples in [0, 1) to reproduce an input stream. Samples advance down each column.
- `PhotonBrowser<TCanvas, TData>` uses an `IPhotonBrowser<TCanvas, TData>` host. The NetWasm adapter in `tools/e2e/photon/shared/Remaining.cs` and `canvas.mjs` uses temporary integer handles and releases them after each sample. Use matching dimensions for writing to Canvas. C# retains image ownership when returning ImageData. The host must return a fresh array from `CopyPixels`. The NetWasm adapter copies ImageData into a newly allocated managed span and uses synchronous `ReadOnlySpan<byte>` views for writes and pixel snapshots. Canvas can consume that view immediately. A returned ImageData takes an independent snapshot before the view expires. Use `ToImageData(image)` to retain each result. The overload `ToImageData(image, released)` takes ownership of one previous output that the caller no longer needs, including all its pixel views. Stop using that output once released. The NetWasm host transfers a matching buffer to the new snapshot and copies the full RGBA image into it. Other live results keep their storage. Hosts without transfer support allocate a new snapshot. `LoadImageData` can overwrite an existing PhotonImage of the same dimensions. Hosts can implement the span overload of `CopyPixels` to avoid a temporary array on such uploads. Older hosts that only implement the array overload still receive a copy.
- `PhotonBase64.Base64ToVec` and `PhotonBase64.Base64ToImage` accept a string or UTF-8 bytes containing standard Base64 with optional padding. The byte overloads leave the encoded input intact. For non-interlaced RGBA8 PNGs the reader recognizes the single-block fdeflate codebook used by Photon. It decodes packed literals and distance-one runs with a bounded scanline buffer, checking chunk CRCs, output length, block termination and Adler-32. Other PNG streams use ZLibStream. `PhotonBase64.Base64ToImage` recognizes PNG (including palettes, transparency and Adam7), single-scan baseline grayscale or YCbCr JPEG with 1× or 2× sampling factors, and the lossless WebP profile emitted by Photon. The built-in readers limit images to 64 × 1024 × 1024 pixels. For other formats and profiles, including progressive JPEG, lossy WebP and GIF, supply a decoder callback. The callback receives the decoded file bytes.

## Effects and filters

- `Filters.Filter(image, "oceanic")` accepts the 22 case-sensitive names in Photon 0.3.3. Unknown names use mauve. The other 16 functions also have dedicated methods such as `Filters.Lofi(image)` and `Filters.DuotoneTint(image, new Rgb(41, 52, 63))`.
- `Effects.SolarizeRetImg` returns a new image. `Solarize` modifies the input. Brightness and `Primary` leave the final pixel untouched. `Primary` uses the first pixel for the preceding RGB values. `Halftone` writes only the first pixel in each eligible block. The C# methods retain these behaviours and the original alpha changes.
- `Effects.Oil(image, 4, 55)` averages the most frequent intensity bin in each neighbourhood. Photon excludes the top row and left column. Its hash map iteration varies across calls when several bins have the same maximum count. C# consistently chooses the lowest winning intensity. Both implementations are checked against the set of valid results.
- With inputs that cause traps in the original WASM, the managed API rejects an oil radius below one or an image smaller than 2 × 2. Undersized offset and halftone regions and zero-width strips leave the image unchanged. Normalization preserves a constant green channel and follows Photon's rule that a constant blue channel also skips green normalization.

## Colour compatibility

- `ColourSpaces.Hsl`, `Hsv`, `Lch` and `Hsluv` accept the original mode strings `lighten`, `darken`, `saturate`, `desaturate` and `shift_hue`. Unknown modes default to saturation. The named methods share the same conversion code. Global rotations take turns (0.25 is 90°). `Channels.SelectiveHueRotate` takes degrees and follows Photon's unscaled sRGB conversion for matched pixels.
- The six selective operations use Euclidean distance in D65 Lab. Below 39 units, `SelectiveColorConvert` blends towards the replacement while preserving alpha. The four selective hue and shade adjustments make matched pixels opaque. `SelectiveGreyscale` makes pixels at least 30 units away opaque greyscale. Unaffected pixels retain their original bytes.
- Photon 0.3.3 consumes the image in `selective_greyscale` and discards the result. The C# method keeps the calculated pixels in the input image. Its output is tested against an independent implementation of the source formula. Only the call time can be compared with the WASM export.
- The colour conversions reproduce the original single-precision arithmetic, including its rounding on near-neutral colours. Even a zero adjustment can change a channel by one byte during conversion.

## Transformation and convolution compatibility

- `Crop` takes exclusive right and bottom coordinates. `Resample` uses top-left integer sampling. `Resize` uses Nearest, Triangle, Catmull–Rom, Gaussian or Lanczos3. `SeamCarve` accepts positive target dimensions and only shrinks.
- `Rotate` preserves Photon's three shear passes after quarter turns and its integer angle test for a full turn. A zero shear still applies the original carry rule. Filter borders and conditional alpha restoration follow the WASM implementation.
- `GaussianBlur` requires a nonnegative radius. A one-pixel axis leaves the image unchanged in C#. The original WASM traps for this input, which is covered separately in the managed tests.
- `CropImageBrowser` and `ResizeImageBrowser` use a host implementation of `IPhotonCanvas<TCanvas>` for DOM calls. See `tools/e2e/photon/shared/Operations.cs` and `canvas.mjs` in the repository for a NetWasm example. Hosts can override `CreateCrop` to create the target and draw the cropped image in one call. Its default implementation uses the existing Create and DrawImage methods. Resize preserves the square canvas of side width created by Photon 0.3.3, which clips taller output or leaves transparent rows below shorter output.
- `Transform.Compress` also ports the Rust-only JPEG round trip. It reconstructs opaque RGB from the encoder's quantized coefficients. This avoids serializing the intermediate JPEG and does not provide a general JPEG decoder.

## Reproduce the comparison

From the repository root, run:

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~Photon
tools/e2e/photon/run.sh
```

The comparison needs the repository's pinned SDKs, Python 3, Node, and the Chromium installation used by the Playwright browser tests. The script checks the reference binary's hash, publishes the C# test host with NetWasm AOT, and runs both engines in the same Chromium page. It compares all RGBA output bytes on deterministic fixtures, including transparent pixels, narrow images, identity, mixed-axis resizes, checkerboard edges and fractional enlargement and reduction. A mismatch fails the test.

The focused transfer test writes `artifacts/photon/transfers.json`. It compares Base64 decoding and five Canvas operations on seeded 512 × 512 noise and a 1920 × 1080 RGBA ramp. It uses three warm-ups and twelve timed samples per engine. To include a previous C# build in the same page, save its published `browser/` directory and `canvas.mjs` together outside the publish directory. Set `DNET_PHOTON_BASELINE` to that directory when running `tools/e2e/photon/run.sh`. With three engines the test cycles through all six execution orders and checks all resulting bytes against the original. The default compares the current build with Photon.

The JSON report at `artifacts/photon/results.json` includes the browser version, OS, architecture, input sizes, individual samples and medians. It times inversion, all colour and selective adjustments, every transformation and convolution, all five resize filters and all effects and filters. The resize cases halve both dimensions of 512 × 512 and 1280 × 720 inputs, and enlarge 512 × 512 to 777 × 579. Each engine starts with the same fresh input for each sample. Two warm-ups precede ten measured samples, alternating which engine runs first.

- `kernelMs` measures one call from JavaScript with pixels already resident in the engine, including any allocations inside the operation.
- `roundTripMs` includes input marshalling, image construction, the operation, and extracting an owned JavaScript pixel array. The managed adapter adopts the new array created on JS import and exports a copy of the pixels.
- Runtime startup, parity checks and explicit handle disposal are outside both timers. Browser clock precision limits interpretation of sub-millisecond differences.
- `remaining.rows` covers the last 29 functions. `remaining.largeRows` repeats 19 at 1920 × 1080. The Base64 image row uses PNG, with JPEG and WebP under `remaining.decoders`. The suite checks 371 deterministic cases and ten seeded noise cases. `remaining.failures` records traps from isolated original WASM instances. Failed calls have no timing.
- `effectRows` and `filterRows` cover 25 effects and 17 filters. `largeEffects` repeats all 41 deterministic operations at 1920 × 1080. The `effectParity` entry covers 728 exact comparisons and 24 oil cases. For oil, `unique` and `tied` count pixels by winner multiplicity. `different` counts unequal pixels after verifying both results independently.
- `colours` contains 31 operations at 512 × 512. `largeColours` repeats eight at 1920 × 1080. The suite compares dimensions and every RGBA byte with Photon in 325 untimed cases plus every timed pair. The `greyscale` entry contains only kernel times. Fifteen untimed cases and the timed greyscale results use the independent reference in `tools/e2e/photon/colours.mjs`.
- The `operations` array covers the 33 browser functions and `compress`. The `largeOperations` array repeats 14 cases at 1920 × 1080. The suite also compares dimensions and every RGBA byte on 1,152 untimed cases including fractional crops, signed shears, rotations, excessive blur radii, transparent and opaque inputs.
- Canvas operations include DOM writes in the kernel and canvas readback in the round trip. For `compress`, the WASM reference calls `get_bytes_jpeg` and `new_from_byteslice` via JavaScript. This includes an extra transfer because the published WASM has no direct `compress` export.

The same run compares the encoded bytes from 72 direct codec cases with Photon and decodes each with Chromium WebCodecs. It also checks lossless RGBA against the input. The editor benchmark calls the published editor module from a NetWasm host. It uses the production `ImageEditorBrowser` for both engines. The default managed engine resizes and encodes in the app instance.

The report’s `exports` array includes nine sets of medians and raw sample times in milliseconds. Each covers reading the crop, drawing the work canvas, Lanczos3 reduction, encoding, preview drawing, Blob readback and delivery of a .NET memory stream. A separate read after the timer compares every byte in the two streams. Source decoding, runtime startup and UI interaction are outside the timer.

The separate `artifacts/photon/editor-workflow.json` report measures the full edit from source bytes through browser decoding, zoom, rotation, flip, crop, preview, export and retrieval of the .NET stream. It includes PNG, JPEG and WebP sources and outputs. Uncapped exports use the common native Canvas encoder as a control.

## Attribution

Adapted into C# from Photon 0.3.3. Copyright 2023 Silvia O'Dwyer and the Photon contributors. The package includes the [Apache 2.0 licence](LICENSE.md) and [third-party notices](THIRD-PARTY-NOTICES.md).
