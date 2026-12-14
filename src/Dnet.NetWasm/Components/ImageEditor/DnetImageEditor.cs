using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Models;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.ImageEditor;

/// <summary>
/// The name, type and size of the file being edited: what Dnet.Blazor's <see cref="DnetImageEditor.ImageFile"/> reads from an
/// <c>IBrowserFile</c>, which NetWasm does not have.
/// </summary>
public sealed class ImageEditorFile
{
    /// <summary>The file name, shown under the dialog title.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The MIME type the browser reported, such as <c>image/png</c>.</summary>
    public string ContentType { get; set; } = string.Empty;

    /// <summary>The size in bytes.</summary>
    public long Size { get; set; }
}

/// <summary>
/// Opens the image editor dialog for an image and hands the result back. It renders nothing where it is placed: call
/// <see cref="ShowDialog"/> with the image bytes. Port of Dnet.Blazor's <c>DnetImageEditor</c>; the browser side comes from the
/// <c>Dnet.NetWasm.ImageEditor</c> package (<c>services.AddDnetImageEditor()</c>).
/// </summary>
public sealed partial class DnetImageEditor
{
    /// <summary>The largest image the editor accepts, in bytes, when <see cref="MaxFileSizes"/> is not set.</summary>
    public const long DefaultMaxFileSize = 1024 * 1024 * 15;

    private IDialogService dialogService = null!;
    private OverlayReference? dialogReference;

    /// <summary>Raised with the edited image (or the untouched original) when the user applies.</summary>
    public Action<MemoryStream>? OnImageSelected { get; set; }

    /// <summary>Raised before the dialog opens.</summary>
    public Action? OnStarLoadingImage { get; set; }

    /// <summary>Raised when the dialog is about to open.</summary>
    public Action? OnEndLoadingImage { get; set; }

    /// <summary>Raised when the user closes the dialog without applying.</summary>
    public Action? OnCancel { get; set; }

    /// <summary>Gets or sets the image container height used by this component. It bounds the size the image is displayed at.</summary>
    public Prop<int> ImageContainerHeight { get; set; } = 480;

    /// <summary>Gets or sets the image container width used by this component. It bounds the size the image is displayed at.</summary>
    public Prop<int> ImageContainerWidth { get; set; } = 640;

    /// <summary>Gets or sets the image preview height used by this component.</summary>
    public Prop<int> ImagePreviewHeight { get; set; } = 170;

    /// <summary>Gets or sets the image preview width used by this component.</summary>
    public Prop<int> ImagePreviewWidth { get; set; } = 170;

    /// <summary>Gets or sets the modal dialog height used by this component.</summary>
    public Prop<int> ModalDialogHeight { get; set; } = 780;

    /// <summary>Gets or sets the modal dialog width used by this component.</summary>
    public Prop<int> ModalDialogWidth { get; set; } = 1024;

    /// <summary>Gets or sets the maximum size accepted for the image, in bytes. A value of zero or less uses <see cref="DefaultMaxFileSize"/>.</summary>
    public Prop<long> MaxFileSizes { get; set; } = 0L;

    /// <summary>Gets or sets the longest edge of the exported image. Zero keeps the native resolution of the selection.</summary>
    public Prop<int> MaxOutputDimension { get; set; } = 0;

    /// <summary>
    /// Gets or sets the format the editor exports, such as <see cref="Infrastructure.Constants.ImageFormat.PNG"/>. A null or empty
    /// value keeps the format of the selected image.
    /// </summary>
    public Prop<string?> OutputFormat { get; set; } = (string?)null;

    /// <summary>Gets or sets the quality used by lossy output formats, from 1 to 100.</summary>
    public Prop<int> OutputQuality { get; set; } = 95;

    /// <summary>Gets or sets the image file formats that may be selected (MIME types or extensions such as <c>.png</c>).</summary>
    public Prop<List<string>> AllowedFormats { get; set; } = new List<string>();

    /// <summary>Gets or sets the image editing controls used by this component; empty shows all of them.</summary>
    public Prop<List<ImageEditorControlType>> ImageEditingControls { get; set; } = new List<ImageEditorControlType>();

    /// <summary>Enable the layer panel for photos up to 16 megapixels. Null keeps the original toolbar.</summary>
    public Prop<ImageEditorLayerTools?> LayerTools { get; set; } = (ImageEditorLayerTools?)null;

    /// <summary>Optional toolbar presets. Leave empty for the standard crop and transform toolbar.</summary>
    public Prop<List<ImageEditorPreset>> Presets { get; set; } = new List<ImageEditorPreset>();

