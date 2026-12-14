using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Constants;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services
{
    /// <summary>
    /// Builds the inline styles the image editor needs. Crop geometry is written as custom properties
    /// (<c>--_crop-*</c>) rather than as finished <c>top/left</c> values: the stylesheet derives the box, the masks
    /// and the resizers from them, and the browser module rewrites the very same four properties on every pointer
    /// frame, so a gesture never needs a round trip to .NET. Port of Dnet.Blazor's <c>IStyleService</c>.
    /// </summary>
    public interface IStyleService
    {
        /// <summary>Returns the crop box geometry for the given rectangle, in display pixels.</summary>
        string GetStyles(double left, double top, double height, double width);

        /// <summary>Returns the styles that bound the box hosting the image and the crop overlay.</summary>
        string GetCropContainerStyles(int height, int width);

        /// <summary>Returns the styles that bound the preview box.</summary>
        string GetImagePreviewStyles(int height, int width);
    }

    /// <summary>The default <see cref="IStyleService"/>: the same strings as Dnet.Blazor's <c>StyleBuilder</c> output.</summary>
    public class StyleService : IStyleService
    {
        /// <inheritdoc />
        public string GetStyles(double left, double top, double height, double width) =>
            "--_crop-left:" + Pixels(left) + ";--_crop-top:" + Pixels(top) + ";--_crop-width:" + Pixels(width) + ";--_crop-height:" + Pixels(height) + ";";

        /// <inheritdoc />
        public string GetCropContainerStyles(int height, int width) =>
            "--_editor-stage-width:" + Pixels(width) + ";--_editor-stage-height:" + Pixels(height) + ";";

        /// <inheritdoc />
        public string GetImagePreviewStyles(int height, int width) =>
            "--_preview-max-width:" + Pixels(width) + ";--_preview-max-height:" + Pixels(height) + ";";

        private static string Pixels(double value) => value.ToString(CultureInfo.InvariantCulture) + "px";

        private static string Pixels(int value) => value.ToString(CultureInfo.InvariantCulture) + "px";
    }

    /// <summary>Port of Dnet.Blazor's <c>IImageEditorService</c>.</summary>
    public interface IImageEditorService
    {
        /// <summary>Returns the eight handles of the crop box. Their geometry lives in the component stylesheet.</summary>
        List<ResizerData> InitializeResizers();
    }

    /// <summary>The default <see cref="IImageEditorService"/>.</summary>
    public class ImageEditorService : IImageEditorService
    {
        /// <inheritdoc />
        public List<ResizerData> InitializeResizers()
        {
            const int size = 8;

            ResizerData Handle(string type, string cursor) => new() { ResizerType = type, Cursor = cursor, Height = size, Width = size };

            return new List<ResizerData>
            {
                Handle(ResizerType.TopCenter, "ns-resize"),
                Handle(ResizerType.BottomCenter, "ns-resize"),
                Handle(ResizerType.LeftCenter, "ew-resize"),
                Handle(ResizerType.RightCenter, "ew-resize"),
                Handle(ResizerType.TopLeft, "nwse-resize"),
                Handle(ResizerType.TopRight, "nesw-resize"),
                Handle(ResizerType.BottomLeft, "nesw-resize"),
                Handle(ResizerType.BottomRight, "nwse-resize"),
            };
        }
    }

    /// <summary>What the browser reports while the user drags or resizes the crop box. Port of Dnet.Blazor's <c>IDragAndDropJsCallbacks</c>.</summary>
    public interface IDragAndDropJsCallbacks
    {
        /// <summary>A move ended.</summary>
        void OnDragEnd(DraggedData draggedData);

        /// <summary>A move started.</summary>
        void OnDragStart();

        /// <summary>A move is in progress (throttled).</summary>
        void OnDrag(DraggedData draggedData);

        /// <summary>A resize ended.</summary>
        void OnResizeEnd(DraggedData draggedData);

        /// <summary>A resize started.</summary>
        void OnResizeStart();

        /// <summary>A resize is in progress (throttled).</summary>
        void OnResize(DraggedData draggedData);
    }

    /// <summary>Optional support for reusable overlays on the editor canvas.</summary>
    public interface IImageEditorLayers
    {
        /// <summary>Choose between positioning layers and adjusting the crop. Selection is a zero-based index or -1.</summary>
        void SetLayerMode(string editorId, bool editing, bool crop, int selected);

        /// <summary>Replace the ordered overlays, back to front. An empty list restores the underlying photo.</summary>
        Task SetLayers(string editorId, IReadOnlyList<ImageEditorLayer> layers);
    }

    /// <summary>Support editable project files and preserve overlays across photo adjustments.</summary>
    public interface IImageEditorProjects : IImageEditorLayers
    {
        /// <summary>Retain the base photo once for the current series of adjustments.</summary>
        void RememberPhoto(string editorId);
        /// <summary>Restore the base photo without removing editable overlays.</summary>
        void RevertPhoto(string editorId);
        /// <summary>Save the working photo and ordered overlays as a local file.</summary>
        Task SaveProject(string editorId);
        /// <summary>Open a local project, allowing only registered SVG presets. Cancellation returns null.</summary>
        Task<ImageEditorProject?> OpenProject(string editorId, IReadOnlyList<ImageEditorLayerPreset> presets);
    }

    /// <summary>Optional browser capability for transforming the full working canvas before export.</summary>
    public interface IImageEditorProcessor
    {
        /// <summary>Apply a preset once and update the canvas and crop preview without encoding an intermediate image.</summary>
        Task ApplyPreset(string editorId, ImageEditorPreset preset);
    }

    /// <summary>
    /// The browser side of the image editor: Dnet.Blazor's <c>window.dnetimageeditor</c> module. The editor keeps its
    /// pixels on a canvas and its crop geometry in the DOM, so these calls carry ids, elements and numbers; the image
    /// crosses the boundary twice, as bytes, without base64. Every call names the editor, so several editors on one
    /// page never share state. Registered by the <c>Dnet.NetWasm.ImageEditor</c> package
    /// (<c>services.AddDnetImageEditor()</c>), which includes the browser module and lazy Dnet.Image processor.
    /// Missing registration shows the initialization error.
    /// </summary>
    public interface IImageEditorBrowser
    {
        /// <summary>Decodes the image and draws it on the editor canvas; the bytes are read before the call returns its task.</summary>
        Task<ImageEditorSourceData> InitializeSource(string editorId, ArraySegment<byte> image, Element canvas, Element preview, Element viewport, ImageEditorOptions options);

        /// <summary>Receives the gesture notifications of an editor (<c>OnDragStart</c>, <c>OnDrag</c>, … with their payload).</summary>
        IDisposable Subscribe(string editorId, Action<string, DraggedData?> notification);

        /// <summary>Wires the crop rectangle to the rendered overlay and reports the initial selection.</summary>
        DraggedData AttachCrop(string editorId, Element board, Element cropContainer, Element cropBox, Element selectionBadge);

        /// <summary>Sets the zoom factor and reports the resulting view.</summary>
        ImageEditorViewState SetZoom(string editorId, double factor);

        /// <summary>Locks the selection to a width/height ratio, or releases it with zero.</summary>
        DraggedData SetAspectRatio(string editorId, double ratio);

        /// <summary>Moves the selection to an explicit rectangle given in source pixels.</summary>
        DraggedData SetCropInSource(string editorId, double left, double top, double width, double height);

        /// <summary>Turns the picture a quarter turn, swapping its dimensions.</summary>
        ImageEditorViewState Rotate(string editorId, bool clockwise);

        /// <summary>Applies the selection to the working image, without re-encoding it.</summary>
        ImageEditorViewState CropToSelection(string editorId);

        /// <summary>Returns to the untouched picture and a centred selection.</summary>
        Task<ImageEditorViewState> Reset(string editorId);

        /// <summary>Mirrors the working image on the canvas, without re-encoding it.</summary>
        void Flip(string editorId, bool horizontal);

        /// <summary>Encodes the selection (or the whole image) at its native resolution and keeps it ready for <see cref="GetResult"/>.</summary>
        Task<ImageEditorExportResult> ExportImage(string editorId, bool useCrop);

        /// <summary>The encoded result, or the untouched original bytes when nothing was exported.</summary>
        Task<byte[]> GetResult(string editorId);

        /// <summary>Preloads the optional original module. The default engine returns a completed task.</summary>
        Task PreloadPhotonWasm();

        /// <summary>Removes the editor's listeners and releases its canvas and blobs.</summary>
        void Dispose(string editorId);
    }

    /// <summary>
    /// Talks to the image editor's browser module for one editor. Port of Dnet.Blazor's <c>DnetImageEditorInterop</c>:
    /// the same operations over <see cref="IImageEditorBrowser"/> instead of <c>IJSRuntime</c>, with elements instead of
    /// <c>ElementReference</c>s and bytes instead of stream references.
    /// </summary>
    public class DnetImageEditorInterop : IDisposable
    {
        private readonly IDragAndDropJsCallbacks owner;
        private readonly IImageEditorBrowser browser;
        private readonly string editorId;
        private IDisposable? subscription;
        internal Action<int, int, int>? LayerMoved { get; set; }
        private bool disposed;

        /// <summary>Creates the interop of the editor <paramref name="editorId"/>; gesture notifications go to <paramref name="owner"/>.</summary>
        public DnetImageEditorInterop(IDragAndDropJsCallbacks owner, IImageEditorBrowser browser, string editorId)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.browser = browser ?? throw new ArgumentNullException(nameof(browser));
            this.editorId = editorId ?? throw new ArgumentNullException(nameof(editorId));
        }

        /// <summary>The element's bounding box.</summary>
        public FlexibleConnectedPositionStrategyOrigin GetBoundingClientRect(Element element)
        {
            if (element is null) throw new ArgumentNullException(nameof(element));
            var rect = element.GetRect();
            return new FlexibleConnectedPositionStrategyOrigin
            {
                X = rect.X, Y = rect.Y, Width = rect.Width, Height = rect.Height,
                Top = rect.Top, Left = rect.Left, Bottom = rect.Bottom, Right = rect.Right,
            };
        }

        /// <summary>Decodes the image in the browser and draws it on the editor canvas. The bytes are not copied in .NET.</summary>
        public Task<ImageEditorSourceData> InitializeSource(MemoryStream image, Element canvas, Element preview, Element viewport, ImageEditorOptions options)
        {
            if (image is null) throw new ArgumentNullException(nameof(image));
            var bytes = image.TryGetBuffer(out var buffer) ? buffer : new ArraySegment<byte>(image.ToArray());
            subscription ??= browser.Subscribe(editorId, Notify);
            return browser.InitializeSource(editorId, bytes, canvas, preview, viewport, options);
        }

        /// <summary>Wires the crop rectangle to the rendered overlay and reports the initial selection.</summary>
        public DraggedData AttachCrop(Element board, Element cropContainer, Element cropBox, Element selectionBadge) =>
            browser.AttachCrop(editorId, board, cropContainer, cropBox, selectionBadge);

        /// <summary>Sets the zoom factor and reports the resulting view.</summary>
        public ImageEditorViewState SetZoom(double factor) => browser.SetZoom(editorId, factor);

        /// <summary>Locks the selection to a width/height ratio, or releases it with zero.</summary>
        public DraggedData SetAspectRatio(double ratio) => browser.SetAspectRatio(editorId, ratio);

        /// <summary>Moves the selection to an explicit rectangle given in source pixels.</summary>
        public DraggedData SetCropInSource(double left, double top, double width, double height) =>
            browser.SetCropInSource(editorId, left, top, width, height);

        /// <summary>Turns the picture a quarter turn, swapping its dimensions.</summary>
        public ImageEditorViewState Rotate(bool clockwise) => browser.Rotate(editorId, clockwise);

        /// <summary>Applies the selection to the working image, without re-encoding it.</summary>
        public ImageEditorViewState CropToSelection() => browser.CropToSelection(editorId);

        /// <summary>Returns to the untouched picture and a centred selection.</summary>
        public Task<ImageEditorViewState> ResetEditor() => browser.Reset(editorId);

        /// <summary>Mirrors the working image on the canvas, without re-encoding it.</summary>
        public void Flip(bool horizontal) => browser.Flip(editorId, horizontal);

        /// <summary>Encodes the selection at its native resolution and keeps it ready for the caller.</summary>
        public Task<ImageEditorExportResult> ExportImage(bool useCrop) => browser.ExportImage(editorId, useCrop);

        /// <summary>Reads the encoded result (or the untouched original) into a new stream, positioned at its start.</summary>
        public async Task<MemoryStream> GetResultStream()
        {
            var bytes = await browser.GetResult(editorId);
            return new MemoryStream(bytes, 0, bytes.Length, writable: true, publiclyVisible: true);
        }

        /// <summary>Preloads the optional original module. The default engine returns a completed task.</summary>
        public Task PreloadPhotonWasm() => browser.PreloadPhotonWasm();

        /// <summary>Forwards a move end to the owner.</summary>
        public void OnDragEnd(DraggedData draggedData) => owner.OnDragEnd(draggedData);

        /// <summary>Forwards a move start to the owner.</summary>
        public void OnDragStart() => owner.OnDragStart();

        /// <summary>Forwards a move to the owner.</summary>
        public void OnDrag(DraggedData draggedData) => owner.OnDrag(draggedData);

        /// <summary>Forwards a resize end to the owner.</summary>
        public void OnResizeEnd(DraggedData draggedData) => owner.OnResizeEnd(draggedData);

        /// <summary>Forwards a resize start to the owner.</summary>
        public void OnResizeStart() => owner.OnResizeStart();

        /// <summary>Forwards a resize to the owner.</summary>
        public void OnResize(DraggedData draggedData) => owner.OnResize(draggedData);

        private void Notify(string method, DraggedData? payload)
        {
            if (disposed) return;
            switch (method)
            {
                case "OnLayerMove":
                    if (payload is not null) LayerMoved?.Invoke((int)payload.Width, (int)payload.Left, (int)payload.Top);
                    break;
                case "OnDragStart": OnDragStart(); break;
                case "OnDrag": if (payload is not null) OnDrag(payload); break;
                case "OnDragEnd": if (payload is not null) OnDragEnd(payload); break;
                case "OnResizeStart": OnResizeStart(); break;
                case "OnResize": if (payload is not null) OnResize(payload); break;
                case "OnResizeEnd": if (payload is not null) OnResizeEnd(payload); break;
            }
        }

        /// <summary>Removes the editor's listeners and releases its browser state.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            subscription?.Dispose();
            subscription = null;
            browser.Dispose(editorId);
        }
    }
}
