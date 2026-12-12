# Dnet.Photon

Assembly `Dnet.Photon`. [Index](../README.md)

## Channels

```csharp
public static class Channels
```

In-place RGB channel operations on a Photon image. Selective hue, shade and greyscale operations make affected pixels opaque.

- `public static void AlterBlueChannel(PhotonImage image, short amount)`: Adjust the blue channel.
- `public static void AlterChannel(PhotonImage image, int channel, short amount)`: Add a signed amount to the specified RGB channel and saturate the result.
- `public static void AlterChannels(PhotonImage image, short red, short green, short blue)`: Adjust each RGB channel by its own signed amount.
- `public static void AlterGreenChannel(PhotonImage image, short amount)`: Adjust the green channel.
- `public static void AlterRedChannel(PhotonImage image, short amount)`: Adjust the red channel.
- `public static void AlterTwoChannels(PhotonImage image, int first, short firstAmount, int second, short secondAmount)`: Adjust two channels. Both amounts apply to the original pixel.
- `public static void Invert(PhotonImage image)`: Invert each RGB component.
- `public static void RemoveBlueChannel(PhotonImage image, byte minimum)`: Remove blue values below the threshold.
- `public static void RemoveChannel(PhotonImage image, int channel, byte minimum)`: Zero the specified channel wherever it is strictly below the threshold.
- `public static void RemoveGreenChannel(PhotonImage image, byte minimum)`: Remove green values below the threshold.
- `public static void RemoveRedChannel(PhotonImage image, byte minimum)`: Remove red values below the threshold.
- `public static void SelectiveColorConvert(PhotonImage image, Rgb reference, Rgb replacement, float fraction)`: Move colours near the reference towards the replacement by the specified fraction, preserving alpha.
- `public static void SelectiveDesaturate(PhotonImage image, Rgb reference, float amount)`: Reduce chroma near the reference in LCh.
- `public static void SelectiveGreyscale(PhotonImage image, Rgb reference)`: Make pixels at least 30 Lab units from the reference opaque greyscale, retaining the result in place.
- `public static void SelectiveHueRotate(PhotonImage image, Rgb reference, float degrees)`: Rotate the hue of nearby colours in degrees using Photon's unscaled sRGB input.
- `public static void SelectiveLighten(PhotonImage image, Rgb reference, float amount)`: Lighten colours near the reference in LCh.
- `public static void SelectiveSaturate(PhotonImage image, Rgb reference, float amount)`: Increase chroma near the reference in LCh.
- `public static void SwapChannels(PhotonImage image, int first, int second)`: Exchange two RGB channels.

## ColourSpaces

```csharp
public static class ColourSpaces
```

In-place colour adjustments on sRGB pixels. Alpha is preserved.

- `public static void DarkenHsl(PhotonImage image, float amount)`: Darken in HSL by a relative amount.
- `public static void DarkenHsluv(PhotonImage image, float amount)`: Darken in HSLUV by a relative amount.
- `public static void DarkenHsv(PhotonImage image, float amount)`: Darken in HSV by a relative amount.
- `public static void DarkenLch(PhotonImage image, float amount)`: Darken in LCH by a relative amount.
- `public static void DesaturateHsl(PhotonImage image, float amount)`: Desaturate in HSL by a relative amount.
- `public static void DesaturateHsluv(PhotonImage image, float amount)`: Desaturate in HSLUV by a relative amount.
- `public static void DesaturateHsv(PhotonImage image, float amount)`: Desaturate in HSV by a relative amount.
- `public static void DesaturateLch(PhotonImage image, float amount)`: Desaturate in LCH by a relative amount.
- `public static void GammaCorrection(PhotonImage image, float red, float green, float blue)`: Apply independent gamma exponents to the red, green and blue channels.
- `public static void Hsl(PhotonImage image, string mode, float amount)`: Adjust HSL using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void Hsluv(PhotonImage image, string mode, float amount)`: Adjust HSLUV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void Hsv(PhotonImage image, string mode, float amount)`: Adjust HSV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void HueRotateHsl(PhotonImage image, float turns)`: Rotate the hue in HSL by a fraction of a turn.
- `public static void HueRotateHsluv(PhotonImage image, float turns)`: Rotate the hue in HSLUV by a fraction of a turn.
- `public static void HueRotateHsv(PhotonImage image, float turns)`: Rotate the hue in HSV by a fraction of a turn.
- `public static void HueRotateLch(PhotonImage image, float turns)`: Rotate the hue in LCH by a fraction of a turn.
- `public static void Lch(PhotonImage image, string mode, float amount)`: Adjust LCH using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public static void LightenHsl(PhotonImage image, float amount)`: Lighten in HSL by a relative amount.
- `public static void LightenHsluv(PhotonImage image, float amount)`: Lighten in HSLUV by a relative amount.
- `public static void LightenHsv(PhotonImage image, float amount)`: Lighten in HSV by a relative amount.
- `public static void LightenLch(PhotonImage image, float amount)`: Lighten in LCH by a relative amount.
- `public static void MixWithColour(PhotonImage image, Rgb colour, float opacity)`: Blend a solid sRGB colour into the image at the given opacity.
- `public static void SaturateHsl(PhotonImage image, float amount)`: Saturate in HSL by a relative amount.
- `public static void SaturateHsluv(PhotonImage image, float amount)`: Saturate in HSLUV by a relative amount.
- `public static void SaturateHsv(PhotonImage image, float amount)`: Saturate in HSV by a relative amount.
- `public static void SaturateLch(PhotonImage image, float amount)`: Saturate in LCH by a relative amount.

