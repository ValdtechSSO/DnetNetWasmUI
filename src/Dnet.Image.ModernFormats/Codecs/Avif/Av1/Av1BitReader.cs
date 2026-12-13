// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;

namespace Dnet.Image.ModernFormats.Codecs;

internal ref struct Av1BitReader
{
    private readonly ReadOnlySpan<byte> _data;
    private long _position;

    public Av1BitReader(ReadOnlySpan<byte> data)
    {
        _data = data;
    }

    public readonly long BitPosition => _position;

    public readonly int BytePosition => (int)((_position + 7) >> 3);

    public readonly long RemainingBits => ((long)_data.Length << 3) - _position;

    public uint ReadBits(int count)
    {
        Debug.Assert(count is >= 0 and <= 32);
        if (count is 0)
            return 0;

        if (count > RemainingBits)
            throw Av1Errors.Truncated();

        var index = (int)(_position >> 3);
        var bitOffset = (int)(_position & 7);
        var byteCount = (bitOffset + count + 7) >> 3;
        ulong accumulator = 0;
        for (var i = 0; i < byteCount; i++)
        {
            accumulator = (accumulator << 8) | _data[index + i];
        }

        _position += count;
        return (uint)((accumulator >> ((byteCount << 3) - bitOffset - count)) & ((1UL << count) - 1));
    }

    public bool ReadFlag() => ReadBits(1) is not 0;

    public int ReadSigned(int count)
    {
        Debug.Assert(count is >= 1 and <= 32);
        var value = (long)ReadBits(count);
        var signMask = 1L << (count - 1);
        if ((value & signMask) is not 0)
            value -= 2 * signMask;

        return (int)value;
    }

    public int ReadNonSymmetric(int valueCount)
    {
        Debug.Assert(valueCount > 0);
        var w = (31 - int.LeadingZeroCount(valueCount)) + 1;
        var m = (1 << w) - valueCount;
        var v = (int)ReadBits(w - 1);
        if (v < m)
            return v;

        var extraBit = (int)ReadBits(1);
        return (v << 1) - m + extraBit;
    }

    public uint ReadUvlc()
    {
        var leadingZeros = 0;
        while (!ReadFlag())
        {
            leadingZeros++;
        }

        if (leadingZeros >= 32)
            return uint.MaxValue;

        return ReadBits(leadingZeros) + ((1u << leadingZeros) - 1);
    }

    public uint ReadLittleEndian(int byteCount)
    {
        Debug.Assert(byteCount is >= 1 and <= 4);
        uint value = 0;
        for (var i = 0; i < byteCount; i++)
        {
            value |= ReadBits(8) << (i * 8);
        }

        return value;
    }

    public uint ReadLeb128()
    {
        ulong value = 0;
        for (var i = 0; i < 8; i++)
        {
            var leb128Byte = ReadBits(8);
            value |= (ulong)(leb128Byte & 0x7F) << (i * 7);
            if ((leb128Byte & 0x80) is 0)
            {
                if (value > uint.MaxValue)
                    throw Av1Errors.Invalid("a leb128 value does not fit in 32 bits.");

                return (uint)value;
            }
        }

        throw Av1Errors.Invalid("a leb128 value uses more than 8 bytes.");
    }

    public void Skip(long count)
    {
        Debug.Assert(count >= 0);
        if (count > RemainingBits)
            throw Av1Errors.Truncated();

        _position += count;
    }

    public void ByteAlign() => _position = (_position + 7) & ~7L;

    public void ReadTrailingBits()
    {
        if (RemainingBits <= 0 || !ReadFlag())
            throw Av1Errors.Invalid("an OBU does not end with its trailing bit.");

        _position = (long)_data.Length << 3;
    }
}
