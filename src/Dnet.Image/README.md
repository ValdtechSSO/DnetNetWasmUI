# Dnet.Image

Dnet.Image is an independent C# port of Photon 0.3.3 for .NET 10 and NetWasm AOT. The library operates on tightly packed RGBA8 pixels and has no package dependencies.

## Quick start

```csharp
using Dnet.Image;

var image = new RgbaImage(new byte[] { 240, 16, 8, 128 }, 1, 1);
Channels.AlterRedChannel(image, 32);
ColourSpaces.HueRotateHsl(image, 0.25f);
Channels.SelectiveSaturate(image, new Rgb(128, 255, 0), 0.2f);
var enlarged = Transform.Resize(image, 2, 1, SamplingFilter.Lanczos3);
byte[] png = enlarged.GetBytes();
byte[] jpeg = enlarged.GetBytesJpeg(95);
byte[] webp = enlarged.GetBytesWebP();
```

The constructor copies its input. `RgbaImage.TakeOwnership(bytes, width, height)` validates the same dimensions and adopts an existing RGBA array. Use this only for an exclusively owned buffer such as the result of a copying JS import. The caller must relinquish the array. Use the constructor for shared or pooled storage.

Channel operations, colour adjustments, convolutions, filters, both flips and all effects except `SolarizeRetImg` modify the image. Other transformations return an independent image or canvas. The C# API checks the pixel-buffer length and dimensions when constructing an image.

## Photographic adjustments

These operations work on straight-alpha sRGB pixels. Colour adjustments update RGB in place, including the hidden RGB of transparent pixels, and keep every alpha byte. The histogram and crop leave their input intact.

```csharp
using Dnet.Image;

static RgbaImage PreparePhoto(RgbaImage source)
{
    var image = Transform.AutoCrop(source, tolerance: 3, padding: 8);
    Photography.WhiteBalance(image);
    Photography.Exposure(image, 0.5);
    Photography.Temperature(image, 12);
    Photography.Levels(image, black: 8, white: 245, gamma: 1.1);
    Photography.Curves(image, [new(0, 0), new(64, 52), new(192, 205), new(255, 255)]);
    return image;
}
```

- `Photography.Histogram(image)` returns a snapshot with 256 counts each for `Red`, `Green`, `Blue` and `Luma`. Luma uses rounded Rec. 709 weights on encoded samples. Partially transparent pixels count once. Pass `includeTransparent: true` to count fully transparent pixels too.
- `Levels` clips to the input black and white points, raises the normalised value to the inverse gamma and scales it to the output range. Reversing the output points inverts the tones. `Curves` interpolates strictly increasing input positions with smooth cubic segments and holds the output constant outside the first and last points. Both accept `channel: PhotoChannel.Red`, `Green` or `Blue` for single-channel edits.
- `Exposure` scales linear light by two per stop from −16 to +16. `Temperature` is a relative slider from −100 to +100. Positive values warm the image. At +100 the red gain doubles, blue halves and green stays fixed.
- `WhiteBalance(image, new Rgb(145, 130, 115))` treats the supplied sample as neutral. Each component must be nonzero. Omitting it uses the alpha-weighted channel means in linear light (gray-world assumption). Both modes equalise the reference channels to their arithmetic mean before clipping. Use a sample for scenes dominated by one colour. Automatic mode skips images with a missing channel.
- `Transform.AutoCrop` returns an independent copy. It trims pixels with alpha at or below `alphaThreshold` and infers a background from matching visible corners. Set `background` to an explicit `Rgba` to override detection, or use transparent black to trim by alpha alone. `tolerance` is the maximum absolute difference per RGBA component. Padding is clipped to the source. If no content remains, the copy keeps the original size.

### Measuring the photographic API on NetWasm

The test host exposes these operations separately from the 148 original functions. Publish with and without the photography bindings to measure their incremental WASM cost, including the bindings. The browser test requires Playwright Chromium and WebKit.

