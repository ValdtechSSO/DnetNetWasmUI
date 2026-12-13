// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Vp8LBitReader
{
    private readonly byte[] _data;
    private readonly int _end;
    private int _position;
    private ulong _value;
    private int _bits;

    public Vp8LBitReader(byte[] data, int offset, int length)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, data.Length - length);
        _data = data;
        _position = offset;
        _end = offset + length;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint ReadBits(int count)
    {
        if (_bits < count)
        {
            Fill();
            if (_bits < count)
                throw Truncated();
        }

        var result = (uint)(_value & ((1UL << count) - 1));
        _value >>= count;
        _bits -= count;
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint PeekBits(int count)
    {
        if (_bits < count)
        {
            Fill();
        }

        return (uint)(_value & ((1UL << count) - 1));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Skip(int count)
    {
        if (_bits < count)
            throw Truncated();

        _value >>= count;
        _bits -= count;
    }

    internal static InvalidImageContentException Truncated() => new("The WebP lossless bitstream is truncated (more bits are needed than the chunk contains).", ImageFormat.WebP);

    public byte[] Data => _data;

    public int End => _end;

    public void Load(out ulong value, out int bits, out int position)
    {
        value = _value;
        bits = _bits;
        position = _position;
    }

    public void Store(ulong value, int bits, int position)
    {
        _value = value;
        _bits = bits;
        _position = position;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Refill(ref byte data, int end, ref ulong value, ref int bits, ref int position)
    {
        if (bits >= 32)
            return;

        if (position <= end - 8)
        {
            // In bounds: position + 8 <= end <= data length
            var next = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref data, position));
            if (!BitConverter.IsLittleEndian)
            {
                next = BinaryPrimitives.ReverseEndianness(next);
            }

            value |= next << bits;
            var bytes = (63 - bits) >> 3;
            position += bytes;
            bits += bytes * 8;
            return;
        }

        while (bits <= 56 && position < end)
        {
            value |= (ulong)Unsafe.Add(ref data, position++) << bits;
            bits += 8;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint ReadBits(ref byte data, int end, ref ulong value, ref int bits, ref int position, int count)
    {
        Refill(ref data, end, ref value, ref bits, ref position);
        if (bits < count)
            throw Truncated();

        var result = (uint)(value & ((1UL << count) - 1));
        value >>= count;
        bits -= count;
        return result;
    }

    private void Fill()
    {
        // Top up to at least 32 buffered bits with one 4-byte read when possible
        if (_bits <= 32 && _end - _position >= 4)
        {
            _value |= (ulong)BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(_position, 4)) << _bits;
            _position += 4;
            _bits += 32;
            return;
        }

        while (_bits <= 56 && _position < _end)
        {
            _value |= (ulong)_data[_position++] << _bits;
            _bits += 8;
        }
    }
}
