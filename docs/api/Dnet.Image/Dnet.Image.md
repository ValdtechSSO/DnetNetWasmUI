# Dnet.Image

Assembly `Dnet.Image`. [Index](../README.md)

## Channels

```csharp
public static class Channels
```

In-place RGB channel operations on an RGBA8 image. Selective hue, shade and greyscale operations make affected pixels opaque.

- `public static void AlterBlueChannel(RgbaImage image, short amount)`: Adjust the blue channel.
- `public static void AlterChannel(RgbaImage image, int channel, short amount)`: Add a signed amount to the specified RGB channel and saturate the result.
- `public static void AlterChannels(RgbaImage image, short red, short green, short blue)`: Adjust each RGB channel by its own signed amount.
- `public static void AlterGreenChannel(RgbaImage image, short amount)`: Adjust the green channel.
- `public static void AlterRedChannel(RgbaImage image, short amount)`: Adjust the red channel.
- `public static void AlterTwoChannels(RgbaImage image, int first, short firstAmount, int second, short secondAmount)`: Adjust two channels. Both amounts apply to the original pixel.
- `public static void Invert(RgbaImage image)`: Invert each RGB component.
- `public static void RemoveBlueChannel(RgbaImage image, byte minimum)`: Remove blue values below the threshold.
- `public static void RemoveChannel(RgbaImage image, int channel, byte minimum)`: Zero the specified channel wherever it is strictly below the threshold.
- `public static void RemoveGreenChannel(RgbaImage image, byte minimum)`: Remove green values below the threshold.
- `public static void RemoveRedChannel(RgbaImage image, byte minimum)`: Remove red values below the threshold.
- `public static void SelectiveColorConvert(RgbaImage image, Rgb reference, Rgb replacement, float fraction)`: Move colours near the reference towards the replacement by the specified fraction, preserving alpha.
- `public static void SelectiveDesaturate(RgbaImage image, Rgb reference, float amount)`: Reduce chroma near the reference in LCh.
- `public static void SelectiveGreyscale(RgbaImage image, Rgb reference)`: Make pixels at least 30 Lab units from the reference opaque greyscale, retaining the result in place.
- `public static void SelectiveHueRotate(RgbaImage image, Rgb reference, float degrees)`: Rotate the hue of nearby colours in degrees using the unscaled sRGB input.
- `public static void SelectiveLighten(RgbaImage image, Rgb reference, float amount)`: Lighten colours near the reference in LCh.
- `public static void SelectiveSaturate(RgbaImage image, Rgb reference, float amount)`: Increase chroma near the reference in LCh.
- `public static void SwapChannels(RgbaImage image, int first, int second)`: Exchange two RGB channels.

## ColourSpaces

```csharp
public static class ColourSpaces
```

In-place colour adjustments on sRGB pixels. Alpha is preserved.

- `public static void DarkenHsl(RgbaImage image, float amount)`: Darken in HSL by a relative amount.
- `public static void DarkenHsluv(RgbaImage image, float amount)`: Darken in HSLUV by a relative amount.
- `public static void DarkenHsv(RgbaImage image, float amount)`: Darken in HSV by a relative amount.
- `public static void DarkenLch(RgbaImage image, float amount)`: Darken in LCH by a relative amount.
- `public static void DesaturateHsl(RgbaImage image, float amount)`: Desaturate in HSL by a relative amount.
- `public static void DesaturateHsluv(RgbaImage image, float amount)`: Desaturate in HSLUV by a relative amount.
- `public static void DesaturateHsv(RgbaImage image, float amount)`: Desaturate in HSV by a relative amount.
- `public static void DesaturateLch(RgbaImage image, float amount)`: Desaturate in LCH by a relative amount.
- `public static void GammaCorrection(RgbaImage image, float red, float green, float blue)`: Apply independent gamma exponents to the red, green and blue channels.
- `public static void Hsl(RgbaImage image, string mode, float amount)`: Adjust HSL using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void Hsluv(RgbaImage image, string mode, float amount)`: Adjust HSLUV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void Hsv(RgbaImage image, string mode, float amount)`: Adjust HSV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void HueRotateHsl(RgbaImage image, float turns)`: Rotate the hue in HSL by a fraction of a turn.
- `public static void HueRotateHsluv(RgbaImage image, float turns)`: Rotate the hue in HSLUV by a fraction of a turn.
- `public static void HueRotateHsv(RgbaImage image, float turns)`: Rotate the hue in HSV by a fraction of a turn.
- `public static void HueRotateLch(RgbaImage image, float turns)`: Rotate the hue in LCH by a fraction of a turn.
- `public static void Lch(RgbaImage image, string mode, float amount)`: Adjust LCH using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void LightenHsl(RgbaImage image, float amount)`: Lighten in HSL by a relative amount.
- `public static void LightenHsluv(RgbaImage image, float amount)`: Lighten in HSLUV by a relative amount.
- `public static void LightenHsv(RgbaImage image, float amount)`: Lighten in HSV by a relative amount.
- `public static void LightenLch(RgbaImage image, float amount)`: Lighten in LCH by a relative amount.
- `public static void MixWithColour(RgbaImage image, Rgb colour, float opacity)`: Blend a solid sRGB colour into the image at the given opacity.
- `public static void SaturateHsl(RgbaImage image, float amount)`: Saturate in HSL by a relative amount.
- `public static void SaturateHsluv(RgbaImage image, float amount)`: Saturate in HSLUV by a relative amount.
- `public static void SaturateHsv(RgbaImage image, float amount)`: Saturate in HSV by a relative amount.
- `public static void SaturateLch(RgbaImage image, float amount)`: Saturate in LCH by a relative amount.