## Convolution

```csharp
public static class Convolution
```

Neighbourhood filters on packed RGBA images.

- `public static void BoxBlur(PhotonImage image)`: Apply Photon's 3 by 3 box blur, including its border and alpha behaviour.
- `public static void Detect135DegLines(PhotonImage image)`: Detect lines at 135 degrees.
- `public static void Detect45DegLines(PhotonImage image)`: Detect lines at 45 degrees.
- `public static void DetectHorizontalLines(PhotonImage image)`: Detect horizontal lines.
- `public static void DetectVerticalLines(PhotonImage image)`: Detect vertical lines.
- `public static void EdgeDetection(PhotonImage image)`: Detect edges using all eight neighbours.
- `public static void EdgeOne(PhotonImage image)`: Apply Photon's fractional edge detector.
- `public static void Emboss(PhotonImage image)`: Apply diagonal embossing.
- `public static void GaussianBlur(PhotonImage image, int radius)`: Blur RGB with three separable box passes, preserving alpha and limiting the radius to the image.
- `public static void Identity(PhotonImage image)`: Keep interior pixels, applying the usual convolution border rules.
- `public static void Laplace(PhotonImage image)`: Apply the four-neighbour Laplacian.
- `public static void NoiseReduction(PhotonImage image)`: Apply Photon's asymmetric noise reduction kernel.
- `public static void PrewittHorizontal(PhotonImage image)`: Apply Photon's horizontal Prewitt kernel.
- `public static void Sharpen(PhotonImage image)`: Sharpen the image.
- `public static void SobelGlobal(PhotonImage image)`: Combine the two clipped Sobel results by magnitude, including alpha.
- `public static void SobelHorizontal(PhotonImage image)`: Detect horizontal edges with Sobel.
- `public static void SobelVertical(PhotonImage image)`: Detect vertical edges with Sobel.

## Effects

```csharp
public static class Effects
```

Photon's pixel effects. All operations except SolarizeRetImg modify the input image.

