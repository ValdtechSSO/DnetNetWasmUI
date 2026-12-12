// Adapted from photon-rs 0.3.3 and Palette 0.6.1 (D65 sRGB, Lab, Lch, Luv, Hsluv).
// See THIRD-PARTY-NOTICES.md.
namespace Dnet.Photon;

public static partial class ColourSpaces
{
    internal readonly record struct Lab(float L, float A, float B);
    private readonly record struct Xyz(float X, float Y, float Z);

    private const float WhiteX = 0.95047f;
    private const float WhiteZ = 1.08883f;
    private const float WhiteReciprocal = 1f / (WhiteX + 15f + 3f * WhiteZ);
    private const float WhiteU = 4f * WhiteX * WhiteReciprocal;
    private const float WhiteV = 9f * WhiteReciprocal;
    private const float Delta = 6f / 29f;
    private const float Epsilon = Delta * Delta * Delta;
    private const float Kappa = (29f / 3f) * (29f / 3f) * (29f / 3f);

    // Photon uses three distinct input conventions. The reciprocal multiplication in
    // Palette's u8 conversion can round differently from an explicit division by 255.
    private static readonly float[] Linear = BuildLinearTable(false, false);
    private static readonly float[] Formatted = BuildLinearTable(true, false);
    private static readonly float[] Unscaled = BuildLinearTable(false, true);

    private static float[] BuildLinearTable(bool format, bool unscaled)
    {
        var table = new float[256];
        for (var i = 0; i < table.Length; i++)
        {
            var x = unscaled ? i : format ? i * (1f / 255f) : i / 255f;
            table[i] = x <= 0.04045f ? x * (1f / 12.92f)
                : ColourMath.Power((x + 0.055f) * (1f / 1.055f), 2.4f);
        }
        return table;
    }

    private static byte Encode(float x, bool clampLinear)
    {
        if (x <= 0) return 0;
        // Palette clamps either before or after sRGB encoding depending on the target type.
        if (clampLinear && x > 1f) x = 1f;
        var encoded = x <= 0.0031308f ? x * 12.92f : ColourMath.Power(x, 1f / 2.4f) * 1.055f - 0.055f;
        return ToByte(encoded * 255f);
    }

    // Palette's rgb_to_xyz_matrix and its inverse evaluated at f32 precision for D65.
    private static Xyz ToXyz(float r, float g, float b) => new(
        0.412456393f * r + 0.357576132f * g + 0.180437490f * b,
        0.212672845f * r + 0.715152264f * g + 0.0721749961f * b,
        0.0193338953f * r + 0.119192004f * g + 0.950304151f * b);

    private static void WriteXyz(byte[] pixels, int i, Xyz xyz, bool clampLinear)
    {
        var (x, y, z) = xyz;
        pixels[i] = Encode(3.24045444f * x - 1.53713870f * y - 0.498531461f * z, clampLinear);
        pixels[i + 1] = Encode(-0.969265938f * x + 1.87601042f * y + 0.0415560305f * z, clampLinear);
        pixels[i + 2] = Encode(0.0556433834f * x - 0.204025820f * y + 1.05722499f * z, clampLinear);
    }

    private static float LabAxis(float x) => x > Epsilon ? ColourMath.CubeRoot(x) : (841f / 108f) * x + 4f / 29f;
    private static float InverseAxis(float x) => x > Delta ? x * x * x : (x - 4f / 29f) * (108f / 841f);

    private static Lab ToLab(Xyz xyz)
    {
        var x = LabAxis(xyz.X / WhiteX);
        var y = LabAxis(xyz.Y);
        var z = LabAxis(xyz.Z / WhiteZ);
        return new Lab(y * 116f - 16f, (x - y) * 500f, (y - z) * 200f);
    }

    internal static Lab PixelLab(byte red, byte green, byte blue) => ToLab(ToXyz(Linear[red], Linear[green], Linear[blue]));

    private static Xyz FromLab(float l, float a, float b)
    {
        var y = (l + 16f) * (1f / 116f);
        return new Xyz(InverseAxis(y + a * (1f / 500f)) * WhiteX, InverseAxis(y), InverseAxis(y - b * (1f / 200f)) * WhiteZ);
    }

