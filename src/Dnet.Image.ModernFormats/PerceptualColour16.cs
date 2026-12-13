// Colour operations adapted from Dnet.Image, photon-rs 0.3.3 and Palette 0.6.1. See THIRD-PARTY-NOTICES.md.
using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Rotate matching colours in LCh by degrees. Enable useOriginalScale to reproduce the unscaled sRGB convention.</summary>
    public ImageDocument16 SelectiveHueRotate(Rgb16 reference, double degrees, bool useOriginalScale = false) =>
        Perceptual(false, Adjustment.ShiftHue, (degrees % 360) / 360, reference, useOriginalScale: useOriginalScale);

    /// <summary>Lighten colours within 39 Lab units and make matches opaque.</summary>
    public ImageDocument16 SelectiveLighten(Rgb16 reference, double amount) =>
        Perceptual(false, Adjustment.Lighten, amount, reference);

    /// <summary>Increase chroma within 39 Lab units and make matches opaque.</summary>
    public ImageDocument16 SelectiveSaturate(Rgb16 reference, double amount) =>
        Perceptual(false, Adjustment.Saturate, amount, reference);

    /// <summary>Decrease chroma within 39 Lab units and make matches opaque.</summary>
    public ImageDocument16 SelectiveDesaturate(Rgb16 reference, double amount) =>
        Perceptual(false, Adjustment.Desaturate, amount, reference);

    /// <summary>Mix colours within 39 Lab units towards a replacement, preserving alpha.</summary>
    public ImageDocument16 SelectiveColorConvert(Rgb16 reference, Rgb16 replacement, double fraction)
    {
        if (!double.IsFinite(fraction) || fraction is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(fraction));
        return Perceptual(false, Adjustment.Replace, fraction, reference, replacement);
    }

    /// <summary>Make pixels at least 30 Lab units from the reference opaque greyscale.</summary>
    public ImageDocument16 SelectiveGreyscale(Rgb16 reference) => Perceptual(false, Adjustment.Grey, 1, reference);

    private const double WhiteX = 0.3127 / 0.3290;
    private const double WhiteZ = (1 - 0.3127 - 0.3290) / 0.3290;
    private const double WhiteU = 4 * WhiteX / (WhiteX + 15 + 3 * WhiteZ);
    private const double WhiteV = 9 / (WhiteX + 15 + 3 * WhiteZ);
    private const double Delta = 6d / 29;

    private readonly record struct Xyz(double X, double Y, double Z);
    private readonly record struct Lab(double L, double A, double B)
    {
        internal double DistanceSquared(Lab other)
        {
            double l = L - other.L, a = A - other.A, b = B - other.B;
            return l * l + a * a + b * b;
        }
    }

    private byte ColourPrimaries => Cicp is null or { ColorPrimaries: 2 } ? CicpPrimaries.Bt709 : Cicp.ColorPrimaries;

    private void ColourMatrices(Span<double> xyz, Span<double> rgb, WorkingIcc? icc)
    {
        if (icc != null)
        {
            // ICC colourants are already adapted to D50. Lab and HSLuv here use D65.
            const double x50 = 63190d / (63190 + 65536 + 54061);
            const double y50 = 65536d / (63190 + 65536 + 54061);
            Span<double> d65 = stackalloc double[9];
            if (!ChromaticityMath.TryGetBradfordAdaptation(x50, y50, [WhiteX, 1, WhiteZ], d65))
                throw new NotSupportedException("Invalid ICC white point.");
            ChromaticityMath.Multiply(d65, icc.Matrix, xyz);
            if (!ChromaticityMath.TryInvert(xyz, rgb)) throw new NotSupportedException("Non-invertible ICC matrix.");
            return;
        }
        Span<double> points = stackalloc double[6];
        if (!CicpPrimaries.TryGet(ColourPrimaries, points, out double x, out double y)
            || !ChromaticityMath.TryGetRgbToXyz(points, x, y, xyz))
            throw new NotSupportedException("Unsupported CICP primaries.");
        if (x != 0.3127 || y != 0.3290)
        {
            Span<double> adaptation = stackalloc double[9];
            Span<double> adapted = stackalloc double[9];
            if (!ChromaticityMath.TryGetBradfordAdaptation(x, y, [WhiteX, 1, WhiteZ], adaptation))
                throw new NotSupportedException("Unsupported source white point.");
            ChromaticityMath.Multiply(adaptation, xyz, adapted);
            adapted.CopyTo(xyz);
        }
        if (!ChromaticityMath.TryInvert(xyz, rgb))
            throw new NotSupportedException("Non-invertible colour matrix.");
    }

    private static Xyz ToXyz(ReadOnlySpan<double> m, double r, double g, double b) => new(
        m[0] * r + m[1] * g + m[2] * b,
        m[3] * r + m[4] * g + m[5] * b,
        m[6] * r + m[7] * g + m[8] * b);

    private static double LabAxis(double x) => x > Delta * Delta * Delta
        ? Math.Pow(x, 1d / 3) : x / (3 * Delta * Delta) + 4d / 29;

    private static double InverseAxis(double x) => x > Delta ? x * x * x : 3 * Delta * Delta * (x - 4d / 29);

    private static Lab ToLab(Xyz xyz)
    {
        double y = LabAxis(xyz.Y);
        return new Lab(116 * y - 16, 500 * (LabAxis(xyz.X / WhiteX) - y), 200 * (y - LabAxis(xyz.Z / WhiteZ)));
    }

    private ImageDocument16 Perceptual(bool hsluv, Adjustment mode, double amount,
        Rgb16? reference = null, Rgb16 replacement = default, bool useOriginalScale = false)
    {
        double change = AdjustmentAmount(mode, amount);
        if (change == 0) return this;
        var space = WorkingSpace();
        if (useOriginalScale && (space.Transfer != CicpTransfer.Srgb || ColourPrimaries != CicpPrimaries.Bt709))
            throw new NotSupportedException("Unscaled hue rotation requires sRGB.");
        var xyz = new double[9];
        var rgb = new double[9];
        ColourMatrices(xyz, rgb, space.Icc);
        double radians = mode == Adjustment.ShiftHue ? change * Math.Tau : 0;
        double sin = Math.Sin(radians), cos = Math.Cos(radians);
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            var red = space.Linear(0);
            var green = space.Linear(1);
            var blue = space.Linear(2);
            Lab target = reference is Rgb16 key
                ? ToLab(ToXyz(xyz, red[key.Red], green[key.Green], blue[key.Blue])) : default;
            for (int i = 0; i < src.Length; i += 4)
            {
                var point = ToXyz(xyz, red[src[i]], green[src[i + 1]], blue[src[i + 2]]);
                var lab = hsluv ? default : ToLab(point);
                dst[i + 3] = src[i + 3];
                if (reference.HasValue)
                {
                    double distance = lab.DistanceSquared(target);
                    if (mode == Adjustment.Grey ? distance < 30 * 30 : distance >= 39 * 39)
                    {
                        src.Slice(i, 3).CopyTo(dst[i..]);
                        continue;
                    }
                    if (mode == Adjustment.Replace)
                    {
                        MixPixel(src, dst, i, replacement, change);
                        continue;
                    }
                    dst[i + 3] = ushort.MaxValue;
                    if (mode == Adjustment.Grey)
                    {
                        dst[i] = dst[i + 1] = dst[i + 2] =
                            (ushort)((30 * src[i] + 59 * src[i + 1] + 11 * src[i + 2] + 50) / 100);
                        continue;
                    }
                    if (useOriginalScale)
                        lab = ToLab(ToXyz(xyz, SrgbTransfer.Decode(src[i] / 257d),
                            SrgbTransfer.Decode(src[i + 1] / 257d), SrgbTransfer.Decode(src[i + 2] / 257d)));
                }
                var adjusted = hsluv ? AdjustHsluv(point, rgb, mode, change, sin, cos)
                    : AdjustLch(lab, mode, change, sin, cos);
                for (int k = 0; k < 3; k++)
                {
                    int j = k * 3;
                    double value = rgb[j] * adjusted.X + rgb[j + 1] * adjusted.Y + rgb[j + 2] * adjusted.Z;
                    dst[i + k] = space.Encode(k, value);
                }
            }
        });
    }

    // Unlike exposure, rotated colour samples arrive in arbitrary order. Seek to
    // the first possible code by exponent and nine mantissa bits, then resolve
    // the exact output using the same half-code boundaries as the gain tables.
    private static class PqEncoder
    {
        private const int Shift = 52 - 9;
        private static readonly int First = Bucket(PqRounding.Boundaries[0]);
        private static readonly ushort[] Starts = CreateStarts();

        private static int Bucket(double value) => (int)(BitConverter.DoubleToInt64Bits(value) >> Shift);

        private static ushort[] CreateStarts()
        {
            var starts = new ushort[Bucket(1) - First];
            var boundaries = PqRounding.Boundaries;
            int code = 0;
            for (int i = 0; i < starts.Length; i++)
            {
                while (code < boundaries.Length && Bucket(boundaries[code]) < First + i) code++;
                starts[i] = (ushort)code;
            }
            return starts;
        }

        internal static ushort Encode(double value)
        {
            var boundaries = PqRounding.Boundaries;
            if (value < boundaries[0]) return 0;
            if (value >= boundaries[^1]) return ushort.MaxValue;
            int code = Starts[Bucket(value) - First];
            while (value >= boundaries[code]) code++;
            return (ushort)code;
        }
    }

    private static Xyz AdjustLch(Lab lab, Adjustment mode, double change, double sin, double cos)
    {
        double light = Math.Clamp(lab.L, 0, 100), a = lab.A, b = lab.B;
        if (mode == Adjustment.ShiftHue) (a, b) = (a * cos - b * sin, a * sin + b * cos);
        else if (mode is Adjustment.Lighten or Adjustment.Darken) light = Adjust(light, change, 100);
        else
        {
            double chroma = Math.Sqrt(a * a + b * b);
            double adjusted = Adjust(chroma, change, 128);
            if (chroma < 1e-8) (a, b) = (adjusted, 0);
            else { a *= adjusted / chroma; b *= adjusted / chroma; }
        }
        double y = (light + 16) / 116;
        return new Xyz(InverseAxis(y + a / 500) * WhiteX, InverseAxis(y), InverseAxis(y - b / 200) * WhiteZ);
    }

    private static Xyz AdjustHsluv(Xyz xyz, ReadOnlySpan<double> rgb, Adjustment mode, double change,
        double sin, double cos)
    {
        double light = Math.Clamp(116 * LabAxis(xyz.Y) - 16, 0, 100);
        double denominator = xyz.X + 15 * xyz.Y + 3 * xyz.Z;
        double u = denominator > 0 ? 4 * xyz.X / denominator - WhiteU : 0;
        double v = denominator > 0 ? 9 * xyz.Y / denominator - WhiteV : 0;
        double length = Math.Sqrt(u * u + v * v);
        if (length < 1e-12) (u, v, length) = (1, 0, 0);
        else { u /= length; v /= length; }

        double limit = GamutLimit(rgb, xyz.Y, u, v);
        double saturation = limit > 0 ? Math.Min(1, length / limit) : 0;
        if (mode == Adjustment.ShiftHue) (u, v) = (u * cos - v * sin, u * sin + v * cos);
        else if (mode is Adjustment.Lighten or Adjustment.Darken) light = Adjust(light, change, 100);
        else saturation = Adjust(saturation, change);

        if (light <= 0) return default;
        if (light >= 100) return new Xyz(WhiteX, 1, WhiteZ);
        double y = InverseAxis((light + 16) / 116);
        if (mode is Adjustment.ShiftHue or Adjustment.Lighten or Adjustment.Darken) limit = GamutLimit(rgb, y, u, v);
        double radius = saturation * limit;
        double up = WhiteU + radius * u, vp = WhiteV + radius * v;
        return new Xyz(y * 2.25 * up / vp, y, y * (3 - 0.75 * up - 5 * vp) / vp);
    }

    // At fixed Y, find the first intersection of a u'v' ray with any RGB cube face.
    // The usual 13 L* multiplier cancels in the ratio of chroma to maximum chroma.
    private static double GamutLimit(ReadOnlySpan<double> matrix, double y, double u, double v)
    {
        if (y <= 0 || y >= 1) return 0;
        double limit = double.PositiveInfinity;
        for (int i = 0; i < 9; i += 3)
        {
            double slope = y * ((2.25 * matrix[i] - 0.75 * matrix[i + 2]) * u
                + (matrix[i + 1] - 5 * matrix[i + 2]) * v);
            if (slope < 0) limit = Math.Min(limit, -y * WhiteV / slope);
            if (slope > v) limit = Math.Min(limit, (1 - y) * WhiteV / (slope - v));
        }
        return double.IsFinite(limit) ? limit : 0;
    }
}
