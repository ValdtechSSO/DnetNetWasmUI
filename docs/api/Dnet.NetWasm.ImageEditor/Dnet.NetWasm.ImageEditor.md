# Dnet.NetWasm.ImageEditor

Assembly `Dnet.NetWasm.ImageEditor`. [Index](../README.md)

## ImageEditorBrowser

```csharp
public sealed class ImageEditorBrowser : IImageEditorBrowser, IImageEditorProcessor, IImageEditorProjects, IImageEditorLayers
```

The browser side of the Dnet image editor (`IImageEditorBrowser`): `dnet-image-editor.mjs`, Dnet.Blazor's `dnet-image-editor.js` ported to NetWasm's `[JSImport]` (ADR-0014). The image enters as a view of the stream's buffer and leaves as a byte array; results cross as arrays mapped here by position.

- `public ImageEditorBrowser()`: Create an editor using Dnet.Image with on-demand workers for presets and reductions.
- `public ImageEditorBrowser(ImageEditorEngine engine)`: Create an editor with a fixed engine for size-limited exports.
- `public Task ApplyPreset(string editorId, ImageEditorPreset preset)`: Apply a preset once and update the canvas and crop preview without encoding an intermediate image.
- `public DraggedData AttachCrop(string editorId, Element board, Element cropContainer, Element cropBox, Element selectionBadge)`: Wires the crop rectangle to the rendered overlay and reports the initial selection.
- `public ImageEditorViewState CropToSelection(string editorId)`: Applies the selection to the working image, without re-encoding it.
- `public void Dispose(string editorId)`: Removes the editor's listeners and releases its canvas and blobs.
- `public Task<ImageEditorExportResult> ExportImage(string editorId, bool useCrop)`: Encodes the selection (or the whole image) at its native resolution and keeps it ready for `IImageEditorBrowser.GetResult`.
- `public void Flip(string editorId, bool horizontal)`: Mirrors the working image on the canvas, without re-encoding it.
- `public Task<byte[]> GetResult(string editorId)`: The encoded result, or the untouched original bytes when nothing was exported.
- `public Task<ImageEditorSourceData> InitializeSource(string editorId, ArraySegment<byte> image, Element canvas, Element preview, Element viewport, ImageEditorOptions options)`: Decodes the image and draws it on the editor canvas; the bytes are read before the call returns its task.
- `public Task<ImageEditorProject> OpenProject(string editorId, IReadOnlyList<ImageEditorLayerPreset> presets)`: Open a local project, allowing only registered SVG presets. Cancellation returns null.
- `public Task PreloadPhotonWasm()`: Preloads the optional original module. The default engine returns a completed task.
- `public void RememberPhoto(string editorId)`: Retain the base photo once for the current series of adjustments.
- `public Task<ImageEditorViewState> Reset(string editorId)`: Returns to the untouched picture and a centred selection.
- `public void RevertPhoto(string editorId)`: Restore the base photo without removing editable overlays.
- `public ImageEditorViewState Rotate(string editorId, bool clockwise)`: Turns the picture a quarter turn, swapping its dimensions.
- `public Task SaveProject(string editorId)`: Save the working photo and ordered overlays as a local file.
- `public DraggedData SetAspectRatio(string editorId, double ratio)`: Locks the selection to a width/height ratio, or releases it with zero.
- `public DraggedData SetCropInSource(string editorId, double left, double top, double width, double height)`: Moves the selection to an explicit rectangle given in source pixels.
- `public void SetLayerMode(string editorId, bool editing, bool crop, int selected)`: Choose between positioning layers and adjusting the crop. Selection is a zero-based index or -1.
- `public Task SetLayers(string editorId, IReadOnlyList<ImageEditorLayer> layers)`: Replace the ordered overlays, back to front. An empty list restores the underlying photo.
- `public ImageEditorViewState SetZoom(string editorId, double factor)`: Sets the zoom factor and reports the resulting view.
- `public IDisposable Subscribe(string editorId, Action<string, DraggedData> notification)`: Receives the gesture notifications of an editor (`OnDragStart`, `OnDrag`, … with their payload).

## ImageEditorEngine

```csharp
public enum ImageEditorEngine
```

Engine for exports that require reducing the dimensions of the selection.

- `DnetImage = 1`: Use the C# Lanczos3 resampler and encoders with on-demand workers for adjustments and reductions.
- `Photon = 0`: Use a separately hosted Photon 0.3.3 module under _content/Dnet.NetWasm.ImageEditor/photon/.

## ImageEditorServices

```csharp
public static class ImageEditorServices
```

App registration for the image editor's browser side.

- `public static Services AddDnetImageEditor(this Services services)`: Registers `IImageEditorBrowser`, which `DnetImageEditor` needs to decode, edit and export images. Call it after `AddDnet()`. Presets and reductions load Dnet.Image on demand.
- `public static Services AddDnetImageEditor(this Services services, ImageEditorEngine engine)`: Register the editor with the selected export engine. The original engine requires separately hosted assets.
