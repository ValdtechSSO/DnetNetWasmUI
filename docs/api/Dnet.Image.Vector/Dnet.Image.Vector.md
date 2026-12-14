# Dnet.Image.Vector

Assembly `Dnet.Image.Vector`. [Index](../README.md)

## PathBoolean

```csharp
public static class PathBoolean
```

Boolean operations on filled SVG geometry, using the same curve flattening as Drawing.

- `public static string Combine(string first, string second, PathOperation operation, FillRule rule = 0)`: Return SVG path data for a fill. Empty results use a move with no segments.
- `public static string CombineContours(string first, string second, PathOperation operation, FillRule rule = 0)`: Build closed, strokeable SVG contours. Retain cubic segments and approximate elliptical arcs with cubics. Throws for ambiguous or over-budget geometry. Use Combine for fill-only trapezoids.

## PathMeasure

```csharp
public sealed class PathMeasure
```

Arc-length queries on SVG subpaths using the drawing engine's adaptive curve subdivision.

- `public PathMeasure(string data)`: Measure a path in user units.
- `public double Length { get; }`: Total length including closing segments, excluding moves.
- `public (DrawingPoint, DrawingPoint) Sample(double distance)`: Return the point and unit tangent at a distance clamped to this path.

## PathOperation

```csharp
public enum PathOperation
```

Set operation between two filled paths.

- `Difference = 2`: First path outside the second.
- `Intersection = 1`: Both paths.
- `Union = 0`: Either path.
- `Xor = 3`: Exactly one path.

## SvgDocument

```csharp
public sealed class SvgDocument
```

Import and export static SVG or compile it to a reusable drawing scene.

- `public SvgDocument(int width, int height)`: Create an empty document with a transparent background.
- `public int Height { get; }`: Default output height in pixels.
- `public int Width { get; }`: Default output width in pixels.
- `public void AddPath(string data, Rgba? fill, Rgba? stroke = null, double strokeWidth = 1, FillRule rule = 0)`: Add SVG path data in viewBox coordinates. Pass null for no fill or no stroke.
- `public static SvgDocument FromImage(RgbaImage image)`: Snapshot an image as a PNG background.
- `public static SvgDocument FromScene(ImageScene scene)`: Export recorded geometry, clips, gradients and embedded images as SVG primitives.
- `public static SvgDocument Parse(string svg)`: Read bounded, static SVG. DTDs, scripts and external resources are disabled.
- `public void RegisterFont(string family, FontFace font)`: Register a local TrueType face by CSS family name for subsequent text rendering.
- `public RgbaImage Render()`: Rasterize at the document's default size.
- `public RgbaImage Render(int width, int height)`: Rasterize at a new resolution, centring the viewBox and preserving its aspect ratio.
- `public ImageScene ToScene()`: Compile to an immutable scene at the document size. Isolated effects become raster layers.
- `public string ToSvg()`: Serialize a standalone SVG with resolved CSS and local definitions.