```sh
out="$PWD/artifacts/image/photography"
dotnet publish tools/e2e/image/ImageBench.csproj -c Release -p:ImagePhotography=false -o "$out/unused"
dotnet publish tools/e2e/image/ImageBench.csproj -c Release -o "$out/enabled"
wc -c "$out"/{unused,enabled}/browser/ImageBench.wasm
DNET_IMAGE_BENCHMARK=true DNET_NETWASM_PUBLISH_DIR="$out/enabled" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~Photography_matches
```

`photography.mjs` checks all histogram bins, crop dimensions and RGBA bytes against a scalar JavaScript reference before timing. It uses deterministic 1080p and 4K images with a warm cast and a light border one sixteenth of each dimension on either side. Each test reloads the same input. Four warm-up rounds precede 16 measured rounds with rotating order. The reports in `chromium.json` and `webkit.json` contain each sample and the median in milliseconds. `kernelMs` measures the call with resident pixels. `totalMs` includes uploading RGBA and reading back the result (4 KiB for the histogram). Timings exclude image decoding, canvas rendering and file encoding.

## Images, animations and metadata

Use `ImageDocument` to read encoded bytes and work with one or more full-size RGBA8 frames. This API extends the original Photon 0.3.3 surface. It has no additional package dependencies. The editor and the 148-function comparison keep their existing entry points.

```csharp
using Dnet.Image;

static byte[] CreatePreview(ReadOnlySpan<byte> file)
{
    var limits = new ImageDecodeLimits
    {
        MaxInputBytes = 32 * 1024 * 1024,
        MaxPixels = 16_000_000,
        MaxFrames = 100,
        MaxMetadataBytes = 1024 * 1024
    };
    var document = ImageDocument.Load(file, limits).AutoOrient();
    int width = Math.Min(800, document.Width);
    int height = Math.Max(1, (int)Math.Round((double)document.Height * width / document.Width));
    var preview = document.Map(image => Transform.Resize(image, width, height, SamplingFilter.Lanczos3));
    return preview.Encode(preview.FrameCount == 1 ? ImageFileFormat.Png : ImageFileFormat.Apng, stripMetadata: true);
}
```

`Load` detects the format from the data and leaves the original bytes intact. `ImageDocument.DetectFormat` identifies the container only. A matching signature does not establish that the specific codec profile can be decoded. Pass `format: ImageFileFormat.Tga` to read Targa files without the TGA 2.0 footer.

| Format | Read and write scope |
|---|---|
| PNG | Existing PNG decoder and RGBA8 encoder. Indexed and high-bit-depth samples are expanded or converted to RGBA8. |
| APNG | Partial rectangles, source and over blending, background and previous disposal, rational frame delays. Decoding omits a separate static poster. Encoding uses full frames. |
| JPEG | 8-bit Huffman sequential and progressive decoding, including grayscale, RGB, YCbCr, CMYK and YCCK. Baseline encoding ignores alpha. Composite first when necessary. |
| WebP | Photon-compatible lossless VP8L subset, including animation with a transparent black background. Use the optional Dnet.Image.ModernFormats package for lossy VP8 input and output and general VP8L input. |
| GIF | GIF87a and GIF89a input, interlacing, local and global palettes, transparent canvas, disposal and loop extensions. GIF89a output uses local palettes. Transparent pixels lose hidden RGB. |
| BMP | Uncompressed 24-bit BGR and 32-bit BGRX, plus 32-bit BGRA with standard V4 or V5 masks. Opaque output uses 24-bit rows. |
| QOI | Eight-bit RGB and RGBA. Output uses RGBA and the sRGB flag. |
| PPM | Binary P6 with samples up to 65535 on input. Output requires opaque pixels and uses 8-bit samples. |
| TGA | 24/32-bit true colour, uncompressed or RLE input. Output uses uncompressed 32-bit BGRA. |
| TIFF | Classic TIFF in either byte order, strips or tiles, interleaved or planar samples. Reads uncompressed, PackBits, LZW and Deflate data, including horizontal prediction for 8/16-bit samples. Supports 1/2/4/8/16-bit grayscale and palettes, 8/16-bit RGB, and optional alpha for grayscale and RGB. Writes uncompressed RGBA8 pages. |
| PSD | Photoshop v1 flattened composite, grayscale or RGB at 8/16 bits per channel. Reads raw, PackBits, ZIP and ZIP with prediction. One optional extra channel is interpreted as straight alpha. Writes an uncompressed 8-bit RGB composite with an alpha channel when needed. Layers, masks, CMYK and PSB are outside this scope. |

