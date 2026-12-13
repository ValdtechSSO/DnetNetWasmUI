using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;

namespace DoclingLab;

public static partial class Exports
{
    private static int outlinedWords, positionedWords;

    [JSExport("outlinedWords")]
    public static int OutlinedWords() => outlinedWords;

    [JSExport("positionedWords")]
    public static int PositionedWords() => positionedWords;

    private static double[] previewInfo = [];

    [JSExport("previewInfo")]
    public static double[] PreviewInfo() => previewInfo;

    // Transfer raw RGBA to the canvas. Only exported pages need PNG compression.
    [JSImport("copyPreview", "doclingIO")]
    private static extern void CopyPreview([JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> pixels);

    [JSExport("previewPage")]
    public static void PreviewPage(int number, int limit) =>
        CopyPreview(Render(number,1,null,previewLimit: Math.Clamp(limit,1,4000)).Pixels);

    // Use the export scale, independent of the zoom and fallback resolution of the viewer.
    [JSExport("referencePage")]
    public static void ReferencePage(int number, int quality) =>
        CopyPreview(Render(number,quality,null,reference: true).Pixels);

    [JSExport("renderPage")]
    public static byte[] RenderPage(int number, int quality) => Render(number,quality,null).ToPng();

    private static RenderedPage Render(int number, int quality, Dictionary<int,IReadOnlyList<DocumentGlyph>>? alternate,
        DocumentPage? adjusted = null, int previewLimit = 0, bool reference = false)
    {
        var model = reference ? beforeFields ?? source : previewLimit > 0 ? source : document;
        if (number < 1 || number > model.Pages.Count) throw new ArgumentOutOfRangeException(nameof(number));
        var page = adjusted ?? model.Pages[number - 1];
        if (page.Width <= 0 || page.Height <= 0) throw new InvalidDataException("Unknown page size.");
        int limit = previewLimit > 0 ? previewLimit : quality == 2 ? 3000 : 1800;
        double scale = Math.Min(quality == 2 ? 6 : previewLimit > 3000 ? previewLimit / 1000d : 3, limit / Math.Max(page.Width, page.Height));
        RenderedPage image;
        if (ReferenceEquals(model,source) && adjusted == null && alternate == null)
        {
            // The session owns this cache exclusively. JS gets a copy, never a
            // reference to a raster that can be reused by the next document.
            previews ??= new PageRenderCache(model,24 * 1024 * 1024);
            var buffer = reusable;
            reusable = null;
            lastBuffer = null;
            image = previews.RenderPageCore(number,scale,null,8,buffer,recycle:true);
            lastBuffer = image.Buffer is { Length: <= 12 * 1024 * 1024 } pixels ? pixels : null;
        }
        else image = DocumentRendering.Render(model,number,page,scale,null,8,alternate);
        if (previewLimit > 0 || reference)
            previewInfo = [image.Region.Width, image.Region.Height, scale, page.Rotation];
        outlinedWords = image.OutlinedWords;
        positionedWords = image.PositionedWords;
        return image;
    }

    private static PageRenderCache? previews;
    private static byte[]? lastBuffer, reusable;

    private static long nextCollection = 16 * 1024 * 1024;

    private static void ResetPreviews()
    {
        bool hadPages = previews != null;
        previews = null;
        reusable = source.Pages.Count == 0 ? null : lastBuffer;
        lastBuffer = null;
        if (reusable != null) Array.Clear(reusable);
        // Only at a document boundary, after releasing the prior model and cache.
        // Leave headroom above the live set so large documents do not force a
        // collection on every edit. Never collect while paging or exporting.
        if (hadPages && GC.GetTotalMemory(false) >= nextCollection)
        {
            GC.Collect();
            nextCollection = Math.Max(16 * 1024 * 1024,GC.GetTotalMemory(false)+4 * 1024 * 1024);
        }
    }
}