## Convolution

```csharp
public static class Convolution
```

Neighbourhood filters on packed RGBA images.

- `public static void BoxBlur(RgbaImage image)`: Apply the 3 by 3 box blur, including its border and alpha behaviour.
- `public static void Detect135DegLines(RgbaImage image)`: Detect lines at 135 degrees.
- `public static void Detect45DegLines(RgbaImage image)`: Detect lines at 45 degrees.
- `public static void DetectHorizontalLines(RgbaImage image)`: Detect horizontal lines.
- `public static void DetectVerticalLines(RgbaImage image)`: Detect vertical lines.
- `public static void EdgeDetection(RgbaImage image)`: Detect edges using all eight neighbours.
- `public static void EdgeOne(RgbaImage image)`: Apply the fractional edge detector.
- `public static void Emboss(RgbaImage image)`: Apply diagonal embossing.
- `public static void GaussianBlur(RgbaImage image, int radius)`: Blur RGB with three separable box passes, preserving alpha and limiting the radius to the image.
- `public static void Identity(RgbaImage image)`: Keep interior pixels, applying the usual convolution border rules.
- `public static void Laplace(RgbaImage image)`: Apply the four-neighbour Laplacian.
- `public static void NoiseReduction(RgbaImage image)`: Apply the asymmetric noise reduction kernel.
- `public static void PrewittHorizontal(RgbaImage image)`: Apply the horizontal Prewitt kernel.
- `public static void Sharpen(RgbaImage image)`: Sharpen the image.
- `public static void SobelGlobal(RgbaImage image)`: Combine the two clipped Sobel results by magnitude, including alpha.
- `public static void SobelHorizontal(RgbaImage image)`: Detect horizontal edges with Sobel.
- `public static void SobelVertical(RgbaImage image)`: Detect vertical edges with Sobel.

## CurvePoint

```csharp
public struct CurvePoint : IEquatable<CurvePoint>
```

One input and output pair on an eight-bit tone curve.

- `public CurvePoint(byte Input, byte Output)`: One input and output pair on an eight-bit tone curve.
- `public byte Input { get; init; }`
- `public byte Output { get; init; }`

## Effects

```csharp
public static class Effects
```

Pixel effects. All operations except SolarizeRetImg modify the input image.