For lossless 16-bit PNG, APNG and TIFF workflows, use `ImageDocument16.Load` and `ImageDocument16.Encode` in the optional `Dnet.Image.ModernFormats` package. The core `ImageDocument` API uses RGBA8.

### JPEG compatibility

`ImageDocument.Load` and `ImageBase64.Base64ToImage` accept 8-bit Huffman-coded sequential and progressive images with 8-bit quantization tables. Supported JPEG sampling includes 4:4:4, 4:2:2, 4:4:0, 4:2:0 and 4:1:1. Single interleaved sequential scans use the direct decoder. Multiple scans use signed 16-bit coefficient blocks, including restart intervals, spectral selection and successive approximation. At most 256 scans are accepted. Progressive decoding buffers the coefficients until the end marker and returns the final image.

Four-component images use a simple conversion from CMYK or Adobe YCCK to RGB. This does not apply printer profiles. Review any retained source ICC packet before using it with RGB output. For colour-managed input use the optional Dnet.Image.ColorManagement package and call `ColorExport.DecodeJpeg` on the original JPEG bytes. That path preserves all four device channels until ICC conversion. Arithmetic-coded, 12-bit and lossless JPEG are unsupported. The encoder continues to write baseline JPEG.

### Frame ownership and timing

`document[i].Image` holds an independent snapshot after composition and before disposal. The decoder materialises all frames. Constructors retain supplied images. `Map` calls the supplied function for each frame and preserves timing and metadata. An in-place operation passed to `Map` will also modify the original frames. Use an operation that returns a new image or copy the pixels first when both versions are needed.

```csharp
static byte[] Animate(RgbaImage first, RgbaImage second)
{
    var animation = new ImageDocument(
        [new ImageFrame(first, 120), new ImageFrame(second, 230)], playCount: 0);
    return animation.Map(frame => Transform.QuantizeForGif(frame)).Encode(ImageFileFormat.Gif);
}
```

All frames must have the same size. `PlayCount` is the total number of plays, with zero for infinite playback. Frame delays are fractions of a second. The default denominator is 1000. GIF requires whole centiseconds and animated WebP requires whole milliseconds. Encoding rejects delays that cannot be represented exactly and rejects multiple frames for still-only formats. The GIF encoder requires binary alpha and at most 256 colours per frame. `QuantizeForGif` explicitly reduces colours and applies an alpha threshold to a copy. Use APNG to retain full alpha.

### TIFF pages and photographic metadata

TIFF pages use the same frame API. Pages must share dimensions and document metadata. The first page carries the tags. Later pages can omit them or repeat matching packets. TIFF encoding requires zero delays and a play count of one. Use the frame index to extract a page.

```csharp
static byte[] ExportPage(ReadOnlySpan<byte> file, int pageIndex)
{
    var pages = ImageDocument.Load(file, format: ImageFileFormat.Tiff);
    var page = new ImageDocument(pages[pageIndex].Image, pages.Metadata);
    return page.AutoOrient().Encode(ImageFileFormat.Png, stripMetadata: true);
}
```

`document.Metadata` exposes nullable EXIF text fields through `CameraMake`, `CameraModel`, `LensModel`, `Artist`, `Copyright` and `DateTimeOriginal`. Capture time retains the camera's original text and has no inferred time zone.

PNG, APNG, JPEG, WebP, TIFF and PSD support EXIF (TIFF bytes), standard XMP packets and ICC profiles. JPEG ICC profiles can span multiple segments. Extended JPEG XMP, arbitrary comments, custom container chunks and other metadata are outside this contract. The library stores ICC bytes without performing colour conversion. EXIF orientation is opt-in. `AutoOrient()` handles values 1 through 8 and resets the transformed tag to 1. It returns the original document for an upright or unknown orientation. Other metadata can become stale after editing, including thumbnails or dimensions.

