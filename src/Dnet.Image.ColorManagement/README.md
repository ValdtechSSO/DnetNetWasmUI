# Dnet.Image.ColorManagement

Convert straight-alpha RGBA8 and RGBA16 images and export ICC-tagged documents on .NET 10 and NetWasm. The only package dependency is Dnet.Image. The assembly generates five small matrix profiles in managed code and uses no system colour service.

## Convert and export

```csharp
using Dnet.Image;
using Dnet.Image.ColorManagement;

static byte[] ExportDisplayP3(ReadOnlySpan<byte> encoded)
{
    var document = ImageDocument.Load(encoded);
    return ColorExport.Encode(document, ImageFileFormat.Png, IccProfile.DisplayP3);
}
```

The embedded ICC profile defines the input colour space. If absent, the default is sRGB. Supply `untaggedSource` to identify untagged pixels from another space. A malformed or unsupported embedded profile raises an exception. The reader does not guess the source from EXIF, XMP, PNG gamma or chromaticity tags.

`ColorExport.Convert` returns an independent ImageDocument with converted frames, original frame delays and playback count, and a replacement destination ICC profile. `ColorExport.Encode` also encodes the result. PNG, APNG, JPEG, lossless WebP, TIFF and composite PSD can carry the profile. The usual ImageDocument restrictions on animation, metadata and frame timing apply. JPEG discards alpha. Formats without ICC support are rejected.

EXIF and XMP are passed through as supplied by the core codecs. Colour names or EXIF ColorSpace fields inside those packets are not rewritten. Set `keepExifAndXmp: false` to discard both while keeping the new ICC profile. Call `AutoOrient()` first if the pixels need orientation correction.

```csharp
var image = new RgbaImage([255, 0, 0, 128], 1, 1);
var document = new ImageDocument(image);
var converted = ColorExport.Convert(document, IccProfile.DisplayP3);
var preview = ColorExport.Encode(converted, ImageFileFormat.Jpeg, IccProfile.Srgb,
    quality: 92, keepExifAndXmp: false);
```

## Reuse a transform

```csharp
static RgbaImage ToSrgb(RgbaImage pixels, ReadOnlySpan<byte> icc)
{
    var source = IccProfile.Load(icc);
    var transform = new RgbTransform(source, IccProfile.Srgb);
    return transform.Apply(pixels);
}
```

A transform can process many images with the same source and destination. Apply returns a new image. ApplyInPlace modifies a caller-owned span containing four bytes per pixel. Both preserve alpha and convert RGB even at zero alpha. To use the original direct D65 conversions without parsing metadata, call `RgbConversion.SrgbToDisplayP3` or `RgbConversion.DisplayP3ToSrgb`. Direct D65 and fixed-point ICC conversion can differ slightly after rounding.

## RGBA16 conversion

Use `RgbTransform16.Apply` to return a new array or `ApplyInPlace` for a writable span of interleaved `ushort` samples. The buffer API only needs ColorManagement and the core. For whole documents, add Dnet.Image.ModernFormats as a separate package.

```csharp
using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.ModernFormats;

static byte[] ConvertPng16(ReadOnlySpan<byte> png)
{
    var source = ImageDocument16.Load(png);
    var transform = RgbTransform16.FromMetadata(source.Metadata, IccProfile.DisplayP3);
    return source.ConvertIcc(transform).Encode(ImageFileFormat.Png);
}
```

The transform evaluates the original ICC curves at 65,536 input codes and 65,535 output rounding boundaries. It shares tables across channels with identical curves. A pair of built-in profiles with different bytes uses about 1.03 MiB of table storage. Reuse the transform across images with the same source profile. Matching profiles skip table allocation. Raw buffer calls assume the specified source space.

`ConvertIcc` validates the source, converts every frame and keeps all alpha samples, durations and play count. It replaces the ICC payload and removes source CICP and HDR display data. Set `keepExifAndXmp: false` to strip both packets. When present, the embedded ICC must match the transform source byte for byte. Without an ICC, the supported CICP pairs (primaries, transfer) are sRGB (1, 13), linear sRGB (1, 8), Display P3 (12, 13) and Rec. 2020 (9, 14 or 15). Supply the matching `untaggedSource` to `FromMetadata` for non-sRGB inputs. Unspecified (2, 2) or absent CICP uses the selected source. PQ and HLG require explicit tone mapping. Other unsupported CICP pairs without ICC fail before conversion.

The built-in Rec. 2020 profile uses ICC parametric type 4 with zero offsets. This represents the same transfer function as the earlier type 3 profile and avoids a display-gamma substitution observed in ColorSync. The embedded bytes and profile ID changed. Read older files through `FromMetadata` to use their original ICC bytes.

RGBA16 documents with embedded matrix profiles can also be edited in their original space. ModernFormats reads the same channel curves for exposure, temperature, white balance and gradients. LCh, HSLuv and selective edits also use the ICC colourants. These operations preserve the embedded profile. Use `ConvertIcc` only when changing the destination colour space.

## Profiles and conversion limits

