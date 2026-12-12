using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ImageEditor;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Constants;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

public sealed partial class ImageEditorExample : Component
{
    // examples.mjs: fetches a file and returns its bytes (a Uint8Array arrives as a byte[]).
    [JSImport("fetchBytes", "examples.browser")]
    private static partial Task<byte[]> FetchBytes(string url);

    protected override Node Build()
    {
        // <snippet name="image-editor">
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
        // </snippet>
    }
}
