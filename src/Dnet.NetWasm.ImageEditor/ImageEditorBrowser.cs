using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services;
using Dnet.Photon;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace Dnet.NetWasm.ImageEditor;

/// <summary>
/// The browser side of the Dnet image editor (<see cref="IImageEditorBrowser"/>): <c>dnet-image-editor.mjs</c>, Dnet.Blazor's
/// <c>dnet-image-editor.js</c> ported to NetWasm's <c>[JSImport]</c> (ADR-0014). The image enters as a view of the stream's buffer
/// and leaves as a byte array; results cross as arrays mapped here by position.
/// </summary>
public sealed class ImageEditorBrowser : IImageEditorBrowser
{
    private readonly Dictionary<string, JSSubscription> subscriptions = new();
    private readonly ImageEditorEngine engine;

    /// <summary>Create an editor using Dnet.Photon in the application runtime.</summary>
    public ImageEditorBrowser() : this(ImageEditorEngine.DnetPhoton) { }

    /// <summary>Create an editor with a fixed engine for size-limited exports.</summary>
    public ImageEditorBrowser(ImageEditorEngine engine)
    {
        if (engine is not (ImageEditorEngine.Photon or ImageEditorEngine.DnetPhoton))
            throw new ArgumentOutOfRangeException(nameof(engine));
        this.engine = engine;
    }

