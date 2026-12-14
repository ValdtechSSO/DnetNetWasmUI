# Dnet.Image.Scene

Record drawing instructions once and replay them on .NET 10 or NetWasm. The package references Dnet.Image, Dnet.Image.Drawing and Dnet.Image.Typography. SVG, GPU and PDF export remain optional.

```csharp
using Dnet.Image;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;

var recorder = new SceneRecorder(320, 180);
var sky = ScenePaint.Linear(0, 0, 0, 180,
    new GradientStop(0, new Rgba(15, 23, 42, 255)),
    new GradientStop(1, new Rgba(8, 145, 178, 255)));
recorder.FillRectangle(0, 0, 320, 180, sky);
recorder.Save();
recorder.Translate(160, 90);
recorder.ClipPath("M-60 -60H60V60H-60Z");
recorder.FillEllipse(0, 0, 42, 42, new Rgba(255, 215, 72, 255));
recorder.Restore();
recorder.DrawText("Dnet.Image", 12, 165, 18, new Rgba(255, 255, 255, 255));

ImageScene scene = recorder.Finish();
RgbaImage preview = scene.Render(640, 360);
var canvas = new DrawingCanvas(640, 360);
canvas.Translate(24, 16);
scene.Replay(canvas);
```

Record SVG path geometry, strokes with round caps and joins, solid colours, linear or radial gradients, snapshots of images, and nested scenes. Affine maps postmultiply the current transformation. Each clip captures the current map. Save and restore scope transformations and clips. Replay preserves the destination's original state. Render uses centred aspect fit. Individual image commands sample pixels with nearest-neighbour interpolation.

DrawText uses the left edge and baseline in user coordinates. Its optional direction argument defaults to TextDirection.Auto. Provide a TrueType face covering the intended script. The recorded layout preserves the source string and visual glyph positions for all destinations.

Finish captures all commands recorded so far. Later changes to the recorder, original images and gradient stop arrays cannot change the snapshot. Geometry is flattened in user units by Drawing. A recording accepts up to 2,097,152 newly parsed points, 262,144 characters per path, 32 simultaneous clips and a 16,777,216-pixel viewport. Nested recordings reuse existing geometry.

## Optional destinations

- Vector can produce standalone SVG with `SvgDocument.FromScene(scene).ToSvg()` or compile SVG with `SvgDocument.Parse(xml).ToScene()`.
- Gpu offers `using var surface = await GpuSurface.RenderAsync(scene)` and `new GpuPipeline().DrawScene(scene)` on NetWasm.
- Pdf accepts `document.AddPage(scene)` for a scalable page with selectable text. Use `document.AddPage(scene.Render())` to flatten the page instead.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
