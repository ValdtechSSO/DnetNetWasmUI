# Dnet.NetWasm.Components.ImageEditor

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetImageEditor

```csharp
public sealed class DnetImageEditor : Component
```

Opens the image editor dialog for an image and hands the result back. It renders nothing where it is placed: call `DnetImageEditor.ShowDialog` with the image bytes. Port of Dnet.Blazor's `DnetImageEditor`; the browser side comes from the `Dnet.NetWasm.ImageEditor` package (`services.AddDnetImageEditor()`).

- `public DnetImageEditor()`
- `public Prop<List<string>> AllowedFormats { get; set; }`: Gets or sets the image file formats that may be selected (MIME types or extensions such as `.png`).
- `public Prop<int> ImageContainerHeight { get; set; }`: Gets or sets the image container height used by this component. It bounds the size the image is displayed at.
- `public Prop<int> ImageContainerWidth { get; set; }`: Gets or sets the image container width used by this component. It bounds the size the image is displayed at.
- `public Prop<List<ImageEditorControlType>> ImageEditingControls { get; set; }`: Gets or sets the image editing controls used by this component; empty shows all of them.
- `public Prop<ImageEditorFile> ImageFile { get; set; }`: Gets or sets the file being edited: its name titles the dialog and its type is checked against `DnetImageEditor.AllowedFormats`.
- `public Prop<int> ImagePreviewHeight { get; set; }`: Gets or sets the image preview height used by this component.
- `public Prop<int> ImagePreviewWidth { get; set; }`: Gets or sets the image preview width used by this component.
- `public Prop<ImageEditorLayerTools> LayerTools { get; set; }`: Enable the layer panel for photos up to 16 megapixels. Null keeps the original toolbar.
- `public Prop<long> MaxFileSizes { get; set; }`: Gets or sets the maximum size accepted for the image, in bytes. A value of zero or less uses `DnetImageEditor.DefaultMaxFileSize`.
- `public Prop<int> MaxOutputDimension { get; set; }`: Gets or sets the longest edge of the exported image. Zero keeps the native resolution of the selection.
- `public Prop<int> ModalDialogHeight { get; set; }`: Gets or sets the modal dialog height used by this component.
- `public Prop<int> ModalDialogWidth { get; set; }`: Gets or sets the modal dialog width used by this component.
- `public Action OnCancel { get; set; }`: Raised when the user closes the dialog without applying.
- `public Action OnEndLoadingImage { get; set; }`: Raised when the dialog is about to open.
- `public Action<MemoryStream> OnImageSelected { get; set; }`: Raised with the edited image (or the untouched original) when the user applies.
- `public Action OnStarLoadingImage { get; set; }`: Raised before the dialog opens.
- `public Prop<string> OutputFormat { get; set; }`: Gets or sets the format the editor exports, such as `ImageFormat.PNG`. A null or empty value keeps the format of the selected image.
- `public Prop<int> OutputQuality { get; set; }`: Gets or sets the quality used by lossy output formats, from 1 to 100.
- `public Prop<List<ImageEditorPreset>> Presets { get; set; }`: Optional toolbar presets. Leave empty for the standard crop and transform toolbar.
- `public Task ShowDialog(MemoryStream fullSizeImageStream)`: Opens the editor for `fullSizeImageStream`. The task fails when the image is larger than `DnetImageEditor.MaxFileSizes` or `DnetImageEditor.ImageFile` has a format outside `DnetImageEditor.AllowedFormats`.
- `public const long DefaultMaxFileSize = 15728640`: The largest image the editor accepts, in bytes, when `DnetImageEditor.MaxFileSizes` is not set.

## ImageEditorContent

```csharp
public sealed class ImageEditorContent : Component, IDragAndDropJsCallbacks
```

The image editor dialog that `DnetImageEditor` opens: crop, quarter turns, flips, zoom, ratio presets and the selection in source pixels, with a live preview. Port of Dnet.Blazor's `ImageEditorContent`. The pixels live on a canvas in the browser (`IImageEditorBrowser`, registered by the `Dnet.NetWasm.ImageEditor` package): the image is decoded once and nothing is re-encoded until the result is needed.

- `public ImageEditorContent()`
- `public DialogData DialogData { get; set; }`: Gets or sets the dialog data used by this component.
- `public int OverlayReferenceId { get; set; }`: The dialog this editor closes (Dnet.Blazor's cascading `OverlayReferenceId`). Zero takes the reference of the overlay the editor is built in.

## ImageEditorFile

```csharp
public sealed class ImageEditorFile
```

The name, type and size of the file being edited: what Dnet.Blazor's `DnetImageEditor.ImageFile` reads from an `IBrowserFile`, which NetWasm does not have.

- `public ImageEditorFile()`
- `public string ContentType { get; set; }`: The MIME type the browser reported, such as `image/png`.
- `public string Name { get; set; }`: The file name, shown under the dialog title.
- `public long Size { get; set; }`: The size in bytes.

## ImageEditorTooltipText

```csharp
public sealed class ImageEditorTooltipText : Component
```

The localized text of an image editor tooltip; it follows language changes. Port of Dnet.Blazor's `ImageEditorTooltipText`.

- `public ImageEditorTooltipText()`
- `public string ResourceKey { get; set; }`: The catalog key of the text, such as `ImageEditor.RotateLeft`.
