// Adapted from photon-rs 0.3.3 colour_spaces.rs and Palette 0.6.1. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Photon;

/// <summary>An eight-bit sRGB colour without alpha.</summary>
public readonly record struct Rgb(byte Red, byte Green, byte Blue);

/// <summary>In-place colour adjustments on sRGB pixels. Alpha is preserved.</summary>
public static partial class ColourSpaces
{
    /// <summary>Apply independent gamma exponents to the red, green and blue channels.</summary>
    public static void GammaCorrection(PhotonImage image, float red, float green, float blue)
    {
        // A single load and store per RGBA pixel. The lookup values already occupy
        // their destination byte, leaving alpha untouched on either byte order.
        var r = BitConverter.IsLittleEndian ? 0 : 24;
        var g = BitConverter.IsLittleEndian ? 8 : 16;
        var b = BitConverter.IsLittleEndian ? 16 : 8;
        var alphaMask = BitConverter.IsLittleEndian ? 0xff000000u : 0xffu;
        Span<uint> reds = stackalloc uint[256];
        Span<uint> greens = stackalloc uint[256];
        Span<uint> blues = stackalloc uint[256];
        var invRed = 1f / red;
        var invGreen = 1f / green;
        var invBlue = 1f / blue;
        for (var i = 0; i < 256; i++)
        {
            var input = i / 255f;
            reds[i] = (uint)ToByte(255f * ColourMath.Power(input, invRed) + 0.5f) << r;
            greens[i] = (uint)ToByte(255f * ColourMath.Power(input, invGreen) + 0.5f) << g;
            blues[i] = (uint)ToByte(255f * ColourMath.Power(input, invBlue) + 0.5f) << b;
        }
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        for (var i = 0; i < pixels.Length; i++)
        {
            var pixel = pixels[i];
            pixels[i] = (pixel & alphaMask) | reds[(byte)(pixel >> r)]
                | greens[(byte)(pixel >> g)] | blues[(byte)(pixel >> b)];
        }
    }