    /// <inheritdoc />
    public async Task<ImageEditorSourceData> InitializeSource(string editorId, ArraySegment<byte> image, Element canvas, Element preview, Element viewport, ImageEditorOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));

        object[] source;
        using (var canvasHandle = BrowserDom.GetHandle(canvas))
        using (var previewHandle = BrowserDom.GetHandle(preview))
        using (var viewportHandle = BrowserDom.GetHandle(viewport))
        {
            source = await Js.InitializeSource(editorId, image, canvasHandle, previewHandle, viewportHandle,
                options.PreviewWidth, options.PreviewHeight, options.MinCropWidth, options.MinCropHeight,
                options.MaxOutputDimension, options.OutputFormat, options.OutputQuality);
        }

        return new ImageEditorSourceData
        {
            SourceWidth = Int(source[0]),
            SourceHeight = Int(source[1]),
            SourceFormat = source[2] as string ?? string.Empty,
            Zoom = Double(source[3]),
            DisplayWidth = Int(source[4]),
            DisplayHeight = Int(source[5]),
            CropLeft = Double(source[6]),
            CropTop = Double(source[7]),
            CropWidth = Double(source[8]),
            CropHeight = Double(source[9]),
        };
    }

    /// <inheritdoc />
    public IDisposable Subscribe(string editorId, Action<string, DraggedData?> notification)
    {
        if (notification is null) throw new ArgumentNullException(nameof(notification));

        var subscription = Js.Subscribe(editorId, (method, payload) => notification(method, payload.Length >= 8 ? Selection(payload, 0) : null));
        if (subscriptions.TryGetValue(editorId, out var previous)) previous.Dispose();
        subscriptions[editorId] = subscription;
        return new Unsubscriber(this, editorId, subscription);
    }

    /// <inheritdoc />
    public DraggedData AttachCrop(string editorId, Element board, Element cropContainer, Element cropBox, Element selectionBadge)
    {
        using var boardHandle = BrowserDom.GetHandle(board);
        using var containerHandle = BrowserDom.GetHandle(cropContainer);
        using var boxHandle = BrowserDom.GetHandle(cropBox);
        using var badgeHandle = BrowserDom.GetHandle(selectionBadge);
        return Selection(Js.AttachCrop(editorId, boardHandle, containerHandle, boxHandle, badgeHandle), 0);
    }

    /// <inheritdoc />
    public ImageEditorViewState SetZoom(string editorId, double factor) => View(Js.SetZoom(editorId, factor));

    /// <inheritdoc />
    public DraggedData SetAspectRatio(string editorId, double ratio) => Selection(Js.SetAspectRatio(editorId, ratio), 0);

    /// <inheritdoc />
    public DraggedData SetCropInSource(string editorId, double left, double top, double width, double height) =>
        Selection(Js.SetCropInSource(editorId, left, top, width, height), 0);

    /// <inheritdoc />
    public ImageEditorViewState Rotate(string editorId, bool clockwise) => View(Js.Rotate(editorId, clockwise));

    /// <inheritdoc />
    public ImageEditorViewState CropToSelection(string editorId) => View(Js.CropToSelection(editorId));

    /// <inheritdoc />
    public async Task<ImageEditorViewState> Reset(string editorId) => View(await Js.Reset(editorId));

    /// <inheritdoc />
    public void Flip(string editorId, bool horizontal) => Js.Flip(editorId, horizontal);

    /// <inheritdoc />
    public async Task<ImageEditorExportResult> ExportImage(string editorId, bool useCrop)
    {
        var result = engine == ImageEditorEngine.DnetPhoton
            ? await ExportManaged(editorId, useCrop)
            : await Js.ExportImage(editorId, useCrop);
        return new ImageEditorExportResult
        {
            Width = Int(result[0]),
            Height = Int(result[1]),
            Format = result[2] as string ?? string.Empty,
            Size = (long)Double(result[3]),
        };
    }

    private static async Task<object[]> ExportManaged(string editorId, bool useCrop)
    {
        // Keep the work canvas alive for this export only. Returning to C# before the resize
        // avoids a reentrant JS callback and a second application instance.
        using var plan = Js.PrepareExport(editorId, useCrop);
        var info = Js.ExportInfo(plan);
        int width = Int(info[0]), height = Int(info[1]), targetWidth = Int(info[2]), targetHeight = Int(info[3]);
        if (width == targetWidth && height == targetHeight) return await Js.EncodeNative(plan);

        var image = PhotonImage.TakeOwnership(Js.ExportPixels(plan), width, height);
        var resized = Transform.Resize(image, targetWidth, targetHeight, SamplingFilter.Lanczos3);
        var bytes = info[4] switch
        {
            "image/png" => resized.GetBytes(),
            "image/webp" => resized.GetBytesWebP(),
            "image/jpeg" => resized.GetBytesJpeg(Int(info[5])),
            _ => throw new NotSupportedException("Unsupported export format.")
        };
        return Js.CompleteExport(plan, bytes);
    }

    /// <inheritdoc />
    public Task<byte[]> GetResult(string editorId) => Js.GetResult(editorId);

    /// <inheritdoc />
    public Task PreloadPhotonWasm() =>
        engine == ImageEditorEngine.Photon ? Js.PreloadPhoton() : Task.CompletedTask;

    /// <inheritdoc />
    public void Dispose(string editorId)
    {
        if (subscriptions.TryGetValue(editorId, out var subscription))
        {
            subscriptions.Remove(editorId);
            subscription.Dispose();
        }

        Js.Dispose(editorId);
    }

    private static DraggedData Selection(double[] values, int offset) => new()
    {
        Left = values[offset],
        Top = values[offset + 1],
        Width = values[offset + 2],
        Height = values[offset + 3],
        OutputLeft = values[offset + 4],
        OutputTop = values[offset + 5],
        OutputWidth = values[offset + 6],
        OutputHeight = values[offset + 7],
    };

    private static ImageEditorViewState View(double[] values) => new()
    {
        SourceWidth = (int)values[0],
        SourceHeight = (int)values[1],
        Zoom = values[2],
        Selection = Selection(values, 3),
    };

    private static double Double(object? value) => value is double number ? number : Convert.ToDouble(value, CultureInfo.InvariantCulture);

    private static int Int(object? value) => (int)Double(value);

    private sealed class Unsubscriber : IDisposable
    {
        private readonly ImageEditorBrowser owner;
        private readonly string editorId;
        private JSSubscription? subscription;

        public Unsubscriber(ImageEditorBrowser owner, string editorId, JSSubscription subscription)
        {
            this.owner = owner;
            this.editorId = editorId;
            this.subscription = subscription;
        }

        public void Dispose()
        {
            var current = subscription;
            if (current is null) return;
            subscription = null;
            if (owner.subscriptions.TryGetValue(editorId, out var registered) && ReferenceEquals(registered, current))
            {
                owner.subscriptions.Remove(editorId);
            }

            current.Dispose();
        }
    }

    private static class Js
    {
        private const string Module = "dnet.imageeditor";

        [JSImport("initializeSource", Module)]
        public static extern Task<object[]> InitializeSource(string id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> image, JSObject canvas, JSObject preview, JSObject viewport,
            int previewWidth, int previewHeight, double minCropWidth, double minCropHeight, int maxOutputDimension, string? outputFormat, int outputQuality);

        [JSImport("subscribe", Module)]
        public static extern JSSubscription Subscribe(string id, Action<string, double[]> listener);

        [JSImport("attachCrop", Module)]
        public static extern double[] AttachCrop(string id, JSObject board, JSObject container, JSObject box, JSObject label);

        [JSImport("setZoom", Module)]
        public static extern double[] SetZoom(string id, double factor);

        [JSImport("setAspectRatio", Module)]
        public static extern double[] SetAspectRatio(string id, double ratio);

        [JSImport("setCropInSource", Module)]
        public static extern double[] SetCropInSource(string id, double x, double y, double width, double height);

        [JSImport("rotate", Module)]
        public static extern double[] Rotate(string id, bool clockwise);

        [JSImport("cropToSelection", Module)]
        public static extern double[] CropToSelection(string id);

        [JSImport("reset", Module)]
        public static extern Task<double[]> Reset(string id);

        [JSImport("flip", Module)]
        public static extern void Flip(string id, bool horizontal);

        [JSImport("exportImage", Module)]
        public static extern Task<object[]> ExportImage(string id, bool useCrop);

        [JSImport("prepareExport", Module)]
        public static extern JSObject PrepareExport(string id, bool useCrop);

        [JSImport("exportInfo", Module)]
        public static extern object[] ExportInfo(JSObject plan);

        [JSImport("exportPixels", Module)]
        public static extern byte[] ExportPixels(JSObject plan);

        [JSImport("encodeNative", Module)]
        public static extern Task<object[]> EncodeNative(JSObject plan);

        [JSImport("completeExport", Module)]
        public static extern object[] CompleteExport(JSObject plan, [JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> bytes);

        [JSImport("getResult", Module)]
        public static extern Task<byte[]> GetResult(string id);

        [JSImport("preloadPhoton", Module)]
        public static extern Task PreloadPhoton();

        [JSImport("dispose", Module)]
        public static extern void Dispose(string id);
    }
}
