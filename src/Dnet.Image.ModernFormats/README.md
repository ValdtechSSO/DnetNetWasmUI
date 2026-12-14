# Dnet.Image.ModernFormats

Managed AVIF, HEIC, JPEG XL, WebP and 16-bit PNG, APNG and TIFF encoding and decoding for .NET 10 and NetWasm. The only package dependency is Dnet.Image. The extension includes adapted C# sources from Meziantou.Framework.Imaging. See THIRD-PARTY-NOTICES.md for provenance and licenses.

```csharp
using Dnet.Image;
using Dnet.Image.ModernFormats;

static byte[] FirstFramePng(ReadOnlySpan<byte> file)
{
    var document = ModernImage.Decode(file, new ImageDecodeLimits
    {
        MaxInputBytes = 32 * 1024 * 1024,
        MaxPixels = 16_000_000,
        MaxFrames = 60,
        MaxMetadataBytes = 1_048_576
    });
    return new ImageDocument(document[0].Image, document.Metadata).Encode(ImageFileFormat.Png);
}
```

## Decoding

Use `DecodeAvif`, `DecodeHeic`, `DecodeWebP` or `DecodeJpegXl` when the format is known. A NetWasm AOT build can then omit unused decoders. `Decode` detects the format and handles HEIF files with both AVIF and HEIC brands.

- Each frame is an independent, fully composited RGBA8 image with straight alpha. The decoder applies container rotation and mirroring, then resets any conflicting EXIF orientation. Frame delays use seconds as a rational number. A play count of zero means infinite playback.
- EXIF, XMP and embedded ICC data are carried in `ImageDocument.Metadata`. The RGBA8 entry points round samples to 8 bits without tone mapping or automatic ICC conversion. Use `Decode16` to access CICP and HDR side data.
- The decoder uses one worker and loads the document in memory. Pixel limits cover coded images before cropping and the accumulated frames, including intermediate hidden pixels. Dimensions are limited to 32,768 per side. The decoder also limits tracked scratch buffers to 512 MiB. Choose smaller limits for constrained devices.
- Malformed input and limit violations raise `InvalidDataException`. Unsupported formats and codec features raise `NotSupportedException`. Unsupported cases include CMYK JPEG XL, XYB with an embedded ICC profile and some HEIF overlays. Brotli-compressed JPEG XL metadata requires desktop .NET.

## Encoding

```csharp
var image = new RgbaImage(rgba, width, height);
var document = new ImageDocument(image);
byte[] avif = ModernImage.EncodeAvif(document);
byte[] heic = ModernImage.EncodeHeic(document, quality: 85);
byte[] jxl = ModernImage.EncodeJpegXl(document, effort: 3);
```

For a format selected at runtime, call `ModernImage.Encode(document, format, quality, effort)`. The format-specific methods make it possible to trim the other encoders from the AOT build. The optional quality and effort arguments work the same way on all RGBA8 entry points.

- Omit quality or pass `null` to preserve RGBA8 exactly, including colour under transparent pixels. An explicit quality from 0 to 100 selects lossy colour even at 100. AVIF, HEIC and VP8 use 4:2:0 for lossy colour. JPEG XL uses VarDCT. Alpha remains lossless. Quality values are specific to each codec.
- Effort ranges from 0 to 9 and defaults to 2. Higher values can spend more time searching for compression opportunities. The encoders run synchronously on the calling thread.
- Pass a multi-frame `ImageDocument` for animation. For AVIF, HEIC and JPEG XL, durations must be positive. The encoder chooses a common time base that preserves the exact rational delays, or throws if the time base or delay cannot be represented. Zero plays means indefinite repetition.
- EXIF orientation is applied before encoding and normalized on output. EXIF, XMP and embedded ICC data are carried through. For lossy JPEG XL, supply sRGB pixels without an ICC profile. The encoder rejects a tagged source in that mode. Lossless JPEG XL stores ICC in the codestream and uses a container when EXIF or XMP is present.
- The in-memory encoders accept up to 256 frames, 32,768 pixels per side, 64 Mi pixels across all frames and 4 MiB of metadata. Codec-specific restrictions, padding and a 512 MiB scratch buffer budget may impose tighter limits. Output uses 8-bit source samples.

## Lossy and lossless WebP

