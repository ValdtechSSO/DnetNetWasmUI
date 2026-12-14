# Dnet.Image.ModernFormats

Assembly `Dnet.Image.ModernFormats`. [Index](../README.md)

## CicpColorDescription

```csharp
public sealed class CicpColorDescription : IEquatable<CicpColorDescription>
```

Source CICP codes for colour primaries, transfer, matrix and range. Decoded RGBA already uses full range and the source matrix has been applied.

- `public CicpColorDescription(byte colorPrimaries, byte transferCharacteristics, byte matrixCoefficients, bool fullRange)`: Initializes a new instance of the `CicpColorDescription` class.
- `public byte ColorPrimaries { get; }`: Gets the color primaries code point (for example 1 for BT.709 and sRGB, 9 for BT.2020, 12 for Display P3). A label: never applied.
- `public bool FullRange { get; }`: Gets a value indicating whether the encoded source uses the full sample range. Already applied by the decoder: decoded samples are always full range.
- `public byte MatrixCoefficients { get; }`: Gets the matrix coefficients code point of the encoded source (for example 0 for identity, 1 for BT.709, 6 for BT.601). Already applied by the decoder.
- `public byte TransferCharacteristics { get; }`: Gets the transfer characteristics code point (for example 13 for sRGB, 8 for linear, 16 for PQ, 18 for HLG). A label: never applied.
- `public bool Equals(CicpColorDescription other)`
- `public override bool Equals(object obj)`
- `public override int GetHashCode()`
- `public override string ToString()`

## ContentLightLevel

```csharp
public sealed class ContentLightLevel : IEquatable<ContentLightLevel>
```

Content light levels in candelas per square metre. Zero indicates an unknown level.

- `public ContentLightLevel(ushort maxContentLightLevel, ushort maxPictureAverageLightLevel)`: Initializes a new instance of the `ContentLightLevel` class.
- `public ushort MaxContentLightLevel { get; }`: Gets the light level of the brightest pixel of the content (MaxCLL), in candelas per square meter, or 0 when unknown.
- `public ushort MaxPictureAverageLightLevel { get; }`: Gets the largest average light level of a picture of the content (MaxPALL or MaxFALL), in candelas per square meter, or 0 when unknown.
- `public bool Equals(ContentLightLevel other)`
- `public override bool Equals(object obj)`
- `public override int GetHashCode()`
- `public override string ToString()`

## CurvePoint16

```csharp
public struct CurvePoint16 : IEquatable<CurvePoint16>
```

One input and output pair on a full-range 16-bit tone curve.

- `public CurvePoint16(ushort Input, ushort Output)`: One input and output pair on a full-range 16-bit tone curve.
- `public ushort Input { get; init; }`
- `public ushort Output { get; init; }`

## IImageBrowser16<TCanvas, TData>

```csharp
public interface IImageBrowser16<TCanvas, TData>
```

Host storage for full-range unsigned RGBA16 samples. Keep this backing store separate from a canvas preview.

- `void CopyPixels(TData data, Span<ushort> destination)`: Fill the destination with interleaved RGBA samples synchronously.
- `TCanvas Create(int width, int height)`: Create a transparent surface.
- `TData CreateImageData(ReadOnlySpan<ushort> pixels, int width, int height)`: Copy borrowed samples into a new independent snapshot.
- `int Height(TData data)`: Get the snapshot height.
- `void PutImageData(TCanvas canvas, ReadOnlySpan<ushort> pixels, int width, int height)`: Copy samples at the origin, clipping to the destination bounds.
- `TData Read(TCanvas canvas)`: Read an independent snapshot of the entire surface.
- `int Width(TData data)`: Get the snapshot width.

## ImageBrowser16<TCanvas, TData>

```csharp
public sealed class ImageBrowser16<TCanvas, TData>
```

Transfer unsigned RGBA16 pixels synchronously. The host owns the handles. Transfers carry pixels only.

- `public ImageBrowser16(IImageBrowser16<TCanvas, TData> host)`: Transfer unsigned RGBA16 pixels synchronously. The host owns the handles. Transfers carry pixels only.
- `public TCanvas CropImageBrowser(TCanvas source, int width, int height, int left, int top)`: Copy a nonempty integer rectangle into a new surface without display conversion.
- `public TData GetImageData(TCanvas canvas)`: Read an independent host snapshot.
- `public ImageDocument16 LoadImageData(TData data)`: Copy a host snapshot into a new still image.
- `public ImageDocument16 OpenImage(TCanvas canvas)`: Read an entire surface into a new still image.
- `public void PutImageData(TCanvas canvas, ImageFrame16 frame)`: Copy a frame to the host without an intermediate RGBA8 image.
- `public TCanvas ResizeImageBrowser(ImageFrame16 frame, int width, int height, SamplingFilter filter)`: Resize into Photon 0.3.3's square canvas of side width, clipping or leaving transparent rows.
- `public TData ToImageData(ImageFrame16 frame)`: Create an independent host snapshot of a frame.
- `public ushort[] ToRawPixels(TData data)`: Copy interleaved RGBA samples into a new array.

