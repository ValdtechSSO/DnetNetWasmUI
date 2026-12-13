// Adapted from Dnet.Image, photon-rs 0.3.3 and Palette 0.6.1. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Apply independent inverse gamma exponents to encoded RGB samples. Alpha is unchanged.</summary>
    public ImageDocument16 GammaCorrection(double red, double green, double blue)
    {
        if (!(red > 0) || !double.IsFinite(red)) throw new ArgumentOutOfRangeException(nameof(red));
        if (!(green > 0) || !double.IsFinite(green)) throw new ArgumentOutOfRangeException(nameof(green));
        if (!(blue > 0) || !double.IsFinite(blue)) throw new ArgumentOutOfRangeException(nameof(blue));
        if (red == 1 && green == 1 && blue == 1) return this;

        static ushort[]? Gamma(double gamma)
        {
            if (gamma == 1) return null;
            var table = new ushort[Range];
            for (int i = 0; i < table.Length; i++)
                table[i] = RoundSample(65535 * Math.Pow(i / 65535d, 1 / gamma));
            return table;
        }

        var r = Gamma(red);
        var g = green == red ? r : Gamma(green);
        var b = blue == red ? r : blue == green ? g : Gamma(blue);
        return MapRgb(r, g, b);
    }

    /// <summary>Mix encoded RGB with a constant colour at opacity 0–1, preserving alpha.</summary>
    public ImageDocument16 MixWithColour(Rgb16 colour, double opacity)
    {
        if (!double.IsFinite(opacity) || opacity is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
        if (opacity == 0) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            for (int i = 0; i < src.Length; i += 4)
            {
                MixPixel(src, dst, i, colour, opacity);
                dst[i + 3] = src[i + 3];
            }
        });
    }

    private static void MixPixel(ReadOnlySpan<ushort> src, Span<ushort> dst, int i, Rgb16 colour, double amount)
    {
        dst[i] = RoundSample(src[i] + amount * (colour.Red - src[i]));
        dst[i + 1] = RoundSample(src[i + 1] + amount * (colour.Green - src[i + 1]));
        dst[i + 2] = RoundSample(src[i + 2] + amount * (colour.Blue - src[i + 2]));
    }

    /// <summary>Adjust HSL using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public ImageDocument16 Hsl(string mode, double amount) =>
        Cylindrical(false, ParseAdjustment(mode), amount);

    /// <summary>Rotate the hue in HSL by a fraction of a turn.</summary>
    public ImageDocument16 HueRotateHsl(double turns) => Hsl("shift_hue", turns);

    /// <summary>Lighten in HSL by a relative amount.</summary>
    public ImageDocument16 LightenHsl(double amount) => Hsl("lighten", amount);

    /// <summary>Darken in HSL by a relative amount.</summary>
    public ImageDocument16 DarkenHsl(double amount) => Hsl("darken", amount);

    /// <summary>Saturate in HSL by a relative amount.</summary>
    public ImageDocument16 SaturateHsl(double amount) => Hsl("saturate", amount);

    /// <summary>Desaturate in HSL by a relative amount.</summary>
    public ImageDocument16 DesaturateHsl(double amount) => Hsl("desaturate", amount);

    /// <summary>Adjust HSV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public ImageDocument16 Hsv(string mode, double amount) =>
        Cylindrical(true, ParseAdjustment(mode), amount);

    /// <summary>Rotate the hue in HSV by a fraction of a turn.</summary>
    public ImageDocument16 HueRotateHsv(double turns) => Hsv("shift_hue", turns);

    /// <summary>Lighten in HSV by a relative amount.</summary>
    public ImageDocument16 LightenHsv(double amount) => Hsv("lighten", amount);

    /// <summary>Darken in HSV by a relative amount.</summary>
    public ImageDocument16 DarkenHsv(double amount) => Hsv("darken", amount);

    /// <summary>Saturate in HSV by a relative amount.</summary>
    public ImageDocument16 SaturateHsv(double amount) => Hsv("saturate", amount);

    /// <summary>Desaturate in HSV by a relative amount.</summary>
    public ImageDocument16 DesaturateHsv(double amount) => Hsv("desaturate", amount);

    /// <summary>Adjust LCH using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public ImageDocument16 Lch(string mode, double amount) =>
        Perceptual(false, ParseAdjustment(mode), amount);

    /// <summary>Rotate the hue in LCH by a fraction of a turn.</summary>
    public ImageDocument16 HueRotateLch(double turns) => Lch("shift_hue", turns);

    /// <summary>Lighten in LCH by a relative amount.</summary>
    public ImageDocument16 LightenLch(double amount) => Lch("lighten", amount);

    /// <summary>Darken in LCH by a relative amount.</summary>
    public ImageDocument16 DarkenLch(double amount) => Lch("darken", amount);

    /// <summary>Saturate in LCH by a relative amount.</summary>
    public ImageDocument16 SaturateLch(double amount) => Lch("saturate", amount);

    /// <summary>Desaturate in LCH by a relative amount.</summary>
    public ImageDocument16 DesaturateLch(double amount) => Lch("desaturate", amount);

    /// <summary>Adjust HSLUV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public ImageDocument16 Hsluv(string mode, double amount) =>
        Perceptual(true, ParseAdjustment(mode), amount);

    /// <summary>Rotate the hue in HSLUV by a fraction of a turn.</summary>
    public ImageDocument16 HueRotateHsluv(double turns) => Hsluv("shift_hue", turns);

    /// <summary>Lighten in HSLUV by a relative amount.</summary>
    public ImageDocument16 LightenHsluv(double amount) => Hsluv("lighten", amount);

    /// <summary>Darken in HSLUV by a relative amount.</summary>
    public ImageDocument16 DarkenHsluv(double amount) => Hsluv("darken", amount);

    /// <summary>Saturate in HSLUV by a relative amount.</summary>
    public ImageDocument16 SaturateHsluv(double amount) => Hsluv("saturate", amount);

    /// <summary>Desaturate in HSLUV by a relative amount.</summary>
    public ImageDocument16 DesaturateHsluv(double amount) => Hsluv("desaturate", amount);

    private enum Adjustment { Saturate, Desaturate, Lighten, Darken, ShiftHue, Replace, Grey }

    private static Adjustment ParseAdjustment(string mode) => mode switch
    {
        "lighten" => Adjustment.Lighten,
        "darken" => Adjustment.Darken,
        "desaturate" => Adjustment.Desaturate,
        "shift_hue" => Adjustment.ShiftHue,
        _ => Adjustment.Saturate
    };

    private static double AdjustmentAmount(Adjustment mode, double amount)
    {
        if (!double.IsFinite(amount)) throw new ArgumentOutOfRangeException(nameof(amount));
        if (mode == Adjustment.ShiftHue) return amount % 1;
        if (amount is < -1 or > 1) throw new ArgumentOutOfRangeException(nameof(amount));
        return mode is Adjustment.Darken or Adjustment.Desaturate ? -amount : amount;
    }

    private static double Adjust(double value, double amount, double maximum = 1) =>
        value + (amount >= 0 ? Math.Max(0, maximum - value) : value) * amount;

    private ImageDocument16 Cylindrical(bool hsv, Adjustment mode, double amount)
    {
        double change = AdjustmentAmount(mode, amount);
        if (change == 0) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            for (int i = 0; i < src.Length; i += 4)
            {
                double r = src[i] / 65535d, g = src[i + 1] / 65535d, b = src[i + 2] / 65535d;
                double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                double delta = max - min, level = hsv ? max : (max + min) * 0.5;
                double h = 0, saturation = 0;
                if (delta > 0)
                {
                    h = max == r ? (g - b) / delta : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
                    saturation = Math.Min(1, delta / (hsv ? max : 1 - Math.Abs(2 * level - 1)));
                }
                if (mode == Adjustment.ShiftHue) h += change * 6;
                else if (mode is Adjustment.Lighten or Adjustment.Darken) level = Adjust(level, change);
                else saturation = Adjust(saturation, change);
                h -= 6 * Math.Floor(h / 6);
                double chroma = (hsv ? level : 1 - Math.Abs(2 * level - 1)) * saturation;
                double x = chroma * (1 - Math.Abs(h % 2 - 1));
                double m = level - (hsv ? chroma : chroma * 0.5);
                (r, g, b) = h switch
                {
                    < 1 => (chroma, x, 0d),
                    < 2 => (x, chroma, 0d),
                    < 3 => (0d, chroma, x),
                    < 4 => (0d, x, chroma),
                    < 5 => (x, 0d, chroma),
                    _ => (chroma, 0d, x)
                };
                dst[i] = RoundSample((r + m) * 65535);
                dst[i + 1] = RoundSample((g + m) * 65535);
                dst[i + 2] = RoundSample((b + m) * 65535);
                dst[i + 3] = src[i + 3];
            }
        });
    }
}
