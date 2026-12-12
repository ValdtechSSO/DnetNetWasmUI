using System.Runtime.InteropServices.JavaScript;
using Dnet.Photon;

namespace PhotonBench;

public static partial class Exports
{
    [JSExport("offset")]
    public static void Offset(int channel, int offset) =>
        Effects.Offset(image, channel, offset);

    [JSExport("offset_red")]
    public static void OffsetRed(int offset) =>
        Effects.OffsetRed(image, offset);

    [JSExport("offset_green")]
    public static void OffsetGreen(int offset) =>
        Effects.OffsetGreen(image, offset);

    [JSExport("offset_blue")]
    public static void OffsetBlue(int offset) =>
        Effects.OffsetBlue(image, offset);

    [JSExport("multiple_offsets")]
    public static void MultipleOffsets(int offset, int first, int second) =>
        Effects.MultipleOffsets(image, offset, first, second);

    [JSExport("halftone")]
    public static void Halftone() =>
        Effects.Halftone(image);

    [JSExport("primary")]
    public static void Primary() =>
        Effects.Primary(image);

    [JSExport("colorize")]
    public static void Colorize() =>
        Effects.Colorize(image);

    [JSExport("solarize")]
    public static void Solarize() =>
        Effects.Solarize(image);

    [JSExport("solarize_retimg")]
    public static void SolarizeRetImg() =>
        image = Effects.SolarizeRetImg(image);

    [JSExport("adjust_brightness")]
    public static void AdjustBrightness(int brightness) =>
        Effects.AdjustBrightness(image, (short)brightness);

    [JSExport("inc_brightness")]
    public static void IncBrightness(int brightness) =>
        Effects.IncBrightness(image, (byte)brightness);

    [JSExport("dec_brightness")]
    public static void DecBrightness(int brightness) =>
        Effects.DecBrightness(image, (byte)brightness);

    [JSExport("adjust_contrast")]
    public static void AdjustContrast(double contrast) =>
        Effects.AdjustContrast(image, (float)contrast);

    [JSExport("tint")]
    public static void Tint(int r, int g, int b) =>
        Effects.Tint(image, (uint)r, (uint)g, (uint)b);

    [JSExport("horizontal_strips")]
    public static void HorizontalStrips(int count) =>
        Effects.HorizontalStrips(image, (byte)count);

    [JSExport("color_horizontal_strips")]
    public static void ColorHorizontalStrips(int count, int colorR, int colorG, int colorB) =>
        Effects.ColorHorizontalStrips(image, (byte)count, new Rgb((byte)colorR, (byte)colorG, (byte)colorB));

    [JSExport("vertical_strips")]
    public static void VerticalStrips(int count) =>
        Effects.VerticalStrips(image, (byte)count);

    [JSExport("color_vertical_strips")]
    public static void ColorVerticalStrips(int count, int colorR, int colorG, int colorB) =>
        Effects.ColorVerticalStrips(image, (byte)count, new Rgb((byte)colorR, (byte)colorG, (byte)colorB));

    [JSExport("oil")]
    public static void Oil(int radius, double intensity) =>
        Effects.Oil(image, radius, intensity);

    [JSExport("frosted_glass")]
    public static void FrostedGlass() =>
        Effects.FrostedGlass(image);

    [JSExport("pixelize")]
    public static void Pixelize(int size) =>
        Effects.Pixelize(image, size);

    [JSExport("normalize")]
    public static void Normalize() =>
        Effects.Normalize(image);

    [JSExport("dither")]
    public static void Dither(int depth) =>
        Effects.Dither(image, depth);

    [JSExport("duotone")]
    public static void Duotone(int firstR, int firstG, int firstB, int secondR, int secondG, int secondB) =>
        Effects.Duotone(image, new Rgb((byte)firstR, (byte)firstG, (byte)firstB), new Rgb((byte)secondR, (byte)secondG, (byte)secondB));

    [JSExport("neue")]
    public static void Neue() =>
        Filters.Neue(image);

    [JSExport("lix")]
    public static void Lix() =>
        Filters.Lix(image);

    [JSExport("ryo")]
    public static void Ryo() =>
        Filters.Ryo(image);

    [JSExport("filter")]
    public static void Filter(string name) =>
        Filters.Filter(image, name);

    [JSExport("lofi")]
    public static void Lofi() =>
        Filters.Lofi(image);

    [JSExport("pastel_pink")]
    public static void PastelPink() =>
        Filters.PastelPink(image);

    [JSExport("golden")]
    public static void Golden() =>
        Filters.Golden(image);

    [JSExport("cali")]
    public static void Cali() =>
        Filters.Cali(image);

    [JSExport("dramatic")]
    public static void Dramatic() =>
        Filters.Dramatic(image);

    [JSExport("monochrome_tint")]
    public static void MonochromeTint(int colorR, int colorG, int colorB) =>
        Filters.MonochromeTint(image, new Rgb((byte)colorR, (byte)colorG, (byte)colorB));

    [JSExport("duotone_violette")]
    public static void DuotoneViolette() =>
        Filters.DuotoneViolette(image);

    [JSExport("duotone_horizon")]
    public static void DuotoneHorizon() =>
        Filters.DuotoneHorizon(image);

    [JSExport("duotone_tint")]
    public static void DuotoneTint(int colorR, int colorG, int colorB) =>
        Filters.DuotoneTint(image, new Rgb((byte)colorR, (byte)colorG, (byte)colorB));

    [JSExport("duotone_lilac")]
    public static void DuotoneLilac() =>
        Filters.DuotoneLilac(image);

    [JSExport("duotone_ochre")]
    public static void DuotoneOchre() =>
        Filters.DuotoneOchre(image);

    [JSExport("firenze")]
    public static void Firenze() =>
        Filters.Firenze(image);

    [JSExport("obsidian")]
    public static void Obsidian() =>
        Filters.Obsidian(image);
}
