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
    MaxOutputDimension = 1024,                     // longer edges are resampled with Dnet.Photon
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
- `services.AddDnetImageEditor()` uses Dnet.Photon in the application's NetWasm instance. The editor package pulls in the C# library automatically.
- The browser opens, edits and previews the image. When `MaxOutputDimension` reduces the selection, Dnet.Photon resamples it with Lanczos3 and encodes PNG, JPEG or lossless WebP. Otherwise Canvas encodes the edited image.
- In Showcase, open `/ImageEditor?imageMax=96`, load the sample image, rotate and apply to try a reduced export.
- Publish to an empty directory when upgrading to avoid leaving old assets on the server. The original module is now a [separately hosted compatibility option](../migration/compatibility.md#dnetimageeditor-imageeditorcontent-imageeditortooltiptext).