    private static void Perceptual(PhotonImage image, bool hsluv, Adjustment mode, float amount)
    {
        var pixels = image.Buffer;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var xyz = ToXyz(Linear[pixels[i]], Linear[pixels[i + 1]], Linear[pixels[i + 2]]);
            var adjusted = hsluv ? AdjustHsluv(xyz, mode, amount) : AdjustLch(ToLab(xyz), mode, amount);
            WriteXyz(pixels, i, adjusted, true);
        }
    }

    internal static void AdjustSelected(byte[] pixels, int i, Adjustment mode, float amount)
    {
        var rotate = mode == Adjustment.ShiftHue;
        var table = rotate ? Unscaled : Formatted;
        var lab = ToLab(ToXyz(table[pixels[i]], table[pixels[i + 1]], table[pixels[i + 2]]));
        WriteXyz(pixels, i, AdjustLch(lab, mode, amount, true), rotate);
        pixels[i + 3] = 255;
    }

    private static Xyz AdjustLch(Lab lab, Adjustment mode, float amount, bool selective = false)
    {
        var light = Math.Clamp(lab.L, 0, 100);
        var hue = ColourMath.Hue(lab.B, lab.A);
        var chroma = MathF.Sqrt(lab.A * lab.A + lab.B * lab.B);
        if (mode == Adjustment.ShiftHue) hue += selective ? amount : amount * 360f;
        else if (mode is Adjustment.Lighten or Adjustment.Darken)
            light = Adjust(light, mode == Adjustment.Darken ? -amount : amount, 100);
        else chroma = Adjust(chroma, mode == Adjustment.Desaturate ? -amount : amount, 128);
        var (sin, cos) = ColourMath.SinCos(hue);
        return FromLab(light, chroma * cos, chroma * sin);
    }

    private static Xyz AdjustHsluv(Xyz xyz, Adjustment mode, float amount)
    {
        var denom = xyz.X + 15f * xyz.Y + 3f * xyz.Z;
        var inverse = denom == 0 ? 0 : 1f / denom;
        var light = xyz.Y > Epsilon ? 116f * ColourMath.Power(xyz.Y, 1f / 3f) - 16f : Kappa * xyz.Y;
        var u = 13f * light * (4f * xyz.X * inverse - WhiteU);
        var v = 13f * light * (9f * xyz.Y * inverse - WhiteV);
        var hue = ColourMath.Hue(v, u);
        var chroma = MathF.Sqrt((float)((double)u * u + (double)v * v));
        var limit = ChromaLimit(light, hue);
        var saturation = Math.Clamp(chroma / limit * 100f, 0, 100);
        light = Math.Clamp(light, 0, 100);
        if (mode == Adjustment.ShiftHue) hue += amount * 360f;
        else if (mode is Adjustment.Lighten or Adjustment.Darken)
            light = Adjust(light, mode == Adjustment.Darken ? -amount : amount, 100);
        else saturation = MathF.Min(100, Adjust(saturation, mode == Adjustment.Desaturate ? -amount : amount, 100));

        if (light < 1e-5f) return default;
        if (mode is Adjustment.ShiftHue or Adjustment.Lighten or Adjustment.Darken) limit = ChromaLimit(light, hue);
        chroma = saturation * limit * 0.01f;
        var (sin, cos) = ColourMath.SinCos(hue);
        var up = chroma * cos / (13f * light) + WhiteU;
        var vp = chroma * sin / (13f * light) + WhiteV;
        var t = (light + 16f) * (1f / 116f);
        var y = light > 8f ? t * t * t : light * (1f / Kappa);
        return new Xyz(y * 2.25f * up / vp, y, y * (3f - 0.75f * up - 5f * vp) / vp);
    }

    // HSLuv measures saturation relative to the first of six sRGB gamut boundaries
    // crossed by the hue ray. Palette constructs those lines in double precision.
    private static float ChromaLimit(float light, float hue)
    {
        if (light == 0) return float.PositiveInfinity;
        double l = light;
        var sub = Math.Pow(l + 16, 3) / 1560896;
        if (sub <= 0.0088564516) sub = l / 903.2962962;
        double radians = PositiveDegrees(hue) * (MathF.PI / 180f);
        var sin = Math.Sin(radians);
        var cos = Math.Cos(radians);
        var min = double.MaxValue;
        Boundary(3.240969941904521, -1.537383177570093, -0.498610760293);
        Boundary(-0.96924363628087, 1.87596750150772, 0.041555057407175);
        Boundary(0.055630079696993, -0.20397695888897, 1.056971514242878);
        return (float)min;

        void Boundary(double x, double y, double z)
        {
            var numerator = (284517 * x - 94839 * z) * sub;
            var intercept = (838422 * z + 769860 * y + 731718 * x) * l * sub;
            var divisor = (632260 * z - 126452 * y) * sub;
            for (var t = 0; t <= 1; t++)
            {
                var bottom = divisor + 126452 * t;
                var denom = sin - numerator / bottom * cos;
                if (Math.Abs(denom) <= 1e-6) continue;
                var length = (intercept - 769860 * t * l) / bottom / denom;
                if (length >= 0 && length < min) min = length;
            }
        }
    }
}