```csharp
var image = ModernImage.DecodeWebP(bytes);
byte[] lossy = ModernImage.EncodeWebP(image, quality: 87, effort: 2);
byte[] lossless = ModernImage.EncodeWebP(image);
```

The generic RGBA8 methods also accept `ModernFormat.WebP`. WebP stores 8-bit samples. Specify quality 0–100 for a VP8 key frame or omit it for the original lossless VP8L writer. Lossy output preserves every alpha byte and can change hidden RGB. ALPH uses a vertically filtered, compressed green plane when smaller than raw alpha. VP8 allows up to 16,383 pixels per side. The decoder reconstructs VP8 through a sliding window, supports VP8L as well as compressed or raw alpha, and handles animation frame rectangles, background colours, blending and disposal. Output animation delays must be exact whole milliseconds. The encoder writes full-canvas replacement frames. The core-only `ImageDocument.Encode(ImageFileFormat.WebP)` remains lossless.

## High precision and HDR

```csharp
var wide = ModernImage.Decode16(bytes);
ReadOnlySpan<ushort> firstFrame = wide[0].Pixels;
ImageDocument preview = wide.IsHdr ? wide.ToneMapToSrgb() : wide.ToRgba8();
byte[] output = ModernImage.Encode16(wide, ModernImage.Detect(bytes));
```

- `Decode16` accepts the same optional limits as `Decode`. It writes oriented, straight-alpha RGBA directly into 16-bit frames. Budget eight bytes per output pixel. Channels span 0–65,535 regardless of the original bit depth. `BitDepth` reports the highest source channel depth. Floating-point samples and depths above 16 bits are unsupported.
- `IsHdr` detects PQ or HLG from the CICP transfer characteristic. A 16-bit image can be SDR. `ToRgba8` simply rounds the samples and retains EXIF, XMP and ICC. It does not convert colour spaces.
- `ToneMapToSrgb` renders an SDR preview from PQ or HLG with known CICP primaries and no embedded ICC profile. It applies a global Reinhard curve to luminance, clips out-of-gamut channels and encodes sRGB. Reference white defaults to 203 nits and maps to 0.5 in linear light. HLG uses a 1,000-nit peak by default and system gamma 1.2. The preview keeps frame timing and rounded alpha and drops the source metadata. Unsupported colour descriptions raise `NotSupportedException`.
- `Encode16` uses reversible coding after rounding each sample to the selected output depth. AVIF and HEIC use 10 or 12 bits, selecting the smallest supported depth at least as large as the source. Above 12 bits, request the reduction explicitly, for example `ModernImage.Encode16(wide, ModernFormat.Avif, bitDepth: 12)`. Conversion to RGB and rounding can change sample values. JPEG XL defaults to 16 bits and also accepts 10 or 12 bits. Use `Decode16` to open the resulting level 10 containers.
- AVIF and HEIC store full-range RGB with an identity matrix, preserving CICP primaries, transfer characteristics, content light levels and mastering display data when present. JPEG XL uses the embedded ICC profile when present, otherwise a supported colour description. It rejects unsupported CICP combinations, mastering display metadata and light levels that cannot be represented by its intensity target.

## PNG, APNG and TIFF in RGBA16

Use `ImageDocument16.Load` and `Encode(ImageFileFormat)` to read and write these three formats. Keeping these entry points separate from `ModernImage.Decode16` and `Encode16` lets NetWasm trim unused codecs. All three writers emit straight RGBA with **16 bits per channel**, even when the source has fewer significant bits.

```csharp
static byte[] AdjustPng(ReadOnlySpan<byte> file)
{
    var source = ImageDocument16.Load(file);
    var result = source.AlterRedChannel(1);
    var format = result.FrameCount > 1 || result.PlayCount != 1 || result[0].Numerator != 0
        ? ImageFileFormat.Apng : ImageFileFormat.Png;
    return result.Encode(format);
}
```

