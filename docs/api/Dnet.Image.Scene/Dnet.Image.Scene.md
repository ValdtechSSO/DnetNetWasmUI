# Dnet.Image.Scene

Assembly `Dnet.Image.Scene`. [Index](../README.md)

## ImageScene

```csharp
public sealed class ImageScene
```

Immutable drawing snapshot. Replay it repeatedly without retaining the recorder or a destination.

- `public int Count { get; }`: Number of drawing operations, excluding state changes.
- `public int Height { get; }`: Logical height.
- `public int Width { get; }`: Logical width.
- `public RgbaImage Render()`: Rasterize into an independent transparent RGBA8 surface at the recorded size.
- `public RgbaImage Render(int width, int height)`: Rasterize into a new viewport with centred aspect fit.
- `public void Replay(DrawingCanvas canvas)`: Replay on top of a canvas, preserving its original transformation and clip.

## ScenePaint

```csharp
public sealed class ScenePaint
```

Immutable solid or gradient paint for recorded paths.

- `public static ScenePaint Linear(double x1, double y1, double x2, double y2, params GradientStop[] stops)`: Linear gradient in user coordinates.
- `public static ScenePaint Radial(double x, double y, double radius, params GradientStop[] stops)`: Radial gradient centred at x,y.
- `public static ScenePaint Solid(Rgba colour)`: Uniform straight-alpha colour.
- `public ScenePaint Transform(SceneTransform matrix)`: Return a paint with an additional gradient-to-user transformation.
- `public static ScenePaint operator Implicit(Rgba colour)`: Use a colour as a solid paint.

## SceneRecorder

```csharp
public sealed class SceneRecorder
```

Record paths, images, nested scenes and graphics state. Finish produces an independent snapshot.

- `public SceneRecorder(int width, int height)`: Start a recording at the specified logical size.
- `public int Height { get; }`: Logical height.
- `public int Width { get; }`: Logical width.
- `public void ClipPath(string data, FillRule rule = 0)`: Intersect with an SVG path under the current transformation.
- `public void DrawImage(RgbaImage image, double x = 0, double y = 0)`: Record an independent copy of a raster image.
- `public void DrawPath(string data, double width, ScenePaint paint)`: Stroke an SVG path with round joins and caps.
- `public void DrawScene(ImageScene scene)`: Embed a scene under the current transform and clip, reusing its immutable geometry.
- `public void DrawText(string text, double x, double baseline, float fontSize, Rgba colour, FontFace font = null, string family = "Roboto", TextDirection direction = 0)`: Record a single line of selectable text at a baseline in user units. The family name is used in SVG export.
- `public void FillEllipse(double x, double y, double rx, double ry, ScenePaint paint)`: Fill an ellipse with positive radii.
- `public void FillPath(string data, ScenePaint paint, FillRule rule = 0)`: Fill an SVG path with a solid colour or gradient.
- `public void FillRectangle(double x, double y, double width, double height, ScenePaint paint)`: Fill a rectangle.
- `public ImageScene Finish()`: Freeze all commands recorded so far. The recorder can continue recording.
- `public void Restore()`: Pop the most recently saved state.
- `public void Rotate(double degrees)`: Rotate clockwise in degrees around the current origin.
- `public void Save()`: Push the current affine map and clipping paths.
- `public void Scale(double x, double y)`: Scale both axes by nonzero factors.
- `public void Transform(SceneTransform transform)`: Postmultiply the current transformation.
- `public void Translate(double x, double y)`: Translate in user units.

## SceneTransform

```csharp
public struct SceneTransform : IEquatable<SceneTransform>
```

Affine map (ax + cy + e, bx + dy + f) in user coordinates.

- `public SceneTransform(double A, double B, double C, double D, double E, double F)`: Affine map (ax + cy + e, bx + dy + f) in user coordinates.
- `public double A { get; init; }`
- `public double B { get; init; }`
- `public double C { get; init; }`
- `public double D { get; init; }`
- `public double E { get; init; }`
- `public double F { get; init; }`
- `public static SceneTransform Identity { get; }`: Identity map.
- `public SceneTransform Append(SceneTransform m)`: Postmultiply by the supplied transformation.
- `public SceneTransform Inverse()`: Return the inverse, rejecting singular or non-finite transforms.
- `public DrawingPoint Map(double x, double y)`: Apply this map to a point.
