#if INCLUDE_REMAINING16 && INCLUDE_HDR && !NO_MODERN && !DECODE_ONLY && !ONLY_AVIF && !ONLY_HEIC && !ONLY_JXL
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

public static partial class Exports
{
    [JSImport("create", "rgba16")]
    private static extern int Create(int width, int height);

    [JSImport("read", "rgba16")]
    private static extern int Read(int handle);

    [JSImport("width", "rgba16")]
    private static extern int DataWidth(int handle);

    [JSImport("height", "rgba16")]
    private static extern int DataHeight(int handle);

    [JSImport("copy", "rgba16")]
    private static extern void CopyData(int handle, [JSMarshalAs<JSType.MemoryView>] Span<byte> pixels);

    [JSImport("put", "rgba16")]
    private static extern void Put(int handle, [JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> pixels, int width, int height);

    private sealed class BrowserHost : IImageBrowser16<int, int>
    {
        public int Create(int width, int height) => Exports.Create(width, height);
        public int Read(int canvas) => Exports.Read(canvas);
        public int Width(int data) => DataWidth(data);
        public int Height(int data) => DataHeight(data);
        public void CopyPixels(int data, Span<ushort> destination) => CopyData(data, MemoryMarshal.AsBytes(destination));
        public void PutImageData(int canvas, ReadOnlySpan<ushort> pixels, int width, int height) =>
            Put(canvas, MemoryMarshal.AsBytes(pixels), width, height);
        public int CreateImageData(ReadOnlySpan<ushort> pixels, int width, int height)
        {
            int data = Create(width, height);
            PutImageData(data, pixels, width, height);
            return data;
        }
    }

    [JSExport("checkSurface16")]
    public static bool CheckSurface16()
    {
        var browser = new ImageBrowser16<int, int>(new BrowserHost());
        var doc = Remaining16Scene.Image.Crop(0, 0, 9, 7);
        int target = browser.ToImageData(doc[0]);
        int snapshot = browser.GetImageData(target);
        var loaded = browser.OpenImage(target);
        browser.PutImageData(target, doc.Invert()[0]);
        if (!loaded[0].Pixels.SequenceEqual(doc[0].Pixels) ||
            !doc[0].Pixels.SequenceEqual(browser.ToRawPixels(snapshot)) ||
            !browser.OpenImage(target)[0].Pixels.SequenceEqual(doc.Invert()[0].Pixels)) return false;
        int crop = browser.CropImageBrowser(snapshot, 4, 3, 2, 1);
        if (!browser.OpenImage(crop)[0].Pixels.SequenceEqual(doc.Crop(2, 1, 6, 4)[0].Pixels)) return false;
        int clipped = browser.ResizeImageBrowser(doc[0], 3, 6, SamplingFilter.Nearest);
        if (!browser.OpenImage(clipped)[0].Pixels.SequenceEqual(doc.ResizeNearest(3, 6).Crop(0, 0, 3, 3)[0].Pixels))
            return false;
        var resized = browser.OpenImage(browser.ResizeImageBrowser(doc[0], 5, 3, SamplingFilter.Lanczos3));
        return resized.Width == 5 && resized.Height == 5 &&
            resized.Crop(0, 0, 5, 3)[0].Pixels.SequenceEqual(doc.Resize(5, 3)[0].Pixels) &&
            resized[0].Pixels[60..].SequenceEqual(new ushort[40]);
    }
}
#endif
