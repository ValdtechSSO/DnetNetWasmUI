using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Chips;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Constants;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Models;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.ImageEditor;

/// <summary>
/// The image editor dialog that <see cref="DnetImageEditor"/> opens: crop, quarter turns, flips, zoom, ratio presets and the
/// selection in source pixels, with a live preview. Port of Dnet.Blazor's <c>ImageEditorContent</c>. The pixels live on a canvas
/// in the browser (<see cref="IImageEditorBrowser"/>, registered by the <c>Dnet.NetWasm.ImageEditor</c> package): the image is
/// decoded once and nothing is re-encoded until the result is needed.
/// </summary>
public sealed partial class ImageEditorContent : IDragAndDropJsCallbacks
{
    // Zoom levels the buttons step through. The picture opens fitted, which is a computed factor that need not be one of these.
    private static readonly double[] ZoomSteps = { 0.25, 0.5, 0.75, 1, 1.5, 2, 4 };

    // Button variants own their appearance; the editor only customizes spacing through Button's public tokens on each instance.
    private const string ToolButtonStyle = "--dnet-btn-padding: 0 var(--dnet-sys-space-3); --dnet-btn-min-width: 0;";

    private const string IconButtonStyle = "--dnet-btn-padding: 0; --dnet-btn-min-width: 0;";

    private const string PrimaryButtonStyle = "--dnet-btn-padding: 0 var(--dnet-sys-space-4);";

    // The ratio presets, as width / height. Zero means free.
    private static readonly double[] RatioOptions = { 0, 1, 4d / 3d, 16d / 9d };

    // Identifies this editor in the browser module: two editors on the same page never share state.
    private readonly string editorId = Guid.NewGuid().ToString("N");

    /// <summary>Gets or sets the dialog data used by this component.</summary>
    public DialogData DialogData { get; set; } = null!;

    /// <summary>
    /// The dialog this editor closes (Dnet.Blazor's cascading <c>OverlayReferenceId</c>). Zero takes the reference of the overlay
    /// the editor is built in.
    /// </summary>
    public int OverlayReferenceId { get; set; }

    private DnetLocalizer localizer = DnetLocalizer.SpanishFallback;
    private IStyleService styleService = null!;
    private IImageEditorService imageEditorService = null!;
    private IDialogService? dialogService;
    private ITooltipService? tooltipService;
    private IImageEditorBrowser? browser;

    private DnetImageEditorInterop? jsInterop;
    private ImageEditorSourceData? sourceData;
    private OverlayReference? tooltipReference;
    private List<ResizerData> resizerData = new();
    private List<ImageEditorControlType> imageEditingControls = new();

    private MemoryStream fullSizeImageStream = null!;
    private MemoryStream? workingImageStream;
    private MemoryStream? resultImageStream;

    private readonly Signal<string> subtitle = new(string.Empty);
    private readonly Signal<bool> initializationFailed = new(false);
    private readonly Signal<string> selectionLabel = new(string.Empty);
    private readonly Signal<string> previewCaption = new(string.Empty);
    private readonly Signal<string> zoomLabel = new(string.Empty);
    private readonly Signal<string?> cropStyles = new(null);
    private readonly Signal<int> cropX = new(0);
    private readonly Signal<int> cropY = new(0);
    private readonly Signal<int> cropWidth = new(0);
    private readonly Signal<int> cropHeight = new(0);
    private readonly Signal<double> ratio = new(0);
    private readonly Signal<bool> ready = new(false);

    // Dnet.Blazor keys the chip list on a revision so that Reset rebuilds it with no selection state: a keyed row here.
    private readonly Signal<IReadOnlyList<int>> ratioRevision = new(new[] { 0 });

