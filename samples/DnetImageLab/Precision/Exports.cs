using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace ImagePrecision;

public static partial class Exports
{
    private static PrecisionScene? scene;
    private static ImageDocument16? output;
    private static ushort[]? device;

    [JSExport("prepare")]
    public static void Prepare(byte[] file)
    {
        scene = new PrecisionScene(file);
        device = null;
        output = scene.Image;
    }

    [JSExport("prepareScan")]
    public static void PrepareScan()
    {
        scene = new PrecisionScene(chart: true);
        device = null;
        output = scene.Image;
    }

    [JSExport("detail")]
    public static double Detail() => scene!.Detail;

    [JSExport("similarity")]
    public static double Similarity() => scene!.Similarity;

    [JSExport("run")]
    public static void Run(int operation)
    {
        output = null;
        if (operation is 5 or 6 or 7)
        {
            device ??= new ushort[scene!.Image[0].Pixels.Length];
            scene!.RenderDevice(operation, device);
            return;
        }
        device = null;
        output = scene!.Run(operation);
    }

    [JSExport("pixels")]
    public static byte[] Pixels() => MemoryMarshal.AsBytes(
        device == null ? output![0].Pixels : device.AsSpan()).ToArray();

    [JSExport("width")]
    public static int Width() => (output ?? scene!.Image).Width;

    [JSExport("height")]
    public static int Height() => (output ?? scene!.Image).Height;

    [JSExport("png")]
    public static byte[] Png()
    {
        if (device != null)
        {
            output = new([ImageFrame16.TakeOwnership(device, Width(), Height())]);
            device = null;
        }
        return output!.Encode(ImageFileFormat.Png);
    }
}
