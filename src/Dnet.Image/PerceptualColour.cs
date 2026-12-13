// Adapted from photon-rs 0.3.3 and Palette 0.6.1 (D65 sRGB, Lab, Lch, Luv, Hsluv).
// See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image;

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

    // Index positive sRGB by exponent and seven mantissa bits. A bucket
    // spans less than one output code. The upper word
    // stores the lower output code. Adding the low mantissa bits to the
    // bias carries into that code exactly at the transition.
    private const int BucketShift = 16;
    private const int FirstBucket = 0x3b000000 >> BucketShift;
    private static readonly int[] Encoded = BuildEncodingTable();

    // Selective hue rotation uses unscaled RGB. Many channels clip to 1.
    // Keep the original f32 conversion of 1, which can truncate below 255.
    private static readonly byte EncodedOne = EncodePower(1f);

    private static byte EncodePower(float x) =>
        ToByte((ColourMath.Power(x, 1f / 2.4f) * 1.055f - 0.055f) * 255f);

    private static int[] BuildEncodingTable()
    {
        var table = new int[(0x3f800000 >> BucketShift) - FirstBucket];
        var previous = EncodePower(BitConverter.Int32BitsToSingle(FirstBucket << BucketShift));
        for (int i = 0; i < table.Length; i++)
        {
            int start = (FirstBucket + i) << BucketShift;
            int end = start + (1 << BucketShift);
            byte next = EncodePower(BitConverter.Int32BitsToSingle(end));
            table[i] = previous << 16;
            if (previous == next) continue;
            int lo = start, hi = end;
            while (hi - lo > 1)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (EncodePower(BitConverter.Int32BitsToSingle(mid)) == previous) lo = mid;
                else hi = mid;
            }
            table[i] |= 65536 - (hi - start);
            previous = next;
        }
        return table;
    }

    internal static byte Encode(float x, bool clampLinear)
    {
        if (x <= 0) return 0;
        if (x <= 0.0031308f) return ToByte(x * 12.92f * 255f);
        if (x >= 1f && clampLinear) return EncodedOne;
        if (!(x < 1f)) return EncodePower(x);
        int bits = BitConverter.SingleToInt32Bits(x);
        int entry = Encoded[(bits >> BucketShift) - FirstBucket];
        return (byte)((entry + (bits & ((1 << BucketShift) - 1))) >> 16);
    }

    // Palette's rgb_to_xyz_matrix and its inverse evaluated at f32 precision for D65.
    private static Xyz ToXyz(float r, float g, float b)
    {
        if (PackedSimd.IsSupported)
        {
            var xyz = Vector128.Create(0.412456393f, 0.212672845f, 0.0193338953f, 0f) * Vector128.Create(r)
                + Vector128.Create(0.357576132f, 0.715152264f, 0.119192004f, 0f) * Vector128.Create(g)
                + Vector128.Create(0.180437490f, 0.0721749961f, 0.950304151f, 0f) * Vector128.Create(b);
            return new Xyz(xyz.GetElement(0), xyz.GetElement(1), xyz.GetElement(2));
        }
        return ScalarXyz(r, g, b);
    }

    private static Xyz ScalarXyz(float r, float g, float b) => new(
            0.412456393f * r + 0.357576132f * g + 0.180437490f * b,
            0.212672845f * r + 0.715152264f * g + 0.0721749961f * b,
            0.0193338953f * r + 0.119192004f * g + 0.950304151f * b);

    private static uint PackXyz(Xyz xyz, bool clampLinear)
    {
        var (x, y, z) = xyz;
        if (PackedSimd.IsSupported)
        {
            var linear = Vector128.Create(3.24045444f, -0.969265938f, 0.0556433834f, 0f) * Vector128.Create(x)
                + Vector128.Create(-1.53713870f, 1.87601042f, -0.204025820f, 0f) * Vector128.Create(y)
                + Vector128.Create(-0.498531461f, 0.0415560305f, 1.05722499f, 0f) * Vector128.Create(z);
            return Encode(linear.GetElement(0), clampLinear)
                | ((uint)Encode(linear.GetElement(1), clampLinear) << 8)
                | ((uint)Encode(linear.GetElement(2), clampLinear) << 16);
        }
        uint r = Encode(3.24045444f * x - 1.53713870f * y - 0.498531461f * z, clampLinear);
        uint g = Encode(-0.969265938f * x + 1.87601042f * y + 0.0415560305f * z, clampLinear);
        uint b = Encode(0.0556433834f * x - 0.204025820f * y + 1.05722499f * z, clampLinear);
        return r | (g << 8) | (b << 16);
    }

    private static float LabAxis(float x) => x > Epsilon ? ColourMath.CubeRoot(x) : (841f / 108f) * x + 4f / 29f;
    private static float InverseAxis(float x) => x > Delta ? x * x * x : (x - 4f / 29f) * (108f / 841f);

    private static Lab ToLab(Xyz xyz)
    {
        float x = xyz.X / WhiteX, y = xyz.Y, z = xyz.Z / WhiteZ;
        if (PackedSimd.IsSupported && x > Epsilon && y > Epsilon && z > Epsilon)
        {
            // Same two binary64 Halley steps as CubeRoot, one axis per lane.
            var pair = Vector128.Create((double)x, y);
            var t = Vector128.Create((double)ColourMath.CubeSeed(x), ColourMath.CubeSeed(y));
            // Interleave Z with the two SIMD lanes, keeping both Halley
            // iterations in binary64 before rounding each axis to float.
            double tz = ColourMath.CubeSeed(z);
            var twice = pair + pair;
            for (int i = 0; i < 2; i++)
            {
                var cube = t * t * t;
                double cz = tz * tz * tz;
                t = t * (twice + cube) / (pair + cube + cube);
                tz = tz * (2d * z + cz) / (z + cz + cz);
            }
            x = (float)t.GetElement(0);
            y = (float)t.GetElement(1);
            z = (float)tz;
        }
        else
        {
            x = LabAxis(x);
            y = LabAxis(y);
            z = LabAxis(z);
        }
        return new Lab(y * 116f - 16f, (x - y) * 500f, (y - z) * 200f);
    }

    // A distance-only test is cheaper without building and extracting vectors.
    internal static Lab PixelLab(byte red, byte green, byte blue)
    {
        var xyz = ScalarXyz(Linear[red], Linear[green], Linear[blue]);
        float x = xyz.X / WhiteX, y = xyz.Y, z = xyz.Z / WhiteZ;
        if (x > Epsilon && y > Epsilon && z > Epsilon)
        {
            // Interleave independent Halley updates so that the three
            // divisions can overlap. Match CubeRoot's binary64 rounding.
            double tx = ColourMath.CubeSeed(x), ty = ColourMath.CubeSeed(y), tz = ColourMath.CubeSeed(z);
            for (int step = 0; step < 2; step++)
            {
                double cx = tx * tx * tx, cy = ty * ty * ty, cz = tz * tz * tz;
                tx = tx * (2d * x + cx) / (x + cx + cx);
                ty = ty * (2d * y + cy) / (y + cy + cy);
                tz = tz * (2d * z + cz) / (z + cz + cz);
            }
            x = (float)tx;
            y = (float)ty;
            z = (float)tz;
        }
        else
        {
            x = LabAxis(x);
            y = LabAxis(y);
            z = LabAxis(z);
        }
        return new Lab(y * 116f - 16f, (x - y) * 500f, (y - z) * 200f);
    }

    private static Xyz FromLab(float l, float a, float b)
    {
        var y = (l + 16f) * (1f / 116f);
        return new Xyz(InverseAxis(y + a * (1f / 500f)) * WhiteX, InverseAxis(y), InverseAxis(y - b * (1f / 200f)) * WhiteZ);
    }

    // Multiplication by an odd number permutes the 24-bit RGB keys. The
    // slot and tag together retain all 24 bits. With at least 18 index bits
    // one word fits the tag (plus one for empty), opacity and output RGB.
    internal readonly struct ColourCache
    {
        private readonly uint[]? entries;
        private readonly int tagBits;
        private readonly int offset;
        private readonly uint tagMask;
        private readonly uint multiplier;

        private static int CacheBits(RgbaImage image)
        {
            var pixels = MemoryMarshal.Cast<byte, uint>(image.Pixels);
            if (pixels.Length < 4096 || !BitConverter.IsLittleEndian) return 0;
            // Sample contiguous runs across the frame. Noise rarely repeats an
            // RGB triple, while palette images need only a small table.
            Span<uint> sample = stackalloc uint[512];
            sample.Clear();
            int hits = 0;
            for (int i = 0; i < 16; i++)
            {
                int start = (pixels.Length - 64) / 15 * i;
                foreach (uint pixel in pixels.Slice(start, 64))
                {
                    uint key = (pixel & 0xffffff) + 1;
                    ref uint cell = ref sample[(int)(unchecked(key * 2654435761u) >> 23)];
                    if (cell == key) hits++;
                    cell = key;
                }
            }
            if (hits < 4) return 0;
            return hits > 850 || pixels.Length < 131072 ? 11 : pixels.Length < 524288 ? 8 :
                pixels.Length < 1048576 ? 6 : 5;
        }

        internal ColourCache(RgbaImage image)
        {
            tagBits = CacheBits(image);
            if (tagBits == 0) return;
            // For a 19-bit index separate nearby colours along the grey axis.
            // RGB differences leading to the same slot are small multiples
            // of the modular inverse (10545377 modulo 2^24).
            multiplier = tagBits == 5 ? 12213025u : 2654435761u;
            tagMask = (1u << tagBits) - 1;
            int slots = 1 << (24 - tagBits);
            offset = tagBits > 6 ? slots : 0;
            entries = image.ColourEntries(slots + offset);
        }

        internal bool TryApply(ref uint pixel, out uint key, out int slot)
        {
            uint hash = unchecked(pixel * multiplier) & 0xffffff;
            slot = (int)(hash >> tagBits);
            key = (hash & tagMask) + 1;
            if (entries == null) return false;
            uint entry = entries[slot];
            if (offset != 0)
            {
                if (entries[slot + offset] != key) return false;
            }
            else if ((entry >> 25) != key) return false;
            pixel = (pixel & 0xff000000) | (entry & 0xffffff) | (0u - ((entry >> 24) & 1) << 24);
            return true;
        }

        internal void Store(int slot, uint key, uint pixel, bool opaque = false)
        {
            if (entries == null) return;
            if (offset != 0) entries[slot + offset] = key;
            entries[slot] = (key << 25) | (opaque ? 0x1000000u : 0) | (pixel & 0xffffff);
        }
    }

    // RGB8 has only 256 possible contributions per primary. Precompute
    // them at the same f32 precision used by the forward matrix. The three
    // lookups retain the red, green, blue addition order of ToXyz.
    private static readonly Vector128<float>[] Contributions = BuildContributions();

    private static Vector128<float>[] BuildContributions()
    {
        if (!PackedSimd.IsSupported) return [];
        var values = new Vector128<float>[768];
        for (int i = 0; i < 256; i++)
        {
            var v = Vector128.Create(Linear[i]);
            values[i] = Vector128.Create(0.412456393f, 0.212672845f, 0.0193338953f, 0f) * v;
            values[i + 256] = Vector128.Create(0.357576132f, 0.715152264f, 0.119192004f, 0f) * v;
            values[i + 512] = Vector128.Create(0.180437490f, 0.0721749961f, 0.950304151f, 0f) * v;
        }
        return values;
    }

    private static Xyz PixelXyz(byte r, byte g, byte b)
    {
        if (!PackedSimd.IsSupported) return ScalarXyz(Linear[r], Linear[g], Linear[b]);
        var value = Contributions[r] + Contributions[g + 256] + Contributions[b + 512];
        return new Xyz(value.GetElement(0), value.GetElement(1), value.GetElement(2));
    }

    private static void Perceptual(RgbaImage image, bool hsluv, Adjustment mode, float amount)
    {
        var pixels = image.Buffer;
        var words = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        var cache = new ColourCache(image);
        for (var p = 0; p < words.Length; p++)
        {
            if (cache.TryApply(ref words[p], out var key, out var slot)) continue;
            // The cache stores packed RGB. Keep alpha from this pixel
            // and write the result and cache entry from the same word.
            uint pixel = words[p];
            if (!BitConverter.IsLittleEndian) pixel = BinaryPrimitives.ReverseEndianness(pixel);
            var xyz = PixelXyz((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16));
            var adjusted = hsluv ? AdjustHsluv(xyz, mode, amount) : AdjustLch(ToLab(xyz), mode, amount);
            pixel = (pixel & 0xff000000u) | PackXyz(adjusted, true);
            words[p] = BitConverter.IsLittleEndian ? pixel : BinaryPrimitives.ReverseEndianness(pixel);
            cache.Store(slot, key, pixel);
        }
    }

    internal static void AdjustSelected(byte[] pixels, int i, Adjustment mode, float amount)
    {
        var rotate = mode == Adjustment.ShiftHue;
        var table = rotate ? Unscaled : Formatted;
        var lab = ToLab(ToXyz(table[pixels[i]], table[pixels[i + 1]], table[pixels[i + 2]]));
        uint rgb = PackXyz(AdjustLch(lab, mode, amount, true), rotate);
        BinaryPrimitives.WriteUInt32LittleEndian(pixels.AsSpan(i), rgb | 0xff000000u);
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
        var radians = PositiveDegrees(hue) * (MathF.PI / 180f);
        var (directionSin, directionCos) = Math.SinCos(radians);
        var sub = GamutScale(light);
        var limit = ChromaLimit(light, sub, directionSin, directionCos);
        var saturation = Math.Clamp(chroma / limit * 100f, 0, 100);
        var originalLight = light;
        light = Math.Clamp(light, 0, 100);
        if (mode == Adjustment.ShiftHue) hue += amount * 360f;
        else if (mode is Adjustment.Lighten or Adjustment.Darken)
            light = Adjust(light, mode == Adjustment.Darken ? -amount : amount, 100);
        else saturation = MathF.Min(100, Adjust(saturation, mode == Adjustment.Desaturate ? -amount : amount, 100));

        if (light < 1e-5f) return default;
        if (mode == Adjustment.ShiftHue)
        {
            radians = PositiveDegrees(hue) * (MathF.PI / 180f);
            (directionSin, directionCos) = Math.SinCos(radians);
        }
        if (mode is Adjustment.ShiftHue or Adjustment.Lighten or Adjustment.Darken)
            limit = ChromaLimit(light, light == originalLight ? sub : GamutScale(light), directionSin, directionCos);
        chroma = saturation * limit * 0.01f;
        var (sin, cos) = ColourMath.SinCos(hue);
        var up = chroma * cos / (13f * light) + WhiteU;
        var vp = chroma * sin / (13f * light) + WhiteV;
        var t = (light + 16f) * (1f / 116f);
        var y = light > 8f ? t * t * t : light * (1f / Kappa);
        return new Xyz(y * 2.25f * up / vp, y, y * (3f - 0.75f * up - 5f * vp) / vp);
    }

    private static double GamutScale(double light)
    {
        double t = light + 16;
        var sub = t * t * t / 1560896;
        return sub <= 0.0088564516 ? light / 903.2962962 : sub;
    }

    // HSLuv measures saturation relative to the first of six sRGB gamut boundaries
    // crossed by the hue ray. Palette constructs those lines in double precision.
    private static float ChromaLimit(float light, double sub, double sin, double cos)
    {
        if (light == 0) return float.PositiveInfinity;
        double l = light;
        var min = double.MaxValue;
        var limits = Vector128.Create(double.MaxValue);
        const double rx = 3.240969941904521, ry = -1.537383177570093, rz = -0.498610760293;
        const double gx = -0.96924363628087, gy = 1.87596750150772, gz = 0.041555057407175;
        const double bx = 0.055630079696993, by = -0.20397695888897, bz = 1.056971514242878;
        // Fold the matrix coefficients at compile time. Keep the two divisions in
        // Palette's order, especially for rays nearly parallel to a gamut edge.
        Boundary(284517 * rx - 94839 * rz, 838422 * rz + 769860 * ry + 731718 * rx, 632260 * rz - 126452 * ry);
        Boundary(284517 * gx - 94839 * gz, 838422 * gz + 769860 * gy + 731718 * gx, 632260 * gz - 126452 * gy);
        Boundary(284517 * bx - 94839 * bz, 838422 * bz + 769860 * by + 731718 * bx, 632260 * bz - 126452 * by);
        if (PackedSimd.IsSupported) min = Math.Min(limits.GetElement(0), limits.GetElement(1));
        return (float)min;

        void Boundary(double a, double b, double c)
        {
            var numerator = a * sub;
            var intercept = b * l * sub;
            var divisor = c * sub;
            if (PackedSimd.IsSupported)
            {
                // Both intersections for this primary, preserving the order
                // of the divisions and the nearly-parallel ray test.
                var bottom = Vector128.Create(divisor, divisor + 126452);
                var d = Vector128.Create(sin) - Vector128.Create(numerator) / bottom * Vector128.Create(cos);
                var lengths = Vector128.Create(intercept, intercept - 769860 * l) / bottom / d;
                var valid = PackedSimd.CompareGreaterThanOrEqual(lengths, Vector128<double>.Zero)
                    & PackedSimd.CompareGreaterThan(PackedSimd.Abs(d), Vector128.Create(1e-6));
                limits = PackedSimd.BitwiseSelect(lengths, limits, valid & PackedSimd.CompareLessThan(lengths, limits));
                return;
            }
            Check(numerator, intercept, divisor);
            Check(numerator, intercept - 769860 * l, divisor + 126452);
        }

        void Check(double numerator, double intercept, double bottom)
        {
            var denom = sin - numerator / bottom * cos;
            if (Math.Abs(denom) <= 1e-6) return;
            var length = intercept / bottom / denom;
            if (length >= 0 && length < min) min = length;
        }
    }
}
