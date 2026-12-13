// Single-precision colour conversion helpers adapted from Rust libm 0.2.8 (FreeBSD msun).
// See THIRD-PARTY-NOTICES.md for the SunPro notice and MIT terms.
namespace Dnet.Image;

internal static class ColourMath
{
    // Match the f32 operations in the pinned WASM. A one-ulp change in a neutral Lab
    // coordinate can change the hue and therefore every channel after saturation.
    internal static float CubeSeed(float x) =>
        BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(x) / 3 + 709958130);

    internal static float CubeRoot(float x)
    {
        // Only positive, normal values above Palette's epsilon reach this path.
        double t = CubeSeed(x);
        for (var i = 0; i < 2; i++)
        {
            var cube = t * t * t;
            t = t * (2d * x + cube) / (x + cube + cube);
        }
        return (float)t;
    }

    internal static float Hue(float y, float x)
    {
        if (y == 0) return x < 0 ? 180f : 0f;
        if (x == 0) return y < 0 ? -90f : 90f;
        var angle = Atan(MathF.Abs(y / x));
        if (x < 0) angle = MathF.PI - (angle + 8.7422776573e-08f);
        return (y < 0 ? -angle : angle) * 57.29578f;
    }

    private static float Atan(float x)
    {
        float hi = 0, lo = 0;
        if (x >= 2.4375f)
        {
            x = -1f / x;
            hi = 1.5707962513f;
            lo = 7.5497894159e-08f;
        }
        else if (x >= 1.1875f)
        {
            x = (x - 1.5f) / (1f + 1.5f * x);
            hi = 0.98279368877f;
            lo = 3.4473217170e-08f;
        }
        else if (x >= 0.6875f)
        {
            x = (x - 1f) / (x + 1f);
            hi = 0.78539812565f;
            lo = 3.7748947079e-08f;
        }
        else if (x >= 0.4375f)
        {
            x = (2f * x - 1f) / (2f + x);
            hi = 0.46364760399f;
            lo = 5.0121582440e-09f;
        }
        var z = x * x;
        var w = z * z;
        var odd = z * (0.33333328366f + w * (0.14253635705f + w * 0.061687607318f));
        var even = w * (-0.19999158382f + w * -0.10648017377f);
        return hi - ((x * (odd + even) - lo) - x);
    }

    internal static (float Sin, float Cos) SinCos(float degrees)
    {
        var normalized = degrees - MathF.Ceiling((degrees + 180f) / 360f - 1f) * 360f;
        var angle = normalized * (MathF.PI / 180f);
        var magnitude = Math.Abs((double)angle);
        var quadrant = magnitude <= Math.PI / 4 ? 0 : magnitude <= 3 * Math.PI / 4 ? 1 : 2;
        var x = magnitude - quadrant * (Math.PI / 2);
        var z = x * x;
        var w = z * z;
        var s = (float)((x + z * x * (-0.16666666641626524 + z * 0.008333329385889463))
            + z * x * w * (-0.00019839334836096632 + z * 0.000002718311493989822));
        var c = (float)(((1d + z * -0.499999997251031) + w * 0.04166662332373906)
            + w * z * (-0.001388676377460993 + z * 0.00002439044879627741));
        if (quadrant == 1) (s, c) = (c, -s);
        else if (quadrant == 2) (s, c) = (-s, -c);
        return (angle < 0 ? -s : s, c);
    }

    private static float High(float x) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(x) & ~4095);

    // Reduced powf for positive normal sRGB/gamma inputs. Split log2 and exp2 into
    // high and low parts to retain the rounding of the reference transfer functions.
    internal static float Power(float x, float y)
    {
        if (x == 1f || y == 0f) return 1f;
        if (x == 0f || !float.IsFinite(x) || !float.IsFinite(y) || MathF.Abs(y) > 134217728f)
            return MathF.Pow(x, y);
        if (y == 1f) return x;
        if (y == 2f) return x * x;
        if (y == 0.5f) return MathF.Sqrt(x);
        var bits = BitConverter.SingleToInt32Bits(x);
        var exponent = (bits >> 23) - 127;
        var fraction = bits & 0x7fffff;
        var normalized = fraction | 0x3f800000;
        var upper = fraction > 0x1cc471 && fraction < 0x5db3d7;
        if (fraction >= 0x5db3d7)
        {
            exponent++;
            normalized -= 0x800000;
        }
        var a = BitConverter.Int32BitsToSingle(normalized);
        var basis = upper ? 1.5f : 1f;
        var reciprocal = 1f / (a + basis);
        var s = (a - basis) * reciprocal;
        var sh = High(s);
        var th = BitConverter.Int32BitsToSingle((((normalized >> 1) & ~4095) | 0x20000000)
            + 0x00400000 + (upper ? 0x00200000 : 0));
        var tl = a - (th - basis);
        var sl = reciprocal * (((a - basis) - sh * th) - sh * tl);
        var sq = s * s;
        var correction = sq * sq * (0.60000002384f + sq * (0.42857143283f + sq * (0.33333334327f
            + sq * (0.27272811532f + sq * (0.23066075146f + sq * 0.20697501302f)))));
        correction += sl * (sh + s);
        sq = sh * sh;
        th = High(3f + sq + correction);
        tl = correction - ((th - 3f) - sq);
        var u = sh * th;
        var v = sl * th + tl * s;
        var ph = High(u + v);
        var pl = v - (ph - u);
        var zh = 0.9619140625f * ph;
        var zl = -0.00011736857402f * ph + pl * 0.96179670095f + (upper ? 0.00000156322085f : 0f);
        var offset = upper ? 0.584960938f : 0f;
        var logHigh = High(zh + zl + offset + exponent);
        var logLow = zl - (((logHigh - exponent) - offset) - zh);
        var yh = High(y);
        pl = (y - yh) * logHigh + y * logLow;
        ph = yh * logHigh;
        var power = pl + ph;
        if (power < -125f || power > 126f) return MathF.Pow(x, y);
        var n = MathF.Abs(power) <= 0.5f ? 0 : (int)(power + MathF.CopySign(0.5f, power));
        ph -= n;
        var t = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(pl + ph) & ~32767);
        u = t * 0.693145752f;
        v = (pl - (t - ph)) * 0.69314718246f + t * 0.00000142860654f;
        var z = u + v;
        var w = v - (z - u);
        t = z * z;
        var p = z - t * (0.16666667163f + t * (-0.002777777845f + t * (0.00006613755977f
            + t * (-0.0000016533901999f + t * 0.000000041381369442f))));
        var r = (z * p) / (p - 2f) - (w + z * w);
        return BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(1f - (r - z)) + (n << 23));
    }
}