    /// <summary>Gets or sets the file being edited: its name titles the dialog and its type is checked against <see cref="AllowedFormats"/>.</summary>
    public Prop<ImageEditorFile?> ImageFile { get; set; } = (ImageEditorFile?)null;

    partial void OnInit()
    {
        dialogService = Inject<IDialogService>();
        OnCleanup(() =>
        {
            if (dialogReference is not null)
            {
                var reference = dialogReference;
                dialogReference = null;
                reference.Close -= CloseDialog;
                reference.Detach(CloseReason.Cancel);
            }
        });
    }

    /// <summary>
    /// Opens the editor for <paramref name="fullSizeImageStream"/>. The task fails when the image is larger than
    /// <see cref="MaxFileSizes"/> or <see cref="ImageFile"/> has a format outside <see cref="AllowedFormats"/>.
    /// </summary>
    public Task ShowDialog(MemoryStream fullSizeImageStream)
    {
        try
        {
            Open(fullSizeImageStream);
            return Task.CompletedTask;
        }
        catch (Exception exception)
        {
            return Task.FromException(exception);
        }
    }

    private void Open(MemoryStream fullSizeImageStream)
    {
        if (fullSizeImageStream is null) throw new ArgumentNullException(nameof(fullSizeImageStream));

        var maxFileSize = MaxFileSizes.Value > 0 ? MaxFileSizes.Value : DefaultMaxFileSize;

        if (fullSizeImageStream.Length > maxFileSize)
        {
            throw new InvalidOperationException($"The image exceeds the configured maximum size of {maxFileSize} bytes.");
        }

        var imageFile = ImageFile.Value;
        var allowedFormats = AllowedFormats.Value ?? new List<string>();

        if (imageFile is not null && allowedFormats.Count > 0 && !IsAllowed(imageFile, allowedFormats))
        {
            throw new InvalidOperationException($"The image format '{imageFile.ContentType}' is not allowed.");
        }

        OnStarLoadingImage?.Invoke();

        var dialogConfig = new DialogConfig
        {
            LocalizedTitleKey = "ImageEditor.Title",
            HasBackdrop = true,
            HasTransparentBackdrop = false,
            Width = $"{ModalDialogWidth.Value}px",
            Height = $"{ModalDialogHeight.Value}px",
        };

        fullSizeImageStream.Position = 0;

        var dialogData = new DialogData
        {
            imageFile = fullSizeImageStream,
            ImageContainerHeight = ImageContainerHeight.Value,
            ImageContainerWidth = ImageContainerWidth.Value,
            ImagePreviewHeight = ImagePreviewHeight.Value,
            ImagePreviewWidth = ImagePreviewWidth.Value,
            FileName = imageFile?.Name,
            ModalDialogHeight = ModalDialogHeight.Value,
            ModalDialogWidth = ModalDialogWidth.Value,
            MaxFileSizes = maxFileSize,
            AllowedFormats = allowedFormats,
            ImageEditingControls = ImageEditingControls.Value,
            Presets = Presets.Value,
            LayerTools = LayerTools.Value,
            WorkingImageStream = fullSizeImageStream,
            MaxOutputDimension = MaxOutputDimension.Value,
            OutputFormat = OutputFormat.Value,
            OutputQuality = OutputQuality.Value,
        };

        OnEndLoadingImage?.Invoke();

        if (dialogReference is not null)
        {
            var previous = dialogReference;
            dialogReference = null;
            previous.Close -= CloseDialog;
            previous.Detach(CloseReason.Cancel);
        }

        dialogReference = dialogService.Open(reference => new ImageEditorContent
        {
            DialogData = dialogData,
            OverlayReferenceId = reference.GetOverlayReferenceId(),
        }, dialogConfig);

        dialogReference.Close += CloseDialog;
    }

    // Dnet.Blazor compares the format without its leading dot with the content type, and the format with the file extension.
    private static bool IsAllowed(ImageEditorFile file, List<string> formats)
    {
        var extension = Path.GetExtension(file.Name);
        foreach (var format in formats)
        {
            if (string.Equals(format.TrimStart('.'), file.ContentType, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(format, extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void CloseDialog(OverlayResult overlayDataResult)
    {
        if (dialogReference is not null)
        {
            dialogReference.Close -= CloseDialog;
            dialogReference = null;
        }

        if (overlayDataResult.CloseReason == CloseReason.Ok && overlayDataResult.ComponentData is MemoryStream stream)
        {
            OnImageSelected?.Invoke(stream);
        }
        else
        {
            OnCancel?.Invoke();
        }
    }
}