- `public static void AdjustBrightness(PhotonImage image, short brightness)`: Adjust RGB brightness except on the final pixel. Photon uses the low byte of the magnitude.
- `public static void AdjustContrast(PhotonImage image, float contrast)`: Apply contrast in the range −255 to 255 and make all pixels opaque.
- `public static void ColorHorizontalStrips(PhotonImage image, byte count, Rgb color)`: Separate horizontal image strips with opaque coloured bands.
- `public static void ColorVerticalStrips(PhotonImage image, byte count, Rgb color)`: Separate vertical image strips with opaque coloured bands.
- `public static void Colorize(PhotonImage image)`: Emphasize green near cyan and make all pixels opaque.
- `public static void DecBrightness(PhotonImage image, byte brightness)`: Decrease RGB brightness with saturation except on the final pixel.
- `public static void Dither(PhotonImage image, int depth)`: Diffuse RGB quantization errors with Photon's one-to-eight-bit depth and edge rules.
- `public static void Duotone(PhotonImage image, Rgb first, Rgb second)`: Map integer luma onto Photon's 256-step RGB gradient while preserving alpha.
- `public static void FrostedGlass(PhotonImage image)`: Displace RGBA pixels using Photon's fixed two-octave Perlin noise with seed 101.
- `public static void Halftone(PhotonImage image)`: Apply the original halftone threshold to the top-left pixel of each eligible two-by-two block.
- `public static void HorizontalStrips(PhotonImage image, byte count)`: Separate horizontal image strips with white bands.
- `public static void IncBrightness(PhotonImage image, byte brightness)`: Increase RGB brightness with saturation except on the final pixel.
- `public static void MultipleOffsets(PhotonImage image, int offset, int first, int second)`: Shift two channels in opposite horizontal directions using Photon's in-place traversal.
- `public static void Normalize(PhotonImage image)`: Stretch RGB ranges using Photon's blue-channel condition for green. Constant channels retain their values.
- `public static void Offset(PhotonImage image, int channel, int offset)`: Copy one diagonally offset RGB channel and make affected pixels opaque. Leave the ten-pixel trailing borders alone.
- `public static void OffsetBlue(PhotonImage image, int offset)`: Offset the blue channel diagonally.
- `public static void OffsetGreen(PhotonImage image, int offset)`: Offset the green channel diagonally.
- `public static void OffsetRed(PhotonImage image, int offset)`: Offset the red channel diagonally.
- `public static void Oil(PhotonImage image, int radius, double intensity)`: Average the most frequent local intensity. The lowest intensity wins ties. A positive radius and at least two rows and columns are required.
- `public static void Pixelize(PhotonImage image, int pixelSize)`: Fill each block with its top-left RGBA pixel. Sizes below two leave the input unchanged.
- `public static void Primary(PhotonImage image)`: Apply Photon's first-pixel primary colour rule, retaining alpha and the last pixel.
- `public static void Solarize(PhotonImage image)`: Replace red values below 200 with their difference from 200.
- `public static PhotonImage SolarizeRetImg(PhotonImage image)`: Return an independent solarized image, leaving the input unchanged.
- `public static void Tint(PhotonImage image, uint red, uint green, uint blue)`: Add independent unsigned channel offsets and make all pixels opaque.
- `public static void VerticalStrips(PhotonImage image, byte count)`: Separate vertical image strips with white bands.

## Filters

```csharp
public static class Filters
```

In-place Photon presets, including the case-sensitive filter name dispatcher.

- `public static void Cali(PhotonImage image)`: Apply the warm Cali tint and contrast.
- `public static void Dramatic(PhotonImage image)`: Convert to high-contrast greyscale.
- `public static void DuotoneHorizon(PhotonImage image)`: Apply the Horizon duotone gradient.
- `public static void DuotoneLilac(PhotonImage image)`: Apply the Lilac duotone gradient.
- `public static void DuotoneOchre(PhotonImage image)`: Apply the Ochre duotone gradient.
- `public static void DuotoneTint(PhotonImage image, Rgb color)`: Map luma from the supplied tint towards dark violet.
- `public static void DuotoneViolette(PhotonImage image)`: Apply the Violette duotone gradient.
- `public static void Filter(PhotonImage image, string name)`: Apply a preset by its original lowercase name. Unrecognized names use mauve.
- `public static void Firenze(PhotonImage image)`: Apply the Firenze mix, brightness and contrast in that order.
- `public static void Golden(PhotonImage image)`: Mix in golden orange and increase contrast.
- `public static void Lix(PhotonImage image)`: Invert red and green.
- `public static void Lofi(PhotonImage image)`: Increase contrast and HSL saturation.
- `public static void MonochromeTint(PhotonImage image, Rgb color)`: Mix a tint into greyscale and increase contrast.
- `public static void Neue(PhotonImage image)`: Invert blue values below 255.
- `public static void Obsidian(PhotonImage image)`: Convert to greyscale and raise contrast by 25.
- `public static void PastelPink(PhotonImage image)`: Apply the pastel pink channel offsets and contrast.
- `public static void Ryo(PhotonImage image)`: Invert red and blue.

## IPhotonBrowser<TCanvas, TData>

