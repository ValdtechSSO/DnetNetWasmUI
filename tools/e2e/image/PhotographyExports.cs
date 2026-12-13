using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image;

namespace ImageBench;

// Keep the new API out of the pinned 148-operation DnetImageLab comparison.
public static partial class Exports
{
    private static PhotoHistogram? histogram;

    [JSExport("photoRun")]
    public static void PhotoRun(int operation)
    {
        switch (operation)
        {
            case 0: histogram = Photography.Histogram(image); break;
            case 1: Photography.Levels(image, 16, 235, 1.2, 4, 250); break;
            case 2: Photography.Curves(image, [new(0,0), new(64,40), new(192,216), new(255,255)]); break;
            case 3: Photography.Exposure(image, 0.75); break;
            case 4: Photography.Temperature(image, 35); break;
            case 5: Photography.WhiteBalance(image); break;
            case 6: image = Transform.AutoCrop(image, tolerance: 3); break;
            case 7: Photography.WhiteBalance(image, new Rgb(145, 130, 115)); break;
            default: throw new System.ArgumentOutOfRangeException(nameof(operation));
        }
    }

    [JSExport("photoBins")]
    public static byte[] PhotoBins()
    {
        var h = histogram ?? throw new System.InvalidOperationException();
        var result = new byte[4096];
        MemoryMarshal.AsBytes(h.Red).CopyTo(result);
        MemoryMarshal.AsBytes(h.Green).CopyTo(result.AsSpan(1024));
        MemoryMarshal.AsBytes(h.Blue).CopyTo(result.AsSpan(2048));
        MemoryMarshal.AsBytes(h.Luma).CopyTo(result.AsSpan(3072));
        return result;
    }
}
