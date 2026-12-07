# Dnet.NetWasm.ImageEditor

Assembly `Dnet.NetWasm.ImageEditor`. [Index](../README.md)

## ImageEditorBrowser

```csharp
public sealed class ImageEditorBrowser : IImageEditorBrowser
```

The browser side of the Dnet image editor (`IImageEditorBrowser`): `dnet-image-editor.mjs`, Dnet.Blazor's `dnet-image-editor.js` ported to NetWasm's `[JSImport]` (ADR-0014). The image enters as a view of the stream's buffer and leaves as a byte array; results cross as arrays mapped here by position.

- `public ImageEditorBrowser()`
- `public DraggedData AttachCrop(string editorId, Element board, Element cropContainer, Element cropBox, Element selectionBadge)`: Wires the crop rectangle to the rendered overlay and reports the initial selection.
- `public ImageEditorViewState CropToSelection(string editorId)`: Applies the selection to the working image, without re-encoding it.
- `public void Dispose(string editorId)`: Removes the editor's listeners and releases its canvas and blobs.
- `public Task<ImageEditorExportResult> ExportImage(string editorId, bool useCrop)`: Encodes the selection (or the whole image) at its native resolution and keeps it ready for `IImageEditorBrowser.GetResult`.
- `public void Flip(string editorId, bool horizontal)`: Mirrors the working image on the canvas, without re-encoding it.
- `public Task<byte[]> GetResult(string editorId)`: The encoded result, or the untouched original bytes when nothing was exported.
- `public Task<ImageEditorSourceData> InitializeSource(string editorId, ArraySegment<byte> image, Element canvas, Element preview, Element viewport, ImageEditorOptions options)`: Decodes the image and draws it on the editor canvas; the bytes are read before the call returns its task.
- `public Task PreloadPhotonWasm()`: Starts loading Photon, which only resampling needs.
- `public Task<ImageEditorViewState> Reset(string editorId)`: Returns to the untouched picture and a centred selection.
- `public ImageEditorViewState Rotate(string editorId, bool clockwise)`: Turns the picture a quarter turn, swapping its dimensions.
- `public DraggedData SetAspectRatio(string editorId, double ratio)`: Locks the selection to a width/height ratio, or releases it with zero.
- `public DraggedData SetCropInSource(string editorId, double left, double top, double width, double height)`: Moves the selection to an explicit rectangle given in source pixels.
- `public ImageEditorViewState SetZoom(string editorId, double factor)`: Sets the zoom factor and reports the resulting view.
- `public IDisposable Subscribe(string editorId, Action<string, DraggedData> notification)`: Receives the gesture notifications of an editor (`OnDragStart`, `OnDrag`, … with their payload).

## ImageEditorServices

```csharp
public static class ImageEditorServices
```

App registration for the image editor's browser side.

- `public static Services AddDnetImageEditor(this Services services)`: Registers `IImageEditorBrowser`, which `DnetImageEditor` needs to decode, edit and export images. Call it after `AddDnet()`. The editor's script is bundled into the app; Photon (about 500 KiB Brotli) is only downloaded when an editor opens a picture.