TIFF stores tags in its image directories. The decoder rebuilds a standalone EXIF packet from selected descriptive, camera, GPS and interoperability fields. Offsets and padding may change. It excludes vendor MakerNotes, private image data and thumbnails. Writing EXIF to TIFF rejects unsupported fields and thumbnail directories that cannot be safely relocated.

### Limits and verification

Use `stripMetadata: true` to omit the retained packets, including any embedded GPS data. Formats without packet support require that choice when converting a document with metadata. By default, decoding accepts at most 128 MiB of input, 256 frames, 4 MiB of retained metadata and 67,108,864 full-canvas pixels across all frames. That pixel count is also a hard ceiling. These bounds do not include scratch buffers or allocations made by transforms.

Run `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~Image` for the managed tests. `tools/e2e/image/run.sh` includes the NetWasm AOT document tests for Chromium and WebKit. Their results are separate from DnetImageLab timing.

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

`RgbaImage` supports raw pixels, dimensions and encoding. PNG and lossless WebP preserve RGBA. Baseline JPEG uses 4:4:4 sampling, ignores alpha and clamps quality to 1–100. The editor composites onto white before JPEG export. Empty images cannot be encoded. JPEG dimensions are limited to 65535 per axis and WebP to 16384. All 148 top-level browser functions have a C# entry point. Full format coverage, native file and byte APIs and Rust-only operations such as `replace_background` and `fade` remain outside this count. The default `services.AddDnetImageEditor()` registration uses Dnet.Image.

## Composition, text and browser helpers

- `Monochrome.Apply(image, 10, 87, 255)` adds a tint to the integer mean. Channel grayscale and shade conversion force opaque alpha. Sepia retains the original blue channel.
- `Multiple.Watermark` clips signed offsets. `Multiple.Blend` accepts a second image at least as large as the first, the 15 case-insensitive modes, and the space, underscore and joined spellings of hard and soft light. Unknown modes use overlay with the input order reversed relative to explicit overlay.
- `Text.DrawText` rasterizes Roboto Regular at sizes from 0 to 4096 pixels and signed positions. `Text.DrawTextWithBorder` places the white glyphs ten pixels to the right and ten pixels above the four-pixel black dilation.
- `Roboto.targets` checks the pinned font's SHA-256 and packs its character map, advances and outlines at build time. It keeps all glyphs, including compound components, and omits unused tables and hint programs. The renderer inflates the embedded DEFLATE data once and reuses it without a separate font request. The browser tests compare both text operations with Photon 0.3.3 for all 896 mapped characters.
- `Noise.AddNoiseRand` and `Noise.PinkNoise` use `Random.Shared` by default. Pass a `Func<double>` returning uniform samples in [0, 1) to reproduce an input stream. Samples advance down each column.
- `ImageBrowser<TCanvas, TData>` uses an `IImageBrowser<TCanvas, TData>` host. The NetWasm adapter in `tools/e2e/image/shared/Remaining.cs` and `canvas.mjs` uses temporary integer handles and releases them after each sample. Use matching dimensions for writing to Canvas. C# retains image ownership when returning ImageData. The host must return a fresh array from `CopyPixels`. The NetWasm adapter copies ImageData into a newly allocated managed span and uses synchronous `ReadOnlySpan<byte>` views for writes and pixel snapshots. Canvas can consume that view immediately. A returned ImageData takes an independent snapshot before the view expires. Use `ToImageData(image)` to retain each result. The overload `ToImageData(image, released)` takes ownership of one previous output that the caller no longer needs, including all its pixel views. Stop using that output once released. The NetWasm host transfers a matching buffer to the new snapshot and copies the full RGBA image into it. Other live results keep their storage. Hosts without transfer support allocate a new snapshot. `LoadImageData` can overwrite an existing RgbaImage of the same dimensions. Hosts can implement the span overload of `CopyPixels` to avoid a temporary array on such uploads. Older hosts that only implement the array overload still receive a copy.
- `ImageBase64.Base64ToVec` and `ImageBase64.Base64ToImage` accept a string or UTF-8 bytes containing standard Base64 with optional padding. The byte overloads leave the encoded input intact. For non-interlaced RGBA8 PNGs the reader recognizes the single-block fdeflate codebook used by Photon. It decodes packed literals and distance-one runs with a bounded scanline buffer, checking chunk CRCs, output length, block termination and Adler-32. Other PNG streams use ZLibStream. `ImageBase64.Base64ToImage` recognizes PNG (including palettes, transparency and Adam7), sequential and progressive JPEG, and the lossless WebP profile emitted by Photon. The built-in readers limit images to 64 × 1024 × 1024 pixels. For GIF and additional containers, use ImageDocument.Load on file bytes. For lossy WebP, supply a decoder callback such as `bytes => ModernImage.DecodeWebP(bytes)[0].Image` from Dnet.Image.ModernFormats. The callback receives the decoded file bytes.