    private int imageContainerHeight;
    private int imageContainerWidth;
    private int imgPreviewHeight;
    private int imgPreviewWidth;
    private int sourceWidth;
    private int sourceHeight;
    private double zoom = 1;
    private long lastExportSize;
    private bool cropDirty;
    private bool pixelsDirty;
    private List<ImageEditorPreset> presets = new();
    private readonly Signal<bool> processing = new(false);
    private readonly Signal<bool> processingFailed = new(false);
    private bool resultHandedOff;
    private bool applyingSelection;
    private bool disposed;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        styleService = TryInject<IStyleService>(out var styles) ? styles : new StyleService();
        imageEditorService = TryInject<IImageEditorService>(out var service) ? service : new ImageEditorService();
        dialogService = TryInject<IDialogService>(out var dialogs) ? dialogs : null;
        tooltipService = TryInject<ITooltipService>(out var tooltips) ? tooltips : null;
        browser = TryInject<IImageEditorBrowser>(out var registered) ? registered : null;
        if (OverlayReferenceId == 0) OverlayReferenceId = Use(DnetOverlay.CurrentReference)?.GetOverlayReferenceId() ?? 0;

        var dialogData = DialogData ?? throw new InvalidOperationException("ImageEditorContent needs DialogData.");
        fullSizeImageStream = dialogData.imageFile ?? throw new InvalidOperationException("ImageEditorContent needs DialogData.imageFile.");
        workingImageStream = dialogData.WorkingImageStream ?? dialogData.imageFile;
        imageContainerHeight = dialogData.ImageContainerHeight;
        imageContainerWidth = dialogData.ImageContainerWidth;
        imgPreviewHeight = dialogData.ImagePreviewHeight;
        imgPreviewWidth = dialogData.ImagePreviewWidth;
        imageEditingControls = dialogData.ImageEditingControls ?? new();
        if (browser is IImageEditorProcessor) presets = dialogData.Presets ?? new();
        resizerData = imageEditorService.InitializeResizers();

