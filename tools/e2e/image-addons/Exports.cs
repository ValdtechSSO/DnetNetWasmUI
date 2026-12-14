using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.Image;
using Dnet.Image.Gpu;
using Dnet.Image.Pdf;
using Dnet.Image.Vector;

public static class Exports
{
    private static RgbaImage Render()
    {
        var scene = SvgDocument.Parse("""
            <svg viewBox="0 0 16 8"><g transform="translate(2 1)" fill="#f80">
            <rect width="12" height="6"/><circle fill="#00f" cx="6" cy="3" r="2"/></g></svg>
            """);
        var image = SvgDocument.Parse(scene.ToSvg()).Render(32, 16);
        return SvgDocument.Parse(SvgDocument.FromImage(image).ToSvg()).Render();
    }

    [JSExport("svg")]
    public static byte[] Svg() => Render().Pixels.ToArray();

    [JSExport("pdf")]
    public static byte[] Pdf()
    {
        var doc = new PdfDocument();
        var image = Render();
        doc.AddPage(image);
        doc.AddPage(image, PdfPageSize.A4);
        return doc.Encode();
    }

    [JSExport("filter")]
    public static async Task<byte[]> Filter(byte[] pixels, int width, int operation, int mode)
    {
        var image = new RgbaImage(pixels, width, pixels.Length / 4 / width);
        var pipeline = new GpuPipeline();
        _ = operation switch
        {
            1 => pipeline.Invert(),
            2 => pipeline.Grayscale(),
            3 => pipeline.Brightness(-31),
            4 => pipeline.Threshold(140),
            5 => pipeline.Blur3x3(),
            6 => pipeline.Sharpen(),
            _ => pipeline.Invert().Brightness(21).Blur3x3().Sharpen().Grayscale().Threshold(115)
        };
        var result = await pipeline.RunAsync(image, (GpuBackend)mode);
        if (!image.Pixels.SequenceEqual(pixels) || ReferenceEquals(image, result.Image))
            throw new InvalidOperationException("Source image changed.");
        if ((mode != 0 && result.Backend != (GpuBackend)mode)
            || (result.FallbackReason != null) != (mode == 0 && result.Backend == GpuBackend.Cpu))
            throw new InvalidOperationException("Incorrect backend report.");
        var bytes = new byte[pixels.Length + 1];
        result.Image.Pixels.CopyTo(bytes);
        bytes[^1] = (byte)result.Backend;
        return bytes;
    }
}