- PNG input includes 16-bit greyscale, greyscale with alpha, RGB and RGBA, transparency keys and Adam7 interlacing. Lower depths and palettes expand to full-range samples. Output uses non-interlaced RGBA16. A still PNG cannot represent multiple frames, playback counts other than one or a nonzero delay.
- APNG accepts partial rectangles, source and over blending, background and previous disposal, and separate default posters. The poster is excluded from the returned animation. Over blending uses wide integer arithmetic on encoded samples. Output consists of independent full-size source frames. Exact delay fractions must fit two unsigned 16-bit fields after reduction. Zero plays means infinite playback.
- Classic TIFF accepts either byte order, strips or tiles, planar or interleaved integer samples, and uncompressed, LZW, PackBits or Deflate data. Horizontal prediction is supported at 8 and 16 bits. Supported images include greyscale, palettes, RGB and optional associated or unassociated alpha for RGB and greyscale. Associated alpha is converted to straight alpha, with zero RGB at zero opacity. Pages must have equal dimensions and compatible tags. Output uses one uncompressed RGBA16 strip per page with unassociated alpha. TIFF accepts untimed pages with one play only. BigTIFF, floating-point, CMYK and JPEG-compressed TIFF are unsupported.
- Loading applies EXIF orientation once and resets it to 1. PNG and APNG carry EXIF, XMP, ICC and full-range RGB cICP. TIFF uses the core's relocatable EXIF subset, XMP and ICC. These methods preserve ICC bytes without transforming pixels. The writers reject mastering display or content light metadata and TIFF rejects CICP. Use `stripMetadata: true` only if discarding the tags and colour description is intended. Stripping tags does not tone-map or convert colours.
- `ModernImage.Decode(file, limits, maxWorkingBytes: 32L * 1024 * 1024)` bounds simultaneously live buffers managed by the codec allocation scope. The same overload works with `Decode16` for AVIF, HEIC and JPEG XL. The default scratch ceiling is 512 MiB. Also set `limits.MaxPixels` for decoded frames. Source storage, frame pixels, auxiliary arrays outside the scope and runtime memory are separate.
- Use `ImageDecodeLimits` to bound input, total pixels, frame count and metadata. The 16-bit path also caps each output dimension at 32,768 and total pixels at 64 Mi. The encoder accepts at most 256 frames and 4 MiB of metadata. Each complete canvas needs eight bytes per pixel, in addition to the encoded file and working buffers. A large uncompressed TIFF can exceed the default 128 MiB input budget. Select an appropriate limit before loading it.

## ICC conversion on RGBA16

Reference Dnet.Image.ColorManagement alongside ModernFormats to use `RgbTransform16`. Both packages depend only on the core. The core interface `IIccTransform16` also accepts custom colour engines.

```csharp
var image = ImageDocument16.Load(encoded);
var transform = Dnet.Image.ColorManagement.RgbTransform16.FromMetadata(
    image.Metadata, Dnet.Image.ColorManagement.IccProfile.DisplayP3);
var converted = image.ConvertIcc(transform, keepExifAndXmp: false);
var output = converted.Encode(ImageFileFormat.Apng);
```

Use the appropriate encoder for the source frame count and timing. PNG, APNG, TIFF and lossless JPEG XL can store the converted 16-bit samples and destination profile. Each frame keeps its straight alpha and duration. Conversion replaces the source colour description, including CICP and display metadata. Check the source profile first when reusing transforms. The built-in SDR converter rejects PQ, HLG and mismatched source tags.

## Photographic adjustments on RGBA16

```csharp
var original = ModernImage.Decode16(bytes);
var edited = original.AutoCrop(padding: 2)
    .Exposure(-0.5)
    .Temperature(10)
    .WhiteBalance(new Rgb16(32000, 33000, 31000))
    .Levels(256, 65000, gamma: 1.1)
    .Curves([new(0, 0), new(20000, 22345), new(65535, 65535)], PhotoChannel.Blue);
var histogram = edited.Histogram();
byte[] avif = ModernImage.Encode16(edited, ModernFormat.Avif, bitDepth: 12);
```

These operations work directly on straight RGBA16 frames. Edits return an immutable document and can share unchanged data. They retain the alpha samples, animation timing, play count, EXIF, XMP, ICC, CICP and mastering display description. Edits that produce a new document clear the content light levels because they may have changed. RGB edits promote the result to 16 bits, so selecting AVIF or HEIC requires an explicit output depth. JPEG XL can keep all 16 bits when it supports the source metadata.