- `public static void AdjustBrightness(RgbaImage image, short brightness)`: Adjust RGB brightness except on the final pixel. Only the low byte of the magnitude is used.
- `public static void AdjustContrast(RgbaImage image, float contrast)`: Apply contrast in the range −255 to 255 and make all pixels opaque.
- `public static void ColorHorizontalStrips(RgbaImage image, byte count, Rgb color)`: Separate horizontal image strips with opaque coloured bands.
- `public static void ColorVerticalStrips(RgbaImage image, byte count, Rgb color)`: Separate vertical image strips with opaque coloured bands.
- `public static void Colorize(RgbaImage image)`: Emphasize green near cyan and make all pixels opaque.
- `public static void DecBrightness(RgbaImage image, byte brightness)`: Decrease RGB brightness with saturation except on the final pixel.
- `public static void Dither(RgbaImage image, int depth)`: Diffuse RGB quantization errors with the one-to-eight-bit depth and edge rules.
- `public static void Duotone(RgbaImage image, Rgb first, Rgb second)`: Map integer luma onto the 256-step RGB gradient while preserving alpha.
- `public static void FrostedGlass(RgbaImage image)`: Displace RGBA pixels using the fixed two-octave Perlin noise with seed 101.
- `public static void Halftone(RgbaImage image)`: Apply the original halftone threshold to the top-left pixel of each eligible two-by-two block.
- `public static void HorizontalStrips(RgbaImage image, byte count)`: Separate horizontal image strips with white bands.
- `public static void IncBrightness(RgbaImage image, byte brightness)`: Increase RGB brightness with saturation except on the final pixel.
- `public static void MultipleOffsets(RgbaImage image, int offset, int first, int second)`: Shift two channels in opposite horizontal directions using the in-place traversal.
- `public static void Normalize(RgbaImage image)`: Stretch RGB ranges using the blue-channel condition for green. Constant channels retain their values.
- `public static void Offset(RgbaImage image, int channel, int offset)`: Copy one diagonally offset RGB channel and make affected pixels opaque. Leave the ten-pixel trailing borders alone.
- `public static void OffsetBlue(RgbaImage image, int offset)`: Offset the blue channel diagonally.
- `public static void OffsetGreen(RgbaImage image, int offset)`: Offset the green channel diagonally.
- `public static void OffsetRed(RgbaImage image, int offset)`: Offset the red channel diagonally.
- `public static void Oil(RgbaImage image, int radius, double intensity)`: Average the most frequent local intensity. The lowest intensity wins ties. A positive radius and at least two rows and columns are required.
- `public static void Pixelize(RgbaImage image, int pixelSize)`: Fill each block with its top-left RGBA pixel. Sizes below two leave the input unchanged.
- `public static void Primary(RgbaImage image)`: Apply the first-pixel primary colour rule, retaining alpha and the last pixel.
- `public static void Solarize(RgbaImage image)`: Replace red values below 200 with their difference from 200.
- `public static RgbaImage SolarizeRetImg(RgbaImage image)`: Return an independent solarized image, leaving the input unchanged.
- `public static void Tint(RgbaImage image, uint red, uint green, uint blue)`: Add independent unsigned channel offsets and make all pixels opaque.
- `public static void VerticalStrips(RgbaImage image, byte count)`: Separate vertical image strips with white bands.

## Filters

```csharp
public static class Filters
```

In-place filter presets, including the case-sensitive filter name dispatcher.

- `public static void Cali(RgbaImage image)`: Apply the warm Cali tint and contrast.
- `public static void Dramatic(RgbaImage image)`: Convert to high-contrast greyscale.
- `public static void DuotoneHorizon(RgbaImage image)`: Apply the Horizon duotone gradient.
- `public static void DuotoneLilac(RgbaImage image)`: Apply the Lilac duotone gradient.
- `public static void DuotoneOchre(RgbaImage image)`: Apply the Ochre duotone gradient.
- `public static void DuotoneTint(RgbaImage image, Rgb color)`: Map luma from the supplied tint towards dark violet.
- `public static void DuotoneViolette(RgbaImage image)`: Apply the Violette duotone gradient.
- `public static void Filter(RgbaImage image, string name)`: Apply a preset by its original lowercase name. Unrecognized names use mauve.
- `public static void Firenze(RgbaImage image)`: Apply the Firenze mix, brightness and contrast in that order.
- `public static void Golden(RgbaImage image)`: Mix in golden orange and increase contrast.
- `public static void Lix(RgbaImage image)`: Invert red and green.
- `public static void Lofi(RgbaImage image)`: Increase contrast and HSL saturation.
- `public static void MonochromeTint(RgbaImage image, Rgb color)`: Mix a tint into greyscale and increase contrast.
- `public static void Neue(RgbaImage image)`: Invert blue values below 255.
- `public static void Obsidian(RgbaImage image)`: Convert to greyscale and raise contrast by 25.
- `public static void PastelPink(RgbaImage image)`: Apply the pastel pink channel offsets and contrast.
- `public static void Ryo(RgbaImage image)`: Invert red and blue.

