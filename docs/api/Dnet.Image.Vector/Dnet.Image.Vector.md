# Dnet.Image.Vector

Assembly `Dnet.Image.Vector`. [Index](../README.md)

## SvgDocument

```csharp
public sealed class SvgDocument
```

A static SVG scene. Import supported shapes, add paths, export SVG or rasterize onto an RGBA8 surface.

- `public SvgDocument(int width, int height)`: Create an empty document with a transparent background.
- `public int Height { get; }`: Default output height in pixels.
- `public int Width { get; }`: Default output width in pixels.
- `public void AddPath(string data, Rgba? fill, Rgba? stroke = null, double strokeWidth = 1, FillRule rule = 0)`: Add SVG path data in viewBox coordinates. Pass null for no fill or no stroke.
- `public static SvgDocument FromImage(RgbaImage image)`: Snapshot an image as a PNG background. Subsequent paths remain vector geometry.
- `public static SvgDocument Parse(string svg)`: Read a bounded static SVG. External references, scripting, DTDs and unsupported elements are rejected.
- `public RgbaImage Render()`: Rasterize at the document's default size.
- `public RgbaImage Render(int width, int height)`: Rasterize at a new resolution, centring the viewBox and preserving its aspect ratio.
- `public string ToSvg()`: Serialize normalized SVG with independent paths, solid paints and an optional embedded PNG.
