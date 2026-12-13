# Dnet.Image.Advanced

Optional .NET 10 image processing in C# for desktop and NetWasm. The only package
dependency is Dnet.Image. The algorithms work on tightly packed straight-alpha RGBA
pixels, supplied as `Span<byte>` or `Span<ushort>`. The length must be exactly
`4 * width * height`. Filters modify their input. Copy a source frame if you need it
again. Values are interpreted in the supplied colour space.

## Correct contrast and compare the result

```csharp
using Dnet.Image.Advanced;

static ImageComparison Enhance(ReadOnlySpan<ushort> input, Span<ushort> result, int width, int height)
{
    input.CopyTo(result);
    AdvancedImage.Clahe(result, width, height, tileSize: 64, clipLimit: 2);
    return AdvancedImage.Compare(input, result, width, height);
}
```

- `EqualizeHistogram` uses the full 256 or 65,536 luma bins and subtracts the
  first nonempty cumulative count. Uniform images are unchanged.
- `Clahe` clips each tile histogram at a multiple of the mean bin count, with a
  minimum of one. Excess counts are spread evenly, including the remainder.
  It interpolates the luma correction across tile centres and bin boundaries.
  Tile sizes range from 8 through 4096 pixels and clip limits from 1 through 65536.
  RGBA8 uses 256 bins. RGBA16 uses 256 for tiles smaller than 32, 1024 below 64
  and 4096 otherwise. A single occupied bin gives an identity map. The algorithm
  retains two rows of tile maps, regardless of image height.
- Both operations compute encoded Rec. 709 luma, exclude fully transparent
  pixels, add the same correction to each RGB channel and clamp to the sample
  range. Alpha and colours under zero alpha stay unchanged. Saturated colours
  can clip at the limits.

`Compare` reports the number of differing pixels, maximum absolute difference,
mean absolute error, mean squared error, PSNR in decibels and mean SSIM.
Errors cover RGB by default, including RGB under zero alpha. Set `includeAlpha`
for RGBA errors and PSNR. Peak is 255 or 65535. Exact matches give positive
infinity for PSNR. SSIM always uses encoded Rec. 709 luma, population moments,
K1 = 0.01, K2 = 0.03 and valid 11 × 11 Gaussian windows with σ = 1.5. Smaller
images use the largest odd square that fits. SSIM retains at most eleven
filtered rows plus one input row. Colour profiles must already agree. To assess
visual differences on a background, composite both inputs onto it first.

## Edit a mask

```csharp
using Dnet.Image.Advanced;

static void CloseSmallHoles(Span<byte> pixels, int width, int height)
{
    AdvancedImage.Morphology(pixels, width, height,
        MorphologyOperation.Close, radius: 2, alphaOnly: true);
}
```

`Erode`, `Dilate`, `Open` and `Close` operate independently on the three RGB
channels by default. Alpha-only mode leaves all RGB values unchanged. The
square neighbourhood includes the centre and is clipped at image edges.
A radius of zero leaves the pixels unchanged. Two separable passes use
a monotonic queue with six bytes of scratch storage per pixel of the longer
dimension, independent of radius.

## Restoration, analysis and streaming

See [image restoration and page analysis](VISION.md) for inpainting, bilateral
filtering, Richardson–Lucy deconvolution, deskew, lines and corners. See
[streaming](STREAMING.md) for fused RGBA8 adjustments and block processing of raw RGBA,
PNG, sequential JPEG, static VP8L and uncompressed TIFF, including stream and format limits.
Block callbacks are suitable for independent pixel transforms. Filters with
neighbourhoods need neighbouring rows across block boundaries. Global statistics
require a separate pass.

## Verification

From the repository root, run `dotnet test tests/Dnet.NetWasm.UnitTests -c Release
--filter FullyQualifiedName~Image`. Run `tools/e2e/image-extensions/run.sh` to
compare desktop and AOT output on Chromium and WebKit. The optional precision
page in DnetImageLab has an Advanced group with a tilted scan and local file input.
