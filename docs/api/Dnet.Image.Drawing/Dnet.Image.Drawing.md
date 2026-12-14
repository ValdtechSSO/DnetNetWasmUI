# Dnet.Image.Drawing

Assembly `Dnet.Image.Drawing`. [Index](../README.md)

## DrawingBrush

```csharp
public sealed class DrawingBrush
```

Immutable fill or stroke sampled at pixel centres in user coordinates.

- `public static DrawingBrush Linear(double x1, double y1, double x2, double y2, params GradientStop[] stops)`: Project onto the gradient axis and extend the endpoint colours.
- `public static DrawingBrush Linear16(double x1, double y1, double x2, double y2, params GradientStop16[] stops)`: Interpolate full-precision colours in premultiplied space along a line.
- `public static DrawingBrush Pattern(RgbaImage tile, int offsetX = 0, int offsetY = 0)`: Repeat a private copy of an image in both directions with nearest-neighbour sampling.
- `public static DrawingBrush Pattern16(DrawingCanvas tile, int offsetX = 0, int offsetY = 0)`: Tile an independent, full-precision canvas snapshot.
- `public static DrawingBrush Radial(double x, double y, double radius, params GradientStop[] stops)`: Interpolate from the centre to a positive radius.
- `public static DrawingBrush Radial16(double x, double y, double radius, params GradientStop16[] stops)`: Interpolate full-precision colours along a radius.
- `public static DrawingBrush Solid(Rgba colour)`: Create a solid colour brush.
- `public static DrawingBrush Solid16(Rgba64 colour)`: Create a full-precision solid fill.
- `public static DrawingBrush operator Implicit(Rgba colour)`: Use a colour wherever a brush is accepted.
- `public static DrawingBrush operator Implicit(Rgba64 colour)`: Use an RGBA16 colour wherever a brush is accepted.

## DrawingCanvas

```csharp
public sealed class DrawingCanvas
```

A mutable RGBA drawing surface. Shapes and images use source-over compositing and clip to the canvas.

- `public DrawingCanvas(RgbaImage source)`: Copy an existing image into a new canvas.
- `public DrawingCanvas(int width, int height)`: Create a transparent canvas.
- `public int Height { get; }`: Height in pixels.
- `public bool HighPrecisionCoverage { get; set; }`: Use 16 scanlines and 1/256-pixel horizontal coverage for paths and clips. The default is the original 4 × 4 sampling grid. This setting applies to subsequent paths.
- `public bool Is16Bit { get; }`: True when the backing surface has 16 bits per channel.
- `public Span<ushort> Pixels16 { get; }`: Borrow the writable RGBA16 surface for compositing, including typography.
- `public int Width { get; }`: Width in pixels.
- `public void ClipMask(RgbaImage mask)`: Intersect the clip with the alpha channel of a canvas-sized mask in device coordinates.
- `public void ClipMask16(ReadOnlySpan<ushort> alpha)`: Intersect with a canvas-sized, single-channel 16-bit opacity mask.
- `public void ClipPath(DrawingPath path, FillRule rule = 0)`: Intersect the clip with a path evaluated under the current transform.
- `public static DrawingCanvas Create16(int width, int height, ReadOnlySpan<ushort> source = null)`: Create an RGBA16 surface, optionally copying a complete interleaved buffer.
- `public void DrawImage(RgbaImage source, int x, int y)`: Draw a clipped copy of another image with its top left corner at (x, y).
- `public void DrawImage16(ReadOnlySpan<ushort> rgba, int width, int height, int x, int y, double opacity = 1, ReadOnlySpan<ushort> mask = null)`: Composite RGBA16 pixels with optional single-channel opacity mask in source coordinates.
- `public void DrawLayer(DrawingCanvas layer, int x = 0, int y = 0, double opacity = 1, RgbaImage mask = null)`: Composite a layer with opacity from zero to one and an optional layer-sized alpha mask.
- `public void DrawLine(double x1, double y1, double x2, double y2, double width, DrawingBrush brush)`: Draw a line with a full-precision brush and round caps.
- `public void DrawLine(double x1, double y1, double x2, double y2, double width, Rgba colour)`: Draw an antialiased line with round end caps and a positive width in pixels.
- `public void DrawPath(DrawingPath path, double width, DrawingBrush brush)`: Stroke a path in user units with round caps and joins. Overlaps composite once.
- `public void DrawShadow(RgbaImage source, int x, int y, int blurRadius, Rgba colour)`: Draw just the tinted shadow of an image at (x, y) using a separable box blur in user units.
- `public void DrawShadow16(DrawingCanvas source, int x, int y, int blurRadius, Rgba64 colour)`: Blur the full-precision alpha of a layer and draw its tinted shadow without painting the layer.
- `public void FillCircle(double x, double y, double radius, DrawingBrush brush)`: Fill a circle with any full-precision brush.
- `public void FillCircle(double x, double y, double radius, Rgba colour)`: Fill an antialiased circle. Coordinates are measured from the top left pixel edge.
- `public void FillEllipse(double x, double y, double rx, double ry, DrawingBrush brush)`: Fill an ellipse with positive horizontal and vertical radii.
- `public void FillPath(DrawingPath path, DrawingBrush brush, FillRule rule = 0)`: Fill all contours together, implicitly closing open contours.
- `public void FillPolygon(ReadOnlySpan<DrawingPoint> vertices, DrawingBrush brush, FillRule rule = 0)`: Fill a closed polygon with at least three vertices.
- `public void FillRectangle(double x, double y, double width, double height, DrawingBrush brush)`: Fill a rectangle with a brush.
- `public void FillRectangle(int x, int y, int width, int height, Rgba colour)`: Fill an axis-aligned rectangle specified by its top left corner and size.
- `public void FillRoundedRectangle(double x, double y, double width, double height, double radius, DrawingBrush brush)`: Fill a rectangle with circular corners, clamping the radius to half the shortest side.
- `public void ResetClip()`: Allow drawing anywhere on the canvas.
- `public void ResetTransform()`: Reset the transform to the identity without changing the current clip.
- `public void Restore()`: Restore the most recently saved transform and clipping region.
- `public void Rotate(double degrees)`: Rotate clockwise in degrees about the current origin.
- `public void Save()`: Save the current transform and clipping region. Drawing operations still modify the canvas.
- `public void Scale(double x, double y)`: Scale by nonzero horizontal and vertical factors.
- `public RgbaImage Snapshot()`: Return an independent copy of the current canvas.
- `public ushort[] Snapshot16()`: Copy all channels at 16 bits, expanding an 8-bit surface when necessary.
- `public void Transform(double a, double b, double c, double d, double e, double f)`: Postmultiply by an invertible affine map (ax + cy + e, bx + dy + f).
- `public void Translate(double x, double y)`: Translate in user units.

