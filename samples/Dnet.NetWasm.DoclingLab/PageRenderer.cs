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
    [JSExport("previewPage")]
    public static byte[] PreviewPage(int number, int limit) =>
        Render(number,1,null,previewLimit: Math.Clamp(limit,1,4000));

    [JSExport("renderPage")]
    public static byte[] RenderPage(int number, int quality) => Render(number,quality,null);

    private static byte[] Render(int number, int quality, Dictionary<int,IReadOnlyList<DocumentGlyph>>? alternate,
        DocumentPage? adjusted = null, int previewLimit = 0)
    {
        var model = previewLimit > 0 ? source : document;
        if (number < 1 || number > model.Pages.Count) throw new ArgumentOutOfRangeException(nameof(number));
        var page = adjusted ?? model.Pages[number - 1];
        if (page.Width <= 0 || page.Height <= 0) throw new InvalidDataException("Unknown page size.");
        int limit = previewLimit > 0 ? previewLimit : quality == 2 ? 3000 : 1800;
        double scale = Math.Min(quality == 2 ? 6 : previewLimit > 3000 ? previewLimit / 1000d : 3, limit / Math.Max(page.Width, page.Height));
        RenderedPage image;
        if (previewLimit > 0)
        {
            if (cachedDocument != model)
            {
                cachedDocument = model;
                previews = new PageRenderCache(model, 24 * 1024 * 1024);
            }
            image = previews!.RenderPage(number,scale);
            previewInfo = [image.Region.Width, image.Region.Height, scale, page.Rotation];
        }
        else image = DocumentRendering.Render(model,number,page,scale,null,8,alternate);
        outlinedWords = image.OutlinedWords;
        positionedWords = image.PositionedWords;
        return previewLimit > 0 ? image.Pixels.ToArray() : image.ToPng();
    }

    private static DoclingDocument? cachedDocument;
    private static PageRenderCache? previews;
}