## IIccTransform16

```csharp
public interface IIccTransform16
```

A reusable colour conversion shared by optional RGBA16 codecs and colour engines.

- `ReadOnlySpan<byte> DestinationIcc { get; }`: ICC profile describing the converted samples.
- `void ApplyInPlace(Span<ushort> rgba)`: Convert straight RGBA16 samples in place, preserving alpha.
- `void ValidateSource(ImageMetadata metadata, byte colorPrimaries, byte transferCharacteristics)`: Reject incompatible source tags before processing. CICP value 2 means unspecified.

## IImageBrowser<TCanvas, TData>

```csharp
public interface IImageBrowser<TCanvas, TData> : IImageCanvas<TCanvas>
```

Canvas and DOM bindings. TData identifies a browser ImageData object.

- `void AppendParagraph(string text)`: Append a paragraph to the document body.
- `byte[] CopyPixels(TData data)`: Copy ImageData into a new RGBA byte array.
- `void CopyPixels(TData data, Span<byte> destination)`: Copy all RGBA bytes into an existing image. The destination is borrowed only for this call.
- `TData CreateImageData(ReadOnlySpan<byte> pixels, int width, int height)`: Copy a borrowed view synchronously into a new ImageData. Hosts can avoid a temporary array.
- `TData CreateImageData(ReadOnlySpan<byte> pixels, int width, int height, TData released)`: Create an independent snapshot. The caller gives up the previous output and all its views. Hosts may transfer that storage exclusively to the new output or allocate fresh storage.
- `TData CreateImageData(byte[] pixels, int width, int height)`: Create an independent ImageData object from RGBA pixels.
- `int Height(TData data)`: Get the backing height of an ImageData object.
- `TData Read(TCanvas canvas)`: Read the full canvas backing store.
- `int Width(TData data)`: Get the backing width of an ImageData object.

## IImageCanvas<TCanvas>

```csharp
public interface IImageCanvas<TCanvas>
```

Browser operations supplied by the host. TCanvas can be a canvas or a handle to one.

- `TCanvas Create(int width, int height)`: Create an empty canvas with the specified backing dimensions.
- `TCanvas CreateCrop(TCanvas source, int pixelWidth, int pixelHeight, double left, double top, double width, double height)`: Create a cropped canvas. Browser hosts can combine allocation and drawing in a single call.
- `void DrawImage(TCanvas target, TCanvas source, double left, double top, double width, double height)`: Draw a source rectangle at the target origin, at its original size, using Canvas 2D drawImage.
- `void PutImageData(TCanvas target, RgbaImage image)`: Write RGBA pixels at the target origin using Canvas 2D putImageData.

## ImageBase64

```csharp
public static class ImageBase64
```

Decode standard Base64 bytes and images.

- `public static RgbaImage Base64ToImage(ReadOnlySpan<byte> base64, Func<byte[], RgbaImage> decoder = null)`: Decode a Base64 image from UTF-8 bytes. A custom decoder can supply additional formats.
- `public static RgbaImage Base64ToImage(string base64, Func<byte[], RgbaImage> decoder = null)`: Decode an encoded image. A custom decoder can supply additional formats.
- `public static byte[] Base64ToVec(ReadOnlySpan<byte> base64)`: Decode standard Base64 directly from UTF-8 bytes with optional trailing padding.
- `public static byte[] Base64ToVec(string base64)`: Decode standard Base64 with optional trailing padding, without a data URL prefix.

## ImageBrowser<TCanvas, TData>

```csharp
public sealed class ImageBrowser<TCanvas, TData>
```

Browser helpers with host-owned Canvas and ImageData lifetimes.

