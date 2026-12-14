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
- `public ImageEditorLayerTools LayerTools { get; set; }`: Optional localized layer controls.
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

## ImageEditorBlend

```csharp
public enum ImageEditorBlend
```

Group compositing modes for a layer.

- `Difference = 3`: Absolute channel distance.
- `Multiply = 1`: Multiply channels.
- `Normal = 0`: Source over.
- `Screen = 2`: Multiply inverted channels and invert.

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

## ImageEditorLayer

```csharp
public sealed record ImageEditorLayer
```

An overlay centred on X,Y in source pixels. A null SVG draws the label as plain text.

- `public ImageEditorLayer(string Label, string Svg, int X, int Y, int Width, bool Visible = true)`: An overlay centred on X,Y in source pixels. A null SVG draws the label as plain text.
- `public ImageEditorBlend Blend { get; init; }`: How to blend with the photo and preceding layers.
- `public bool EllipseMask { get; init; }`: Clip the layer to an ellipse inscribed in its bounds.
- `public string Label { get; init; }`
- `public int Opacity { get; init; }`: Opacity as a percentage.
- `public string Svg { get; init; }`
- `public bool Visible { get; init; }`
- `public int Width { get; init; }`
- `public int X { get; init; }`
- `public int Y { get; init; }`

## ImageEditorLayerPreset

```csharp
public sealed record ImageEditorLayerPreset
```

A reusable SVG supplied by the application, with a localized button label.

- `public ImageEditorLayerPreset(string Label, string Svg)`: A reusable SVG supplied by the application, with a localized button label.
- `public string Label { get; init; }`
- `public string Svg { get; init; }`

## ImageEditorLayerTools

```csharp
public sealed record ImageEditorLayerTools
```

Localized labels and optional SVG stamps for the layer panel.

- `public ImageEditorLayerTools(string Title, string Text, string AddText, string Hide, string Show, string Raise, string Lower, string Delete, string Undo, string Redo, string MergeNotice)`: Localized labels and optional SVG stamps for the layer panel.
- `public string AddText { get; init; }`
- `public string Delete { get; init; }`
- `public string Hide { get; init; }`
- `public string Lower { get; init; }`
- `public string MergeNotice { get; init; }`
- `public List<ImageEditorLayerPreset> Presets { get; init; }`: Trusted static SVG artwork. No external resources are fetched.
- `public ImageEditorProjectTools Project { get; init; }`: Optional localized labels for opacity, blend modes, masks and project files.
- `public string Raise { get; init; }`
- `public string Redo { get; init; }`
- `public string Show { get; init; }`
- `public string Text { get; init; }`
- `public string Title { get; init; }`
- `public string Undo { get; init; }`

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
- `public bool PreferWebGpu { get; set; }`: Try the WebGPU lookup path for point adjustments. Blur and Sobel always use the managed processor.
- `public bool Sobel { get; set; }`: Finish with the global Sobel edge detector.
- `public double Temperature { get; set; }`: Temperature correction from -100 to 100.
- `public byte White { get; set; }`: Input white point, above Black.

## ImageEditorProject

```csharp
public sealed record ImageEditorProject
```

The new view and editable overlays after opening a project.

- `public ImageEditorProject(ImageEditorViewState View, ImageEditorLayer[] Layers, bool HasAdjustments)`: The new view and editable overlays after opening a project.
- `public bool HasAdjustments { get; init; }`
- `public ImageEditorLayer[] Layers { get; init; }`
- `public ImageEditorViewState View { get; init; }`

## ImageEditorProjectTools

```csharp
public sealed record ImageEditorProjectTools
```

Localized controls for editable image projects.

- `public ImageEditorProjectTools(string Opacity, string Normal, string Multiply, string Screen, string Difference, string Mask, string Save, string Open, string UpdateText, string RevertPhoto)`: Localized controls for editable image projects.
- `public string Difference { get; init; }`
- `public string Mask { get; init; }`
- `public string Multiply { get; init; }`
- `public string Normal { get; init; }`
- `public string Opacity { get; init; }`
- `public string Open { get; init; }`
- `public string RevertPhoto { get; init; }`
- `public string Save { get; init; }`
- `public string Screen { get; init; }`
- `public string UpdateText { get; init; }`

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