## DrawingPath

```csharp
public sealed class DrawingPath
```

Reusable path of line segments, curves and elliptical arcs. Coordinates are in user units.

- `public DrawingPath()`
- `public DrawingPath ArcTo(double rx, double ry, double rotation, bool largeArc, bool sweep, double x, double y)`: Append an SVG endpoint arc with axis rotation in degrees.
- `public DrawingPath Close()`: Return to the first point of the current contour.
- `public DrawingPath CubicTo(double cx1, double cy1, double cx2, double cy2, double x, double y)`: Add a cubic Bézier with two control points.
- `public DrawingPath LineTo(double x, double y)`: Append a straight segment.
- `public DrawingPath MoveTo(double x, double y)`: Start a new contour at the specified point.
- `public static DrawingPath ParseSvg(string data)`: Parse SVG path data (the d attribute), including relative commands, arcs and smooth curves.
- `public DrawingPath QuadraticTo(double cx, double cy, double x, double y)`: Add a quadratic Bézier with one control point.

## DrawingPoint

```csharp
public struct DrawingPoint : IEquatable<DrawingPoint>
```

A point in canvas user coordinates.

- `public DrawingPoint(double X, double Y)`: A point in canvas user coordinates.
- `public double X { get; init; }`
- `public double Y { get; init; }`

## FillRule

```csharp
public enum FillRule
```

How overlapping contours determine the filled area.

- `EvenOdd = 1`: Fill wherever the number of boundary crossings is odd.
- `NonZero = 0`: Fill wherever the signed winding count is nonzero.

## GradientStop

```csharp
public struct GradientStop : IEquatable<GradientStop>
```

A colour at a normalized position along a gradient.

- `public GradientStop(double Offset, Rgba Colour)`: A colour at a normalized position along a gradient.
- `public Rgba Colour { get; init; }`
- `public double Offset { get; init; }`

## GradientStop16

```csharp
public struct GradientStop16 : IEquatable<GradientStop16>
```

A full-precision colour at a normalized position along a gradient.

- `public GradientStop16(double Offset, Rgba64 Colour)`: A full-precision colour at a normalized position along a gradient.
- `public Rgba64 Colour { get; init; }`
- `public double Offset { get; init; }`