        OnMount(() => Run(InitializeEditor));
        OnCleanup(DisposeEditor);
    }

    private string CropContainerStyles() => styleService.GetCropContainerStyles(imageContainerHeight, imageContainerWidth);

    private string ImagePreviewStyles() => styleService.GetImagePreviewStyles(imgPreviewHeight, imgPreviewWidth);

    private async Task InitializeEditor()
    {
        try
        {
            if (browser is null)
            {
                throw new InvalidOperationException("No IImageEditorBrowser is registered: reference Dnet.NetWasm.ImageEditor and call services.AddDnetImageEditor().");
            }

            jsInterop = new DnetImageEditorInterop(this, browser, editorId) { LayerMoved = LayerMoved };
            fullSizeImageStream.Position = 0;

            var options = new ImageEditorOptions
            {
                PreviewWidth = imgPreviewWidth,
                PreviewHeight = imgPreviewHeight,
                MaxOutputDimension = DialogData.MaxOutputDimension,
                OutputFormat = DialogData.OutputFormat,
                OutputQuality = DialogData.OutputQuality > 0 ? DialogData.OutputQuality : 95,
            };

            // The bytes cross once, as a view of the stream's buffer: no base64, no copy in .NET.
            sourceData = await jsInterop.InitializeSource(fullSizeImageStream, canvas, previewCanvas, viewport, options);
            fullSizeImageStream.Position = 0;
        }
        catch (Exception exception)
        {
            if (disposed) return;
            Console.WriteLine($"Dnet.NetWasm: the image editor could not load the image. {exception.Message}");
            Scheduler.Batch(() =>
            {
                initializationFailed.Value = true;
                ready.Value = false;
            });
            return;
        }

        if (disposed) return;

        Scheduler.Batch(() =>
        {
            sourceWidth = sourceData.SourceWidth;
            sourceHeight = sourceData.SourceHeight;
            zoom = sourceData.Zoom > 0 ? sourceData.Zoom : 1;
            zoomLabel.Value = FormatZoom(zoom);
            subtitle.Value = BuildSubtitle();
            cropStyles.Value = styleService.GetStyles(sourceData.CropLeft, sourceData.CropTop, sourceData.CropHeight, sourceData.CropWidth);
            layersAvailable.Value = DialogData.LayerTools != null && browser is IImageEditorLayers &&
                (long)sourceWidth * sourceHeight <= 16777216;
            ready.Value = true;
        });

        // The crop chrome exists from the batch above on, so the overlay is hooked up now (the browser side applies the pending
        // DOM updates first). The preview follows the selection from that first moment, which is why the labels describe it too.
        var selection = jsInterop.AttachCrop(board, cropContainer, cropBox, selectionBadge);

        Scheduler.Batch(() =>
        {
            ApplySelection(selection);
            previewCaption.Value = FormatSelection();
        });

        // Only a browser configured for the original engine downloads a separate module.
        _ = PreloadPhotonAsync();
    }

    private async Task PreloadPhotonAsync()
    {
        try
        {
            if (jsInterop is not null) await jsInterop.PreloadPhotonWasm();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: Photon WASM could not be preloaded. {exception.Message}");
        }
    }

    /// <summary>Applies the selection to the working image and keeps a result at hand.</summary>
    private void OnCropImage() => Run(async () =>
    {
        if (!ready.Value || jsInterop is null || processing.Peek()) return;

        Scheduler.Batch(() => processing.Value = true);
        try
        {
            var view = jsInterop.CropToSelection();
            Scheduler.Batch(() => ApplyView(view));
            pixelsDirty = true;
            ClearResultStream();
            ClearLayers();
            await ExportAsync(useCrop: true);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the selected image could not be cropped. {exception.Message}");
        }
        finally
        {
            if (!disposed) Scheduler.Batch(() => processing.Value = false);
        }
    });

    private void ApplyPreset(ImageEditorPreset preset) => Run(async () =>
    {
        if (processing.Peek() || !ready.Value || browser is not IImageEditorProcessor processor) return;
        Scheduler.Batch(() =>
        {
            processing.Value = true;
            processingFailed.Value = false;
        });
        try
        {
            bool remember = layersAvailable.Peek() && ProjectEnabled;
            if (remember) ((IImageEditorProjects)browser).RememberPhoto(editorId);
            await processor.ApplyPreset(editorId, preset);
            if (disposed) return;
            pixelsDirty = true;
            ClearResultStream();
            if (remember) Scheduler.Batch(() => canRevertPhoto.Value = true);
            if (browser is not IImageEditorProjects) ClearLayers();
        }
        catch (Exception exception)
        {
            if (disposed) return;
            Console.WriteLine($"Dnet.NetWasm: the image adjustment failed. {exception.Message}");
            Scheduler.Batch(() => processingFailed.Value = true);
        }
        finally
        {
            if (!disposed) Scheduler.Batch(() => processing.Value = false);
        }
    });

    private void OnRotateLeft() => Rotate(clockwise: false);

    private void OnRotateRight() => Rotate(clockwise: true);

    private void Rotate(bool clockwise)
    {
        if (processing.Peek() || !ready.Value || jsInterop is null) return;

        try
        {
            var view = jsInterop.Rotate(clockwise);
            Scheduler.Batch(() => ApplyView(view));

            // A quarter turn changes the pixels, so the image has to be exported again before it can be handed over.
            pixelsDirty = true;
            ClearResultStream();
            ClearLayers();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the image could not be rotated. {exception.Message}");
        }
    }

    private void OnFlipHorizontal() => Flip(horizontal: true);

    private void OnFlipVertical() => Flip(horizontal: false);

    private void Flip(bool horizontal)
    {
        if (processing.Peek() || !ready.Value || jsInterop is null) return;

        try
        {
            // The flip only touches the canvas pixels: it is lossless and can be repeated as many times as the user wants.
            jsInterop.Flip(horizontal);

            pixelsDirty = true;
            ClearResultStream();
            ClearLayers();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the image could not be flipped. {exception.Message}");
        }
    }

    private void OnReset() => Run(async () =>
    {
        if (!ready.Value || jsInterop is null || processing.Peek()) return;

        Scheduler.Batch(() => processing.Value = true);
        try
        {
            var view = await jsInterop.ResetEditor();
            if (disposed) return;

            // Back to the untouched picture, so the caller gets its own bytes.
            cropDirty = false;
            pixelsDirty = false;
            Scheduler.Batch(() =>
            {
                processingFailed.Value = false;
                ApplyView(view);
                ClearLayers();
                ratio.Value = 0;
                ratioRevision.Value = new[] { ratioRevision.Peek()[0] + 1 };
            });
            ClearResultStream();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the image could not be reset. {exception.Message}");
        }
        finally
        {
            if (!disposed) Scheduler.Batch(() => processing.Value = false);
        }
    });

    private void OnZoomOut() => ZoomTo(NextZoom(-1));

    private void OnZoomIn() => ZoomTo(NextZoom(1));

    private void ZoomTo(double factor)
    {
        if (!ready.Value || jsInterop is null) return;

        try
        {
            var view = jsInterop.SetZoom(factor);
            Scheduler.Batch(() => ApplyView(view));
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the zoom could not be applied. {exception.Message}");
        }
    }

    private double NextZoom(int direction)
    {
        if (direction > 0)
        {
            foreach (var step in ZoomSteps)
            {
                if (step > zoom + 0.001) return step;
            }

            return ZoomSteps[ZoomSteps.Length - 1];
        }

        for (var index = ZoomSteps.Length - 1; index >= 0; index--)
        {
            if (ZoomSteps[index] < zoom - 0.001) return ZoomSteps[index];
        }

        return ZoomSteps[0];
    }

    private void OnRatioChanged(List<DnetChip> chips)
    {
        if (!ready.Value || jsInterop is null) return;

        var value = 0d;
        var selected = chips is { Count: > 0 } ? chips[0] : null;

        if (selected?.Value is not null)
        {
            double.TryParse(selected.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        try
        {
            ratio.Value = value;
            SyncRatioChips(value);
            var selection = jsInterop.SetAspectRatio(value);
            Scheduler.Batch(() => ApplySelection(selection));

            cropDirty = true;
            ClearResultStream();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the ratio could not be applied. {exception.Message}");
        }
    }

    // Dnet.Blazor re-renders this component after every chip click, and each chip then takes its Selected parameter again, even
    // an unchanged one: the chips always show the ratio in use (clicking the selected Free chip leaves it selected). A Prop only
    // applies changed values, so the chips are set here.
    private void SyncRatioChips(double value)
    {
        var current = RatioValue(value);
        var list = ratioList;
        if (list is null) return;
        foreach (var chip in list.Chips)
        {
            chip.SelectThisChip(chip.Value == current);
        }
    }

    private void OnCropXChanged(int value)
    {
        cropX.Value = value;
        ApplyFields();
    }

    private void OnCropYChanged(int value)
    {
        cropY.Value = value;
        ApplyFields();
    }

    private void OnCropWidthChanged(int value)
    {
        cropWidth.Value = value;
        ApplyFields();
    }

    private void OnCropHeightChanged(int value)
    {
        cropHeight.Value = value;
        ApplyFields();
    }

    // The panel fields are the other way into the selection: they speak source pixels, which is the size the export will have.
    private void ApplyFields()
    {
        if (!ready.Value || applyingSelection || jsInterop is null) return;

        try
        {
            var selection = jsInterop.SetCropInSource(cropX.Peek(), cropY.Peek(), cropWidth.Peek(), cropHeight.Peek());
            Scheduler.Batch(() => ApplySelection(selection));

            cropDirty = true;
            ClearResultStream();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the selection could not be applied. {exception.Message}");
        }
    }

    private async Task<MemoryStream> ReadResultAsync()
    {
        var result = await jsInterop!.GetResultStream();
        var maxAllowedSize = Math.Max(1, Math.Max(fullSizeImageStream.Length, lastExportSize));

        if (result.Length > maxAllowedSize)
        {
            result.Dispose();
            throw new InvalidOperationException($"The exported image is larger than the {maxAllowedSize} bytes the editor accepts.");
        }

        return result;
    }

    private async Task ExportAsync(bool useCrop)
    {
        var result = await jsInterop!.ExportImage(useCrop);

        lastExportSize = result.Size;

        var stream = await ReadResultAsync();
        if (disposed)
        {
            stream.Dispose();
            return;
        }

        ClearResultStream();
        resultImageStream = stream;
        Scheduler.Batch(() => previewCaption.Value = $"{result.Width} × {result.Height} px");
    }

    private void ClearResultStream()
    {
        if (resultImageStream is not null && OwnsResultStream())
        {
            resultImageStream.Dispose();
        }

        resultImageStream = null;
    }

    private bool OwnsResultStream() =>
        resultImageStream is not null &&
        !ReferenceEquals(resultImageStream, workingImageStream) &&
        !ReferenceEquals(resultImageStream, fullSizeImageStream);

    void IDragAndDropJsCallbacks.OnDragStart()
    {
    }

    void IDragAndDropJsCallbacks.OnDrag(DraggedData draggedData) => UpdateSelection(draggedData, commit: false);

    void IDragAndDropJsCallbacks.OnDragEnd(DraggedData draggedData) => UpdateSelection(draggedData, commit: true);

    void IDragAndDropJsCallbacks.OnResizeStart()
    {
    }

    void IDragAndDropJsCallbacks.OnResize(DraggedData draggedData) => UpdateSelection(draggedData, commit: false);

    void IDragAndDropJsCallbacks.OnResizeEnd(DraggedData draggedData) => UpdateSelection(draggedData, commit: true);

    private void UpdateSelection(DraggedData draggedData, bool commit)
    {
        if (disposed) return;

        // The browser has already drawn the new rectangle; .NET only tracks the result, which is why a gesture does not cost a
        // render per frame. The notifications arrive outside the framework's handlers, hence the batch.
        cropDirty = true;

        Scheduler.Batch(() => ApplySelection(draggedData, commit));

        ClearResultStream();
    }

    private void ApplyView(ImageEditorViewState? view)
    {
        if (view is null) return;

        sourceWidth = view.SourceWidth;
        sourceHeight = view.SourceHeight;
        zoom = view.Zoom > 0 ? view.Zoom : 1;
        zoomLabel.Value = FormatZoom(zoom);
        subtitle.Value = BuildSubtitle();

        ApplySelection(view.Selection);
    }

    // The panel fields move with the browser; the rendered geometry is only rewritten when a gesture commits, so a render
    // cannot snap the box back.
    private void ApplySelection(DraggedData? selection, bool commit = true)
    {
        if (selection is null) return;

        applyingSelection = true;

        cropX.Value = ToInt32(selection.OutputLeft);
        cropY.Value = ToInt32(selection.OutputTop);
        cropWidth.Value = ToInt32(selection.OutputWidth);
        cropHeight.Value = ToInt32(selection.OutputHeight);
        selectionLabel.Value = FormatSelection();

        if (commit)
        {
            cropStyles.Value = styleService.GetStyles(selection.Left, selection.Top, selection.Height, selection.Width);
        }

        applyingSelection = false;
    }

    // Convert.ToInt32(double): rounds half to even, as Dnet.Blazor does.
    private static int ToInt32(double value) => Convert.ToInt32(value);

    private string FormatSelection() =>
        cropWidth.Peek() <= 0 || cropHeight.Peek() <= 0 ? string.Empty : $"{cropWidth.Peek()} × {cropHeight.Peek()} px";

    private static string FormatZoom(double factor) => $"{Convert.ToInt32(Math.Round(factor * 100))}%";

    private string BuildSubtitle()
    {
        var size = $"{sourceWidth} × {sourceHeight} px";

        return string.IsNullOrWhiteSpace(DialogData.FileName) ? size : $"{DialogData.FileName} · {size}";
    }

    private static string RatioValue(double option) => option.ToString(CultureInfo.InvariantCulture);

    private string RatioLabel(double option)
    {
        if (option <= 0) return localizer["ImageEditor.FreeRatio"];
        if (Math.Abs(option - 1) < 0.0001) return "1:1";
        if (Math.Abs(option - (4d / 3d)) < 0.0001) return "4:3";
        if (Math.Abs(option - (16d / 9d)) < 0.0001) return "16:9";

        return option.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void ShowTooltip(string resourceKey, Element target)
    {
        HideTooltip();

        if (tooltipService is null) return;

        tooltipReference = tooltipService.Show(
            new TooltipConfig { MaxWidth = "180px", ShowDelay = 400 },
            () => new ImageEditorTooltipText { ResourceKey = resourceKey },
            target);
    }

    private void HideTooltip()
    {
        if (tooltipReference is null) return;

        tooltipService?.Close(new OverlayResult { OverlayReferenceId = tooltipReference.GetOverlayReferenceId() });
        tooltipReference = null;
    }

    private void CloseOverlay() => Run(async () =>
    {
        if (!ready.Value || processing.Peek()) return;

        Scheduler.Batch(() => processing.Value = true);
        try
        {
            if (resultImageStream is null)
            {
                if (!cropDirty && !pixelsDirty && !VisibleLayers)
                {
                    // Nothing was edited: the caller gets its own bytes back, untouched.
                    resultImageStream = workingImageStream ?? fullSizeImageStream;
                }
                else
                {
                    try
                    {
                        await ExportAsync(useCrop: cropDirty);
                    }
                    catch (Exception exception)
                    {
                        Console.WriteLine($"Dnet.NetWasm: the image could not be exported. {exception.Message}");
                        return;
                    }
                }
            }

            if (disposed || resultImageStream is null) return;

            resultImageStream.Position = 0;
            resultHandedOff = true;

            dialogService?.Close(new OverlayResult
            {
                CloseReason = CloseReason.Ok,
                ComponentData = resultImageStream,
                OverlayReferenceId = OverlayReferenceId,
            });
        }
        finally
        {
            if (!disposed) Scheduler.Batch(() => processing.Value = false);
        }
    });

    private void CancelOverlay()
    {
        HideTooltip();

        dialogService?.Close(new OverlayResult
        {
            CloseReason = CloseReason.Cancel,
            ComponentData = null,
            OverlayReferenceId = OverlayReferenceId,
        });
    }

    private bool ShowControl(ImageEditorControlType control) =>
        imageEditingControls is null || imageEditingControls.Count == 0 || imageEditingControls.Contains(control);

    private static string ResizerClass(string resizerType) => "dnet-crop-box-resizer " + GetResizerClass(resizerType);

    private static string GetResizerClass(string resizerType)
    {
        if (resizerType == ResizerType.TopLeft) return "dnet-crop-box-resizer-top-left";
        if (resizerType == ResizerType.TopCenter) return "dnet-crop-box-resizer-top-center";
        if (resizerType == ResizerType.TopRight) return "dnet-crop-box-resizer-top-right";
        if (resizerType == ResizerType.LeftCenter) return "dnet-crop-box-resizer-left-center";
        if (resizerType == ResizerType.RightCenter) return "dnet-crop-box-resizer-right-center";
        if (resizerType == ResizerType.BottomLeft) return "dnet-crop-box-resizer-bottom-left";
        if (resizerType == ResizerType.BottomCenter) return "dnet-crop-box-resizer-bottom-center";
        if (resizerType == ResizerType.BottomRight) return "dnet-crop-box-resizer-bottom-right";

        return string.Empty;
    }

    // Async work started by a handler: an unexpected failure is reported, never thrown into the browser's event loop.
    private static async void Run(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Dnet.NetWasm: the image editor failed. {exception.Message}");
        }
    }

    private void DisposeEditor()
    {
        disposed = true;
        HideTooltip();
        jsInterop?.Dispose();
        jsInterop = null;

        // Once the result is handed to the caller it belongs to the caller.
        if (!resultHandedOff && OwnsResultStream())
        {
            resultImageStream!.Dispose();
        }
    }
}
