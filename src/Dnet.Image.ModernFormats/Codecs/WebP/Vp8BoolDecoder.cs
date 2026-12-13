// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal struct Vp8BoolDecoder
{
    private readonly byte[] _data;
    private readonly int _start;
    private readonly int _end;

    // The next byte to load; it may run past _end (those bytes read as zeros)
    private int _position;

    // The bit position of the window, and the number of meaningful bits below it (negative: the low bits of the window are
    // not loaded yet and read as zeros)
    private const int WindowShift = 40;

    private ulong _value;

    // The range minus one (127 to 254)
    private uint _range;
    private int _bits;

    public Vp8BoolDecoder(byte[] data, int offset, int length)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, data.Length - length);
        if (offset + length < 8)
        {
            // The refill reads the 8 bytes that end the partition when it reaches the end: give them room
            var padded = new byte[8 + length];
            data.AsSpan(offset, length).CopyTo(padded.AsSpan(8));
            data = padded;
            offset = 8;
        }

        _data = data;
        _start = offset;
        _position = offset;
        _end = offset + length;
        _range = 254;
        _value = NextBytes() << 8;
        _bits = WindowShift - 8;
    }

    public readonly int OverrunBytes
    {
        get
        {
            // Bits consumed by the normalization shifts; a byte-at-a-time reader holds two bytes, then reads one per 8 bits
            var consumed = ((long)(_position - _start) * 8) - 8 - _bits;
            var read = 2 + (consumed >> 3);
            return (int)Math.Max(0, read - (_end - _start));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ReadBool(int probability) => ReadBool(ref this, ref _value, ref _range, ref _bits, probability);

    public readonly void Load(out ulong value, out uint range, out int bits)
    {
        value = _value;
        range = _range;
        bits = _bits;
    }

    public void Store(ulong value, uint range, int bits)
    {
        _value = value;
        _range = range;
        _bits = bits;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ReadBool(ref Vp8BoolDecoder decoder, ref ulong value, ref uint range, ref int bits, int probability)
    {
        // The window is refilled before it is used rather than after the shift, so that no call separates the decision from
        // its use; the state may therefore be stored with up to 7 missing bits. The state is updated in a branch on the
        // decoded bit, which is usually predicted (faster than selects)
        var currentBits = bits;
        var currentValue = value;
        if (currentBits < 0)
        {
            currentValue |= decoder.NextBytes() << -currentBits;
            currentBits += WindowShift;
        }

        // The range is held minus one: split - 1 = ((range - 1) * probability) >> 8 is one multiplication and one shift, and the
        // decision compares the window with it (window >= split), without waiting for the split itself
        var rangeMinusOne = range;
        var splitMinusOne = (rangeMinusOne * (uint)probability) >> 8;
        uint newRange;
        bool result;
        if ((currentValue >> WindowShift) > splitMinusOne)
        {
            newRange = rangeMinusOne - splitMinusOne;
            currentValue -= (ulong)(splitMinusOne + 1) << WindowShift;
            result = true;
        }
        else
        {
            newRange = splitMinusOne + 1;
            result = false;
        }

        // Normalize: shift the range back to [128, 255], and the value by as many bits
        var shift = BitOperations.LeadingZeroCount(newRange) - 24;
        range = (newRange << shift) - 1;
        value = currentValue << shift;
        bits = currentBits - shift;
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadSigned(ref Vp8BoolDecoder decoder, ref ulong value, ref uint range, ref int bits, int magnitude)
    {
        var currentBits = bits;
        var currentValue = value;
        if (currentBits < 0)
        {
            currentValue |= decoder.NextBytes() << -currentBits;
            currentBits += WindowShift;
        }

        // split - 1 = ((range - 1) * 128) >> 8; mask is all ones when the window is at least the split (the bit is set)
        var rangeMinusOne = range;
        var splitMinusOne = rangeMinusOne >> 1;
        var mask = (int)((long)(splitMinusOne - (currentValue >> WindowShift)) >> 63);
        currentValue -= (ulong)((splitMinusOne + 1) & (uint)mask) << WindowShift;

        // The new range: split, or range - split
        var newRange = splitMinusOne + 1 + ((rangeMinusOne - (2 * splitMinusOne) - 1) & (uint)mask);
        var shift = BitOperations.LeadingZeroCount(newRange) - 24;
        range = (newRange << shift) - 1;
        value = currentValue << shift;
        bits = currentBits - shift;
        return (magnitude ^ mask) - mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ReadBit() => ReadBool(128) ? 1 : 0;

    public int ReadLiteral(int bits)
    {
        var value = 0;
        while (bits-- > 0)
        {
            value = (value << 1) | ReadBit();
        }

        return value;
    }

    public int ReadOptionalSigned(int bits)
    {
        if (ReadBit() == 0)
            return 0;

        var magnitude = ReadLiteral(bits);
        return ReadBit() != 0 ? -magnitude : magnitude;
    }

    public int ReadTree(ReadOnlySpan<sbyte> tree, ReadOnlySpan<byte> probabilities)
    {
        var index = 0;
        while ((index = tree[index + (ReadBool(probabilities[index >> 1]) ? 1 : 0)]) > 0)
        {
        }

        return -index;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ulong NextBytes()
    {
        var position = _position;
        _position = position + (WindowShift / 8);
        var start = Math.Min(position, _end - 8);
        var bytes = BinaryPrimitives.ReadUInt64BigEndian(_data.AsSpan(start, 8));
        var skipped = position - start;
        return skipped < 8 ? (bytes << (8 * skipped)) >> (64 - WindowShift) : 0;
    }
}
