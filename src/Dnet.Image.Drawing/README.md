# Dnet.Image.Drawing

An optional C# drawing surface for .NET 10 and NetWasm. The only package dependency is Dnet.Image.

```csharp
using Dnet.Image;
using Dnet.Image.Drawing;

var canvas = new DrawingCanvas(640, 360);
var sky = DrawingBrush.Linear(0, 0, 0, 360,
    new(0, new Rgba(45, 50, 121, 255)),
    new(1, new Rgba(255, 195, 115, 255)));
canvas.FillRoundedRectangle(0, 0, 640, 360, 32, sky);

canvas.Save();
canvas.ClipPath(DrawingPath.ParseSvg("M32 32 H608 V328 H32 Z"));
canvas.Translate(320, 180);
canvas.FillEllipse(0, 0, 64, 64, new Rgba(255, 249, 216, 255));
var ridge = new DrawingPath().MoveTo(-320, 12).QuadraticTo(-200, -92, 0, 28)
    .CubicTo(95, 80, 225, -44, 320, -10).LineTo(320, 180).LineTo(-320, 180);
canvas.FillPath(ridge, new Rgba(49, 48, 92, 255));
canvas.Restore();

byte[] png = canvas.Snapshot().GetBytes();
```

## Coordinates and paths

The origin is the upper left pixel edge. Positive Y points down. Transforms postmultiply the current matrix. Angles are in degrees. Translate before rotating to choose the centre of rotation. Save and Restore track the transform and clip. Pixels survive Restore.

`DrawingPath.ParseSvg` accepts [SVG path data](https://www.w3.org/TR/SVG2/paths.html#PathData) from the `d` attribute. It supports M, L, H, V, Q, T, C, S, A and Z, their relative forms, repeated arguments and decimal exponents. The parser reads up to 17 significant decimal digits. XML documents, styles and external resources are outside its scope. Arcs follow the [SVG endpoint conversion](https://www.w3.org/TR/SVG2/implnote.html#ArcConversionEndpointToCenter).

FillPath and ClipPath close open contours implicitly and use nonzero winding by default. Pass `FillRule.EvenOdd` for alternating holes. DrawPath uses round joins and caps. Call Close for an explicit closing stroke. Curves are flattened in user units before transformation. Large magnification may reveal straight segments. Each path and expanded stroke outline is limited to 262,144 points. Split complex drawings into smaller paths if needed.

## Brushes and compositing

- Pass an RGBA colour directly or create a linear, radial or repeating image brush. Gradient offsets increase strictly within [0, 1]. Colours extend beyond the end stops and interpolate in premultiplied encoded RGB. Pattern copies the tile.
- Paths default to a 4 × 4 coverage grid. Set `canvas.HighPrecisionCoverage = true` before filling or clipping to use 16 vertical samples with 1/256-pixel horizontal steps. The setting is canvas-wide and independent of the transform stack. Untransformed solid circles and lines retain their one-pixel coverage ramp. Brushes, images and layers use pixel centres. Image sampling is nearest neighbour.
- DrawImage and DrawLayer blend source-over on straight RGBA pixels. Each snapshot owns its pixels. The canvas also copies the input when constructed from a RgbaImage.
- ClipPath freezes the transformed shape in canvas coordinates. ClipMask multiplies the current clip by the alpha of a canvas-sized image. Both affect subsequent draws. ResetClip restores the whole surface.
- DrawLayer combines a layer's alpha with opacity and an optional layer-sized alpha mask before compositing. DrawShadow draws only the tinted, box-blurred alpha of the source at the supplied position. Draw the original separately.

```csharp
var layer = new DrawingCanvas(120, 80);
layer.FillRoundedRectangle(0, 0, 120, 80, 12, new Rgba(245, 180, 90, 255));
var mask = new DrawingCanvas(120, 80);
mask.FillEllipse(60, 40, 54, 36, new Rgba(255, 255, 255, 255));
canvas.DrawShadow(layer.Snapshot(), 36, 40, 6, new Rgba(0, 0, 0, 110));
canvas.DrawLayer(layer, 32, 32, opacity: .8, mask: mask.Snapshot());
```

## Drawing on RGBA16

`DrawingCanvas.Create16(width, height, samples)` copies a full interleaved RGBA16 surface. Omit the samples to start transparent. The same paths, transforms, clips and fill rules work at either depth. Colours are straight alpha. Gradients interpolate in premultiplied space, and source-over uses 64-bit intermediates. Compositing operates in the supplied channel space. Convert colour spaces before mixing layers.

```csharp
var surface = DrawingCanvas.Create16(480, 240);
var paint = DrawingBrush.Linear16(0, 0, 480, 0,
    new(0, new Rgba64(109, 3509, 65331)), new(1, new Rgba64(55917, 3321, 237)));
surface.FillRoundedRectangle(0, 0, 480, 240, 14, paint);
surface.DrawLine(8, 8, 472, 232, 3, new Rgba64(65013, 64211, 63003, 45321));
ushort[] snapshot = surface.Snapshot16();
```

`Pixels16` borrows the writable buffer. It is suitable for `TextLayout.Draw16` from the Typography package. `Snapshot16` always returns an independent copy. `Snapshot` rounds the result to RGBA8. `ClipMask16` takes one opacity sample per destination pixel. The optional mask of `DrawImage16` takes one sample per source pixel. `DrawLayer` accepts both depths and `DrawShadow16` uses the full alpha precision of the supplied layer. Both coverage modes work at either channel depth.