- `Histogram` counts all frames equally, excluding fully transparent pixels unless requested. Its four 65,536-bin distributions occupy 1 MiB. Luma uses the same fixed Rec. 709 weights on encoded samples as the core histogram.
- `Levels` and `Curves` operate on encoded values from 0 to 65,535. Select all RGB components or one `PhotoChannel`. Curve inputs must increase strictly.
- `Exposure` accepts ±16 stops. `Temperature` applies opposing red and blue gains from −100 to +100. `WhiteBalance()` computes a shared alpha-weighted estimate across the animation. Pass an encoded, nonzero RGB sample for manual balance.
- These three gain adjustments decode and re-encode each channel with its embedded ICC v2/v4 RGB matrix profile when available. Without ICC they use CICP, including PQ and scene-linear HLG, and default to sRGB for absent or unspecified transfer. Malformed or unsupported ICC, an ICC combined with PQ or HLG, and unsupported transfer codes raise `NotSupportedException` when linearisation is required. The first PQ adjustment caches about 512 KiB of rounding thresholds in addition to the decode table.
- `AdjustPhoto(-0.5, 15, 128, 65000, 1.1)` composes the lookup tables for `Exposure(-0.5).Temperature(15).Levels(128, 65000, 1.1)`. The single frame pass keeps intermediate clipping and 16-bit rounding and avoids two full-frame allocations.
- `AutoCrop` uses one rectangle enclosing content across all frames. Set `background` to an `Rgba16` or let matching corners identify each frame's background. Tolerance and alpha threshold use full-range samples. Padding is in pixels. Empty bounds leave the document unchanged.

## Geometry, resizing and convolution in RGBA16

```csharp
var source = ModernImage.Decode16(bytes);
var resized = source.Rotate(90).Resize(640, 360, SamplingFilter.Lanczos3);
var edited = resized.GaussianBlur(2).Sharpen();
byte[] output = ModernImage.Encode16(edited, ModernFormat.JpegXl);
```

All spatial operations return immutable documents and process every frame. They retain timing, play count, EXIF, XMP, ICC, CICP and mastering display data. New frames are limited to 32,768 pixels per side and 64 Mi pixels across the document. Operations that change image content clear the original content light levels. Flips and quarter turns keep them. The original metadata packets are opaque, so embedded thumbnails or dimensions may become stale.

- `Crop(x1, y1, x2, y2)` uses exclusive right and bottom coordinates and requires a nonempty rectangle. `FlipH`, `FlipV` and quarter turns rearrange complete pixels, including hidden colours. `Pad` accepts four independent margins. The five `Padding*` shortcuts use the same implementation.
- `Rotate` takes clockwise degrees. Fractional turns, `ShearX` and `ShearY` use a centred inverse transform on an expanded canvas with transparent margins. They interpolate bilinearly with alpha weighting and return straight-alpha pixels. The RGBA8 core instead reproduces the original Photon shear passes, so fractional transformations can have different dimensions and samples.
- `Resize` defaults to Lanczos3. It also supports Nearest, Triangle, CatmullRom and Gaussian. Filtered resizing samples the four straight encoded channels independently, as in the core. It reuses weights across frames, keeps one intermediate row in double precision and clips and rounds only at the end. `ResizeNearest` samples the centre of a cell. `Resample` uses its upper left corner.
- `SeamCarve` shrinks by removing columns before rows. A minimum-cost path uses the sum of RGBA Sobel magnitudes across all frames. Every frame loses the same path. Each removed seam requires a new energy calculation. For large reductions prefer `Resize`.
- The 17 named convolution operations mirror the core API. The 3 × 3 filters evaluate straight RGBA on the interior, leave the outer border zero and, if all output alpha values are zero, restore source alpha except on the last row and column. This also applies to `Identity` and tiny images. `EdgeOne` uses exact tenths. `SobelGlobal` combines the two clipped responses. `GaussianBlur` uses three horizontal and vertical box passes with repeated edge samples and retains the original alpha.
- Cropping, mirroring, quarter turns, nearest sampling and seam carving retain the declared depth. Padding, interpolation and convolution can introduce new codes and promote results to 16 bits. As with other edits, select an explicit output depth for AVIF or HEIC. Spatial filters operate on encoded samples without transfer conversion or tone mapping.

## Colour spaces and compositing in RGBA16

```csharp
var image = ModernImage.Decode16(bytes);
var key = new Rgb16(31001, 23002, 47003);
var layer = image.HueRotateLch(0.125)
    .SelectiveColorConvert(key, new Rgb16(5001, 20002, 45003), 0.35);
var edited = image.Blend(layer, "soft_light");
byte[] output = ModernImage.Encode16(edited, ModernFormat.Avif, bitDepth: 12);
```