## Effects and filters

- `Filters.Filter(image, "oceanic")` accepts the 22 case-sensitive names in Photon 0.3.3. Unknown names use mauve. The other 16 functions also have dedicated methods such as `Filters.Lofi(image)` and `Filters.DuotoneTint(image, new Rgb(41, 52, 63))`.
- `Effects.SolarizeRetImg` returns a new image. `Solarize` modifies the input. Brightness and `Primary` leave the final pixel untouched. `Primary` uses the first pixel for the preceding RGB values. `Halftone` writes only the first pixel in each eligible block. The C# methods retain these behaviours and the original alpha changes.
- `Effects.Oil(image, 4, 55)` averages the most frequent intensity bin in each neighbourhood. Photon excludes the top row and left column. Its hash map iteration varies across calls when several bins have the same maximum count. C# consistently chooses the lowest winning intensity. Both implementations are checked against the set of valid results. C# delays writes by the radius so the source remains available without a second full frame for small radii.
- With inputs that cause traps in the original WASM, the managed API rejects an oil radius below one or an image smaller than 2 × 2. Undersized offset and halftone regions and zero-width strips leave the image unchanged. Normalization preserves a constant green channel and follows Photon's rule that a constant blue channel also skips green normalization.

## Colour compatibility

- `ColourSpaces.Hsl`, `Hsv`, `Lch` and `Hsluv` accept the original mode strings `lighten`, `darken`, `saturate`, `desaturate` and `shift_hue`. Unknown modes default to saturation. The named methods share the same conversion code. Global rotations take turns (0.25 is 90°). `Channels.SelectiveHueRotate` takes degrees and follows Photon's unscaled sRGB conversion for matched pixels.
  The 8-bit perceptual path converts linear RGB back to bytes using a 4.5 KiB
  table. Each interval stores a base byte and the exact binary32 boundary
  for the next byte. It preserves the original power function's truncation,
  including the upper endpoint.
- The six selective operations use Euclidean distance in D65 Lab. Below 39 units, `SelectiveColorConvert` blends towards the replacement while preserving alpha. The four selective hue and shade adjustments make matched pixels opaque. `SelectiveGreyscale` makes pixels at least 30 units away opaque greyscale. Unaffected pixels retain their original bytes.
- Photon 0.3.3 consumes the image in `selective_greyscale` and discards the result. The C# method keeps the calculated pixels in the input image. Its output is tested against an independent implementation of the source formula. Only the call time can be compared with the WASM export.
- The colour conversions reproduce the original single-precision arithmetic, including its rounding on near-neutral colours. Even a zero adjustment can change a channel by one byte during conversion. For LCh, HSLuv and the four selective LCh adjustments, a per-call table reuses exact RGB results on repeated colours. It checks the full key and retains at most 2 MiB per call. Selection forces opaque alpha only for matching pixels.

### Repeated filtering and storage

For a stream of frames, pass the previous destination to `ImageBrowser.LoadImageData`.
The browser adapter copies all input bytes into the destination when the dimensions
match. Output snapshots remain independent. DnetImageLab follows this path for
image filters and includes the upload in the measurement with transfers.

Gaussian blur and Oil can share private row and column scratch space across
calls on the same mutable `RgbaImage`. Row storage is limited to the smaller
of 512 KiB and one eighth of the frame. Column storage is limited to the smaller
of 128 KiB and one eighth of the frame. Larger requests use temporary arrays.
Nothing is pooled across images. Oil histograms of at most 64 bins use stack
storage. Scratch space can stay live as long as the frame. The limits concern
the retained buffers, not the total working set of an arbitrary filter radius.

