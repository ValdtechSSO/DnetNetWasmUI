# Dnet.Image.Advanced

Assembly `Dnet.Image.Advanced`. [Index](../README.md)

## AdvancedImage

```csharp
public static class AdvancedImage
```

Analysis and editing of interleaved, straight-alpha RGBA8 and RGBA16 pixels.

- `public static void BilateralFilter(Span<byte> rgba, int width, int height, int radius = 2, double spatialSigma = 1.5, double rangeSigma = 0.08)`: Reduce noise with a spatial and RGB Gaussian weighting, preserving alpha.
- `public static void BilateralFilter(Span<ushort> rgba, int width, int height, int radius = 2, double spatialSigma = 1.5, double rangeSigma = 0.08)`: Filter RGBA16 using a square radius 1–16, spatial sigma in pixels and range sigma in normalized RGB units.
- `public static void Clahe(Span<byte> rgba, int width, int height, int tileSize = 64, double clipLimit = 2)`: Apply contrast-limited adaptive histogram equalization to RGBA8. Clip limit is relative to mean bin population.
- `public static void Clahe(Span<ushort> rgba, int width, int height, int tileSize = 64, double clipLimit = 2)`: Apply adaptive luma equalization to RGBA16 with interpolation between bins and tile centres.
- `public static ImageComparison Compare(ReadOnlySpan<byte> reference, ReadOnlySpan<byte> candidate, int width, int height, bool includeAlpha = false)`: Compare two RGBA8 images. Alpha optionally counts towards the errors and PSNR. SSIM always uses RGB luma.
- `public static ImageComparison Compare(ReadOnlySpan<ushort> reference, ReadOnlySpan<ushort> candidate, int width, int height, bool includeAlpha = false)`: Compare two RGBA16 images without quantization. PSNR is positive infinity for identical samples.
- `public static void Deconvolve(Span<byte> rgba, int width, int height, double sigma = 1.2, int iterations = 5)`: Deblur RGB with Richardson–Lucy iterations and a Gaussian point spread function. Alpha is preserved.
- `public static void Deconvolve(Span<ushort> rgba, int width, int height, double sigma = 1.2, int iterations = 5)`: Deblur RGBA16 using 1–32 Richardson–Lucy iterations. The Gaussian sigma is in pixels, from 0.1 to 8.
- `public static double Deskew(Span<byte> rgba, int width, int height, double maxDegrees = 15)`: Correct detected skew on the same canvas. Returns the original clockwise angle. Newly exposed areas are transparent.
- `public static double Deskew(Span<ushort> rgba, int width, int height, double maxDegrees = 15)`: Correct detected skew in RGBA16 by bilinear resampling in premultiplied space, preserving the canvas size.
- `public static ImageCorner[] DetectCorners(ReadOnlySpan<byte> rgba, int width, int height, int maxCorners = 128, double quality = 0.01, int minDistance = 5)`: Detect Shi–Tomasi corners with a relative quality threshold and a minimum Euclidean spacing in pixels.
- `public static ImageCorner[] DetectCorners(ReadOnlySpan<ushort> rgba, int width, int height, int maxCorners = 128, double quality = 0.01, int minDistance = 5)`: Detect up to 4096 Shi–Tomasi corners on an RGBA16 surface. Quality is in (0,1].
- `public static ImageLine[] DetectLines(ReadOnlySpan<byte> rgba, int width, int height, int maxLines = 32, int minVotes = 0)`: Find up to 256 prominent lines using Sobel edges and Hough voting. Zero minimum votes selects an adaptive threshold.
- `public static ImageLine[] DetectLines(ReadOnlySpan<ushort> rgba, int width, int height, int maxLines = 32, int minVotes = 0)`: Find lines on an RGBA16 surface in descending order of sampled Hough votes.
- `public static void EqualizeHistogram(Span<byte> rgba, int width, int height)`: Equalize encoded luma of visible RGBA8 pixels in place. Preserve alpha and hidden colours.
- `public static void EqualizeHistogram(Span<ushort> rgba, int width, int height)`: Equalize visible RGBA16 pixels with a full 65,536-bin luma histogram.
- `public static double EstimateSkew(ReadOnlySpan<byte> rgba, int width, int height, double maxDegrees = 15)`: Estimate the clockwise angle of near-horizontal text or rules in degrees. Returns zero on weak evidence.
- `public static double EstimateSkew(ReadOnlySpan<ushort> rgba, int width, int height, double maxDegrees = 15)`: Estimate clockwise skew in RGBA16 at 0.1 degree resolution. The search limit ranges from 0.1 to 45 degrees.
- `public static void Inpaint(Span<byte> rgba, int width, int height, ReadOnlySpan<byte> mask, int radius = 3)`: Replace nonzero mask pixels from the surrounding colours, one inward contour at a time.
- `public static void Inpaint(Span<ushort> rgba, int width, int height, ReadOnlySpan<byte> mask, int radius = 3)`: Fill a byte mask on an RGBA16 surface. Radius ranges from 1 through 16. At least one pixel must remain unmasked.
- `public static void Morphology(Span<byte> rgba, int width, int height, MorphologyOperation operation, int radius = 1, bool alphaOnly = false)`: Filter RGB independently, preserving alpha, or filter only alpha. Radius zero is identity.
- `public static void Morphology(Span<ushort> rgba, int width, int height, MorphologyOperation operation, int radius = 1, bool alphaOnly = false)`: Filter RGBA16 in place with a square neighbourhood. The optional alpha-only mode preserves RGB.