## ImageDocument16

```csharp
public sealed class ImageDocument16
```

Oriented RGBA16 frames with their colour description, HDR display data and embedded metadata.

- `public ImageDocument16(ImageFrame16[] frames, int bitDepth = 16, int playCount = 1, ImageMetadata metadata = null, CicpColorDescription cicp = null, ContentLightLevel contentLightLevel = null, MasteringDisplayColorVolume masteringDisplay = null)`: Create a document from full-range RGBA16 frames. Supply upright pixels and normalized EXIF orientation.
- `public int BitDepth { get; }`: Highest source channel depth, promoted to 16 after processing RGB. In memory each channel always uses 16 bits.
- `public CicpColorDescription Cicp { get; }`: Source colour description, when available. The source matrix and range have already been applied.
- `public ContentLightLevel ContentLightLevel { get; }`: Content light levels, if declared.
- `public int FrameCount { get; }`: Number of frames, including a single still.
- `public int Height { get; }`: Canvas height in pixels.
- `public bool IsHdr { get; }`: True for PQ or HLG transfer characteristics, independent of sample precision.
- `public MasteringDisplayColorVolume MasteringDisplay { get; }`: Mastering display colour volume, if declared.
- `public ImageMetadata Metadata { get; }`: EXIF, XMP and ICC data.
- `public int PlayCount { get; }`: Number of plays. Zero means infinite repetition.
- `public int Width { get; }`: Canvas width in pixels.
- `public ImageFrame16 this[int] { get; }`: Frame in presentation order.
- `public ImageDocument16 AddNoiseRand(Func<double> sample = null)`: Add one random full-precision offset per pixel to RGBA in column order. Supply samples in [0,1).
- `public ImageDocument16 AdjustBrightness(int brightness)`: Add a signed RGB offset in 16-bit sample units, except on the last pixel of each frame.
- `public ImageDocument16 AdjustContrast(double contrast)`: Apply contrast on the −255 to 255 scale and make all pixels opaque.
- `public ImageDocument16 AdjustPhoto(double exposureStops, double temperature, ushort black = 0, ushort white = 65535, double gamma = 1)`: Apply exposure, temperature and RGB levels in order in one pixel pass. Retain the rounding and clipping of each stage.
- `public ImageDocument16 AlterBlueChannel(int amount)`: Adjust blue in full-range sample units.
- `public ImageDocument16 AlterChannel(int channel, int amount)`: Add a signed 16-bit sample offset to RGB channel 0, 1 or 2, saturating at both ends.
- `public ImageDocument16 AlterChannels(int red, int green, int blue)`: Add independent RGB offsets in the range −65,535 to 65,535. Preserve alpha.
- `public ImageDocument16 AlterGreenChannel(int amount)`: Adjust green in full-range sample units.
- `public ImageDocument16 AlterRedChannel(int amount)`: Adjust red in full-range sample units.
- `public ImageDocument16 AlterTwoChannels(int first, int firstAmount, int second, int secondAmount)`: Adjust two RGB channels. A repeated channel uses only the second offset.
- `public ImageDocument16 ApplyGradient()`: Blend a linear RGB gradient in the document's own encoding using the overlay mode.
- `public ImageDocument16 AutoCrop(Rgba16? background = null, ushort tolerance = 0, ushort alphaThreshold = 0, int padding = 0)`: Trim margins around the union of all frames. Omit the background to infer it from matching corners in each frame.
- `public ImageDocument16 BGrayscale()`: Use blue as opaque greyscale.
- `public ImageDocument16 Blend(ImageDocument16 second, string mode)`: Blend a covering layer in encoded RGB using the specified blend mode. A still layer is reused for every frame.
- `public ImageDocument16 BoxBlur()`: Average the nine straight RGBA neighbours using the convolution border rules.
- `public ImageDocument16 Cali()`: Apply the warm Cali tint and contrast.
- `public ImageDocument16 ColorHorizontalStrips(byte count, Rgb16 color)`: Separate horizontal strips with an opaque colour.
- `public ImageDocument16 ColorVerticalStrips(byte count, Rgb16 color)`: Separate vertical strips with an opaque colour.
- `public ImageDocument16 Colorize()`: Emphasize green near cyan and make all pixels opaque.
- `public ImageDocument16 ConvertIcc(IIccTransform16 transform, bool keepExifAndXmp = true)`: Convert every frame, replacing source colour and display tags with the destination ICC profile.
- `public static ImageDocument16 CreateGradient(int width, int height)`: Create an opaque horizontal red-blue-green gradient interpolated in linear sRGB.
- `public ImageDocument16 Crop(int x1, int y1, int x2, int y2)`: Copy a nonempty rectangle from every frame. Right and bottom coordinates are exclusive.
- `public ImageDocument16 Curves(ReadOnlySpan<CurvePoint16> points, PhotoChannel channel = 0)`: Apply a shape-preserving cubic curve to encoded samples. Endpoint values extend to 0 and 65,535.
- `public ImageDocument16 DarkenHsl(double amount)`: Darken in HSL by a relative amount.
- `public ImageDocument16 DarkenHsluv(double amount)`: Darken in HSLUV by a relative amount.
- `public ImageDocument16 DarkenHsv(double amount)`: Darken in HSV by a relative amount.
- `public ImageDocument16 DarkenLch(double amount)`: Darken in LCH by a relative amount.
- `public ImageDocument16 DecBrightness(ushort brightness)`: Decrease brightness in 16-bit sample units with saturation.
- `public ImageDocument16 DecomposeMax()`: Replace RGB with the maximum channel value.
- `public ImageDocument16 DecomposeMin()`: Replace RGB with the minimum channel value.
- `public ImageDocument16 Desaturate()`: Average the lightest and darkest RGB channels.
- `public ImageDocument16 DesaturateHsl(double amount)`: Desaturate in HSL by a relative amount.
- `public ImageDocument16 DesaturateHsluv(double amount)`: Desaturate in HSLUV by a relative amount.
- `public ImageDocument16 DesaturateHsv(double amount)`: Desaturate in HSV by a relative amount.
- `public ImageDocument16 DesaturateLch(double amount)`: Desaturate in LCH by a relative amount.
- `public ImageDocument16 Detect135DegLines()`: Detect lines at 135 degrees.
- `public ImageDocument16 Detect45DegLines()`: Detect lines at 45 degrees.
- `public ImageDocument16 DetectHorizontalLines()`: Detect horizontal lines.
- `public ImageDocument16 DetectVerticalLines()`: Detect vertical lines.
- `public ImageDocument16 Dither(int depth)`: Diffuse RGB quantization errors at depths from 1 to 16 using the edge rules.
- `public ImageDocument16 Dramatic()`: Convert to high-contrast greyscale.
- `public ImageDocument16 DrawText(string text, int x, int y, float fontSize)`: Draw antialiased white Roboto text on every frame, clipping to the image.
- `public ImageDocument16 DrawTextWithBorder(string text, int x, int y, float fontSize)`: Draw the four-pixel black dilation and displaced white Roboto text.
- `public ImageDocument16 Duotone(Rgb16 first, Rgb16 second)`: Map integer luma onto a 65,536-step RGB gradient while preserving alpha.
- `public ImageDocument16 DuotoneHorizon()`: Apply the Horizon duotone gradient.
- `public ImageDocument16 DuotoneLilac()`: Apply the Lilac duotone gradient.
- `public ImageDocument16 DuotoneOchre()`: Apply the Ochre duotone gradient.
- `public ImageDocument16 DuotoneTint(Rgb16 color)`: Map luma from the supplied tint towards dark violet.
- `public ImageDocument16 DuotoneViolette()`: Apply the Violette duotone gradient.
- `public ImageDocument16 EdgeDetection()`: Detect edges using all eight neighbours.
- `public ImageDocument16 EdgeOne()`: Apply the fractional edge kernel with exact tenths.
- `public ImageDocument16 Emboss()`: Apply the emboss kernel.
- `public byte[] Encode(ImageFileFormat format, bool stripMetadata = false)`: Write full-range 16-bit RGBA as PNG, APNG or classic TIFF. Strip metadata explicitly to discard colour and camera tags.
- `public ImageDocument16 Exposure(double stops)`: Adjust linear light by -16 to +16 stops using the source transfer curve. Untagged RGB uses sRGB.
- `public ImageDocument16 Filter(string name)`: Apply a preset by its original lowercase name. Unrecognized names use mauve.
- `public ImageDocument16 Firenze()`: Apply the Firenze mix, brightness and contrast in that order.
- `public ImageDocument16 FlipH()`: Mirror every frame left to right.
- `public ImageDocument16 FlipV()`: Mirror every frame top to bottom.
- `public ImageDocument16 FrostedGlass()`: Displace complete RGBA samples using the same fixed two-octave Perlin noise on every frame.
- `public ImageDocument16 GGrayscale()`: Use green as opaque greyscale.
- `public ImageDocument16 GammaCorrection(double red, double green, double blue)`: Apply independent inverse gamma exponents to encoded RGB samples. Alpha is unchanged.
- `public ImageDocument16 GaussianBlur(int radius)`: Use three separable box passes with clamped edges, preserving the original alpha.
- `public ImageDocument16 Golden()`: Mix in golden orange and increase contrast.
- `public ImageDocument16 Grayscale()`: Replace RGB with the integer channel mean.
- `public ImageDocument16 GrayscaleHumanCorrected()`: Use the 30/59/11 weighted mean of encoded RGB.
- `public ImageDocument16 GrayscaleShades(int numShades)`: Add the half-step shade offset to the mean and make the result opaque. Accepts 0 through 65,536.
- `public ImageDocument16 Halftone()`: Threshold the top-left RGB sample of each eligible two-by-two block.
- `public PhotoHistogram16 Histogram(bool includeTransparent = false)`: Count full-range channel values across all frames. Fully transparent pixels are excluded by default.
- `public ImageDocument16 HorizontalStrips(byte count)`: Separate horizontal strips with opaque white bands.
- `public ImageDocument16 Hsl(string mode, double amount)`: Adjust HSL using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public ImageDocument16 Hsluv(string mode, double amount)`: Adjust HSLUV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public ImageDocument16 Hsv(string mode, double amount)`: Adjust HSV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public ImageDocument16 HueRotateHsl(double turns)`: Rotate the hue in HSL by a fraction of a turn.
- `public ImageDocument16 HueRotateHsluv(double turns)`: Rotate the hue in HSLUV by a fraction of a turn.
- `public ImageDocument16 HueRotateHsv(double turns)`: Rotate the hue in HSV by a fraction of a turn.
- `public ImageDocument16 HueRotateLch(double turns)`: Rotate the hue in LCH by a fraction of a turn.
- `public ImageDocument16 Identity()`: Keep the interior while applying the border and alpha rules.
- `public ImageDocument16 IncBrightness(ushort brightness)`: Increase brightness in 16-bit sample units with saturation.
- `public ImageDocument16 Invert()`: Complement each RGB sample, preserving alpha.
- `public ImageDocument16 Laplace()`: Apply the four-neighbour Laplacian.
- `public ImageDocument16 Lch(string mode, double amount)`: Adjust LCH using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.
- `public ImageDocument16 Levels(ushort black, ushort white, double gamma = 1, ushort outputBlack = 0, ushort outputWhite = 65535, PhotoChannel channel = 0)`: Clip and rescale encoded samples, applying inverse gamma before mapping to the output range.
- `public ImageDocument16 LightenHsl(double amount)`: Lighten in HSL by a relative amount.
- `public ImageDocument16 LightenHsluv(double amount)`: Lighten in HSLUV by a relative amount.
- `public ImageDocument16 LightenHsv(double amount)`: Lighten in HSV by a relative amount.
- `public ImageDocument16 LightenLch(double amount)`: Lighten in LCH by a relative amount.
- `public ImageDocument16 Lix()`: Invert red and green.
- `public static ImageDocument16 Load(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null)`: Load PNG, APNG or classic TIFF as oriented RGBA16 without reducing high-precision samples.
- `public ImageDocument16 Lofi()`: Increase contrast and HSL saturation.
- `public ImageDocument16 MixWithColour(Rgb16 colour, double opacity)`: Mix encoded RGB with a constant colour at opacity 0–1, preserving alpha.
- `public ImageDocument16 Monochrome(ushort red, ushort green, ushort blue)`: Add unsigned channel offsets to the integer RGB mean and preserve alpha.
- `public ImageDocument16 MonochromeTint(Rgb16 color)`: Mix a tint into greyscale and increase contrast.
- `public ImageDocument16 MultipleOffsets(int offset, int first, int second)`: Shift two RGB channels horizontally using the left-to-right traversal on a copy.
- `public ImageDocument16 Neue()`: Invert blue values below 65,535.
- `public ImageDocument16 NoiseReduction()`: Apply the asymmetric noise reduction kernel.
- `public ImageDocument16 Normalize()`: Stretch RGB ranges in each frame. A constant blue channel also disables green stretching.
- `public ImageDocument16 Obsidian()`: Convert to greyscale and raise contrast by 25.
- `public ImageDocument16 Offset(int channel, int offset)`: Copy a diagonally displaced channel (0–2), making affected pixels opaque and leaving the trailing ten-pixel borders.
- `public ImageDocument16 OffsetBlue(int offset)`: Offset the blue channel diagonally.
- `public ImageDocument16 OffsetGreen(int offset)`: Offset the green channel diagonally.
- `public ImageDocument16 OffsetRed(int offset)`: Offset the red channel diagonally.
- `public ImageDocument16 Oil(int radius, double intensity)`: Average the most frequent local intensity, resolving ties towards darker bins. Requires a positive radius and two rows and columns.
- `public ImageDocument16 Pad(Rgba16 color, int left = 0, int right = 0, int top = 0, int bottom = 0)`: Add independently sized margins in one pass. The new colour may use all 16 bits.
- `public ImageDocument16 PaddingBottom(int padding, Rgba16 color)`: Add a bottom margin.
- `public ImageDocument16 PaddingLeft(int padding, Rgba16 color)`: Add a left margin.
- `public ImageDocument16 PaddingRight(int padding, Rgba16 color)`: Add a right margin.
- `public ImageDocument16 PaddingTop(int padding, Rgba16 color)`: Add a top margin.
- `public ImageDocument16 PaddingUniform(int padding, Rgba16 color)`: Add equal margins of a straight-alpha RGBA16 colour.
- `public ImageDocument16 PastelPink()`: Apply the pastel pink channel offsets and contrast.
- `public ImageDocument16 PinkNoise(Func<double> sample = null)`: Multiply RGB by independent random factors in column order and make the result opaque. Supply samples in [0,1).
- `public ImageDocument16 Pixelize(int pixelSize)`: Copy the top-left RGBA sample across each block, including partial edge blocks.
- `public ImageDocument16 PrewittHorizontal()`: Apply the horizontal Prewitt kernel.
- `public ImageDocument16 Primary()`: Apply the first-pixel primary colour rule, retaining alpha and the last pixel.
- `public ImageDocument16 RGrayscale()`: Use red as opaque greyscale.
- `public ImageDocument16 RemoveBlueChannel(ushort minimum)`: Remove blue values below the threshold.
- `public ImageDocument16 RemoveChannel(int channel, ushort minimum)`: Zero the selected RGB channel strictly below the supplied value.
- `public ImageDocument16 RemoveGreenChannel(ushort minimum)`: Remove green values below the threshold.
- `public ImageDocument16 RemoveRedChannel(ushort minimum)`: Remove red values below the threshold.
- `public ImageDocument16 Resample(int width, int height)`: Copy the source sample at the top left of each destination cell.
- `public ImageDocument16 Resize(int width, int height, SamplingFilter filter = 5)`: Resize using pixel centres and the straight-channel sampling convention. Lanczos3 is the default.
- `public ImageDocument16 ResizeNearest(int width, int height)`: Copy the nearest source sample at the centre of each destination cell.
- `public ImageDocument16 Rotate(double angle)`: Rotate clockwise in degrees on an expanded canvas. Quarter turns are exact pixel permutations.
- `public ImageDocument16 Ryo()`: Invert red and blue.
- `public ImageDocument16 SaturateHsl(double amount)`: Saturate in HSL by a relative amount.
- `public ImageDocument16 SaturateHsluv(double amount)`: Saturate in HSLUV by a relative amount.
- `public ImageDocument16 SaturateHsv(double amount)`: Saturate in HSV by a relative amount.
- `public ImageDocument16 SaturateLch(double amount)`: Saturate in LCH by a relative amount.
- `public ImageDocument16 SeamCarve(int width, int height)`: Shrink by removing minimum-energy seams, columns before rows. Frames share a seam to keep the canvas aligned.
- `public ImageDocument16 SelectiveColorConvert(Rgb16 reference, Rgb16 replacement, double fraction)`: Mix colours within 39 Lab units towards a replacement, preserving alpha.
- `public ImageDocument16 SelectiveDesaturate(Rgb16 reference, double amount)`: Decrease chroma within 39 Lab units and make matches opaque.
- `public ImageDocument16 SelectiveGreyscale(Rgb16 reference)`: Make pixels at least 30 Lab units from the reference opaque greyscale.
- `public ImageDocument16 SelectiveHueRotate(Rgb16 reference, double degrees, bool useOriginalScale = false)`: Rotate matching colours in LCh by degrees. Enable useOriginalScale to reproduce the unscaled sRGB convention.
- `public ImageDocument16 SelectiveLighten(Rgb16 reference, double amount)`: Lighten colours within 39 Lab units and make matches opaque.
- `public ImageDocument16 SelectiveSaturate(Rgb16 reference, double amount)`: Increase chroma within 39 Lab units and make matches opaque.
- `public ImageDocument16 Sepia()`: Set red and green from weighted luma plus the offsets. Keep the original blue and alpha.
- `public ImageDocument16 Sharpen()`: Sharpen using the four axial neighbours.
- `public ImageDocument16 ShearX(double shear)`: Shear horizontally by the given displacement per row.
- `public ImageDocument16 ShearY(double shear)`: Shear vertically by the given displacement per column.
- `public ImageDocument16 SingleChannelGrayscale(int channel)`: Use channel 0 through 3 (RGBA) as opaque greyscale.
- `public ImageDocument16 SobelGlobal()`: Combine the clipped horizontal and vertical Sobel responses by magnitude, including alpha.
- `public ImageDocument16 SobelHorizontal()`: Return the positive horizontal Sobel response.
- `public ImageDocument16 SobelVertical()`: Return the positive vertical Sobel response.
- `public ImageDocument16 Solarize()`: Reflect red samples strictly below 51,400 around half that threshold.
- `public ImageDocument16 SolarizeRetImg()`: Returning variant of Solarize. Both methods return independent pixel buffers.
- `public ImageDocument16 SwapChannels(int first, int second)`: Exchange two RGB channels, preserving alpha.
- `public ImageDocument16 Temperature(double amount)`: Apply opposite linear-light gains to red and blue, from -100 (cool) to +100 (warm).
- `public ImageDocument16 Threshold(ushort threshold)`: Map weighted intensities at or above the threshold to white and the rest to black.
- `public ImageDocument16 Tint(ushort red, ushort green, ushort blue)`: Add unsigned 16-bit channel offsets and make all pixels opaque.
- `public ImageDocument ToRgba8()`: Round each channel to 8 bits without changing its transfer curve or applying tone mapping.
- `public ImageDocument ToneMapToSrgb(double referenceWhiteNits = 203, double hlgPeakNits = 1000)`: Render a PQ or HLG preview in sRGB with a global Reinhard curve. Keeps timing and alpha and omits the original metadata.
- `public ImageDocument16 VerticalStrips(byte count)`: Separate vertical strips with opaque white bands.
- `public ImageDocument16 Watermark(ImageDocument16 watermark, long x, long y)`: Composite a watermark over each frame, clipping to the canvas at signed offsets.
- `public ImageDocument16 WhiteBalance(Rgb16? neutral = null)`: Neutralise an encoded RGB sample or estimate a single alpha-weighted gray world across all frames.

## ImageDocumentFloat

```csharp
public sealed class ImageDocumentFloat
```

Immutable display-linear HDR frames. Floating-point edits never pass through an integer transfer curve.

- `public ImageDocumentFloat(ImageFrameFloat[] frames, byte colorPrimaries = 9, int playCount = 1)`: Build a linear document. Primaries default to BT.2020.
- `public byte ColorPrimaries { get; }`: Source CICP colour primaries, retained throughout editing.
- `public int FrameCount { get; }`: Frame count including a single still.
- `public int Height { get; }`: Height in pixels.
- `public int PlayCount { get; }`: Zero means continuous playback.
- `public int Width { get; }`: Width in pixels.
- `public ImageFrameFloat this[int] { get; }`: Frames in presentation order.
- `public ImageDocumentFloat Adjust(double stops, double red = 1, double green = 1, double blue = 1)`: Apply a linear exposure shift in stops and independent white-balance gains, without clipping.
- `public static ImageDocumentFloat FromHdr(ImageDocument16 source, double hlgPeakNits = 1000)`: Decode PQ or HLG with system gamma 1.2. Timing is retained. Encoded metadata is not copied.
- `public ImageDocument16 ToHdr16(byte transfer = 16, double hlgPeakNits = 1000)`: Encode to PQ (16) or HLG (18), clipping only at the encoding boundary.
- `public ImageDocument16 ToneMapToSrgb16(ToneMapper mapper = 0, double referenceWhiteNits = 203)`: Map luminance to SDR, preserving chromaticity until gamut clipping and encoding to sRGB.

## ImageFrame16

```csharp
public sealed class ImageFrame16
```

A full-canvas, straight-alpha RGBA frame. Each channel uses the entire 0–65535 range.

- `public ImageFrame16(ReadOnlySpan<ushort> rgba, int width, int height, int numerator = 0, int denominator = 1000)`: Copy full-range RGBA16 samples and an optional frame duration.
- `public int Denominator { get; }`: Denominator of the frame delay in seconds.
- `public int Height { get; }`: Height in pixels.
- `public int Numerator { get; }`: Numerator of the frame delay in seconds.
- `public ReadOnlySpan<ushort> Pixels { get; }`: Interleaved RGBA samples in row order, with the original transfer curve.
- `public int Width { get; }`: Width in pixels.
- `public static ImageFrame16 TakeOwnership(ushort[] rgba, int width, int height, int numerator = 0, int denominator = 1000)`: Adopt an exclusively owned RGBA16 array without copying it. The caller must stop using the array.

## ImageFrameFloat

```csharp
public sealed class ImageFrameFloat
```

Full-canvas linear RGB in nits, followed by straight alpha in [0,1]. Negative components are legal.

- `public ImageFrameFloat(ReadOnlySpan<float> rgba, int width, int height, int numerator = 0, int denominator = 1000)`: Copy a linear frame, validating its dimensions, samples and timing.
- `public int Denominator { get; }`: Frame duration denominator.
- `public int Height { get; }`: Canvas height.
- `public int Numerator { get; }`: Frame duration numerator in seconds.
- `public ReadOnlySpan<float> Pixels { get; }`: Interleaved RGBA samples in the document primaries.
- `public int Width { get; }`: Canvas width.

## ImagePipeline16

```csharp
public sealed class ImagePipeline16
```

Reusable RGBA16 point operations. Configure before sharing. Each stage rounds exactly as a separate call, then one lookup pass applies the entire chain.

- `public ImagePipeline16(ImageDocument16 reference = null)`: Use the colour description of a reference document, or untagged sRGB by default.
- `public ImagePipeline16 AlterChannels(int red, int green, int blue)`: Add saturated RGB offsets.
- `public ImageDocument16 Apply(ImageDocument16 source)`: Produce one new frame per input frame, using the configured transfer curves.
- `public void Apply(Span<ushort> rgba)`: Apply in place, preserving straight alpha and hidden colours.
- `public void Apply(Span<ushort> rgba, int width, int firstRow, int rowCount)`: Apply to a streaming block in place without retaining its storage.
- `public ImagePipeline16 Curves(ReadOnlySpan<CurvePoint16> points, PhotoChannel channel = 0)`: Apply a shape-preserving curve.
- `public ImagePipeline16 Exposure(double stops)`: Apply a linear-light exposure gain.
- `public ImagePipeline16 Invert()`: Invert all colour channels.
- `public ImagePipeline16 Levels(ushort black, ushort white, double gamma = 1, PhotoChannel channel = 0)`: Adjust levels and gamma for one or all colour channels.
- `public ImagePipeline16 Temperature(double amount)`: Adjust the red and blue gains.
- `public ImagePipeline16 WhiteBalance(Rgb16 neutral)`: Balance from a fixed neutral sample.

## JpegXlContainer

```csharp
public static class JpegXlContainer
```

Lossless access to the encoded JPEG XL stream and uncompressed EXIF and XMP boxes. This API does not decode pixels.

- `public static byte[] Pack(ReadOnlySpan<byte> codestream, ImageMetadata metadata = null)`: Wrap a raw level 5 codestream in a new container. An ICC profile must already be encoded in the codestream.
- `public static byte[] Unpack(ReadOnlySpan<byte> input, out ImageMetadata metadata, ImageDecodeLimits limits = null)`: Extract a single jxlc codestream or concatenate ordered jxlp fragments. Returns copies of encoded data and selected metadata only.

## MasteringDisplayColorVolume

```csharp
public sealed class MasteringDisplayColorVolume : IEquatable<MasteringDisplayColorVolume>
```

SMPTE ST 2086 mastering display metadata. Chromaticities use units of 0.00002 and luminances use 0.0001 cd/m².

- `public MasteringDisplayColorVolume(ushort redX, ushort redY, ushort greenX, ushort greenY, ushort blueX, ushort blueY, ushort whitePointX, ushort whitePointY, uint maxLuminance, uint minLuminance)`: Initializes a new instance of the `MasteringDisplayColorVolume` class.
- `public ushort BlueX { get; }`: Gets the x chromaticity coordinate of the blue primary, in units of 0.00002.
- `public ushort BlueY { get; }`: Gets the y chromaticity coordinate of the blue primary, in units of 0.00002.
- `public ushort GreenX { get; }`: Gets the x chromaticity coordinate of the green primary, in units of 0.00002.
- `public ushort GreenY { get; }`: Gets the y chromaticity coordinate of the green primary, in units of 0.00002.
- `public uint MaxLuminance { get; }`: Gets the nominal maximum luminance of the display, in units of 0.0001 candela per square meter.
- `public double MaxLuminanceCandelasPerSquareMeter { get; }`: Gets the nominal maximum luminance of the display, in candelas per square meter.
- `public uint MinLuminance { get; }`: Gets the nominal minimum luminance of the display, in units of 0.0001 candela per square meter.
- `public double MinLuminanceCandelasPerSquareMeter { get; }`: Gets the nominal minimum luminance of the display, in candelas per square meter.
- `public ushort RedX { get; }`: Gets the x chromaticity coordinate of the red primary, in units of 0.00002.
- `public ushort RedY { get; }`: Gets the y chromaticity coordinate of the red primary, in units of 0.00002.
- `public ushort WhitePointX { get; }`: Gets the x chromaticity coordinate of the white point, in units of 0.00002.
- `public ushort WhitePointY { get; }`: Gets the y chromaticity coordinate of the white point, in units of 0.00002.
- `public bool Equals(MasteringDisplayColorVolume other)`
- `public override bool Equals(object obj)`
- `public override int GetHashCode()`
- `public override string ToString()`

## ModernFormat

```csharp
public enum ModernFormat
```

Image types identified by signature or a specific file type brand.

- `Avif = 1`: AV1 image or sequence.
- `Heic = 2`: HEVC image or sequence.
- `JpegXl = 3`: JPEG XL in a container or as a raw codestream.
- `Unknown = 0`: Unrecognised or insufficient data.
- `WebP = 4`: WebP lossless or lossy, including animations.

## ModernImage

```csharp
public static class ModernImage
```

Managed AVIF, HEIC, WebP and JPEG XL identification and decoding.

- `public static ImageDocument16 Base64ToImage16(ReadOnlySpan<byte> base64, ImageDecodeLimits limits = null)`: Decode standard Base64 from UTF-8 bytes into RGBA16 frames, preserving animation and HDR metadata.
- `public static ImageDocument16 Base64ToImage16(string base64, ImageDecodeLimits limits = null)`: Decode standard Base64 containing an AVIF, HEIC or JPEG XL file into RGBA16 frames.
- `public static ImageDocument Decode(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null)`: Decode an AVIF, HEIC, WebP or JPEG XL file into oriented, independent RGBA8 frames.
- `public static ImageDocument Decode(ReadOnlySpan<byte> data, ImageDecodeLimits limits, long maxWorkingBytes)`: Decode RGBA8 with a byte ceiling on simultaneously live codec scratch buffers. Use MaxPixels separately to bound output frames.
- `public static ImageDocument16 Decode16(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null)`: Decode integer samples up to 16 bits into full-range RGBA16, preserving transfer characteristics and HDR metadata.
- `public static ImageDocument16 Decode16(ReadOnlySpan<byte> data, ImageDecodeLimits limits, long maxWorkingBytes)`: Decode RGBA16 with a byte ceiling on simultaneously live codec scratch buffers. Output storage requires eight bytes per pixel and is bounded separately by MaxPixels.
- `public static ImageDocument DecodeAvif(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null)`: Decode AVIF only, allowing an AOT build to omit the HEVC and JPEG XL decoders.
- `public static ImageDocument DecodeHeic(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null)`: Decode HEIC only, allowing an AOT build to omit the AV1 and JPEG XL decoders.
- `public static ImageDocument DecodeJpegXl(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null)`: Decode raw or boxed JPEG XL only, allowing an AOT build to omit the HEIF decoders.
- `public static ImageDocument DecodeWebP(ReadOnlySpan<byte> data, ImageDecodeLimits limits = null)`: Decode VP8, VP8L or mixed animated WebP into oriented RGBA8 frames, including compressed alpha.
- `public static ModernFormat Detect(ReadOnlySpan<byte> data)`: Identify a WebP or JPEG XL signature or an AVIF or HEIC file type box. A recognised header does not validate the rest of the file.
- `public static byte[] Encode(ImageDocument document, ModernFormat format, int? quality = null, int effort = 2)`: Encode RGBA frames. Omit quality for lossless output, or set 0–100 for lossy colour. Effort ranges from 0 to 9.
- `public static byte[] Encode16(ImageDocument16 document, ModernFormat format, int? bitDepth = null, int effort = 2)`: Encode full-range RGBA16 with reversible compression. AVIF and HEIC accept 10 or 12 bits, JPEG XL also accepts 16. Lower depths round to the nearest code value.
- `public static byte[] EncodeAvif(ImageDocument document, int? quality = null, int effort = 2)`: Encode a still or animated AVIF. Omit quality for lossless output. Alpha is always lossless.
- `public static byte[] EncodeHeic(ImageDocument document, int? quality = null, int effort = 2)`: Encode a still or animated HEIC. Omit quality for lossless output. Alpha is always lossless.
- `public static byte[] EncodeJpegXl(ImageDocument document, int? quality = null, int effort = 2)`: Encode a still or animated JPEG XL. Omit quality for lossless output. Alpha is always lossless.
- `public static byte[] EncodeWebP(ImageDocument document, int? quality = null, int effort = 2)`: Encode still or animated WebP. Omit quality for lossless VP8L or specify 0–100 for VP8 with exact alpha.

## PhotoHistogram16

```csharp
public sealed class PhotoHistogram16
```

Four 65,536-bin distributions over the document. Each included pixel is counted once per frame.

- `public ReadOnlySpan<int> Blue { get; }`: Blue channel counts.
- `public ReadOnlySpan<int> Green { get; }`: Green channel counts.
- `public ReadOnlySpan<int> Luma { get; }`: Rounded Rec. 709 luma on encoded samples, regardless of the source primaries.
- `public ReadOnlySpan<int> Red { get; }`: Red channel counts.

## Rgb16

```csharp
public struct Rgb16 : IEquatable<Rgb16>
```

Full-range colour sample in the document's transfer curve.

- `public Rgb16(ushort Red, ushort Green, ushort Blue)`: Full-range colour sample in the document's transfer curve.
- `public ushort Blue { get; init; }`
- `public ushort Green { get; init; }`
- `public ushort Red { get; init; }`

## Rgba16

```csharp
public struct Rgba16 : IEquatable<Rgba16>
```

Full-range colour and straight alpha for margin detection.

- `public Rgba16(ushort Red, ushort Green, ushort Blue, ushort Alpha = 65535)`: Full-range colour and straight alpha for margin detection.
- `public ushort Alpha { get; init; }`
- `public ushort Blue { get; init; }`
- `public ushort Green { get; init; }`
- `public ushort Red { get; init; }`

## ToneMapper

```csharp
public enum ToneMapper
```

Global luminance operators applied after linear-light editing.

- `AcesFit = 1`: ACES-inspired five-coefficient filmic approximation, applied to luminance.
- `Hable = 2`: Hable filmic curve normalized at 11.2 times reference white.
- `Reinhard = 0`: Map the reference white to 50% linear intensity.
