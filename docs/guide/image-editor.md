# Image editor

`DnetImageEditor` opens Dnet.Blazor's image editor in a dialog: crop with ratio presets, quarter turns, flips, zoom and the selection
in source pixels, with a live preview. It needs the `Dnet.NetWasm.ImageEditor` package and `AddDnetImageEditor()` (ADR-0014).

<!-- snippet: image-editor -->
```csharp
var result = new Signal<string>("No image yet");
var editor = new DnetImageEditor
{
    AllowedFormats = new List<string> { ImageFormat.PNG, ImageFormat.JPEG },
    ImageEditingControls = new List<ImageEditorControlType> { ImageEditorControlType.Crop, ImageEditorControlType.RotateClockWise },
    MaxOutputDimension = 1024,                     // longer edges are resampled with Photon
    OnImageSelected = image =>
    {
        result.Value = $"Edited image: {image.Length} bytes";
        image.Dispose();                           // the stream belongs to the caller
    },
    OnCancel = () => result.Value = "Cancelled",
};

async void Open()
{
    var bytes = await FetchBytes("img/sample.png");
    await editor.ShowDialog(new MemoryStream(bytes));
}

return Section(
    editor,                                        // renders nothing; it opens the dialog
    new DnetButton { Attributes = [Id("example-edit")], OnClick = Open, ChildContent = new Slot(() => Text("Edit the sample image")) },
    P(Id("example-edit-result"), Text(() => result.Value)));
```
<!-- /snippet -->

- Pass the image as a `MemoryStream`. Its bytes reach the browser once, as a view of the stream's buffer, and the result comes back
  as a new `MemoryStream`: no base64, no server.
- An image the user did not change comes back as the caller's own stream, with its original bytes.
- `MaxFileSizes` (15 MiB by default) and `AllowedFormats` (checked against `ImageFile`) refuse images through `ShowDialog`'s task.
- Photon is downloaded only when an editor opens a picture, and only resamples when `MaxOutputDimension` caps an export.
- Content Security Policy: Photon needs `'wasm-unsafe-eval'`, which NetWasm apps already allow.
