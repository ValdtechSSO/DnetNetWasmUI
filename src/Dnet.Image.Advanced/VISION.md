# Image restoration and page analysis

These operations live in the optional `Dnet.Image.Advanced` package. They take exactly
`4 * width * height` straight-alpha RGBA samples in row-major order. Pass
`Span<byte>` for 8-bit channels or `Span<ushort>` for 16-bit channels. Both dimensions
must be positive. The read-only operations accept `ReadOnlySpan<T>` and leave the
input unchanged. Filtering uses the supplied RGB values without colour conversion.

## Restore a scan

```csharp
using Dnet.Image.Advanced;

static void Restore(Span<ushort> pixels, int width, int height, ReadOnlySpan<byte> scratches)
{
    AdvancedImage.Inpaint(pixels, width, height, scratches, radius: 3);
    AdvancedImage.BilateralFilter(pixels, width, height, radius: 2, spatialSigma: 1.5, rangeSigma: .08);
    AdvancedImage.Deconvolve(pixels, width, height, sigma: 1.2, iterations: 5);
}
```

All three methods edit the buffer in place. Choose the operations that match the damage.

- **Inpaint** takes one mask byte per pixel. Zero keeps a pixel and any other value
  marks a hole. At least one pixel must remain. The fill proceeds inward one
  four-connected layer at a time. Each replacement averages known pixels inside
  the radius (1–16 pixels) with inverse squared distance weights and premultiplied
  alpha. Results from a layer become available together. This smooth fill works
  best on small blemishes and cannot infer missing textures.
- **BilateralFilter** reduces noise while retaining colour boundaries. The square
  window has a radius of 1–16 pixels. Both sigmas must be finite and positive.
  Spatial distance is measured in pixels and colour distance is Euclidean in RGB
  with each channel normalized to [0, 1]. Smaller range sigma protects more
  edges. The filter weights neighbours by alpha and clips the window at borders.
  It interpolates a table for the colour Gaussian, skipping exponents below −36.
- **Deconvolve** applies 1–32 Richardson–Lucy iterations per channel. Model the
  point spread as a Gaussian with a sigma of 0.1–8 pixels and a radius of
  `ceil(3 * sigma)`. The separable blur reflects at pixel boundaries and uses
  alpha-weighted data normalized by blurred coverage. Start with a low iteration
  count. Excessive iteration or an incorrect blur model can amplify noise and
  produce halos.

The two filters preserve alpha and leave fully transparent pixels unchanged.
Inpainting replaces all four samples in masked pixels.

## Measure and correct geometry

```csharp
using Dnet.Image.Advanced;

static (double Skew, ImageLine[] Lines, ImageCorner[] Corners) Analyse(
    Span<byte> pixels, int width, int height)
{
    double skew = AdvancedImage.Deskew(pixels, width, height);
    var lines = AdvancedImage.DetectLines(pixels, width, height, maxLines: 32);
    var corners = AdvancedImage.DetectCorners(pixels, width, height, maxCorners: 128);
    return (skew, lines, corners);
}
```

Coordinates start at the top left with positive Y downwards. Analysis uses
luminance composited over white and Sobel gradients on interior pixels. The
limits are 32,768 pixels per side and 67,108,864 pixels in total.

- **EstimateSkew** reports clockwise degrees for nearly horizontal rules or text.
  The search covers ±`maxDegrees` (default 15°, allowed 0.1°–45°) at 0.5° steps,
  refined to 0.1° near the strongest projection. Opposite gradient polarities
  vote separately. Weak evidence or a gain of 5% or less over zero returns zero.
  This method assumes a dominant text direction and does not correct perspective.
- **Deskew** returns the same estimate and rotates the supplied pixels by the
  opposite angle about the centre. It preserves dimensions, clips excess content
  and uses premultiplied bilinear interpolation with a transparent exterior.
  A zero estimate leaves every sample untouched.
- **DetectLines** returns up to `maxLines` (0–256, default 32) Hough peaks,
  strongest first. `ImageLine.AngleDegrees` is the clockwise **normal** angle in
  [0°, 180°), so a vertical line has a zero-degree normal. Its equation is
  `x cos(θ) + y sin(θ) = Distance`. Distance can be negative. The angle step is
  1° and the distance step is `ceil(diagonal / 4096)` pixels. The default
  `minVotes = 0` uses the greater of four votes and one third of the strongest
  vote count rounded up. A positive value sets an absolute threshold.
- **DetectCorners** returns Shi–Tomasi peaks in descending score order. The
  score is the smaller eigenvalue of the normalized 3×3 gradient tensor. The
  threshold is `quality` times the best score (default 0.01, allowed (0, 1]).
  `minDistance` controls Euclidean spacing in pixels (1–32,768, default 5).
  `maxCorners` ranges from 0 to 4,096 and defaults to 128.

Skew and line detection use deterministic reservoir sampling, capped at 32,768
and 65,536 edge pixels respectively. `ImageLine.Votes` counts sampled edge
pixels. A detected line represents an infinite line, with no endpoint estimates.

## Working memory

The estimates below exclude the input, returned arrays and runtime bookkeeping.
Let `N` be the pixel count, `W` the width, `H` the height and `r` the radius.

| Operation | Main temporary storage |
| --- | --- |
| Inpaint | One state byte per pixel plus four queue bytes per masked pixel. RGBA8 uses eight additional bytes per masked pixel to retain full precision until the last layer has been filled. |
| BilateralFilter | Both depths use up to `min(H, r + 1)` RGBA16 rows and spatial weights. The process shares a 72 KiB Gaussian table. |
| Deconvolve | Two 4N-byte float planes, plus one if any alpha is below full coverage. The separable blur retains `min(H, 2r + 1)` rows of W floats. Both depths use the same scratch space across channels and iterations. |
| EstimateSkew | Three luminance rows, sampled edges and projection buffers proportional to W + H. |
| Deskew | Estimation buffers plus an 8N-byte source copy when rotation is needed. RGBA8 uses one additional RGBA16 output row. |
| DetectLines | Three luminance rows, sampled edges, up to 180 × 8,193 integer vote bins and a list of local peaks. |
| DetectCorners | Three rows each of luminance, gradient tensors and scores, plus a list of local peaks. |

The line and corner limits cap returned features. The peak lists grow with the number
of candidates before spacing and output limits are applied. Large, highly textured
surfaces may therefore consume more memory than plain scans.

## Verification

Run the focused tests from the repository root.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~ImageVisionTests
```

Cases cover a direct Gaussian bilateral reference, a known blurred signal, scratch
masks, transparent input, measured angles, signed line distances, corner coordinates,
cross-depth rounding and scratch allocations for all three restoration methods. The allocation tests
measure .NET managed allocations on the test thread, separate from browser memory.
