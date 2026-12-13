// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Numerics;

namespace Dnet.Image.ModernFormats.Codecs;

internal ref struct HevcBitWriter
{
    private readonly PooledPayloadWriter _output;
    private readonly int _start;
    private uint _pending;
    private int _pendingBits;

    public HevcBitWriter(PooledPayloadWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _start = output.Length;
    }

    public readonly long BitPosition => ((long)(_output.Length - _start) << 3) + _pendingBits;

    public readonly bool IsByteAligned => _pendingBits is 0;

    public void WriteBits(uint value, int count)
    {
        Debug.Assert(count is >= 0 and <= 32);
        Debug.Assert(count is 32 || (value >> count) is 0);

        // At most 7 bits are pending: the accumulator has at most 39 bits
        var accumulator = ((ulong)_pending << count) | value;
        var bits = _pendingBits + count;
        while (bits >= 8)
        {
            bits -= 8;
            _output.Write((byte)(accumulator >> bits));
        }

        _pending = (uint)(accumulator & ((1UL << bits) - 1));
        _pendingBits = bits;
    }

    public void WriteFlag(bool value) => WriteBits(value ? 1u : 0u, 1);

    public void WriteUE(uint value)
    {
        Debug.Assert(value < uint.MaxValue);
        var coded = value + 1;
        var leadingZeroBits = BitOperations.Log2(coded);
        WriteBits(0, leadingZeroBits);
        WriteBits(coded, leadingZeroBits + 1);
    }

    public void WriteSE(int value)
    {
        Debug.Assert(value > int.MinValue);
        WriteUE(value > 0 ? ((uint)value << 1) - 1 : (uint)(-(long)value << 1));
    }

    public void WriteRbspTrailingBits()
    {
        WriteBits(1, 1);
        WriteAlignmentZeroBits();
    }

    public void WriteByteAlignment() => WriteRbspTrailingBits();

    public void WriteAlignmentZeroBits()
    {
        if (_pendingBits is not 0)
        {
            WriteBits(0, 8 - _pendingBits);
        }
    }

    public static int GetUELength(uint value)
    {
        Debug.Assert(value < uint.MaxValue);
        return (BitOperations.Log2(value + 1) << 1) + 1;
    }

    public static int GetSELength(int value)
    {
        Debug.Assert(value > int.MinValue);
        return GetUELength(value > 0 ? ((uint)value << 1) - 1 : (uint)(-(long)value << 1));
    }
}
