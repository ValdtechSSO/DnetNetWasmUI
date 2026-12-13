using System;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

#if INCLUDE_UHD
public static partial class Exports
{
    private static class UltraHd
    {
        internal static readonly ImageDocument16 Image = Create();
        internal static ImageDocument16? Output;

        private static ImageDocument16 Create()
        {
            var samples = new ushort[3840 * 2160 * 4];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = unchecked((ushort)(i * 193 + (i >> 10) * 347));
            return new ImageDocument16([new ImageFrame16(samples, 3840, 2160)]);
        }
    }

    [JSExport("edit4k")]
    public static void Edit4k(int operation)
    {
        UltraHd.Output = null;
        var source = UltraHd.Image;
        UltraHd.Output = operation switch
        {
            1 => source.AlterChannels(830, -1721, 347),
            2 => source.Invert(),
            3 => source.AdjustPhoto(-0.5, 15, 128, 65000, 1.1),
            4 => source.Exposure(-0.5).Temperature(15).Levels(128, 65000, 1.1),
            5 => source.RemoveGreenChannel(31023),
            6 => source.SwapChannels(0, 2),
            7 => source.SingleChannelGrayscale(1),
            8 => source.Desaturate(),
            9 => source.Sharpen(),
            10 => source.GaussianBlur(5),
            11 => source.SobelGlobal(),
            12 => source.DecomposeMin(),
            13 => source.DecomposeMax(),
            14 => source.Laplace(),
            _ => source
        };
    }

    [JSExport("check4k")]
    public static int Check4k()
    {
        int hash = 17;
        foreach (var sample in UltraHd.Output![0].Pixels)
            hash = unchecked((hash ^ sample) * 16777619);
        return hash;
    }
}
#endif
