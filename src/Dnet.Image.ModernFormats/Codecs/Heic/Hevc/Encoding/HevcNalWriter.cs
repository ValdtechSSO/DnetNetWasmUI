// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Diagnostics;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class HevcNalWriter
{
    public const int NalLengthSize = 4;

    public static int WriteNalUnit(PooledPayloadWriter output, int nalUnitType, int temporalId, ReadOnlySpan<byte> rbsp)
    {
        ArgumentNullException.ThrowIfNull(output);
        Debug.Assert(nalUnitType is >= 0 and <= 63);
        Debug.Assert(temporalId is >= 0 and <= 6);
        Debug.Assert(!output.WrittenSpan.Overlaps(rbsp));
        var start = output.Length;

        // forbidden_zero_bit, nal_unit_type, nuh_layer_id equal to 0, nuh_temporal_id_plus1
        output.Write((byte)(nalUnitType << 1));
        output.Write((byte)(temporalId + 1));
        WriteEscaped(output, rbsp);
        return output.Length - start;
    }

    public static int WriteLengthPrefixed(PooledPayloadWriter output, int nalUnitType, int temporalId, ReadOnlySpan<byte> rbsp)
    {
        ArgumentNullException.ThrowIfNull(output);
        var start = output.Length;
        output.WriteZeros(NalLengthSize);
        var length = WriteNalUnit(output, nalUnitType, temporalId, rbsp);
        BinaryPrimitives.WriteUInt32BigEndian(output.WrittenSpan.Slice(start, NalLengthSize), (uint)length);
        return length;
    }

    public static int WriteByteStream(PooledPayloadWriter output, int nalUnitType, int temporalId, ReadOnlySpan<byte> rbsp)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Write([0, 0, 0, 1]);
        return WriteNalUnit(output, nalUnitType, temporalId, rbsp);
    }

    public static int CountEmulationPreventionBytes(ReadOnlySpan<byte> rbsp)
    {
        var count = 0;
        var position = 0;
        while (true)
        {
            // The same search as WriteEscaped
            var index = rbsp[position..].IndexOf((ReadOnlySpan<byte>)[0, 0]);
            if (index < 0 || position + index + 2 >= rbsp.Length)
                return count;

            position += index + 2;
            if (rbsp[position] <= 3)
            {
                count++;
            }
        }
    }

    // Clause 7.4.2.3: a byte equal to 3 is inserted before a byte of the payload that is at most 3 and follows two bytes
    // equal to 0. The byte that follows an inserted byte starts a new search: the two zero bytes before it do not count
    // anymore, and it counts itself when it is zero. A byte equal to 3 is also appended to a payload that ends with a
    // cabac_zero_word, the only payloads whose last byte is zero: a NAL unit does not end with a zero byte. The appended
    // byte follows two zero bytes that no inserted byte separates, so that a decoder removes it.
    private static void WriteEscaped(PooledPayloadWriter output, ReadOnlySpan<byte> rbsp)
    {
        var start = 0;
        var position = 0;
        while (true)
        {
            // The next pair of zero bytes that a third byte follows
            var index = rbsp[position..].IndexOf((ReadOnlySpan<byte>)[0, 0]);
            if (index < 0 || position + index + 2 >= rbsp.Length)
                break;

            position += index + 2;
            if (rbsp[position] <= 3)
            {
                output.Write(rbsp[start..position]);
                output.Write(3);
                start = position;
            }
        }

        var remaining = rbsp[start..];
        output.Write(remaining);
        if (remaining.EndsWith((ReadOnlySpan<byte>)[0, 0]))
        {
            output.Write(3);
        }
    }
}