```csharp
public interface IPhotonBrowser<TCanvas, TData> : IPhotonCanvas<TCanvas>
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

## IPhotonCanvas<TCanvas>

```csharp
public interface IPhotonCanvas<TCanvas>
```

Browser operations supplied by the host. TCanvas can be a canvas or a handle to one.

- `TCanvas Create(int width, int height)`: Create an empty canvas with the specified backing dimensions.
- `TCanvas CreateCrop(TCanvas source, int pixelWidth, int pixelHeight, double left, double top, double width, double height)`: Create a cropped canvas. Browser hosts can combine allocation and drawing in a single call.
- `void DrawImage(TCanvas target, TCanvas source, double left, double top, double width, double height)`: Draw a source rectangle at the target origin, at its original size, using Canvas 2D drawImage.
- `void PutImageData(TCanvas target, PhotonImage image)`: Write RGBA pixels at the target origin using Canvas 2D putImageData.

## Monochrome

```csharp
public static class Monochrome
```

Photon's in-place tint, grayscale and threshold operations.

- `public static void Apply(PhotonImage image, uint red, uint green, uint blue)`: Add per-channel offsets to the integer RGB mean.
- `public static void BGrayscale(PhotonImage image)`: Use blue as opaque grayscale.
- `public static void DecomposeMax(PhotonImage image)`: Use the lightest channel.
- `public static void DecomposeMin(PhotonImage image)`: Use the darkest channel.
- `public static void Desaturate(PhotonImage image)`: Average the lightest and darkest channels.
- `public static void GGrayscale(PhotonImage image)`: Use green as opaque grayscale.
- `public static void Grayscale(PhotonImage image)`: Replace RGB with the channel mean.
- `public static void GrayscaleHumanCorrected(PhotonImage image)`: Replace RGB with perceptually weighted luma.
- `public static void GrayscaleShades(PhotonImage image, byte numShades)`: Use Photon's half-step shade offset and set alpha to 255.
- `public static void RGrayscale(PhotonImage image)`: Use red as opaque grayscale.
- `public static void Sepia(PhotonImage image)`: Tint red and green, retaining the original blue and alpha channels.
- `public static void SingleChannelGrayscale(PhotonImage image, int channel)`: Use channel 0 through 3 (RGBA) as opaque grayscale.
- `public static void Threshold(PhotonImage image, uint threshold)`: Map weighted intensities at or above the threshold to white and the rest to black.

## Multiple

```csharp
public static class Multiple
```

Image composition and gradients using Photon 0.3.3 and Palette 0.6.1 semantics.

- `public static void ApplyGradient(PhotonImage image)`: Blend a horizontal gradient into the image in overlay mode.
- `public static void Blend(PhotonImage image, PhotonImage second, string mode)`: Blend the upper-left region of a second image into the first using a Photon mode name.
- `public static PhotonImage CreateGradient(int width, int height)`: Create an opaque horizontal red-blue-green gradient interpolated in linear RGB.
- `public static void Watermark(PhotonImage image, PhotonImage watermark, long x, long y)`: Composite a watermark at a signed offset, clipping it to the destination.

## Noise

```csharp
public static class Noise
```

Random effects with an optional reproducible source of uniform samples in [0, 1).

- `public static void AddNoiseRand(PhotonImage image, Func<double> sample = null)`: Add a random offset from 0 to 149 to all four channels of each pixel.
- `public static void PinkNoise(PhotonImage image, Func<double> sample = null)`: Apply independent random RGB multipliers and set alpha to 255.

## PhotonBase64

```csharp
public static class PhotonBase64
```

Decode standard Base64 bytes and images.

- `public static PhotonImage Base64ToImage(ReadOnlySpan<byte> base64, Func<byte[], PhotonImage> decoder = null)`: Decode a Base64 image from UTF-8 bytes. A custom decoder can supply additional formats.
- `public static PhotonImage Base64ToImage(string base64, Func<byte[], PhotonImage> decoder = null)`: Decode an encoded image. A custom decoder can supply additional formats.
- `public static byte[] Base64ToVec(ReadOnlySpan<byte> base64)`: Decode standard Base64 directly from UTF-8 bytes with optional trailing padding.
- `public static byte[] Base64ToVec(string base64)`: Decode standard Base64 with optional trailing padding, without a data URL prefix.

## PhotonBrowser<TCanvas, TData>

```csharp
public sealed class PhotonBrowser<TCanvas, TData>
```

Photon's browser helpers with host-owned Canvas and ImageData lifetimes.

- `public PhotonBrowser(IPhotonBrowser<TCanvas, TData> host)`: Photon's browser helpers with host-owned Canvas and ImageData lifetimes.
- `public TData GetImageData(TCanvas canvas)`: Read the entire canvas as ImageData.
- `public PhotonImage LoadImageData(TData data, PhotonImage destination = null)`: Read ImageData, overwriting the optional destination when its dimensions match. The source remains independent.
- `public PhotonImage OpenImage(TCanvas canvas)`: Read the entire canvas as an independently owned image.
- `public void PutImageData(TCanvas canvas, PhotonImage image)`: Write an image into a canvas of matching dimensions at the origin.
- `public void Run()`: Append the Photon WASM startup message to the document.
- `public TData ToImageData(PhotonImage image)`: Copy the image into a browser ImageData object.
- `public TData ToImageData(PhotonImage image, TData released)`: Copy the image into an independent snapshot, relinquishing one unused output from this host. The released output and its pixel views must no longer be used. Other snapshots stay valid.
- `public byte[] ToRawPixels(TData data)`: Copy the RGBA bytes of an ImageData object.

## PhotonImage

```csharp
public sealed class PhotonImage
```

A tightly packed, row-major RGBA8 image with its own mutable pixel storage.

- `public PhotonImage(ReadOnlySpan<byte> pixels, int width, int height)`: Construct an image by copying exactly four bytes per pixel.
- `public int Height { get; }`: Height in pixels.
- `public ReadOnlySpan<byte> Pixels { get; }`: A read-only view over the image's current pixel buffer.
- `public int Width { get; }`: Width in pixels.
- `public byte[] GetBytes()`: Encode the current RGBA pixels as a lossless PNG.
- `public byte[] GetBytesJpeg(int quality)`: Encode RGB as baseline JPEG, ignoring alpha and clamping quality to 1 through 100.
- `public byte[] GetBytesWebP()`: Encode RGBA as lossless WebP (VP8L).
- `public static PhotonImage TakeOwnership(byte[] pixels, int width, int height)`: Adopt an exclusively owned RGBA array without copying. The caller must relinquish all access.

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

Single-line white text using Photon's embedded Roboto Regular.

- `public static void DrawText(PhotonImage image, string text, int x, int y, float fontSize)`: Draw antialiased glyphs at a signed offset, clipping them to the image.
- `public static void DrawTextWithBorder(PhotonImage image, string text, int x, int y, float fontSize)`: Draw a four-pixel black dilation and the original's displaced white text.

## Transform

```csharp
public static class Transform
```

Image transformations. Only the two flips modify the source.

- `public static PhotonImage Compress(PhotonImage image, int quality)`: Return the opaque pixels of a JPEG round trip at the given quality, clamped to 1 through 100.
- `public static PhotonImage Crop(PhotonImage image, int x1, int y1, int x2, int y2)`: Copy a rectangle with exclusive right and bottom coordinates.
- `public static TCanvas CropImageBrowser<TCanvas>(IPhotonCanvas<TCanvas> host, TCanvas source, double width, double height, double left, double top)`: Crop a canvas with fractional source coordinates, truncating only the backing dimensions.
- `public static void FlipH(PhotonImage image)`: Mirror the image horizontally in place.
- `public static void FlipV(PhotonImage image)`: Mirror the image vertically in place.
- `public static PhotonImage PaddingBottom(PhotonImage image, int padding, Rgba color)`: Pad the bottom side.
- `public static PhotonImage PaddingLeft(PhotonImage image, int padding, Rgba color)`: Pad the left side.
- `public static PhotonImage PaddingRight(PhotonImage image, int padding, Rgba color)`: Pad the right side.
- `public static PhotonImage PaddingTop(PhotonImage image, int padding, Rgba color)`: Pad the top side.
- `public static PhotonImage PaddingUniform(PhotonImage image, int padding, Rgba color)`: Pad all four sides with a solid colour.
- `public static PhotonImage Resample(PhotonImage image, int width, int height)`: Sample at the top-left of each destination cell using integer ratios.
- `public static PhotonImage Resize(PhotonImage image, int width, int height, SamplingFilter filter)`: Resize packed RGBA8 pixels with Photon's selected sampling kernel and return an independent image.
- `public static TCanvas ResizeImageBrowser<TCanvas>(IPhotonCanvas<TCanvas> host, PhotonImage image, int width, int height, SamplingFilter filter)`: Resize into a square canvas of side width, including Photon 0.3.3's clipping or transparent rows.
- `public static PhotonImage ResizeNearest(PhotonImage image, int width, int height)`: Resize an image using Photon's nearest-neighbour sampling mode.
- `public static PhotonImage Rotate(PhotonImage image, float angle)`: Rotate clockwise in degrees using Photon's quarter turns and three shear passes.
- `public static PhotonImage SeamCarve(PhotonImage image, int width, int height)`: Shrink by removing low-energy seams, first columns and then rows. Larger targets retain the source size.
- `public static PhotonImage ShearX(PhotonImage image, float shear)`: Shear horizontally with Photon's fractional pixel carry.
- `public static PhotonImage ShearY(PhotonImage image, float shear)`: Shear vertically with Photon's fractional pixel carry.