- `public ImageBrowser(IImageBrowser<TCanvas, TData> host)`: Browser helpers with host-owned Canvas and ImageData lifetimes.
- `public TData GetImageData(TCanvas canvas)`: Read the entire canvas as ImageData.
- `public RgbaImage LoadImageData(TData data, RgbaImage destination = null)`: Read ImageData, overwriting the optional destination when its dimensions match. The source remains independent.
- `public RgbaImage OpenImage(TCanvas canvas)`: Read the entire canvas as an independently owned image.
- `public void PutImageData(TCanvas canvas, RgbaImage image)`: Write an image into a canvas of matching dimensions at the origin.
- `public void Run()`: Append the original Rust module’s startup message to the document.
- `public TData ToImageData(RgbaImage image)`: Copy the image into a browser ImageData object.
- `public TData ToImageData(RgbaImage image, TData released)`: Copy the image into an independent snapshot, relinquishing one unused output from this host. The released output and its pixel views must no longer be used. Other snapshots stay valid.
- `public byte[] ToRawPixels(TData data)`: Copy the RGBA bytes of an ImageData object.

## ImageDecodeLimits

```csharp
public sealed class ImageDecodeLimits
```

Bounds checked before allocating decoded frames or retaining metadata.

- `public ImageDecodeLimits()`
- `public int MaxFrames { get; init; }`: Maximum number of frames, including a still image.
- `public int MaxInputBytes { get; init; }`: Maximum encoded file size in bytes.
- `public int MaxMetadataBytes { get; init; }`: Maximum combined EXIF, XMP and decompressed ICC bytes.
- `public int MaxPixels { get; init; }`: Maximum number of full-size RGBA pixels across all frames.

## ImageDocument

```csharp
public sealed class ImageDocument
```

A still image, multipage TIFF or animation with full-canvas frames and optional embedded metadata.

- `public ImageDocument(ImageFrame[] frames, int playCount = 1, ImageMetadata metadata = null)`: Build a document from equally sized frames, retaining the supplied images.
- `public ImageDocument(RgbaImage image, ImageMetadata metadata = null)`: Wrap a still image without copying its pixels.
- `public int FrameCount { get; }`: Number of frames in playback order or pages in directory order.
- `public int Height { get; }`: Canvas height in pixels.
- `public ImageMetadata Metadata { get; }`: Embedded metadata retained independently of the input buffer.
- `public int PlayCount { get; }`: Number of plays. Zero means infinite playback.
- `public int Width { get; }`: Canvas width in pixels.
- `public ImageFrame this[int] { get; }`: Frame at the specified zero-based position.
- `public ImageDocument AutoOrient()`: Apply all eight EXIF orientations to the pixels and reset the EXIF orientation to 1. Returns this instance if already upright.
- `public static ImageFileFormat DetectFormat(ReadOnlySpan<byte> data)`: Detect an encoded image from its bytes. Targa without a signature requires an explicit format.
- `public byte[] Encode(ImageFileFormat format, int quality = 95, bool stripMetadata = false)`: Encode all frames. Set stripMetadata to discard embedded profiles and tags explicitly. JPEG ignores alpha.
- `public static ImageDocument Load(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null, ImageFileFormat? format = null)`: Read a complete encoded image without mutating its storage. No file system or Base64 conversion is required.
- `public ImageDocument Map(Func<RgbaImage, RgbaImage> transform)`: Apply a transformation to every frame, retaining delays, playback count and metadata.

## ImageFileFormat

```csharp
public enum ImageFileFormat
```

Image containers supported by ImageDocument.

- `Apng = 1`: Animated PNG.
- `Bmp = 5`: Windows bitmap.
- `Gif = 4`: GIF with indexed colours and binary transparency.
- `Jpeg = 2`: Sequential or progressive JPEG input and baseline JPEG output.
- `Png = 0`: Static PNG.
- `Ppm = 7`: Binary Netpbm portable pixmap.
- `Psd = 10`: Photoshop PSD composite image.
- `Qoi = 6`: Quite OK Image Format.
- `Tga = 8`: True-colour Targa.
- `Tiff = 9`: Classic TIFF with one or more equally sized pages.
- `WebP = 3`: Lossless WebP profile, including animated frames.

## ImageFrame

```csharp
public sealed class ImageFrame
```

One fully composited RGBA frame. Delay is a fraction of a second.

- `public ImageFrame(RgbaImage image, int numerator = 0, int denominator = 1000)`: Create a frame from an image without copying. The default time unit is milliseconds.
- `public int Denominator { get; }`: Denominator of the frame delay in seconds.
- `public RgbaImage Image { get; }`: Independent full-canvas pixels when decoded.
- `public int Numerator { get; }`: Numerator of the frame delay in seconds.