## ImageBlock16

```csharp
public delegate void ImageBlock16(Span<ushort> rgba, int width, int firstRow, int rowCount)
```

Transform consecutive straight RGBA16 rows in place. The first row is zero-based in the input image.

## ImageBlock8

```csharp
public delegate void ImageBlock8(Span<byte> rgba, int width, int firstRow, int rowCount)
```

Transform consecutive straight RGBA8 rows in place. The first row is zero-based in the input image.

## ImageComparison

```csharp
public struct ImageComparison : IEquatable<ImageComparison>
```

Errors in sample units, number of differing pixels, PSNR in dB and mean luma SSIM.

- `public ImageComparison(double MeanSquaredError, double MeanAbsoluteError, int MaximumDifference, int DifferentPixels, double Psnr, double Ssim)`: Errors in sample units, number of differing pixels, PSNR in dB and mean luma SSIM.
- `public int DifferentPixels { get; init; }`
- `public int MaximumDifference { get; init; }`
- `public double MeanAbsoluteError { get; init; }`
- `public double MeanSquaredError { get; init; }`
- `public double Psnr { get; init; }`
- `public double Ssim { get; init; }`

## ImageCorner

```csharp
public struct ImageCorner : IEquatable<ImageCorner>
```

Pixel coordinates and the normalized minimum eigenvalue of the local gradient tensor.

- `public ImageCorner(int X, int Y, double Score)`: Pixel coordinates and the normalized minimum eigenvalue of the local gradient tensor.
- `public double Score { get; init; }`
- `public int X { get; init; }`
- `public int Y { get; init; }`

## ImageLine

```csharp
public struct ImageLine : IEquatable<ImageLine>
```

A line x cos(angle) + y sin(angle) = distance, in pixel coordinates. The normal angle is clockwise in [0,180).

- `public ImageLine(double AngleDegrees, double Distance, int Votes)`: A line x cos(angle) + y sin(angle) = distance, in pixel coordinates. The normal angle is clockwise in [0,180).
- `public double AngleDegrees { get; init; }`
- `public double Distance { get; init; }`
- `public int Votes { get; init; }`

## ImagePipeline8

```csharp
public sealed class ImagePipeline8
```

Reusable RGBA8 point operations. Configure before sharing. Each stage rounds exactly as a separate call, then one lookup pass applies the entire chain.