- Built-in profiles are `Srgb`, `LinearSrgb`, `DisplayP3`, `A98Rgb` and `Rec2020`. A98 RGB uses Adobe RGB (1998) primaries and gamma 563/256. Rec2020 uses the [BT.2020 opto-electronic transfer function](https://www.itu.int/rec/R-REC-BT.2020/en) with continuous coefficients, without HDR tone mapping.
- The [ICC.1 profile reader](https://www.color.org/specification/ICC.1-2022-05.pdf) supports v2/v4 RGB matrix profiles with XYZ connection space, D50-adapted colourants and monotone channel curves. It reads identity, gamma, sampled and parametric functions 0 through 4. Input is copied and limited to 4 MiB and 1,024 directory entries. The reader checks the data needed for conversion and does not certify full profile conformance.
- The RGB matrix classes use media-relative colorimetry and clip channels outside the destination gamut. Quantization and clipping can lose information. Use `IccTransform` for the additional device spaces, lookup tables and rendering options below.
- Built-in matrix columns use D65 primaries adapted to the ICC D50 white point. Incoming ICC columns already describe the connection space. Applying the profile's chromatic adaptation matrix again would change the colours.

The [CSS Color conversion examples](https://www.w3.org/TR/css-color-4/#color-conversion-code) provide a reference for the direct sRGB and Display P3 path.

## Device profiles, LUTs and black points

```csharp
var proof = new IccTransform(printerProfile, IccProfile.Srgb.Bytes,
    IccIntent.RelativeColorimetric, blackPointCompensation: true);
ushort[] rgba = proof.Apply16(cmyka, alpha: true);
var image = ColorExport.DecodeJpeg(jpegBytes, IccProfile.Srgb, untaggedSource: printerProfile);
```

`Apply8` and `Apply16` accept complete interleaved device pixels with one, three or four components. CMYK uses zero for no ink. If `alpha` is true the final sample of each pixel is copied unchanged, including fully transparent pixels. Use `InputChannels` and `OutputChannels` to determine each stride. Both methods return independent buffers. Conversion between RGB profiles is also available through `ApplyInPlace` and the optional ModernFormats package's `ImageDocument16.ConvertIcc`.

Use `Convert8` or `Convert16` to reuse a destination buffer across rows or frames. Provide exactly one output pixel per input pixel, with alpha on both sides when requested. The spans must be disjoint or coincide exactly with the same channel count. Invalid sizes and partial overlap throw before any writes.

```csharp
static void ProofRow(IccTransform proof, ReadOnlySpan<ushort> cmyka, Span<ushort> rgba)
{
    proof.Convert16(cmyka, rgba, alpha: true);
}
```

Construct a transform once per pair of profiles and rendering settings. Identical RGB curves share their 16-bit tables. Each output curve uses 65,536 linear intervals to index its inverse thresholds. Empty intervals return directly. A single transition needs one double-precision comparison. Denser intervals keep the ordered search, including equal thresholds on sampled plateaus. The index adds 96 KiB per distinct curve compared with the earlier 16,384 intervals. Small RGB and CMYK grids are decoded to double precision once, with a limit of 256 KiB per expanded grid. Larger grids stay packed in the copied profile. Both paths use the same multilinear weights and summation order.

Call `ColorExport.DecodeJpeg` on the original bytes to retain gray, CMYK or YCCK data through colour conversion. Embedded profiles take priority. Untagged files require an explicit source profile matching the component count. Conversion reuses the decoder's four-byte pixel buffer in blocks of up to 64 pixels. The decoder returns opaque RGB with the destination ICC, EXIF and XMP. It preserves orientation metadata. Apply orientation separately when needed.

- The device reader accepts ICC v2 and v4 profiles up to 16 MiB and 1,024 directory entries. It supports D50 RGB matrices (4 MiB limit), XYZ gray curves and RGB, gray or CMYK lookup tables with XYZ or Lab connection space. Input and output use A2B and B2A respectively. Profiles can supply just one direction. Lookup tables support lut8, lut16, mAB and mBA, one to four grid dimensions, multilinear interpolation, channel curves and matrix stages. Monotonic curves use the same restrictions as the matrix reader.
- Perceptual, relative colorimetric and saturation request tables 0, 1 and 2. A missing intent falls back to table 0 in the same direction. For matrix destinations the perceptual option reduces out-of-gamut chroma toward an equal-luminance neutral. The other modes clip the linear channels. This fallback is specific to Dnet.Image.
- Optional black point compensation maps relative XYZ between black levels with D50 fixed. It uses the luminance of the black point tag when available. Otherwise it samples the forward LUT at black (K-only for CMYK), or uses the matrix/gray black level. A LUT destination without a declared black level needs a forward table for this option.
- Device links, D2B/B2D multi-process elements, arbitrary spot channels, absolute colorimetric conversion and general appearance modelling are unsupported. The device transform implements a defined subset of ICC. Engines may differ in interpolation, black point estimation and handling of older tables. Validate actual print profiles independently.

## Reproduce the CMYK benchmark

From the repository root, use two published DnetImageLab directories and the browser tests' Release installation of Playwright with Chromium and WebKit.

```sh
node tools/e2e/image-extensions/measure-icc.mjs artifacts/image/perf/before/lab artifacts/image/perf/after/lab
```

The script runs Precision scene 7 on the same 1920 × 1080 RGBA16 ramp in each build. It alternates which build runs first, warms up twice and records ten calls per build. The median includes conversion and output handling. The earlier scene created a new frame per call. The updated scene reuses a destination buffer after warm-up and copies the result only when requested. Loading, profile setup, byte transfer and hashing are outside the timed interval. The script checks the reference digest and compares SHA-256 across builds and browsers. It writes raw timings to `icc-1080p.json` in the second directory. The byte counts measure WebAssembly linear memory capacity after preparation and after the last operation. They include space retained by the runtime and cannot measure live objects or total allocations.
