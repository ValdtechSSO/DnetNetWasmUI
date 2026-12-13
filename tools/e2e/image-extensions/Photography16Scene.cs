using System;
using System.Runtime.InteropServices;
using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

internal static class Photography16Scene
{
    internal static readonly ImageFrame16 Source = CreateFrame();

    private static ImageFrame16 CreateFrame()
    {
        const int width = 642, height = 362;
        var pixels = new ushort[width * height * 4];
        for (int y = 1; y < height - 1; y++)
        for (int x = 1; x < width - 1; x++)
        {
            int p = (y * width + x) * 4;
            pixels[p] = (ushort)((x - 1) * 65535 / 639);
            pixels[p + 1] = (ushort)((y - 1) * 65535 / 359);
            pixels[p + 2] = (ushort)((x * 193 + y * 347) & 65535);
            pixels[p + 3] = (ushort)(1 + ((x * 131 + y * 103) % 65535));
        }
        return new ImageFrame16(pixels, width, height);
    }

    internal static byte[] Render(int transfer)
    {
        var source = new ImageDocument16([Source], cicp: new(transfer == 13 ? (byte)1 : (byte)9, (byte)transfer, 0, true));
        var adjusted = source.AutoCrop().Exposure(-0.5).Temperature(15).WhiteBalance()
            .Levels(128, 65000, 1.1)
            .Curves([new(0, 0), new(20000, 22345), new(65535, 65535)], PhotoChannel.Blue);
        if (adjusted.Width != 640 || adjusted.Height != 360) throw new InvalidOperationException("Unexpected crop.");
        var histogram = adjusted.Histogram();
        var pixels = MemoryMarshal.AsBytes(adjusted[0].Pixels);
        int size = histogram.Red.Length * sizeof(int);
        var output = new byte[pixels.Length + 4 * size];
        pixels.CopyTo(output);
        MemoryMarshal.AsBytes(histogram.Red).CopyTo(output.AsSpan(pixels.Length));
        MemoryMarshal.AsBytes(histogram.Green).CopyTo(output.AsSpan(pixels.Length + size));
        MemoryMarshal.AsBytes(histogram.Blue).CopyTo(output.AsSpan(pixels.Length + 2 * size));
        MemoryMarshal.AsBytes(histogram.Luma).CopyTo(output.AsSpan(pixels.Length + 3 * size));
        return output;
    }
}
