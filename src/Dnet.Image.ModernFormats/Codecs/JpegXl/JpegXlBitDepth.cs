// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct JpegXlBitDepth(int BitsPerSample, int ExponentBits)
{
    public static JpegXlBitDepth Default => new(8, 0);

    public bool IsFloat => ExponentBits != 0;

    public int One => IsFloat ? ((1 << (ExponentBits - 1)) - 1) << MantissaBits : (int)((1L << BitsPerSample) - 1);

    private int MantissaBits => BitsPerSample - ExponentBits - 1;

    public static JpegXlBitDepth Read(JpegXlBitReader reader)
    {
        if (!reader.ReadBool())
        {
            var bits = (int)reader.ReadU32(8, 0, 10, 0, 12, 0, 1, 6);
            if (bits > 31)
                throw JpegXlFormat.Invalid("the bit depth of integer samples is larger than 31.");

            return new JpegXlBitDepth(bits, 0);
        }

        var floatBits = (int)reader.ReadU32(32, 0, 16, 0, 24, 0, 1, 6);
        var exponentBits = (int)reader.ReadBits(4) + 1;
        var mantissaBits = floatBits - exponentBits - 1;
        if (exponentBits is < 2 or > 8 || mantissaBits is < 2 or > 23)
            throw JpegXlFormat.Invalid("the bit depth of floating-point samples is not valid.");

        return new JpegXlBitDepth(floatBits, exponentBits);
    }

    public void ToSingle(ReadOnlySpan<int> source, Span<float> destination)
    {
        destination = destination[..source.Length];
        if (!IsFloat)
        {
            if (BitsPerSample > 16)
            {
                // Rounded once from the exact quotient: a sample of up to 24 bits goes back to itself when it is multiplied
                // by the largest value and rounded (a 31-bit maximum does not fit the arithmetic of 32-bit integers)
                var max = (double)((1L << BitsPerSample) - 1);
                for (var i = 0; i < source.Length; i++)
                {
                    destination[i] = (float)(source[i] / max);
                }

                return;
            }

            var scale = 1f / ((1 << BitsPerSample) - 1);
            for (var i = 0; i < source.Length; i++)
            {
                destination[i] = source[i] * scale;
            }

            return;
        }

        if (BitsPerSample == 32)
        {
            // The validation of the depth leaves 8 exponent bits and 23 mantissa bits: the samples are single-precision numbers
            for (var i = 0; i < source.Length; i++)
            {
                destination[i] = BitConverter.Int32BitsToSingle(source[i]);
            }

            return;
        }

        for (var i = 0; i < source.Length; i++)
        {
            destination[i] = ToSingle(source[i]);
        }
    }

    private float ToSingle(int sample)
    {
        var mantissaBits = MantissaBits;
        var signShift = BitsPerSample - 1;
        var bits = (uint)sample;
        var sign = (bits >> signShift) != 0 ? 0x8000_0000u : 0;
        bits &= (1u << signShift) - 1;
        if (bits == 0)
            return BitConverter.UInt32BitsToSingle(sign);

        var exponent = (int)(bits >> mantissaBits);
        var mantissa = (bits & ((1u << mantissaBits) - 1)) << (23 - mantissaBits);
        if (exponent == 0 && ExponentBits < 8)
        {
            // A subnormal number is normal in single precision, whose exponent range is larger
            while ((mantissa & 0x80_0000) == 0)
            {
                mantissa <<= 1;
                exponent--;
            }

            exponent++;
            mantissa &= 0x7F_FFFF;
        }

        exponent += 127 - ((1 << (ExponentBits - 1)) - 1);
        return BitConverter.UInt32BitsToSingle(sign | ((uint)exponent << 23) | mantissa);
    }
}
