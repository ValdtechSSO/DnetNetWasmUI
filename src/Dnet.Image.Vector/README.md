# Dnet.Image.Vector

Import static SVG, rasterize onto RGBA8 surfaces and export SVG on .NET 10 or NetWasm. The package references Dnet.Image and Dnet.Image.Drawing. It requires no browser DOM.

```csharp
using Dnet.Image;
using Dnet.Image.Vector;

var scene = SvgDocument.Parse("""
    <svg viewBox="0 0 64 64">
      <circle cx="32" cy="32" r="30" fill="#192636"/>
    </svg>
    """);
scene.AddPath("M16 32L28 44L48 20", null, new Rgba(255, 255, 255, 255), 4);
RgbaImage preview = scene.Render(256, 256);
string svg = scene.ToSvg();
```

Use `new SvgDocument(width, height)` for a blank scene. `SvgDocument.FromImage(image)` takes a snapshot and embeds a PNG background. Only paths added on top of it are vector geometry. Export normalizes shapes to paths and preserves transforms and supported paints.

The supported subset includes groups, paths, rectangles, lines, circles, ellipses, polylines, polygons, viewBox with centred aspect fit, translate, scale, rotate, matrix, solid fills, even-odd or nonzero winding, round strokes and inline paint styles. Use unitless lengths or px. Hex colours and black, white, red, green, blue, yellow, transparent and none are supported. Strokes always use round joins and caps. Rasterization uses the Drawing package's antialiasing and curve approximation.

The reader rejects DTDs, scripts, external resources, CSS sheets, text, gradients and group opacity. Images are limited to one viewport-sized embedded PNG at the start of the scene. Parsing limits include 10,000 elements, depth 32, 262,144 characters per path and 16,777,216 pixels per surface. For untrusted inputs, apply application-specific resource budgets before parsing and rendering.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
