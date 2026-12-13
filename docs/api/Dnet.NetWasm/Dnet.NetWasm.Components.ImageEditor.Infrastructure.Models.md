# Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DialogData

```csharp
public class DialogData
```

Carries everything the editor dialog needs to render and export an image. Port of Dnet.Blazor's `DialogData`.

- `public DialogData()`
- `public List<string> AllowedFormats { get; set; }`: Gets or sets the formats that may be selected.
- `public string FileName { get; set; }`: Gets or sets the name of the file being edited, shown under the dialog title.
- `public int ImageContainerHeight { get; set; }`: Gets or sets the height of the box that displays the image.
- `public int ImageContainerWidth { get; set; }`: Gets or sets the width of the box that displays the image.
- `public List<ImageEditorControlType> ImageEditingControls { get; set; }`: Gets or sets the controls the toolbar shows; empty shows all of them.
- `public int ImagePreviewHeight { get; set; }`: Gets or sets the height of the preview box.
- `public int ImagePreviewWidth { get; set; }`: Gets or sets the width of the preview box.
- `public long MaxFileSizes { get; set; }`: Gets or sets the largest image, in bytes, that the editor may read back from the browser.
- `public int MaxOutputDimension { get; set; }`: Gets or sets the longest edge allowed in the exported image. Zero keeps the native resolution of the selection.
- `public int ModalDialogHeight { get; set; }`: Gets or sets the dialog height.
- `public int ModalDialogWidth { get; set; }`: Gets or sets the dialog width.
- `public string OutputFormat { get; set; }`: Gets or sets the format the editor must export. A null or empty value keeps the format of the source image.
- `public int OutputQuality { get; set; }`: Gets or sets the quality used by lossy output formats, from 1 to 100.
- `public List<ImageEditorPreset> Presets { get; set; }`: Optional named adjustments exposed by the browser processor.
- `public MemoryStream WorkingImageStream { get; set; }`: Gets or sets the working image stream. Points at the same image as `DialogData.imageFile`.
- `public MemoryStream imageFile { get; set; }`: Gets or sets the image being edited.

## DraggedData

```csharp
public class DraggedData
```

A crop rectangle, in display pixels and in source pixels. Port of Dnet.Blazor's `DraggedData`.

- `public DraggedData()`
- `public double Height { get; set; }`: Gets or sets the height of the crop box, in display pixels.
- `public double Left { get; set; }`: Gets or sets the left edge of the crop box, in display pixels.
- `public double OutputHeight { get; set; }`: Gets or sets the height of the selection in source pixels, which is the size the export will have.
- `public double OutputLeft { get; set; }`: Gets or sets the left edge of the selection in source pixels.
- `public double OutputTop { get; set; }`: Gets or sets the top edge of the selection in source pixels.
- `public double OutputWidth { get; set; }`: Gets or sets the width of the selection in source pixels, which is the size the export will have.
- `public double Top { get; set; }`: Gets or sets the top edge of the crop box, in display pixels.
- `public double Width { get; set; }`: Gets or sets the width of the crop box, in display pixels.

## FlexibleConnectedPositionStrategyOrigin

```csharp
public class FlexibleConnectedPositionStrategyOrigin
```

An element's bounding box. Port of Dnet.Blazor's `FlexibleConnectedPositionStrategyOrigin`.

- `public FlexibleConnectedPositionStrategyOrigin()`
- `public double Bottom { get; set; }`: The bottom edge.
- `public double Height { get; set; }`: The height.
- `public double Left { get; set; }`: The left edge.
- `public double Right { get; set; }`: The right edge.
- `public double Top { get; set; }`: The top edge.
- `public double Width { get; set; }`: The width.
- `public double X { get; set; }`: The x coordinate.
- `public double Y { get; set; }`: The y coordinate.

## ImageEditorExportResult

```csharp
public class ImageEditorExportResult
```

Describes the image the browser has already encoded and kept ready for the caller.

- `public ImageEditorExportResult()`
- `public string Format { get; set; }`: Gets or sets the MIME type the image was encoded with.
- `public int Height { get; set; }`: Gets or sets the height of the encoded image, in pixels.
- `public long Size { get; set; }`: Gets or sets the size of the encoded image, in bytes.
- `public int Width { get; set; }`: Gets or sets the width of the encoded image, in pixels.

