using System.Runtime.InteropServices.JavaScript;
using Dnet.Photon;

namespace PhotonBench;

public static partial class Exports
{
    [JSExport("gamma_correction")]
    public static void GammaCorrection(double r, double g, double b) =>
        ColourSpaces.GammaCorrection(image, (float)r, (float)g, (float)b);

    [JSExport("mix_with_colour")]
    public static void MixWithColour(int r, int g, int b, double amount) =>
        ColourSpaces.MixWithColour(image, new Rgb((byte)r, (byte)g, (byte)b), (float)amount);

    [JSExport("hsl")]
    public static void Hsl(string mode, double amount) =>
        ColourSpaces.Hsl(image, mode, (float)amount);

    [JSExport("hue_rotate_hsl")]
    public static void HueRotateHsl(double amount) =>
        ColourSpaces.HueRotateHsl(image, (float)amount);

    [JSExport("lighten_hsl")]
    public static void LightenHsl(double amount) =>
        ColourSpaces.LightenHsl(image, (float)amount);

    [JSExport("darken_hsl")]
    public static void DarkenHsl(double amount) =>
        ColourSpaces.DarkenHsl(image, (float)amount);

    [JSExport("saturate_hsl")]
    public static void SaturateHsl(double amount) =>
        ColourSpaces.SaturateHsl(image, (float)amount);

    [JSExport("desaturate_hsl")]
    public static void DesaturateHsl(double amount) =>
        ColourSpaces.DesaturateHsl(image, (float)amount);

    [JSExport("hsv")]
    public static void Hsv(string mode, double amount) =>
        ColourSpaces.Hsv(image, mode, (float)amount);

    [JSExport("hue_rotate_hsv")]
    public static void HueRotateHsv(double amount) =>
        ColourSpaces.HueRotateHsv(image, (float)amount);

    [JSExport("lighten_hsv")]
    public static void LightenHsv(double amount) =>
        ColourSpaces.LightenHsv(image, (float)amount);

    [JSExport("darken_hsv")]
    public static void DarkenHsv(double amount) =>
        ColourSpaces.DarkenHsv(image, (float)amount);

    [JSExport("saturate_hsv")]
    public static void SaturateHsv(double amount) =>
        ColourSpaces.SaturateHsv(image, (float)amount);

    [JSExport("desaturate_hsv")]
    public static void DesaturateHsv(double amount) =>
        ColourSpaces.DesaturateHsv(image, (float)amount);

    [JSExport("lch")]
    public static void Lch(string mode, double amount) =>
        ColourSpaces.Lch(image, mode, (float)amount);

    [JSExport("hue_rotate_lch")]
    public static void HueRotateLch(double amount) =>
        ColourSpaces.HueRotateLch(image, (float)amount);

    [JSExport("lighten_lch")]
    public static void LightenLch(double amount) =>
        ColourSpaces.LightenLch(image, (float)amount);

    [JSExport("darken_lch")]
    public static void DarkenLch(double amount) =>
        ColourSpaces.DarkenLch(image, (float)amount);

    [JSExport("saturate_lch")]
    public static void SaturateLch(double amount) =>
        ColourSpaces.SaturateLch(image, (float)amount);

    [JSExport("desaturate_lch")]
    public static void DesaturateLch(double amount) =>
        ColourSpaces.DesaturateLch(image, (float)amount);

    [JSExport("hsluv")]
    public static void Hsluv(string mode, double amount) =>
        ColourSpaces.Hsluv(image, mode, (float)amount);

    [JSExport("hue_rotate_hsluv")]
    public static void HueRotateHsluv(double amount) =>
        ColourSpaces.HueRotateHsluv(image, (float)amount);

    [JSExport("lighten_hsluv")]
    public static void LightenHsluv(double amount) =>
        ColourSpaces.LightenHsluv(image, (float)amount);

    [JSExport("darken_hsluv")]
    public static void DarkenHsluv(double amount) =>
        ColourSpaces.DarkenHsluv(image, (float)amount);

    [JSExport("saturate_hsluv")]
    public static void SaturateHsluv(double amount) =>
        ColourSpaces.SaturateHsluv(image, (float)amount);

    [JSExport("desaturate_hsluv")]
    public static void DesaturateHsluv(double amount) =>
        ColourSpaces.DesaturateHsluv(image, (float)amount);

    [JSExport("selective_lighten")]
    public static void SelectiveLighten(int r, int g, int b, double amount) =>
        Channels.SelectiveLighten(image, new Rgb((byte)r, (byte)g, (byte)b), (float)amount);

    [JSExport("selective_desaturate")]
    public static void SelectiveDesaturate(int r, int g, int b, double amount) =>
        Channels.SelectiveDesaturate(image, new Rgb((byte)r, (byte)g, (byte)b), (float)amount);

    [JSExport("selective_saturate")]
    public static void SelectiveSaturate(int r, int g, int b, double amount) =>
        Channels.SelectiveSaturate(image, new Rgb((byte)r, (byte)g, (byte)b), (float)amount);

    [JSExport("selective_hue_rotate")]
    public static void SelectiveHueRotate(int r, int g, int b, double amount) =>
        Channels.SelectiveHueRotate(image, new Rgb((byte)r, (byte)g, (byte)b), (float)amount);

    [JSExport("selective_color_convert")]
    public static void SelectiveColorConvert(int r, int g, int b, int nr, int ng, int nb, double amount) =>
        Channels.SelectiveColorConvert(image, new Rgb((byte)r, (byte)g, (byte)b), new Rgb((byte)nr, (byte)ng, (byte)nb), (float)amount);

    [JSExport("selective_greyscale")]
    public static void SelectiveGreyscale(int r, int g, int b) =>
        Channels.SelectiveGreyscale(image, new Rgb((byte)r, (byte)g, (byte)b));
}