    /// <summary>Blend a solid sRGB colour into the image at the given opacity.</summary>
    public static void MixWithColour(PhotonImage image, Rgb colour, float opacity)
    {
        var red = colour.Red * opacity;
        var green = colour.Green * opacity;
        var blue = colour.Blue * opacity;
        var factor = 1f - opacity;
        var pixels = image.Buffer;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = ToByte(red + pixels[i] * factor);
            pixels[i + 1] = ToByte(green + pixels[i + 1] * factor);
            pixels[i + 2] = ToByte(blue + pixels[i + 2] * factor);
        }
    }

    /// <summary>Adjust HSL using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public static void Hsl(PhotonImage image, string mode, float amount) =>
        Cylindrical(image, false, Parse(mode), amount);

    /// <summary>Rotate the hue in HSL by a fraction of a turn.</summary>
    public static void HueRotateHsl(PhotonImage image, float turns) => Hsl(image, "shift_hue", turns);

    /// <summary>Lighten in HSL by a relative amount.</summary>
    public static void LightenHsl(PhotonImage image, float amount) => Hsl(image, "lighten", amount);

    /// <summary>Darken in HSL by a relative amount.</summary>
    public static void DarkenHsl(PhotonImage image, float amount) => Hsl(image, "darken", amount);

    /// <summary>Saturate in HSL by a relative amount.</summary>
    public static void SaturateHsl(PhotonImage image, float amount) => Hsl(image, "saturate", amount);

    /// <summary>Desaturate in HSL by a relative amount.</summary>
    public static void DesaturateHsl(PhotonImage image, float amount) => Hsl(image, "desaturate", amount);

    /// <summary>Adjust HSV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public static void Hsv(PhotonImage image, string mode, float amount) =>
        Cylindrical(image, true, Parse(mode), amount);

    /// <summary>Rotate the hue in HSV by a fraction of a turn.</summary>
    public static void HueRotateHsv(PhotonImage image, float turns) => Hsv(image, "shift_hue", turns);

    /// <summary>Lighten in HSV by a relative amount.</summary>
    public static void LightenHsv(PhotonImage image, float amount) => Hsv(image, "lighten", amount);

    /// <summary>Darken in HSV by a relative amount.</summary>
    public static void DarkenHsv(PhotonImage image, float amount) => Hsv(image, "darken", amount);

    /// <summary>Saturate in HSV by a relative amount.</summary>
    public static void SaturateHsv(PhotonImage image, float amount) => Hsv(image, "saturate", amount);

    /// <summary>Desaturate in HSV by a relative amount.</summary>
    public static void DesaturateHsv(PhotonImage image, float amount) => Hsv(image, "desaturate", amount);

    /// <summary>Adjust LCH using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public static void Lch(PhotonImage image, string mode, float amount) =>
        Perceptual(image, false, Parse(mode), amount);

    /// <summary>Rotate the hue in LCH by a fraction of a turn.</summary>
    public static void HueRotateLch(PhotonImage image, float turns) => Lch(image, "shift_hue", turns);

    /// <summary>Lighten in LCH by a relative amount.</summary>
    public static void LightenLch(PhotonImage image, float amount) => Lch(image, "lighten", amount);

    /// <summary>Darken in LCH by a relative amount.</summary>
    public static void DarkenLch(PhotonImage image, float amount) => Lch(image, "darken", amount);

    /// <summary>Saturate in LCH by a relative amount.</summary>
    public static void SaturateLch(PhotonImage image, float amount) => Lch(image, "saturate", amount);

    /// <summary>Desaturate in LCH by a relative amount.</summary>
    public static void DesaturateLch(PhotonImage image, float amount) => Lch(image, "desaturate", amount);

    /// <summary>Adjust HSLUV using saturate, desaturate, lighten, darken or shift_hue (in turns). Other modes saturate.</summary>
    public static void Hsluv(PhotonImage image, string mode, float amount) =>
        Perceptual(image, true, Parse(mode), amount);

    /// <summary>Rotate the hue in HSLUV by a fraction of a turn.</summary>
    public static void HueRotateHsluv(PhotonImage image, float turns) => Hsluv(image, "shift_hue", turns);

    /// <summary>Lighten in HSLUV by a relative amount.</summary>
    public static void LightenHsluv(PhotonImage image, float amount) => Hsluv(image, "lighten", amount);

    /// <summary>Darken in HSLUV by a relative amount.</summary>
    public static void DarkenHsluv(PhotonImage image, float amount) => Hsluv(image, "darken", amount);

    /// <summary>Saturate in HSLUV by a relative amount.</summary>
    public static void SaturateHsluv(PhotonImage image, float amount) => Hsluv(image, "saturate", amount);

    /// <summary>Desaturate in HSLUV by a relative amount.</summary>
    public static void DesaturateHsluv(PhotonImage image, float amount) => Hsluv(image, "desaturate", amount);

    internal enum Adjustment { Saturate, Desaturate, Lighten, Darken, ShiftHue }

    private static Adjustment Parse(string mode) => mode switch
    {
        "lighten" => Adjustment.Lighten,
        "darken" => Adjustment.Darken,
        "desaturate" => Adjustment.Desaturate,
        "shift_hue" => Adjustment.ShiftHue,
        _ => Adjustment.Saturate
    };

    internal static byte ToByte(float value) => (byte)Math.Clamp(value, 0f, 255f);

    private static float PositiveDegrees(float degrees) => degrees - MathF.Floor(degrees / 360f) * 360f;

    private static float Adjust(float component, float amount, float maximum)
    {
        var range = amount >= 0 ? MathF.Max(0, maximum - component) : component;
        return MathF.Max(0, component + range * amount);
    }

    private static void Cylindrical(PhotonImage image, bool hsv, Adjustment mode, float amount)
    {
        var pixels = image.Buffer;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var r = pixels[i] / 255f;
            var g = pixels[i + 1] / 255f;
            var b = pixels[i + 2] / 255f;
            var max = MathF.Max(r, MathF.Max(g, b));
            var min = MathF.Min(r, MathF.Min(g, b));
            var sum = max + min;
            var level = hsv ? max : sum * 0.5f;
            float hue = 0, saturation = 0;
            if (max != min)
            {
                var delta = max - min;
                var sector = b > r && b > g ? (r - g) / delta + 4f
                    : r > g ? (g - b) / delta : (b - r) / delta + 2f;
                hue = sector * 60f;
                saturation = MathF.Min(1, delta / (hsv ? max : sum > 1 ? 2f - sum : sum));
            }
            if (mode == Adjustment.ShiftHue) hue += amount * 360f;
            else if (mode is Adjustment.Lighten or Adjustment.Darken)
                level = Adjust(level, mode == Adjustment.Darken ? -amount : amount, 1);
            else saturation = Adjust(saturation, mode == Adjustment.Desaturate ? -amount : amount, 1);

            var chroma = (hsv ? level : 1f - MathF.Abs(level * 2f - 1f)) * saturation;
            var h = PositiveDegrees(hue) / 60f;
            var x = chroma * (1f - MathF.Abs(h % 2f - 1f));
            var m = level - (hsv ? chroma : chroma * 0.5f);
            (r, g, b) = h switch
            {
                < 1 => (chroma, x, 0f),
                < 2 => (x, chroma, 0f),
                < 3 => (0f, chroma, x),
                < 4 => (0f, x, chroma),
                < 5 => (x, 0f, chroma),
                _ => (chroma, 0f, x)
            };
            pixels[i] = ToByte((r + m) * 255f);
            pixels[i + 1] = ToByte((g + m) * 255f);
            pixels[i + 2] = ToByte((b + m) * 255f);
        }
    }
}
