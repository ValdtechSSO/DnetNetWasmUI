using System;
using System.Runtime.InteropServices;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

internal static class Effects16Scene
{
    private static readonly ImageDocument16 Image =
        new ImageDocument16([Photography16Scene.Source], cicp: new(9, 16, 0, true)).Crop(1, 1, 641, 361);

    internal static byte[] Render(int operation)
    {
        if (operation == 0) return AllOperations();
        var result = operation switch
        {
            1 => Image.Firenze(),
            2 => Image.DuotoneLilac(),
            3 => Image.Dither(10),
            4 => Image.FrostedGlass(),
            5 => Image.Oil(2, 20),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        return MemoryMarshal.AsBytes(result[0].Pixels).ToArray();
    }

    private static byte[] AllOperations()
    {
        const int width = 17, height = 13;
        var samples = new ushort[width * height * 4];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = (ushort)((i * 31427 + (i / 4) * 137 + 41) & 65535);
        var a = new ImageDocument16([new ImageFrame16(samples, width, height)]);
        Rgb16 key = new(31001, 23002, 47003);
        ImageDocument16[] cases =
        [
            a.Offset(1, 2), a.OffsetRed(3), a.OffsetGreen(1), a.OffsetBlue(2), a.MultipleOffsets(2, 1, 2),
            a.Halftone(), a.Primary(), a.Colorize(), a.Solarize(), a.SolarizeRetImg(), a.AdjustBrightness(-4001),
            a.IncBrightness(1234), a.DecBrightness(2345), a.AdjustContrast(43), a.Tint(1, 1207, 37),
            a.HorizontalStrips(3), a.VerticalStrips(4), a.ColorHorizontalStrips(3, key), a.ColorVerticalStrips(4, key),
            a.Pixelize(5), a.Normalize(), a.Dither(10), a.Duotone(key, new(1, 32767, 65535)),
            a.Oil(2, 20), a.FrostedGlass(),
            a.Neue(), a.Lix(), a.Ryo(), a.Lofi(), a.PastelPink(), a.Golden(), a.Cali(), a.Dramatic(),
            a.MonochromeTint(key), a.DuotoneViolette(), a.DuotoneHorizon(), a.DuotoneTint(key),
            a.DuotoneLilac(), a.DuotoneOchre(), a.Firenze(), a.Obsidian(), a.Filter("LOFI"),
            a.Filter("oceanic"), a.Filter("islands"), a.Filter("marine"), a.Filter("seagreen"),
            a.Filter("flagblue"), a.Filter("diamante"), a.Filter("liquid"), a.Filter("radio"),
            a.Filter("twenties"), a.Filter("rosetint"), a.Filter("bluechrome"), a.Filter("vintage"),
            a.Filter("perfume"), a.Filter("serenity"), a.Filter("golden"), a.Filter("pastel_pink"),
            a.Filter("cali"), a.Filter("dramatic"), a.Filter("firenze"), a.Filter("obsidian"),
            a.Filter("lofi"), a.Filter("mauve")
        ];
        int stride = samples.Length * sizeof(ushort);
        var bytes = new byte[cases.Length * stride];
        for (int i = 0; i < cases.Length; i++)
            MemoryMarshal.AsBytes(cases[i][0].Pixels).CopyTo(bytes.AsSpan(i * stride, stride));
        return bytes;
    }
}