## ImageMetadata

```csharp
public sealed class ImageMetadata
```

Opaque EXIF (TIFF payload), XMP packet and ICC profile. Reading metadata does not change pixel colours.

- `public ImageMetadata(ReadOnlySpan<byte> exif = null, ReadOnlySpan<byte> xmp = null, ReadOnlySpan<byte> icc = null)`: Copy optional EXIF, XMP and ICC data without container-specific prefixes.
- `public string Artist { get; }`: EXIF artist or photographer, if present.
- `public string CameraMake { get; }`: EXIF camera manufacturer, if present.
- `public string CameraModel { get; }`: EXIF camera model, if present.
- `public string Copyright { get; }`: EXIF copyright text, if present.
- `public string DateTimeOriginal { get; }`: Original capture time as stored in EXIF, without assuming a time zone.
- `public ReadOnlySpan<byte> Exif { get; }`: Raw TIFF bytes, without the JPEG EXIF prefix.
- `public ReadOnlySpan<byte> Icc { get; }`: Uncompressed ICC profile bytes.
- `public bool IsEmpty { get; }`: True when there are no embedded packets.
- `public string LensModel { get; }`: EXIF lens model, if present.
- `public int Orientation { get; }`: IFD0 orientation, or 1 for an absent or malformed orientation tag.
- `public ReadOnlySpan<byte> Xmp { get; }`: Raw XMP packet.

## Monochrome

```csharp
public static class Monochrome
```

In-place tint, grayscale and threshold operations.

- `public static void Apply(RgbaImage image, uint red, uint green, uint blue)`: Add per-channel offsets to the integer RGB mean.
- `public static void BGrayscale(RgbaImage image)`: Use blue as opaque grayscale.
- `public static void DecomposeMax(RgbaImage image)`: Use the lightest channel.
- `public static void DecomposeMin(RgbaImage image)`: Use the darkest channel.
- `public static void Desaturate(RgbaImage image)`: Average the lightest and darkest channels.
- `public static void GGrayscale(RgbaImage image)`: Use green as opaque grayscale.
- `public static void Grayscale(RgbaImage image)`: Replace RGB with the channel mean.
- `public static void GrayscaleHumanCorrected(RgbaImage image)`: Replace RGB with perceptually weighted luma.
- `public static void GrayscaleShades(RgbaImage image, byte numShades)`: Use the half-step shade offset and set alpha to 255.
- `public static void RGrayscale(RgbaImage image)`: Use red as opaque grayscale.
- `public static void Sepia(RgbaImage image)`: Tint red and green, retaining the original blue and alpha channels.
- `public static void SingleChannelGrayscale(RgbaImage image, int channel)`: Use channel 0 through 3 (RGBA) as opaque grayscale.
- `public static void Threshold(RgbaImage image, uint threshold)`: Map weighted intensities at or above the threshold to white and the rest to black.

## Multiple

```csharp
public static class Multiple
```

Image composition and gradients using Photon 0.3.3 and Palette 0.6.1 semantics.

- `public static void ApplyGradient(RgbaImage image)`: Blend a horizontal gradient into the image in overlay mode.
- `public static void Blend(RgbaImage image, RgbaImage second, string mode)`: Blend the upper-left region of a second image into the first using the specified blend mode name.
- `public static RgbaImage CreateGradient(int width, int height)`: Create an opaque horizontal red-blue-green gradient interpolated in linear RGB.
- `public static void Watermark(RgbaImage image, RgbaImage watermark, long x, long y)`: Composite a watermark at a signed offset, clipping it to the destination.

## Noise

```csharp
public static class Noise
```

Random effects with an optional reproducible source of uniform samples in [0, 1).

- `public static void AddNoiseRand(RgbaImage image, Func<double> sample = null)`: Add a random offset from 0 to 149 to all four channels of each pixel.
- `public static void PinkNoise(RgbaImage image, Func<double> sample = null)`: Apply independent random RGB multipliers and set alpha to 255.

## PhotoChannel

```csharp
public enum PhotoChannel
```

Colour components affected by a levels or curves adjustment.

- `Blue = 3`: Blue only.
- `Green = 2`: Green only.
- `Red = 1`: Red only.
- `Rgb = 0`: Apply the same mapping to each colour component.

