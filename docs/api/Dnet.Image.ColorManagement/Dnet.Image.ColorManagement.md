# Dnet.Image.ColorManagement

Assembly `Dnet.Image.ColorManagement`. [Index](../README.md)

## ColorExport

```csharp
public static class ColorExport
```

Convert the pixels and replace the ICC profile in a single document operation.

- `public static ImageDocument Convert(ImageDocument document, IccProfile destination, IccProfile untaggedSource = null, bool keepExifAndXmp = true)`: Convert all frames, preserving playback information. Embedded ICC takes precedence over the untagged fallback.
- `public static ImageDocument DecodeJpeg(ReadOnlySpan<byte> file, IccProfile destination, ReadOnlySpan<byte> untaggedSource = null, IccIntent intent = 1, bool blackPointCompensation = false, ImageDecodeLimits limits = null)`: Decode a JPEG using its embedded device profile or an explicit fallback. Preserve EXIF and XMP. The output profile must be RGB. Four-component files are converted from their original inks.
- `public static byte[] Encode(ImageDocument document, ImageFileFormat format, IccProfile destination, int quality = 95, IccProfile untaggedSource = null, bool keepExifAndXmp = true)`: Convert and encode an ICC-tagged document. Untagged sources default to sRGB. JPEG ignores alpha.

## IccIntent

```csharp
public enum IccIntent
```

Rendering table selection for device profiles. Missing tables fall back to table zero.

- `Perceptual = 0`: Perceptual table, or luminance-preserving chroma reduction for matrix output.
- `RelativeColorimetric = 1`: Media-relative colorimetric conversion.
- `Saturation = 2`: Saturation table, or media-relative clipping for matrix output.

## IccProfile

```csharp
public sealed class IccProfile
```

An immutable ICC v2 or v4 RGB matrix profile with a D50 XYZ connection space.

- `public static IccProfile A98Rgb { get; }`: Adobe RGB (1998) compatible primaries and gamma 563/256.
- `public ReadOnlySpan<byte> Bytes { get; }`: The original profile payload, ready to embed in an image.
- `public string Description { get; }`: First profile description, or an empty string if none can be read.
- `public static IccProfile DisplayP3 { get; }`: Display P3 primaries with the sRGB transfer function.
- `public static IccProfile LinearSrgb { get; }`: sRGB primaries with linear light channel values.
- `public int MajorVersion { get; }`: ICC major version, either 2 or 4.
- `public static IccProfile Rec2020 { get; }`: BT.2020 RGB primaries with the extended-precision BT.2020 transfer function.
- `public static IccProfile Srgb { get; }`: sRGB primaries with the sRGB transfer function.
- `public static IccProfile FromMetadata(ImageMetadata metadata, IccProfile fallback = null)`: Read the embedded ICC profile. Only an absent profile uses the fallback, which defaults to sRGB.
- `public static IccProfile Load(ReadOnlySpan<byte> bytes)`: Copy and parse a standalone RGB matrix profile of up to 4 MiB.

## IccTransform

```csharp
public sealed class IccTransform : IIccTransform16
```

Reusable ICC v2/v4 conversion between grayscale, RGB and CMYK device samples.

- `public IccTransform(ReadOnlySpan<byte> inputIcc, ReadOnlySpan<byte> outputIcc, IccIntent intent = 1, bool blackPointCompensation = false)`: Copy profiles up to 16 MiB each and prepare the selected conversion. CMYK uses zero for no ink.
- `public ReadOnlySpan<byte> DestinationIcc { get; }`: ICC profile describing the converted samples.
- `public int InputChannels { get; }`: Number of input components excluding optional alpha.
- `public int OutputChannels { get; }`: Number of output components excluding optional alpha.
- `public ushort[] Apply16(ReadOnlySpan<ushort> input, bool alpha = false)`: Convert interleaved components, optionally copying a final straight alpha sample per pixel.
- `public byte[] Apply8(ReadOnlySpan<byte> input, bool alpha = false)`: Convert byte samples in bounded blocks, rounding at the output boundary.
- `public void ApplyInPlace(Span<ushort> rgba)`: Convert RGBA16 samples in place. Both profiles must be RGB.
- `public void Convert16(ReadOnlySpan<ushort> input, Span<ushort> output, bool alpha = false)`: Convert 16-bit samples into an exact-sized destination, optionally copying a final alpha per pixel. Input and output may coincide only when the device channel counts are equal.
- `public void Convert8(ReadOnlySpan<byte> input, Span<byte> output, bool alpha = false)`: Convert 8-bit samples into an exact-sized destination, optionally copying a final alpha per pixel. Input and output may coincide only when the device channel counts are equal.
- `public void ValidateSource(ImageMetadata metadata, byte colorPrimaries, byte transferCharacteristics)`: Reject incompatible source tags before processing. CICP value 2 means unspecified.

## RgbConversion

```csharp
public static class RgbConversion
```

Explicit D65 colour conversions for straight-alpha, eight-bit image buffers. Out-of-gamut channels are clipped.

- `public static RgbaImage DisplayP3ToSrgb(RgbaImage source)`: Convert Display P3 pixels to sRGB and return an independent image.
- `public static RgbaImage SrgbToDisplayP3(RgbaImage source)`: Convert sRGB pixels to Display P3 and return an independent image.

## RgbTransform

```csharp
public sealed class RgbTransform
```

Reusable media-relative RGB conversion for straight-alpha RGBA8 pixels.

- `public RgbTransform(IccProfile source, IccProfile destination)`: Combine the source matrix and the inverse destination matrix once for all images.
- `public RgbaImage Apply(RgbaImage image)`: Return an independent image. Clip out-of-gamut channels and preserve every alpha byte.
- `public void ApplyInPlace(Span<byte> rgba)`: Convert a caller-owned buffer of consecutive RGBA8 pixels, including fully transparent colours.

## RgbTransform16

```csharp
public sealed class RgbTransform16 : IIccTransform16
```

Reusable media-relative RGB conversion for straight-alpha RGBA16 pixels.

- `public RgbTransform16(IccProfile source, IccProfile destination)`: Prepare the matrix and full-resolution channel tables once for a pair of profiles.
- `public ReadOnlySpan<byte> DestinationIcc { get; }`: ICC profile describing the converted samples.
- `public ushort[] Apply(ReadOnlySpan<ushort> rgba)`: Return an independent copy with converted RGB and unchanged alpha.
- `public void ApplyInPlace(Span<ushort> rgba)`: Clip out-of-gamut channels and convert hidden RGB even at zero alpha.
- `public static RgbTransform16 FromMetadata(ImageMetadata metadata, IccProfile destination, IccProfile untaggedSource = null)`: Read the source ICC profile. Only an absent profile uses the fallback, which defaults to sRGB.
- `public void ValidateSource(ImageMetadata metadata, byte colorPrimaries, byte transferCharacteristics)`: Require matching ICC bytes or compatible SDR CICP tags. PQ and HLG require explicit tone mapping.