On little-endian hosts, LCh, HSLuv and selective adjustments also reuse
a per-image RGB lookup table. For images with at least 4,096 pixels a
sample of 16 runs of 64 pixels estimates repetition. Near-random input
bypasses the cache. Small palettes use 64 KiB. Other images use up to
64 KiB, 512 KiB, 1 MiB or 2 MiB from 4,096, 131,072, 524,288 and 1,048,576
pixels respectively. Each operation clears the active range. A frame retains
the largest allocation made for it. In the two largest tables an invertible
24-bit hash splits the RGB key between a slot and a tag, packing each entry
into four bytes. A match still requires all 24 bits. Alpha is handled per
input pixel. WASM SIMD evaluates XYZ coordinates and pairs of Lab axes.
HSLuv evaluates both boundaries of each primary in paired binary64 lanes
and reuses the gamut scale when a hue rotation leaves lightness unchanged.
Oil with up to 64 intensity bins and a radius up to four uses a bit set per
frequency and selects its lowest set bit on ties. The general histogram
handles wider ranges. NetWasm SIMD handles the horizontal and vertical
Gaussian passes and four duotone pixels at a time.

The optional [worker module](../Dnet.Image.Parallel/README.md) can process
RGBA8 filter chains and return a range of preview rows in one call.

## Transformation and convolution compatibility

- `Crop` takes exclusive right and bottom coordinates. `Resample` uses top-left integer sampling. `Resize` uses Nearest, Triangle, Catmull–Rom, Gaussian or Lanczos3. `SeamCarve` accepts positive target dimensions and only shrinks.
- `Rotate` preserves Photon's three shear passes after quarter turns and its integer angle test for a full turn. A zero shear still applies the original carry rule. Filter borders and conditional alpha restoration follow the WASM implementation.
- `GaussianBlur` requires a nonnegative radius. A one-pixel axis leaves the image unchanged in C#. The original WASM traps for this input, which is covered separately in the managed tests. The managed filter stores a ring of horizontally filtered rows and preserves alpha through all three passes. The WASM SIMD loop processes four interior pixels per iteration and keeps the original floating-point truncation at each pass.
- `CropImageBrowser` and `ResizeImageBrowser` use a host implementation of `IImageCanvas<TCanvas>` for DOM calls. See `tools/e2e/image/shared/Operations.cs` and `canvas.mjs` in the repository for a NetWasm example. Hosts can override `CreateCrop` to create the target and draw the cropped image in one call. Its default implementation uses the existing Create and DrawImage methods. Resize preserves the square canvas of side width created by Photon 0.3.3, which clips taller output or leaves transparent rows below shorter output.
- `Transform.Compress` also ports the Rust-only JPEG round trip. It reconstructs opaque RGB from the encoder's quantized coefficients. This avoids serializing the intermediate JPEG and does not provide a general JPEG decoder.

## Reproduce the comparison

