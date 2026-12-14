# Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetImageEditorInterop

```csharp
public class DnetImageEditorInterop : IDisposable
```

Talks to the image editor's browser module for one editor. Port of Dnet.Blazor's `DnetImageEditorInterop`: the same operations over `IImageEditorBrowser` instead of `IJSRuntime`, with elements instead of `ElementReference`s and bytes instead of stream references.

- `public DnetImageEditorInterop(IDragAndDropJsCallbacks owner, IImageEditorBrowser browser, string editorId)`: Creates the interop of the editor `editorId`; gesture notifications go to `owner`.
- `public DraggedData AttachCrop(Element board, Element cropContainer, Element cropBox, Element selectionBadge)`: Wires the crop rectangle to the rendered overlay and reports the initial selection.
- `public ImageEditorViewState CropToSelection()`: Applies the selection to the working image, without re-encoding it.
- `public void Dispose()`: Removes the editor's listeners and releases its browser state.
- `public Task<ImageEditorExportResult> ExportImage(bool useCrop)`: Encodes the selection at its native resolution and keeps it ready for the caller.
- `public void Flip(bool horizontal)`: Mirrors the working image on the canvas, without re-encoding it.
- `public FlexibleConnectedPositionStrategyOrigin GetBoundingClientRect(Element element)`: The element's bounding box.
- `public Task<MemoryStream> GetResultStream()`: Reads the encoded result (or the untouched original) into a new stream, positioned at its start.
- `public Task<ImageEditorSourceData> InitializeSource(MemoryStream image, Element canvas, Element preview, Element viewport, ImageEditorOptions options)`: Decodes the image in the browser and draws it on the editor canvas. The bytes are not copied in .NET.
- `public void OnDrag(DraggedData draggedData)`: Forwards a move to the owner.
- `public void OnDragEnd(DraggedData draggedData)`: Forwards a move end to the owner.
- `public void OnDragStart()`: Forwards a move start to the owner.
- `public void OnResize(DraggedData draggedData)`: Forwards a resize to the owner.
- `public void OnResizeEnd(DraggedData draggedData)`: Forwards a resize end to the owner.
- `public void OnResizeStart()`: Forwards a resize start to the owner.
- `public Task PreloadPhotonWasm()`: Preloads the optional original module. The default engine returns a completed task.
- `public Task<ImageEditorViewState> ResetEditor()`: Returns to the untouched picture and a centred selection.
- `public ImageEditorViewState Rotate(bool clockwise)`: Turns the picture a quarter turn, swapping its dimensions.
- `public DraggedData SetAspectRatio(double ratio)`: Locks the selection to a width/height ratio, or releases it with zero.
- `public DraggedData SetCropInSource(double left, double top, double width, double height)`: Moves the selection to an explicit rectangle given in source pixels.
- `public ImageEditorViewState SetZoom(double factor)`: Sets the zoom factor and reports the resulting view.

## IDragAndDropJsCallbacks

```csharp
public interface IDragAndDropJsCallbacks
```

What the browser reports while the user drags or resizes the crop box. Port of Dnet.Blazor's `IDragAndDropJsCallbacks`.

- `void OnDrag(DraggedData draggedData)`: A move is in progress (throttled).
- `void OnDragEnd(DraggedData draggedData)`: A move ended.
- `void OnDragStart()`: A move started.
- `void OnResize(DraggedData draggedData)`: A resize is in progress (throttled).
- `void OnResizeEnd(DraggedData draggedData)`: A resize ended.
- `void OnResizeStart()`: A resize started.

## IImageEditorBrowser

```csharp
public interface IImageEditorBrowser
```

The browser side of the image editor: Dnet.Blazor's `window.dnetimageeditor` module. The editor keeps its pixels on a canvas and its crop geometry in the DOM, so these calls carry ids, elements and numbers; the image crosses the boundary twice, as bytes, without base64. Every call names the editor, so several editors on one page never share state. Registered by the `Dnet.NetWasm.ImageEditor` package (`services.AddDnetImageEditor()`), which includes the browser module and lazy Dnet.Image processor. Missing registration shows the initialization error.