All operations process immutable full-range samples (0–65,535). Edits promote the result to 16 bits and retain frame delays, plays, EXIF, XMP, ICC, CICP and mastering display metadata from the canvas. New content invalidates its content light levels. The original packets may still contain stale previews or measurements. No colour operation tone maps automatically.

### Colour adjustments

- `GammaCorrection(red, green, blue)` uses positive gamma values. `MixWithColour(colour, opacity)` accepts opacity from 0 to 1. Both operate on encoded RGB and retain alpha.
- `Hsl`, `Hsv`, `Lch` and `Hsluv` take a mode and amount. The modes are `shift_hue` in turns, and `lighten`, `darken`, `saturate` and `desaturate` with relative amounts from −1 to 1. Unknown names select saturation, as in Photon. The five named shortcuts per space include `HueRotateHsl`, `LightenHsv`, `DarkenLch` and `DesaturateHsluv`. All preserve alpha.
- HSL and HSV work on encoded RGB. LCh, HSLuv and Lab selections use the embedded ICC curves and matrix with Bradford adaptation from D50 to D65. Without ICC they use the CICP transfer curve and primaries with D65 white adaptation. The HSLuv chroma limit uses the document's RGB gamut. Untagged or unspecified primaries and transfer default to BT.709 and sRGB respectively. PQ uses light relative to 10,000 nits, HLG uses scene light. These edits preserve the source colour space and its ICC payload. Use `ConvertIcc` to change colour spaces.
- The six selective adjustments take a reference in the source encoding. `SelectiveHueRotate` takes degrees, `SelectiveLighten`, `SelectiveSaturate` and `SelectiveDesaturate` take relative amounts. They affect distances strictly below 39 in CIE Lab and make matches opaque. Hue rotation defaults to normalized samples. For Photon's legacy unscaled sRGB behaviour, pass `useOriginalScale: true` (sRGB only). A zero adjustment returns the input unchanged.
- `SelectiveColorConvert` uses the same selection, interpolates encoded RGB by a fraction from 0 to 1 and preserves alpha. `SelectiveGreyscale` makes pixels at a distance of 30 or more opaque greyscale, retaining colour near the reference.

### Layer composition

`Blend` takes a layer covering the canvas and uses its upper-left region. The 15 modes are `over`, `atop`, `xor`, `plus`, `multiply`, `burn`, `difference`, `soft_light`, `screen`, `hard_light`, `dodge`, `exclusion`, `lighten`, `darken` and `overlay`. Names are case insensitive. Explicit overlay swaps the source and destination as in Photon. Unknown modes fall back to overlay without swapping. Compositing uses encoded RGB, premultiplies during the calculation and returns straight alpha. A transparent result has zero RGB.

`Watermark(layer, x, y)` clips signed offsets and preserves hidden canvas colours where the watermark is transparent. Both composition methods reuse a still layer for every frame. Animated layers must have the same frame and play counts and equivalent rational delays. The inputs must share ICC bytes, effective primaries and transfer. Matrix and range differences are already resolved by decoding.

`ImageDocument16.CreateGradient(width, height)` creates an opaque horizontal red-blue-green gradient interpolated in linear sRGB. `ApplyGradient()` creates the gradient in the canvas encoding and applies overlay. It uses the embedded RGB matrix profile’s channel curves or the CICP transfer curve.

## Effects and filters in RGBA16

All 25 effects and 17 filter methods run on every frame of a `ImageDocument16`. You can chain them without making an RGBA8 copy. For example, the following code applies a preset and a 12-bit dither before lossless export.

```csharp
static byte[] Stylize(ReadOnlySpan<byte> file)
{
    var source = ModernImage.Decode16(file);
    var result = source.Filter("firenze").FrostedGlass().Dither(12);
    return ModernImage.Encode16(result, ModernFormat.JpegXl);
}
```