## PhotoHistogram

```csharp
public sealed class PhotoHistogram
```

Snapshot of four 256-bin distributions. Each included pixel contributes one count per distribution.

- `public ReadOnlySpan<int> Blue { get; }`: Blue channel counts.
- `public ReadOnlySpan<int> Green { get; }`: Green channel counts.
- `public ReadOnlySpan<int> Luma { get; }`: Rounded Rec. 709 luma counts on encoded RGB values.
- `public ReadOnlySpan<int> Red { get; }`: Red channel counts.

## Photography

```csharp
public static class Photography
```

Photographic adjustments for straight-alpha sRGB images. Adjustments modify RGB in place and preserve alpha.

- `public static void Curves(RgbaImage image, ReadOnlySpan<CurvePoint> points, PhotoChannel channel = 0)`: Apply a smooth shape-preserving curve through two or more points with strictly increasing inputs. End values extend to 0 and 255.
- `public static void Exposure(RgbaImage image, double stops)`: Adjust linear-light exposure in stops, from -16 to +16. One stop doubles the light.
- `public static PhotoHistogram Histogram(RgbaImage image, bool includeTransparent = false)`: Count RGB and luma values without changing the image. Fully transparent pixels are excluded by default.
- `public static void Levels(RgbaImage image, byte black, byte white, double gamma = 1, byte outputBlack = 0, byte outputWhite = 255, PhotoChannel channel = 0)`: Clip and rescale input levels, apply inverse gamma, then map to the output range. Gamma above one brightens midtones.
- `public static void Temperature(RgbaImage image, double amount)`: Relative temperature from -100 (cool) to +100 (warm). Red and blue move by opposite stops around neutral green.
- `public static void WhiteBalance(RgbaImage image, Rgb? neutral = null)`: Neutralise a sampled colour or use an alpha-weighted gray-world estimate. Automatic mode leaves images with a missing channel unchanged.

## Rgb

```csharp
public struct Rgb : IEquatable<Rgb>
```

An eight-bit sRGB colour without alpha.

- `public Rgb(byte Red, byte Green, byte Blue)`: An eight-bit sRGB colour without alpha.
- `public byte Blue { get; init; }`
- `public byte Green { get; init; }`
- `public byte Red { get; init; }`

## Rgba

```csharp
public struct Rgba : IEquatable<Rgba>
```

An eight-bit colour with straight alpha.

- `public Rgba(byte Red, byte Green, byte Blue, byte Alpha)`: An eight-bit colour with straight alpha.
- `public byte Alpha { get; init; }`
- `public byte Blue { get; init; }`
- `public byte Green { get; init; }`
- `public byte Red { get; init; }`

## Rgba64

```csharp
public struct Rgba64 : IEquatable<Rgba64>
```

Straight RGBA colour with four full-range unsigned 16-bit components.

- `public Rgba64(ushort Red, ushort Green, ushort Blue, ushort Alpha = 65535)`: Straight RGBA colour with four full-range unsigned 16-bit components.
- `public ushort Alpha { get; init; }`
- `public ushort Blue { get; init; }`
- `public ushort Green { get; init; }`
- `public ushort Red { get; init; }`
- `public static Rgba64 FromRgba(Rgba c)`: Expand the full 8-bit interval, including both endpoints.
- `public Rgba ToRgba()`: Round to the nearest 8-bit samples.

## RgbaImage

```csharp
public sealed class RgbaImage
```

A tightly packed, row-major RGBA8 image with its own mutable pixel storage.

- `public RgbaImage(ReadOnlySpan<byte> pixels, int width, int height)`: Construct an image by copying exactly four bytes per pixel.
- `public int Height { get; }`: Height in pixels.
- `public ReadOnlySpan<byte> Pixels { get; }`: A read-only view over the image's current pixel buffer.
- `public int Width { get; }`: Width in pixels.
- `public byte[] GetBytes()`: Encode the current RGBA pixels as a lossless PNG.
- `public byte[] GetBytesJpeg(int quality)`: Encode RGB as baseline JPEG, ignoring alpha and clamping quality to 1 through 100.
- `public byte[] GetBytesWebP()`: Encode RGBA as lossless WebP (VP8L).
- `public static RgbaImage TakeOwnership(byte[] pixels, int width, int height)`: Adopt an exclusively owned RGBA array without copying. The caller must relinquish all access.

