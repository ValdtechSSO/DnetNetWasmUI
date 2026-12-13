using System;
using System.Runtime.InteropServices;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

internal static class Remaining16Scene
{
    internal static readonly ImageDocument16 Image =
        new ImageDocument16([Photography16Scene.Source], cicp: new(9, 16, 0, true)).Crop(1, 1, 641, 361);

    // Same deterministic sequence as DnetImageLab, restarted for each operation.
    private static Func<double> Samples()
    {
        uint state = 12345;
        return () =>
        {
            state = unchecked(state * 1664525 + 1013904223);
            return state / 4294967296d;
        };
    }

    internal const int Count = 29;

    private static ImageDocument16 Apply(ImageDocument16 image, int operation) => operation switch
    {
        1 => image.AlterChannel(1, -3),
        2 => image.AlterRedChannel(145),
        3 => image.AlterGreenChannel(65535),
        4 => image.AlterBlueChannel(-119),
        5 => image.AlterTwoChannels(2, 371, 0, -577),
        6 => image.AlterChannels(1023, -3001, 17),
        7 => image.RemoveChannel(0, 15307),
        8 => image.RemoveRedChannel(16701),
        9 => image.RemoveGreenChannel(12101),
        10 => image.RemoveBlueChannel(38251),
        11 => image.SwapChannels(1, 2),
        12 => image.Invert(),
        13 => image.Monochrome(14501, 2333, 312),
        14 => image.Grayscale(),
        15 => image.Sepia(),
        16 => image.GrayscaleHumanCorrected(),
        17 => image.Desaturate(),
        18 => image.DecomposeMin(),
        19 => image.DecomposeMax(),
        20 => image.GrayscaleShades(1024),
        21 => image.RGrayscale(),
        22 => image.GGrayscale(),
        23 => image.BGrayscale(),
        24 => image.SingleChannelGrayscale(3),
        25 => image.Threshold(32768),
        26 => image.AddNoiseRand(Samples()),
        27 => image.PinkNoise(Samples()),
        28 => image.DrawText("Ág Ω", -3, 1, 25),
        29 => image.DrawTextWithBorder("Ág Ω", 0, 8, 24),
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    internal static byte[] Render(int operation)
    {
        if (operation != 0) return MemoryMarshal.AsBytes(Apply(Image, operation)[0].Pixels).ToArray();
        var crop = Image.Crop(131, 53, 198, 84);
        int stride = crop[0].Pixels.Length * sizeof(ushort);
        var bytes = new byte[Count * stride];
        for (int i = 0; i < Count; i++)
            MemoryMarshal.AsBytes(Apply(crop, i + 1)[0].Pixels).CopyTo(bytes.AsSpan(i * stride, stride));
        return bytes;
    }
}
