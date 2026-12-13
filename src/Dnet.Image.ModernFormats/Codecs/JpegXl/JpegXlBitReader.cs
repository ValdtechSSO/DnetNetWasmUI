// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlBitReader
{
    private byte[] _data = [];
    private int _start;
    private int _end;
    private long _position;
    private ulong _bits;
    private int _bitCount;

    public JpegXlBitReader()
    {
    }

    public JpegXlBitReader(byte[] data, int offset, int length) => Reset(data, offset, length);

    public long BitsConsumed => ((_position - _start) * 8) - _bitCount;

    public long TotalBits => (long)(_end - _start) * 8;

    public bool IsOverrun => BitsConsumed > TotalBits;

    public long BytesConsumed => (BitsConsumed + 7) >> 3;

    public void Reset(byte[] data, int offset, int length)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, data.Length - offset);
        _data = data;
        _start = offset;
        _end = offset + length;
        _position = offset;
        _bits = 0;
        _bitCount = 0;
    }

    public void EnsureNotOverrun()
    {
        if (IsOverrun)
            throw JpegXlFormat.Invalid("a section of the codestream ends before its content.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint ReadBits(int count)
    {
        Debug.Assert(count is >= 0 and <= 32);
        if (_bitCount < count)
        {
            Refill();
        }

        var value = (uint)(_bits & ((1UL << count) - 1));
        _bits >>= count;
        _bitCount -= count;
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint PeekBits(int count)
    {
        Debug.Assert(count is >= 0 and <= 32);
        if (_bitCount < count)
        {
            Refill();
        }

        return (uint)(_bits & ((1UL << count) - 1));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Consume(int count)
    {
        Debug.Assert(count >= 0 && count <= _bitCount);
        _bits >>= count;
        _bitCount -= count;
    }

    public bool ReadBool() => ReadBits(1) != 0;

    public uint ReadU32(uint offset0, int bits0, uint offset1, int bits1, uint offset2, int bits2, uint offset3, int bits3)
    {
        return ReadBits(2) switch
        {
            0 => offset0 + ReadBits(bits0),
            1 => offset1 + ReadBits(bits1),
            2 => offset2 + ReadBits(bits2),
            _ => offset3 + ReadBits(bits3),
        };
    }

    public ulong ReadU64()
    {
        switch (ReadBits(2))
        {
            case 0:
                return 0;
            case 1:
                return 1 + ReadBits(4);
            case 2:
                return 17 + ReadBits(8);
        }

        ulong value = ReadBits(12);
        var shift = 12;
        while (ReadBits(1) != 0)
        {
            if (shift == 60)
            {
                value |= (ulong)ReadBits(4) << shift;
                break;
            }

            value |= (ulong)ReadBits(8) << shift;
            shift += 8;
        }

        return value;
    }

    public float ReadF16()
    {
        var bits = (ushort)ReadBits(16);
        if ((bits & 0x7C00) == 0x7C00)
            throw JpegXlFormat.Invalid("a floating-point field is not finite.");

        return (float)BitConverter.UInt16BitsToHalf(bits);
    }

    public int ReadEnum()
    {
        var value = ReadU32(0, 0, 1, 0, 2, 4, 18, 6);
        if (value > 63)
            throw JpegXlFormat.Invalid("an enumerated field is out of range.");

        return (int)value;
    }

    public static int UnpackSigned(uint value) => (int)(value >> 1) ^ -(int)(value & 1);

    public void SkipBits(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count <= _bitCount)
        {
            Consume((int)count);
            return;
        }

        count -= _bitCount;
        _bits = 0;
        _bitCount = 0;
        _position += count >> 3;
        var rest = (int)(count & 7);
        if (rest != 0)
        {
            _ = ReadBits(rest);
        }
    }

    public void ZeroPadToByte()
    {
        var count = (int)(-BitsConsumed & 7);
        if (ReadBits(count) != 0 && !IsOverrun)
            throw JpegXlFormat.Invalid("the padding bits of the codestream are not zero.");
    }

    internal ReadOnlySpan<byte> DataToEnd => _data.AsSpan(0, _end);

    internal void GetState(out ulong bits, out int bitCount, out int position)
    {
        bits = _bits;
        bitCount = _bitCount;
        position = (int)_position;
    }

    internal void SetState(ulong bits, int bitCount, int position)
    {
        _bits = bits;
        _bitCount = bitCount;
        _position = position;
    }

    internal void Refill()
    {
        // Eight bytes at once when they are all in the data: the whole bytes that fit are counted, and the bits above them
        // are those of the next byte, which the next refill sets again with the same values
        var position = _position;
        if (position <= _end - 8)
        {
            _bits |= BinaryPrimitives.ReadUInt64LittleEndian(_data.AsSpan((int)position, 8)) << _bitCount;
            var count = (63 - _bitCount) >> 3;
            _position = position + count;
            _bitCount += count << 3;
            return;
        }

        // Bytes past the end are zeros: BitsConsumed tells whether they were used
        while (_bitCount <= 56)
        {
            var value = _position < _end ? _data[_position] : (byte)0;
            _bits |= (ulong)value << _bitCount;
            _bitCount += 8;
            _position++;
        }
    }
}
