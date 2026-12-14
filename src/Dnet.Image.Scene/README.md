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

## Incremental rendering and persistence

```csharp
var layers = new SceneLayers(3840, 2160);
layers.Add(new SceneLayer(background));
layers.Add(new SceneLayer(badge, 100, 50));
layers.Update();
layers[1] = layers[1] with { X = 132 };
SceneRegion changed = layers.Update();
ReadOnlySpan<byte> rgba = layers.Pixels;
byte[] recording = layers.Finish().Serialize();
ImageScene restored = ImageScene.Deserialize(recording);
```

Layers are clipped to their logical dimensions. Replace a layer, toggle Visible, reorder with Move or remove with RemoveAt. Update rebuilds the union of affected bounds over the optional background or transparent black and visits only intersecting layers. The returned rectangle uses destination coordinates. Pixels borrows the entire frame with a stride of Width × 4 bytes. Render returns an independent copy. Finish preserves vector commands for ordinary layers, subject to the 32-clip limit. It renders a single snapshot if any visible layer uses group opacity, a mask or a blend mode.

## Editable projects

```csharp
layers.SetBackground(photo);
layers[1] = layers[1] with { Opacity = 180, Mask = stencil, Blend = SceneBlendMode.Multiply };
byte[] project = layers.Serialize();
SceneLayers reopened = SceneLayers.Deserialize(project, maxPixels: 8_294_400);
reopened[1] = reopened[1] with { Visible = false };
RgbaImage preview = reopened.Render();
```

The optional mask is an ImageScene with the same logical dimensions as the layer. Its alpha multiplies the opacity of the whole rendered group. Normal, Multiply, Screen and Difference operate on straight RGBA8 values. SetBackground borrows a viewport-sized photo. Call Invalidate after external edits.

The LYR version 1 archive includes the background pixels, order, positions, visibility, opacity, masks, blending and individual SCN recordings. The reader accepts up to 256 layers, 128 MiB of serialized data and 16,777,216 viewport pixels. Lower the byte and pixel ceilings for smaller devices. These limits apply to encoded data and the viewport separately. Additional rasterization buffers, referenced fonts and nested drawing commands can consume more memory. The editor's .dnetimage format separately records application stamps and editable labels.

The SCN version 1 binary format stores resolved drawing commands, clip paths, transforms, paints, text and raw RGBA8 snapshots. It preserves drawing order. The editable layer stack and hidden layers are omitted. Supply a family resolver such as `ImageScene.Deserialize(bytes, family => fonts[family])` for custom fonts. Use the same fonts to reproduce metrics. Limits include 128 MiB per archive, 65,536 commands, 4,096 stops per paint and the recorder's geometry budget. Missing fonts, unknown versions and truncated data fail during loading. Treat archives as application data and apply smaller limits for untrusted inputs.

## Optional destinations

- Vector can produce standalone SVG with `SvgDocument.FromScene(scene).ToSvg()` or compile SVG with `SvgDocument.Parse(xml).ToScene()`.
- Gpu offers `using var surface = await GpuSurface.RenderAsync(scene)` and `new GpuPipeline().DrawScene(scene)` on NetWasm.
- Pdf accepts `document.AddPage(scene)` for a scalable page with selectable text. Use `document.AddPage(scene.Render())` to flatten the page instead.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
