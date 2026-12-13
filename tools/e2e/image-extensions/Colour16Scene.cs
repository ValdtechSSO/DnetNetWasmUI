using System;
using System.Runtime.InteropServices;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

internal static class Colour16Scene
{
    private static readonly ImageDocument16 Image = new ImageDocument16([Photography16Scene.Source]).Crop(1,1,641,361);
    private static readonly ImageDocument16 Layer = Image.FlipH();
    private static readonly ImageDocument16 Pq = new([Image[0]], cicp: new(9,16,0,true));
    private static readonly Rgb16 Key = new(31001, 23002, 47003);

    internal static byte[] Render(int operation)
    {
        if (operation == 0) return AllOperations();
        var result = operation switch
        {
            1 => Image.HueRotateHsl(0.125),
            2 => Image.HueRotateLch(0.125),
            3 => Image.LightenHsluv(0.15),
            4 => Image.SelectiveSaturate(Key, 0.3),
            5 => Image.Blend(Layer, "soft_light"),
            6 => Pq.HueRotateLch(0.125),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        return MemoryMarshal.AsBytes(result[0].Pixels).ToArray();
    }

    private static byte[] AllOperations()
    {
        // Include dark and light pixels, partially transparent colours and adjacent 16-bit codes.
        const int width = 17, height = 13;
        var samples = new ushort[width * height * 4];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = (ushort)((i * 31427 + (i / 4) * 137 + 41) & 65535);
        ReadOnlySpan<ushort> swatches = [0,0,0,0, 65535,65535,65535,65535, 31001,23002,47003,17,
            31002,23002,47003,18, 65535,0,0,65535, 32768,32768,32768,32768, 0,65535,0,0];
        swatches.CopyTo(samples);
        var a = new ImageDocument16([new ImageFrame16(samples, width, height)]);
        var b = a.FlipV();
        var pq = new ImageDocument16([a[0]], cicp: new(9,16,0,true));
        var hlg = new ImageDocument16([a[0]], cicp: new(9,18,0,true));
        ImageDocument16[] cases =
        [
            a.GammaCorrection(0.8,1.25,2.2), a.MixWithColour(Key,0.3),
            a.Hsl("shift_hue",-0.6), a.HueRotateHsl(0.25), a.LightenHsl(0.2), a.DarkenHsl(0.3),
            a.SaturateHsl(0.45), a.DesaturateHsl(0.32),
            a.Hsv("lighten",0.17), a.HueRotateHsv(-0.2), a.LightenHsv(0.32), a.DarkenHsv(0.4),
            a.SaturateHsv(0.35), a.DesaturateHsv(0.2),
            a.Lch("shift_hue",0.4), a.HueRotateLch(0.25), a.LightenLch(0.1), a.DarkenLch(0.13),
            a.SaturateLch(0.35), a.DesaturateLch(0.5),
            a.Hsluv("saturate",0.25), a.HueRotateHsluv(-0.25), a.LightenHsluv(0.14), a.DarkenHsluv(0.2),
            a.SaturateHsluv(0.35), a.DesaturateHsluv(0.5),
            a.SelectiveHueRotate(Key,47), a.SelectiveHueRotate(Key,47,true), a.SelectiveLighten(Key,0.3),
            a.SelectiveSaturate(Key,0.4), a.SelectiveDesaturate(Key,0.35),
            a.SelectiveColorConvert(Key,new(12,101,50001),0.7), a.SelectiveGreyscale(Key),
            a.Blend(b,"over"), a.Blend(b,"atop"), a.Blend(b,"xor"), a.Blend(b,"plus"),
            a.Blend(b,"multiply"), a.Blend(b,"burn"), a.Blend(b,"difference"), a.Blend(b,"soft_light"),
            a.Blend(b,"screen"), a.Blend(b,"hard_light"), a.Blend(b,"dodge"), a.Blend(b,"exclusion"),
            a.Blend(b,"lighten"), a.Blend(b,"darken"), a.Blend(b,"overlay"),
            a.Watermark(b,-2,3), ImageDocument16.CreateGradient(width,height), a.ApplyGradient(),
            pq.HueRotateLch(0.18), hlg.LightenHsluv(0.23)
        ];
        int stride = samples.Length * sizeof(ushort);
        var result = new byte[cases.Length * stride];
        for (int i = 0; i < cases.Length; i++)
            MemoryMarshal.AsBytes(cases[i][0].Pixels).CopyTo(result.AsSpan(i * stride, stride));
        return result;
    }
}