- RGB offsets, tint and gradient endpoints use the full 0–65,535 sample range. Multiply byte values by 257 for the same nominal strength. `AdjustBrightness` accepts signed offsets from −65,535 to 65,535. `AdjustContrast` retains the −255 to 255 scale. These effects work on encoded RGB values, including PQ and HLG. They do not tone-map the input.
- `Dither` clamps the requested depth to 1–16 and diffuses RGB errors. The last row and column receive errors without further quantization. At the left edge, the lower-left contribution reaches the last pixel of the current row. The output remains a full-range RGBA16 buffer. Select the codec bit depth separately.
- `Oil` requires at least two rows and columns, a positive radius and a finite nonnegative intensity. Its neighbourhood skips row zero and column zero. Ties go to the darker intensity. `FrostedGlass` moves whole RGBA samples using a deterministic displacement.
- Alpha follows each original operation. For example, duotone and brightness retain alpha, while contrast, tint, colorize and oil produce opaque pixels. Brightness and primary leave the final pixel of each frame unchanged. `Primary` uses the first pixel to choose the replacement colour.
- `Filter` accepts the lowercase names `oceanic`, `islands`, `marine`, `seagreen`, `flagblue`, `diamante`, `liquid`, `radio`, `twenties`, `rosetint`, `bluechrome`, `vintage`, `perfume`, `serenity`, `golden`, `pastel_pink`, `cali`, `dramatic`, `firenze`, `obsidian`, `lofi` and `mauve`. Unknown names select mauve. Call methods such as `Neue()`, `Lix()`, `Ryo()` and `DuotoneLilac()` directly.

## Channels, greyscale, noise and text in RGBA16

```csharp
static byte[] Caption(string base64)
{
    var source = ModernImage.Base64ToImage16(base64);
    var result = source.AlterChannels(800, -350, 1)
        .GrayscaleHumanCorrected()
        .DrawTextWithBorder("Águila", 8, 24, 36);
    return ModernImage.Encode16(result, ModernFormat.JpegXl);
}
```

- `AlterChannel`, the three named channel helpers, `AlterTwoChannels` and `AlterChannels` accept signed offsets from −65,535 through 65,535. When both indices are equal, the second offset applies to the original sample. `RemoveChannel` and its red, green and blue variants clear values strictly below the threshold. Channel indices for adjustments and `SwapChannels` run from 0 to 2. `Invert` complements RGB and leaves alpha untouched.
- `Monochrome` adds three unsigned offsets to the integer RGB mean. `Grayscale` uses that mean and `GrayscaleHumanCorrected` uses 30/59/11 weights. `Sepia` retains blue and alpha. `Desaturate`, `DecomposeMin` and `DecomposeMax` use the RGB extremes. `Threshold` uses Photon's 0.2126, 0.7152 and 0.072 coefficients. The 16-bit implementation uses integer weights. At a cutoff, floating-point rounding in an 8-bit implementation can change the decision.
- `GrayscaleShades` keeps Photon's half-step offset and makes the result opaque. It accepts up to 65,536 shades. Zero subtracts half the range and one produces white. `SingleChannelGrayscale` accepts indices 0–3, including alpha. It and `RGrayscale`, `GGrayscale` and `BGrayscale` set alpha to 65,535.
- `AddNoiseRand` adds the same offset to RGBA, truncating after scaling the sample by 150 × 257. `PinkNoise` uses three independent RGB multipliers and produces opaque pixels. Supply a `Func<double>` returning values in [0, 1) to reproduce an edit. Samples are consumed down each column, left to right, then in frame order.
- `DrawText` and `DrawTextWithBorder` share the core's packed Roboto Regular data, glyph layout and rasterizer. They apply fractional coverage directly to all four 16-bit channels. The border retains the four-pixel dilation and the white text moves ten pixels right and ten up.

## Base64 and browser surfaces

`ModernImage.Base64ToImage16` accepts a string or UTF-8 bytes containing standard Base64 for AVIF, HEIC or JPEG XL. Omit the data URL prefix. Decoding honours `ImageDecodeLimits` and retains animation and HDR information. The core's PNG, JPEG and WebP Base64 decoder returns RGBA8.

Use `ImageBrowser16<TCanvas, TData>` with an `IImageBrowser16<TCanvas, TData>` host for raw pixel exchange. The host must copy borrowed spans synchronously and keep each snapshot independent. A JavaScript host can keep a `Uint16Array` backing store and render a separate preview. The backing store holds unsigned samples, so a display conversion or a floating-point canvas round trip may lose precision. Handles carry pixels and dimensions only. Keep the original document for metadata, colour interpretation and timing.