## ImageEditorOptions

```csharp
public class ImageEditorOptions
```

Options the editor sends to the browser when the image is decoded.

- `public ImageEditorOptions()`
- `public int MaxOutputDimension { get; set; }`: Gets or sets the longest edge allowed in the exported image. Zero keeps the native resolution.
- `public double MinCropHeight { get; set; }`: Gets or sets the smallest height the crop box may have, in display pixels.
- `public double MinCropWidth { get; set; }`: Gets or sets the smallest width the crop box may have, in display pixels.
- `public string OutputFormat { get; set; }`: Gets or sets the format the export must use. A null or empty value keeps the source format.
- `public int OutputQuality { get; set; }`: Gets or sets the quality used by lossy output formats, from 1 to 100.
- `public int PreviewHeight { get; set; }`: Gets or sets the height of the preview box, in pixels.
- `public int PreviewWidth { get; set; }`: Gets or sets the width of the preview box, in pixels.

## ImageEditorPreset

```csharp
public sealed class ImageEditorPreset
```

A named group of RGBA8 adjustments applied to the current working canvas in one action.

- `public ImageEditorPreset()`
- `public byte Black { get; set; }`: Input black point, below White.
- `public int BlurRadius { get; set; }`: Optional Gaussian radius in source pixels, applied after the point adjustments.
- `public double Exposure { get; set; }`: Linear-light exposure correction in stops, from -16 to 16.
- `public double Gamma { get; set; }`: Positive gamma for levels after exposure and temperature.
- `public string Label { get; set; }`: Localized text of the toolbar button.
- `public bool Sobel { get; set; }`: Finish with the global Sobel edge detector.
- `public double Temperature { get; set; }`: Temperature correction from -100 to 100.
- `public byte White { get; set; }`: Input white point, above Black.

## ImageEditorSourceData

```csharp
public class ImageEditorSourceData
```

Source and display geometry reported by the browser once the image has been decoded.

- `public ImageEditorSourceData()`
- `public double CropHeight { get; set; }`: Gets or sets the initial height of the crop box, in display pixels.
- `public double CropLeft { get; set; }`: Gets or sets the initial left offset of the crop box, in display pixels.
- `public double CropTop { get; set; }`: Gets or sets the initial top offset of the crop box, in display pixels.
- `public double CropWidth { get; set; }`: Gets or sets the initial width of the crop box, in display pixels.
- `public int DisplayHeight { get; set; }`: Gets or sets the height the image is displayed at.
- `public int DisplayWidth { get; set; }`: Gets or sets the width the image is displayed at.
- `public string SourceFormat { get; set; }`: Gets or sets the detected MIME type of the source image.
- `public int SourceHeight { get; set; }`: Gets or sets the height of the image in source pixels.
- `public int SourceWidth { get; set; }`: Gets or sets the width of the image in source pixels.
- `public double Zoom { get; set; }`: Gets or sets the zoom factor the picture is displayed with, where 1 shows one source pixel per CSS pixel.

## ImageEditorViewState

```csharp
public class ImageEditorViewState
```

Source geometry, zoom and selection reported after an operation that changes the view.

- `public ImageEditorViewState()`
- `public DraggedData Selection { get; set; }`: Gets or sets the selection the crop box frames.
- `public int SourceHeight { get; set; }`: Gets or sets the height of the working image in source pixels.
- `public int SourceWidth { get; set; }`: Gets or sets the width of the working image in source pixels.
- `public double Zoom { get; set; }`: Gets or sets the zoom the picture is displayed with.

## ResizerData

```csharp
public class ResizerData
```

A handle of the crop box. Port of Dnet.Blazor's `ResizerData`.

- `public ResizerData()`
- `public string Cursor { get; set; }`: The cursor the handle shows.
- `public double Height { get; set; }`: The handle height.
- `public double Left { get; set; }`: Kept for compatibility: the geometry lives in the stylesheet.
- `public Element Reference { get; set; }`: The rendered handle (Dnet.Blazor's `ElementReference`).
- `public string ResizerType { get; set; }`: The handle, a `ResizerType` value.
- `public double Top { get; set; }`: Kept for compatibility: the geometry lives in the stylesheet.
- `public double Width { get; set; }`: The handle width.