From the repository root, run:

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~Image
tools/e2e/image/run.sh
```

The comparison needs the repository's pinned SDKs, Python 3, Node, and the Chromium installation used by the Playwright browser tests. The script checks the reference binary's hash, publishes the C# test host with NetWasm AOT, and runs both engines in the same Chromium page. It compares all RGBA output bytes on deterministic fixtures, including transparent pixels, narrow images, identity, mixed-axis resizes, checkerboard edges and fractional enlargement and reduction. A mismatch fails the test.

The focused transfer test writes `artifacts/image/transfers.json`. It compares Base64 decoding and five Canvas operations on seeded 512 × 512 noise and a 1920 × 1080 RGBA ramp. It uses three warm-ups and twelve timed samples per engine. To include a previous C# build in the same page, save its published `browser/` directory and `canvas.mjs` together outside the publish directory. Set `DNET_IMAGE_BASELINE` to that directory when running `tools/e2e/image/run.sh`. With three engines the test cycles through all six execution orders and checks all resulting bytes against the original. The default compares the current build with Photon.

The JSON report at `artifacts/image/results.json` includes the browser version, OS, architecture, input sizes, individual samples and medians. It times inversion, all colour and selective adjustments, every transformation and convolution, all five resize filters and all effects and filters. The resize cases halve both dimensions of 512 × 512 and 1280 × 720 inputs, and enlarge 512 × 512 to 777 × 579. Each engine starts with the same fresh input for each sample. Two warm-ups precede ten measured samples, alternating which engine runs first.

- `kernelMs` measures one call from JavaScript with pixels already resident in the engine, including any allocations inside the operation.
- `roundTripMs` includes input marshalling, image construction, the operation, and extracting an owned JavaScript pixel array. The managed adapter adopts the new array created on JS import and exports a copy of the pixels.
- Runtime startup, parity checks and explicit handle disposal are outside both timers. Browser clock precision limits interpretation of sub-millisecond differences.
- `remaining.rows` covers the last 29 functions. `remaining.largeRows` repeats 19 at 1920 × 1080. The Base64 image row uses PNG, with JPEG and WebP under `remaining.decoders`. The suite checks 371 deterministic cases and ten seeded noise cases. `remaining.failures` records traps from isolated original WASM instances. Failed calls have no timing.
- `effectRows` and `filterRows` cover 25 effects and 17 filters. `largeEffects` repeats all 41 deterministic operations at 1920 × 1080. The `effectParity` entry covers 728 exact comparisons and 24 oil cases. For oil, `unique` and `tied` count pixels by winner multiplicity. `different` counts unequal pixels after verifying both results independently.
- `colours` contains 31 operations at 512 × 512. `largeColours` repeats eight at 1920 × 1080. The suite compares dimensions and every RGBA byte with Photon in 325 untimed cases plus every timed pair. The `greyscale` entry contains only kernel times. Fifteen untimed cases and the timed greyscale results use the independent reference in `tools/e2e/image/colours.mjs`.
- The `operations` array covers the 33 browser functions and `compress`. The `largeOperations` array repeats 14 cases at 1920 × 1080. The suite also compares dimensions and every RGBA byte on 1,152 untimed cases including fractional crops, signed shears, rotations, excessive blur radii, transparent and opaque inputs.
- Canvas operations include DOM writes in the kernel and canvas readback in the round trip. For `compress`, the WASM reference calls `get_bytes_jpeg` and `new_from_byteslice` via JavaScript. This includes an extra transfer because the published WASM has no direct `compress` export.

The same run compares the encoded bytes from 72 direct codec cases with Photon and decodes each with Chromium WebCodecs. It also checks lossless RGBA against the input. The editor benchmark calls the published editor module from a NetWasm host. It uses the production `ImageEditorBrowser` for both engines. The default managed engine resizes and encodes in the app instance.

The report’s `exports` array includes nine sets of medians and raw sample times in milliseconds. Each covers reading the crop, drawing the work canvas, Lanczos3 reduction, encoding, preview drawing, Blob readback and delivery of a .NET memory stream. A separate read after the timer compares every byte in the two streams. Source decoding, runtime startup and UI interaction are outside the timer.

The separate `artifacts/image/editor-workflow.json` report measures the full edit from source bytes through browser decoding, zoom, rotation, flip, crop, preview, export and retrieval of the .NET stream. It includes PNG, JPEG and WebP sources and outputs. Uncapped exports use the common native Canvas encoder as a control.

### Large editor exports

The [large image probe](../../tools/e2e/image-memory/large.mjs) measures the
production C# editor export on Chromium and WebKit. It uses 3840 × 2160,
6000 × 4000, 7680 × 4320 and 8000 × 6000 selections with a 1920-pixel long
edge limit. It tiles the sample photograph on the editable canvas, adds
transparent and translucent regions and selects a crop eight pixels from
each edge. This synthetic workload isolates export from upload limits and
source decoding. It does not measure uncapped native Canvas encoding.

Build the Release browser tests and install their Playwright engines first.
Run the first two commands on the earlier version with the probe available,
then the remaining commands on the updated version. Keep both publications
in separate directories. To measure a single build, omit the reference JSON.

```bash
dotnet publish tools/e2e/image/ImageBench.csproj -c Release -o artifacts/image/large/baseline
node tools/e2e/image-memory/large.mjs artifacts/image/large/baseline
dotnet publish tools/e2e/image/ImageBench.csproj -c Release -o artifacts/image/large/stream
node tools/e2e/image-memory/large.mjs artifacts/image/large/stream all artifacts/image/large/baseline/large-all.json
node tools/e2e/image-memory/large.mjs artifacts/image/large/stream all artifacts/image/large/baseline/large-all.json --stress
```

Each combination of browser, format and resolution gets a fresh page. The
timer covers the work canvas, pixel transfers, Lanczos3, JPEG quality 95,
PNG or lossless WebP encoding, preview, Blob readback and delivery of the
managed stream. The probe checks output dimensions and compares SHA-256
hashes of each file and preview outside the timer. Comparisons use the same
browser version. The report stores a warm-up and three measured calls in
the capacity series and the median of the three timed calls. The separate
`--stress` run uses one warm-up and 15 measured calls at 48 MP per format.
Use `--small` for nine warm exports of a 1672 × 941 selection reduced to a 1024 px long edge, or `--4k` for nine warm exports of a 3840 × 2160 selection reduced to 1920 × 1080. Use `--12mp` for a 4001 × 3001 selection just above the four-worker threshold.
Append `--workers` to require worker execution and fail on fallback.
For earlier builds using only two PNG workers at 4K, add `--legacy-png`
to check their worker count. This flag only changes the assertion.
The probe
instruments the published worker in the test server to include its memory in
each reply. Capacity sums the WASM linear memory sizes of the page and active
workers at the end of each export. This includes reusable space and excludes
browser canvases, JS buffers and other process memory. It cannot establish peak
resident memory. The `gaps` array records the longest scheduling gap of an
8 ms timer during each export, including the first and last partial interval.
It measures main-thread responsiveness, not individual rendering frames.
The first call (`coldMs`) includes worker startup. Later calls reuse the pool.

### Browser memory and boundary checks

For a separate diagnostic run, append `--rss` to the 4K command on a
system with POSIX `ps` supporting the PID, parent PID and RSS columns.
It samples the Playwright browser process tree every 50 ms, including
browser and JavaScript allocations in those processes. Shared pages may
appear in several processes and external services are excluded. Compare
fresh runs with the same browser and codec. Keep timings from this
instrumented run separate.

Use `--edges` instead of `--4k` for a noisy, odd-sized input. Pass the
earlier publication's JSON as the reference to compare file and preview
digests. Use `--blocked` instead of `--workers` to exercise local export.
The worker run with a reference checks the stored PNG path, VP8L replay
and 60 comparisons between full-frame and banded encoders per browser.
The edge probe also checks repeated reads and tests 2048-pixel rows
at heights 1023, 1024 and 1025 around the WebP retention limit. When a
dedicated encoder keeps all reduced strips, `replays` is zero because
the page does not have to resize again. For the previous scheduler (two JPEG workers, three WebP
workers and a cached WebP prefix) add `--prefix-webp`. When `replays` is positive, divide
`cachedRows` by it to find the skipped rows per VP8L output pass.

### Cold worker startup

Publish two Release versions of ImageBench into empty directories, then run

```sh
node tools/e2e/image-memory/cold.mjs before/editor after/editor cold.json
```

The probe serves both builds over loopback HTTP with caching disabled. It
runs one discarded pair and twelve measured pairs per case and browser,
alternating order. Each sample gets a fresh page and browser context.
The 16 × 16 prepare request measures time from worker construction to its
first reply. For each PNG workflow the clock starts before the first edit
and stops after delivery of the managed stream. The probe rotates, flips,
crops and immediately exports, with no delay for user interaction. It checks
the file and preview hashes after timing. The input canvas is already open.
The 512 × 512 case runs locally and the 1672 × 941 case requires one worker.
The script verifies both paths and reports worker launch time only when applicable.
This is a worker and editing benchmark, separate from application startup.

## Attribution

Adapted into C# from Photon 0.3.3. Copyright 2023 Silvia O'Dwyer and the Photon contributors. The package includes the [Apache 2.0 licence](LICENSE.md) and [third-party notices](THIRD-PARTY-NOTICES.md).