- `DraggedData AttachCrop(string editorId, Element board, Element cropContainer, Element cropBox, Element selectionBadge)`: Wires the crop rectangle to the rendered overlay and reports the initial selection.
- `ImageEditorViewState CropToSelection(string editorId)`: Applies the selection to the working image, without re-encoding it.
- `void Dispose(string editorId)`: Removes the editor's listeners and releases its canvas and blobs.
- `Task<ImageEditorExportResult> ExportImage(string editorId, bool useCrop)`: Encodes the selection (or the whole image) at its native resolution and keeps it ready for `IImageEditorBrowser.GetResult`.
- `void Flip(string editorId, bool horizontal)`: Mirrors the working image on the canvas, without re-encoding it.
- `Task<byte[]> GetResult(string editorId)`: The encoded result, or the untouched original bytes when nothing was exported.
- `Task<ImageEditorSourceData> InitializeSource(string editorId, ArraySegment<byte> image, Element canvas, Element preview, Element viewport, ImageEditorOptions options)`: Decodes the image and draws it on the editor canvas; the bytes are read before the call returns its task.
- `Task PreloadPhotonWasm()`: Preloads the optional original module. The default engine returns a completed task.
- `Task<ImageEditorViewState> Reset(string editorId)`: Returns to the untouched picture and a centred selection.
- `ImageEditorViewState Rotate(string editorId, bool clockwise)`: Turns the picture a quarter turn, swapping its dimensions.
- `DraggedData SetAspectRatio(string editorId, double ratio)`: Locks the selection to a width/height ratio, or releases it with zero.
- `DraggedData SetCropInSource(string editorId, double left, double top, double width, double height)`: Moves the selection to an explicit rectangle given in source pixels.
- `ImageEditorViewState SetZoom(string editorId, double factor)`: Sets the zoom factor and reports the resulting view.
- `IDisposable Subscribe(string editorId, Action<string, DraggedData> notification)`: Receives the gesture notifications of an editor (`OnDragStart`, `OnDrag`, … with their payload).

## IImageEditorLayers

```csharp
public interface IImageEditorLayers
```

Optional support for reusable overlays on the editor canvas.

- `void SetLayerMode(string editorId, bool editing, bool crop, int selected)`: Choose between positioning layers and adjusting the crop. Selection is a zero-based index or -1.
- `Task SetLayers(string editorId, IReadOnlyList<ImageEditorLayer> layers)`: Replace the ordered overlays, back to front. An empty list restores the underlying photo.

## IImageEditorProcessor

```csharp
public interface IImageEditorProcessor
```

Optional browser capability for transforming the full working canvas before export.

- `Task ApplyPreset(string editorId, ImageEditorPreset preset)`: Apply a preset once and update the canvas and crop preview without encoding an intermediate image.

## IImageEditorProjects

```csharp
public interface IImageEditorProjects : IImageEditorLayers
```

Support editable project files and preserve overlays across photo adjustments.

- `Task<ImageEditorProject> OpenProject(string editorId, IReadOnlyList<ImageEditorLayerPreset> presets)`: Open a local project, allowing only registered SVG presets. Cancellation returns null.
- `void RememberPhoto(string editorId)`: Retain the base photo once for the current series of adjustments.
- `void RevertPhoto(string editorId)`: Restore the base photo without removing editable overlays.
- `Task SaveProject(string editorId)`: Save the working photo and ordered overlays as a local file.

## IImageEditorService

```csharp
public interface IImageEditorService
```

Port of Dnet.Blazor's `IImageEditorService`.

- `List<ResizerData> InitializeResizers()`: Returns the eight handles of the crop box. Their geometry lives in the component stylesheet.

## IStyleService

```csharp
public interface IStyleService
```

Builds the inline styles the image editor needs. Crop geometry is written as custom properties (`--_crop-*`) rather than as finished `top/left` values: the stylesheet derives the box, the masks and the resizers from them, and the browser module rewrites the very same four properties on every pointer frame, so a gesture never needs a round trip to .NET. Port of Dnet.Blazor's `IStyleService`.

- `string GetCropContainerStyles(int height, int width)`: Returns the styles that bound the box hosting the image and the crop overlay.
- `string GetImagePreviewStyles(int height, int width)`: Returns the styles that bound the preview box.
- `string GetStyles(double left, double top, double height, double width)`: Returns the crop box geometry for the given rectangle, in display pixels.

## ImageEditorService

```csharp
public class ImageEditorService : IImageEditorService
```

The default `IImageEditorService`.

- `public ImageEditorService()`
- `public List<ResizerData> InitializeResizers()`: Returns the eight handles of the crop box. Their geometry lives in the component stylesheet.

## StyleService

```csharp
public class StyleService : IStyleService
```

The default `IStyleService`: the same strings as Dnet.Blazor's `StyleBuilder` output.

- `public StyleService()`
- `public string GetCropContainerStyles(int height, int width)`: Returns the styles that bound the box hosting the image and the crop overlay.
- `public string GetImagePreviewStyles(int height, int width)`: Returns the styles that bound the preview box.
- `public string GetStyles(double left, double top, double height, double width)`: Returns the crop box geometry for the given rectangle, in display pixels.
