// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;

namespace Dnet.Image.ModernFormats.Codecs;

internal ref struct HevcBitReader
{
    private readonly ReadOnlySpan<byte> _data;
    private long _position;
    private long _trailingBitPosition;

    public HevcBitReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _trailingBitPosition = -1;
    }

    public readonly long BitPosition => _position;

    public readonly int BytePosition => (int)((_position + 7) >> 3);

    public readonly long RemainingBits => ((long)_data.Length << 3) - _position;

    public readonly bool IsByteAligned => (_position & 7) is 0;

    public uint ReadBits(int count)
    {
        Debug.Assert(count is >= 0 and <= 32);
        if (count is 0)
            return 0;

        if (count > RemainingBits)
            throw HevcErrors.Truncated();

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

    public uint ReadUE()
    {
        var leadingZeroBits = 0;
        while (!ReadFlag())
        {
            if (++leadingZeroBits > 32)
                throw HevcErrors.Invalid("an Exp-Golomb code has a prefix of more than 32 bits.");
        }

        if (leadingZeroBits is 0)
            return 0;

        var codeNum = ((1UL << leadingZeroBits) - 1) + ReadBits(leadingZeroBits);
        if (codeNum > uint.MaxValue - 1)
            throw HevcErrors.Invalid("an Exp-Golomb code is larger than the largest value of the syntax.");

        return (uint)codeNum;
    }

    public int ReadUE(int maximum, string name)
    {
        Debug.Assert(maximum >= 0);
        var value = ReadUE();
        if (value > (uint)maximum)
            throw HevcErrors.Invalid($"{name} is out of range.");

        return (int)value;
    }

    public int ReadSE()
    {
        var codeNum = ReadUE();
        var magnitude = (long)(((ulong)codeNum + 1) >> 1);
        return (int)((codeNum & 1) is not 0 ? magnitude : -magnitude);
    }

    public int ReadSE(int minimum, int maximum, string name)
    {
        var value = ReadSE();
        if (value < minimum || value > maximum)
            throw HevcErrors.Invalid($"{name} is out of range.");

        return value;
    }

    public void Skip(long count)
    {
        Debug.Assert(count >= 0);
        if (count > RemainingBits)
            throw HevcErrors.Truncated();

        _position += count;
    }

    public bool MoreRbspData()
    {
        if (_trailingBitPosition < 0)
        {
            _trailingBitPosition = 0;
            for (var i = _data.Length - 1; i >= 0; i--)
            {
                if (_data[i] is not 0)
                {
                    _trailingBitPosition = ((long)i << 3) + 7 - int.TrailingZeroCount(_data[i]);
                    break;
                }
            }
        }

        return _position < _trailingBitPosition;
    }

    public void SkipExtensionData()
    {
        if (MoreRbspData())
        {
            _position = _trailingBitPosition;
        }
    }

    public void ReadRbspTrailingBits()
    {
        if (RemainingBits <= 0)
            throw HevcErrors.Truncated();

        if (!ReadFlag())
            throw HevcErrors.Invalid("a payload does not end with its stop bit.");

        while (!IsByteAligned)
        {
            if (ReadFlag())
                throw HevcErrors.Invalid("the alignment bits of a payload are not zero.");
        }

        if (RemainingBits is not 0)
            throw HevcErrors.Invalid("data follow the trailing bits of a payload.");
    }

    public void ReadByteAlignment()
    {
        if (!ReadFlag())
            throw HevcErrors.Invalid("an alignment does not start with a bit equal to 1.");

        while (!IsByteAligned)
        {
            if (ReadFlag())
                throw HevcErrors.Invalid("the alignment bits are not zero.");
        }
    }
}