- `public ImagePipeline8()`: Start with the identity mapping.
- `public ImagePipeline8 AlterChannels(short red, short green, short blue)`: Add saturated RGB offsets.
- `public void Apply(RgbaImage image)`: Update an existing image in place.
- `public void Apply(Span<byte> rgba)`: Apply in place, preserving straight alpha and hidden colours.
- `public void Apply(Span<byte> rgba, int width, int firstRow, int rowCount)`: Apply to a streaming block in place without retaining its storage.
- `public ImagePipeline8 Curves(ReadOnlySpan<CurvePoint> points, PhotoChannel channel = 0)`: Apply a shape-preserving curve.
- `public ImagePipeline8 Exposure(double stops)`: Apply a linear-light exposure gain.
- `public ImagePipeline8 Invert()`: Invert all colour channels.
- `public ImagePipeline8 Levels(byte black, byte white, double gamma = 1, PhotoChannel channel = 0)`: Adjust levels and gamma for one or all colour channels.
- `public ImagePipeline8 Temperature(double amount)`: Adjust the red and blue gains.
- `public ImagePipeline8 WhiteBalance(Rgb neutral)`: Balance from a fixed neutral sample.

## ImageStreaming

```csharp
public static class ImageStreaming
```

Forward-only image processing with reusable blocks. Caller-owned streams stay open, including on failure.

- `public static void TransformJpeg8(Stream input, Stream output, ImageBlock8 transform = null, int quality = 95, ImageDecodeLimits limits = null)`: Transcode one sequential JPEG scan to baseline RGB JPEG. Bands contain 8 or 16 rows except at the bottom. Metadata is discarded. Input may be buffered past the end marker.
- `public static void TransformPng16(Stream input, Stream output, ImageBlock16 transform = null, int blockRows = 8, ImageDecodeLimits limits = null)`: Process a non-interlaced RGBA16 PNG without rounding or changing byte order in the file. A late error can leave incomplete output.
- `public static void TransformPng8(Stream input, Stream output, ImageBlock8 transform = null, int blockRows = 8, ImageDecodeLimits limits = null)`: Process a non-interlaced RGBA8 PNG and write a new losslessly compressed PNG. A late error can leave incomplete output.
- `public static void TransformRaw16(Stream input, Stream output, int width, int height, ImageBlock16 transform = null, int blockRows = 8)`: Process a tightly packed little-endian RGBA16 raster. The callback sees native ushort samples.
- `public static void TransformRaw8(Stream input, Stream output, int width, int height, ImageBlock8 transform = null, int blockRows = 8)`: Process a tightly packed RGBA8 raster. The stream cursor stops immediately after the final row.
- `public static void TransformTiff16(Stream input, Stream output, ImageBlock16 transform = null, int blockRows = 8, ImageDecodeLimits limits = null)`: Transcode one uncompressed, strip-based RGB or straight RGBA TIFF from seekable input to RGBA16 TIFF.
- `public static void TransformTiff8(Stream input, Stream output, ImageBlock8 transform = null, int blockRows = 8, ImageDecodeLimits limits = null)`: Transcode one uncompressed, strip-based RGB or straight RGBA TIFF from seekable input to RGBA8 TIFF.
- `public static void TransformWebP8(Stream input, Stream output, ImageBlock8 transform = null, int blockRows = 8, ImageDecodeLimits limits = null, Stream scratch = null)`: Transcode the static VP8L subset. Without scratch, use fixed literal codes for forward-only lossless output. An independent, seekable read/write scratch stream enables byte-identical adaptive compression and stores four bytes per pixel from its current position.

## MorphologyOperation

```csharp
public enum MorphologyOperation
```

Extrema over a square neighbourhood, clipped at the image boundary.

- `Close = 3`: Dilate, then erode.
- `Dilate = 1`: Maximum.
- `Erode = 0`: Minimum.
- `Open = 2`: Erode, then dilate.
