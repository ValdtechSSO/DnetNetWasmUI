// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;

namespace Dnet.Image.ModernFormats.Codecs;

internal ref struct Av1BitWriter
{
    private readonly PooledPayloadWriter _output;
    private readonly int _start;
    private uint _pending;
    private int _pendingBits;

    public Av1BitWriter(PooledPayloadWriter output)
    {
        _output = output;
        _start = output.Length;
    }

    public readonly long BitPosition => ((long)(_output.Length - _start) << 3) + _pendingBits;

    public void WriteBits(uint value, int count)
    {
        Debug.Assert(count is >= 0 and <= 32);
        Debug.Assert(count is 32 || (value >> count) is 0);
        for (var i = count - 1; i >= 0; i--)
        {
            _pending = (_pending << 1) | ((value >> i) & 1);
            if (++_pendingBits is 8)
            {
                _output.Write((byte)_pending);
                _pending = 0;
                _pendingBits = 0;
            }
        }
    }

    public void WriteFlag(bool value) => WriteBits(value ? 1u : 0u, 1);

    public void WriteSigned(int value, int count)
    {
        Debug.Assert(count is >= 1 and <= 32);
        WriteBits(count is 32 ? (uint)value : (uint)value & ((1u << count) - 1), count);
    }

    public void WriteNonSymmetric(int value, int valueCount)
    {
        Debug.Assert(valueCount > 0 && (uint)value < (uint)valueCount);
        var w = (31 - int.LeadingZeroCount(valueCount)) + 1;
        var m = (1 << w) - valueCount;
        if (value < m)
        {
            WriteBits((uint)value, w - 1);
            return;
        }

        // The reader computes (v << 1) - m + extra_bit from the w - 1 bits of v and the extra bit
        var coded = value + m;
        WriteBits((uint)(coded >> 1), w - 1);
        WriteBits((uint)(coded & 1), 1);
    }

    public void WriteUvlc(uint value)
    {
        Debug.Assert(value < uint.MaxValue);
        var coded = (ulong)value + 1;
        var leadingZeros = 63 - (int)ulong.LeadingZeroCount(coded);
        WriteBits(0, leadingZeros);
        WriteBits(1, 1);
        WriteBits((uint)(coded - (1UL << leadingZeros)), leadingZeros);
    }

    public void WriteLittleEndian(uint value, int byteCount)
    {
        Debug.Assert(byteCount is >= 1 and <= 4);
        for (var i = 0; i < byteCount; i++)
        {
            WriteBits((value >> (i * 8)) & 0xFF, 8);
        }
    }

    public void WriteLeb128(uint value)
    {
        do
        {
            var group = value & 0x7F;
            value >>= 7;
            WriteBits(value is not 0 ? group | 0x80 : group, 8);
        }
        while (value is not 0);
    }

    public void ByteAlign()
    {
        if (_pendingBits is not 0)
            WriteBits(0, 8 - _pendingBits);
    }

    public void WriteTrailingBits()
    {
        WriteBits(1, 1);
        ByteAlign();
    }

    public static int GetLeb128Length(uint value)
    {
        var length = 1;
        while ((value >>= 7) is not 0)
        {
            length++;
        }

        return length;
    }
}
