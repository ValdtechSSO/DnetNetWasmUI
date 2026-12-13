using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.NetWasm.ImageEditor;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services;

namespace ImageBench;

/// <summary>Entry points for editor exports.</summary>
public static partial class Exports
{
    private static readonly ImageEditorBrowser Original = new(ImageEditorEngine.Photon);
    private static readonly ImageEditorBrowser Managed = new();

    // Programmatic editing does not synthesize pointer events.
    private sealed class Gestures : IDragAndDropJsCallbacks
    {
        public void OnDragStart() { }
        public void OnDrag(DraggedData data) { }
        public void OnDragEnd(DraggedData data) { }
        public void OnResizeStart() { }
        public void OnResize(DraggedData data) { }
        public void OnResizeEnd(DraggedData data) { }
    }

    private static readonly System.Collections.Generic.Dictionary<string, DnetImageEditorInterop> Editors = new();

    // The test page owns real DOM nodes without a component tree. Pass their JS handles to
    // the same bundled module as ImageEditorBrowser.InitializeSource and AttachCrop.
    [JSImport("node", "editor")]
    private static extern JSObject Node(string id, string name);

    [JSImport("initializeSource", "dnet.imageeditor")]
    private static extern Task<object[]> Initialize(string id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> bytes,
        JSObject canvas, JSObject preview, JSObject viewport, int previewWidth, int previewHeight,
        double minWidth, double minHeight, int cap, string format, int quality, bool managed);

    [JSImport("attachCrop", "dnet.imageeditor")]
    private static extern double[] Attach(string id, JSObject board, JSObject container, JSObject box, JSObject label);

    [JSExport("beginEdit")]
    public static async Task<int> BeginEdit(string id, byte[] bytes, string format, int cap, int quality)
    {
        var editor = new DnetImageEditorInterop(new Gestures(), id == "netwasm" ? Managed : Original, id);
        Editors.Add(id, editor);
        using var canvas = Node(id, "canvas");
        using var preview = Node(id, "preview");
        using var viewport = Node(id, "viewport");
        using var box = Node(id, "box");
        using var label = Node(id, "label");
        var source = await Initialize(id, new ArraySegment<byte>(bytes), canvas, preview, viewport, 160, 160, 1, 1, cap, format, quality, id == "netwasm");
        Attach(id, viewport, viewport, box, label);
        await editor.PreloadPhotonWasm();
        return Convert.ToInt32(source[0]);
    }

    [JSExport("editSelection")]
    public static void EditSelection(string id, int width, int height, bool transform)
    {
        var editor = Editors[id];
        if (transform)
        {
            editor.SetZoom(1.5);
            editor.Rotate(true);
            editor.Flip(true);
            (width, height) = (height, width);
        }
        var selection = editor.SetCropInSource(8, 8, width, height);
        if (selection.OutputWidth != width || selection.OutputHeight != height)
            throw new InvalidOperationException("Incorrect selection dimensions.");
        if (transform)
        {
            var view = editor.CropToSelection();
            if (view.SourceWidth != width || view.SourceHeight != height)
                throw new InvalidOperationException("Incorrect cropped dimensions.");
        }
    }

    [JSExport("closeEdit")]
    public static void CloseEdit(string id)
    {
        if (Editors.Remove(id, out var editor)) editor.Dispose();
    }

    private static byte[] lastExport = [];

    [JSExport("readExport")]
    public static byte[] ReadExport() => lastExport;

    [JSExport("exportSelection")]
    public static async Task<int> ExportSelection(string id)
    {
        var editor = Editors[id];
        var result = await editor.ExportImage(true);
        using var stream = await editor.GetResultStream();
        if (stream.Length != result.Size) throw new System.InvalidOperationException();
        lastExport = stream.GetBuffer();
        return lastExport.Length;
    }
}