`CropImageBrowser` copies an in-bounds integer rectangle. For fractional Canvas 2D coordinates use the core's `Transform.CropImageBrowser`. `ResizeImageBrowser` retains the square output of Photon 0.3.3, clipping or padding with transparent rows. For ordinary rectangular output use `ImageDocument16.Resize`.

## Identification and JPEG XL containers

```csharp
using Dnet.Image;
using Dnet.Image.ModernFormats;

static byte[] Repackage(ReadOnlySpan<byte> level5Codestream, ReadOnlySpan<byte> xmp)
{
    if (ModernImage.Detect(level5Codestream) != ModernFormat.JpegXl)
        throw new InvalidDataException();
    return JpegXlContainer.Pack(level5Codestream, new ImageMetadata(xmp: xmp));
}
```

Detection recognises raw and boxed JPEG XL signatures, and specific AVIF and HEIC brands in the first file type box. A generic HEIF brand alone is ambiguous. Recognition does not validate the encoded image.

Pack creates a new level 5 container from a raw JPEG XL codestream. Unpack returns the encoded stream plus uncompressed EXIF and XMP, with input and metadata limits from ImageDecodeLimits. It handles a single jxlc box or sequential jxlp fragments. Compressed metadata and level 10 are unsupported. Other boxes, including JPEG reconstruction data, will not survive unpacking and repacking. ICC data remains inside the stream. The stream orientation takes precedence over EXIF orientation.

See the [libjxl box descriptions](https://libjxl.readthedocs.io/en/latest/api_decoder.html) and the [registered file type brands](https://mp4ra.org/registered-types/brands).

## Floating-point HDR editing

```csharp
var original = ModernImage.Decode16(bytes);
var linear = ImageDocumentFloat.FromHdr(original, hlgPeakNits: 1000);
var edit = linear.Adjust(stops: -.5, red: 1.08, green: 1, blue: .96);
var pq = edit.ToHdr16(transfer: 16);
var preview = edit.ToneMapToSrgb16(ToneMapper.Hable, referenceWhiteNits: 203);
byte[] png = preview.Encode(ImageFileFormat.Png);
```

`ImageFrameFloat` stores interleaved, display-linear RGB in nits in the document primaries and straight alpha in [0, 1]. Each pixel occupies 16 bytes. The buffer can contain negative colours and highlights above the display peak. Inputs are copied and all samples must be finite. Use the frame constructor directly for linear data. The file codecs still decode to integer samples.

`FromHdr` accepts CICP PQ (16) and HLG (18) without an embedded ICC. PQ uses 10,000 nits and HLG uses a configurable display peak with system gamma 1.2. `Adjust` applies a linear gain of 2 raised to the exposure in stops, then channel gains. `ToHdr16` encodes PQ or HLG, retaining primaries. Decoding and re-encoding HLG use the same peak by default. These operations preserve straight alpha, frame durations and loop count. Source metadata and mastering declarations are discarded because they may no longer describe the edited image.

The SDR operators transform luminance and apply the resulting gain to linear sRGB before clipping and encoding. Reinhard maps reference white to half intensity. Hable is normalized at 11.2 times reference white. AcesFit is an ACES-inspired rational approximation, without the ACES colour pipeline. These are global operators. The returned document declares sRGB. Use `ToRgba8()` for an eight-bit preview. For animation, encode APNG instead of a still PNG.

## Reusable RGBA16 adjustments

```csharp
var edits = new ImagePipeline16(document).Exposure(-0.5).Temperature(15)
    .Levels(128, 65000, 1.1).AlterChannels(830, -1721, 347).Invert();
var result = edits.Apply(document);
```

Each stage evaluates a 65,536-value ramp using the existing document operations.
The prepared ramp occupies 512 KiB. Reuse it across frames with the same ICC and
CICP description. Without a reference document the default is untagged sRGB.
The document overload creates one output per frame and preserves delays, play count
and alpha. Processing a writable span edits samples in place with no per-block
allocation. With the optional Advanced package, pass `edits.Apply` directly to
`ImageStreaming.TransformTiff16`, `TransformPng16` or `TransformRaw16`.
The caller supplies the colour context for untagged pixel spans. Configure the
builder before sharing it. Additional adjustments mutate its mapping.