## SamplingFilter

```csharp
public enum SamplingFilter
```

Sampling kernels exposed by Photon 0.3.3, with the original numeric identifiers.

- `CatmullRom = 3`: Catmull–Rom cubic spline with radius two.
- `Gaussian = 4`: Gaussian with standard deviation 0.5 and radius three.
- `Lanczos3 = 5`: Windowed sinc with radius three.
- `Nearest = 1`: Nearest source pixel.
- `Triangle = 2`: Linear interpolation with radius one.

## Text

```csharp
public static class Text
```

Single-line white text using the embedded Roboto Regular.

- `public static void DrawText(RgbaImage image, string text, int x, int y, float fontSize)`: Draw antialiased glyphs at a signed offset, clipping them to the image.
- `public static void DrawTextWithBorder(RgbaImage image, string text, int x, int y, float fontSize)`: Draw a four-pixel black dilation and the original's displaced white text.

## Transform

```csharp
public static class Transform
```

Image transformations. Only the two flips modify the source.

- `public static RgbaImage AutoCrop(RgbaImage image, Rgba? background = null, byte tolerance = 0, byte alphaThreshold = 0, int padding = 0)`: Copy the bounds of content, trimming transparent margins and a matching RGBA background. Omit the background to infer it from four matching corners. Uniform images retain their dimensions.
- `public static RgbaImage Compress(RgbaImage image, int quality)`: Return the opaque pixels of a JPEG round trip at the given quality, clamped to 1 through 100.
- `public static RgbaImage Crop(RgbaImage image, int x1, int y1, int x2, int y2)`: Copy a rectangle with exclusive right and bottom coordinates.
- `public static TCanvas CropImageBrowser<TCanvas>(IImageCanvas<TCanvas> host, TCanvas source, double width, double height, double left, double top)`: Crop a canvas with fractional source coordinates, truncating only the backing dimensions.
- `public static void FlipH(RgbaImage image)`: Mirror the image horizontally in place.
- `public static void FlipV(RgbaImage image)`: Mirror the image vertically in place.
- `public static RgbaImage PaddingBottom(RgbaImage image, int padding, Rgba color)`: Pad the bottom side.
- `public static RgbaImage PaddingLeft(RgbaImage image, int padding, Rgba color)`: Pad the left side.
- `public static RgbaImage PaddingRight(RgbaImage image, int padding, Rgba color)`: Pad the right side.
- `public static RgbaImage PaddingTop(RgbaImage image, int padding, Rgba color)`: Pad the top side.
- `public static RgbaImage PaddingUniform(RgbaImage image, int padding, Rgba color)`: Pad all four sides with a solid colour.
- `public static RgbaImage QuantizeForGif(RgbaImage image, byte alphaThreshold = 128)`: Return a GIF-ready copy using at most 256 colours. Alpha below the threshold becomes transparent, all other pixels become opaque.
- `public static RgbaImage Resample(RgbaImage image, int width, int height)`: Sample at the top-left of each destination cell using integer ratios.
- `public static RgbaImage Resize(RgbaImage image, int width, int height, SamplingFilter filter)`: Resize packed RGBA8 pixels with the selected sampling kernel and return an independent image.
- `public static TCanvas ResizeImageBrowser<TCanvas>(IImageCanvas<TCanvas> host, RgbaImage image, int width, int height, SamplingFilter filter)`: Resize into a square canvas of side width, including Photon 0.3.3's clipping or transparent rows.
- `public static RgbaImage ResizeNearest(RgbaImage image, int width, int height)`: Resize an image using the nearest-neighbour sampling mode.
- `public static RgbaImage Rotate(RgbaImage image, float angle)`: Rotate clockwise in degrees using the quarter turns and three shear passes.
- `public static RgbaImage SeamCarve(RgbaImage image, int width, int height)`: Shrink by removing low-energy seams, first columns and then rows. Larger targets retain the source size.
- `public static RgbaImage ShearX(RgbaImage image, float shear)`: Shear horizontally with the fractional pixel carry.
- `public static RgbaImage ShearY(RgbaImage image, float shear)`: Shear vertically with the fractional pixel carry.
