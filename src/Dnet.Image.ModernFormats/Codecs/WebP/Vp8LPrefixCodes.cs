// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Vp8LPrefixCodes : IDisposable
{
    public const int MaxCodeLength = 15;
    private const int MaxRootBits = 8;
    private const int InitialCapacity = 1024;

    private readonly AllocationScope _scope;
    private PooledBuffer? _arena;
    private int _used;

    public Vp8LPrefixCodes(AllocationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    public int Mark => _used;

    public void Reset() => _used = 0;

    public void Release(int mark)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(mark);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mark, _used);
        _used = mark;
    }

    public Vp8LPrefixCode Build(ReadOnlySpan<byte> codeLengths)
    {
        Span<int> counts = stackalloc int[MaxCodeLength + 1];
        var usedSymbols = Analyze(codeLengths, counts, out var lastSymbol, out var maxLength);
        if (usedSymbols == 1)
        {
            // The single leaf node tree: no bit is consumed
            var offset = Allocate(1);
            Entries[offset] = (uint)lastSymbol;
            return new Vp8LPrefixCode(offset, 0);
        }

        Span<int> nextCode = stackalloc int[MaxCodeLength + 1];
        var code = 0;
        for (var length = 1; length <= MaxCodeLength; length++)
        {
            code = (code + counts[length - 1]) << 1;
            nextCode[length] = code;
        }

        nextCode[0] = 0;
        var rootBits = Math.Min(maxLength, MaxRootBits);
        var rootSize = 1 << rootBits;

        // First pass: the size of the second-level table of each root prefix (the longest code sharing it)
        Span<byte> subBits = stackalloc byte[1 << MaxRootBits];
        subBits[..rootSize].Clear();
        if (maxLength > rootBits)
        {
            Span<int> next = stackalloc int[MaxCodeLength + 1];
            nextCode.CopyTo(next);
            for (var symbol = 0; symbol < codeLengths.Length; symbol++)
            {
                int length = codeLengths[symbol];
                if (length == 0)
                    continue;

                var reversed = Reverse(next[length]++, length);
                if (length > rootBits)
                {
                    var prefix = reversed & (rootSize - 1);
                    subBits[prefix] = (byte)Math.Max(subBits[prefix], length - rootBits);
                }
            }
        }

        var total = rootSize;
        Span<int> subOffsets = stackalloc int[1 << MaxRootBits];
        for (var prefix = 0; prefix < rootSize; prefix++)
        {
            if (subBits[prefix] != 0)
            {
                subOffsets[prefix] = total;
                total += 1 << subBits[prefix];
            }
        }

        var baseOffset = Allocate(total);
        var table = Entries.Slice(baseOffset, total);
        for (var prefix = 0; prefix < rootSize; prefix++)
        {
            if (subBits[prefix] != 0)
            {
                table[prefix] = ((uint)(rootBits + subBits[prefix]) << 16) | (uint)subOffsets[prefix];
            }
        }

        for (var symbol = 0; symbol < codeLengths.Length; symbol++)
        {
            int length = codeLengths[symbol];
            if (length == 0)
                continue;

            var reversed = Reverse(nextCode[length]++, length);
            if (length <= rootBits)
            {
                var entry = ((uint)length << 16) | (uint)symbol;
                for (var index = reversed; index < rootSize; index += 1 << length)
                {
                    table[index] = entry;
                }
            }
            else
            {
                var prefix = reversed & (rootSize - 1);
                var bits = subBits[prefix];
                var subLength = length - rootBits;
                var entry = ((uint)subLength << 16) | (uint)symbol;
                var sub = table.Slice(subOffsets[prefix], 1 << bits);
                for (var index = reversed >> rootBits; index < sub.Length; index += 1 << subLength)
                {
                    sub[index] = entry;
                }
            }
        }

        return new Vp8LPrefixCode(baseOffset, rootBits);
    }

    public static void Validate(ReadOnlySpan<byte> codeLengths)
    {
        Span<int> counts = stackalloc int[MaxCodeLength + 1];
        _ = Analyze(codeLengths, counts, out _, out _);
    }

    private static int Analyze(ReadOnlySpan<byte> codeLengths, Span<int> counts, out int lastSymbol, out int maxLength)
    {
        counts.Clear();
        var usedSymbols = 0;
        lastSymbol = 0;
        maxLength = 0;
        for (var symbol = 0; symbol < codeLengths.Length; symbol++)
        {
            int length = codeLengths[symbol];
            if (length == 0)
                continue;

            if (length > MaxCodeLength)
                throw Invalid("A WebP lossless code length is above 15.");

            counts[length]++;
            usedSymbols++;
            lastSymbol = symbol;
            maxLength = Math.Max(maxLength, length);
        }

        if (usedSymbols == 0)
            throw Invalid("A WebP lossless prefix code has no symbol.");

        if (usedSymbols == 1)
            return usedSymbols;

        // Complete tree: sum(count[len] * 2^(15 - len)) == 2^15
        long kraft = 0;
        for (var length = 1; length <= MaxCodeLength; length++)
        {
            kraft += (long)counts[length] << (MaxCodeLength - length);
        }

        if (kraft != 1L << MaxCodeLength)
            throw Invalid("A WebP lossless prefix code is not complete (its code lengths do not describe a full binary tree).");

        return usedSymbols;
    }

    public int ReadSymbol(Vp8LBitReader reader, Vp8LPrefixCode code) => ReadSymbol(reader, Entries, code);

    public ReadOnlySpan<uint> GetEntries() => Entries;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadSymbol(Vp8LBitReader reader, ReadOnlySpan<uint> entries, Vp8LPrefixCode code)
    {
        var rootBits = code.RootBits;
        var peek = reader.PeekBits(MaxCodeLength);
        var entry = entries[code.Offset + (int)(peek & ((1u << rootBits) - 1))];
        var bits = (int)(entry >> 16);
        if (bits <= rootBits)
        {
            reader.Skip(bits);
            return (int)(entry & 0xFFFF);
        }

        var subBits = bits - rootBits;
        entry = entries[code.Offset + (int)(entry & 0xFFFF) + (int)((peek >> rootBits) & ((1u << subBits) - 1))];
        reader.Skip(rootBits + (int)(entry >> 16));
        return (int)(entry & 0xFFFF);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadSymbol(ref uint entries, in Vp8LPrefixCode code, ref byte data, int end, ref ulong value, ref int bits, ref int position)
    {
        // A code is at most 15 bits long: the buffer is topped up only below that (a refill then adds 5 bytes or more)
        if (bits < MaxCodeLength)
        {
            Vp8LBitReader.Refill(ref data, end, ref value, ref bits, ref position);
        }

        var rootBits = code.RootBits;
        var peek = (uint)value;

        // The root table has 2^rootBits entries and each second-level table 2^subBits (Build): a length never exceeds
        // MaxCodeLength, so the indexes stay inside the tables that Build sized for the code
        Debug.Assert(rootBits is >= 0 and <= MaxCodeLength);
        Debug.Assert(code.Offset >= 0);
        ref var table = ref Unsafe.Add(ref entries, code.Offset);
        var entry = Unsafe.Add(ref table, (int)(peek & ((1u << rootBits) - 1)));
        var length = (int)(entry >> 16);
        if (length > rootBits)
        {
            var subBits = length - rootBits;
            Debug.Assert(length <= MaxCodeLength);
            entry = Unsafe.Add(ref table, (int)(entry & 0xFFFF) + (int)((peek >> rootBits) & ((1u << subBits) - 1)));
            length = rootBits + (int)(entry >> 16);
        }

        if (bits < length)
            throw Vp8LBitReader.Truncated();

        value >>= length;
        bits -= length;
        return (int)(entry & 0xFFFF);
    }

    public void Dispose()
    {
        _arena?.Dispose();
        _arena = null;
    }

    private Span<uint> Entries => MemoryMarshal.Cast<byte, uint>(_arena!.RawBuffer.AsSpan());

    private static int Reverse(int code, int length)
    {
        var result = 0;
        for (var i = 0; i < length; i++)
        {
            result = (result << 1) | (code & 1);
            code >>= 1;
        }

        return result;
    }

    private int Allocate(int count)
    {
        var required = (long)_used + count;
        var capacity = _arena is null ? 0 : _arena.Capacity / sizeof(uint);
        if (required > capacity)
        {
            var newCapacity = Math.Max(Math.Max(InitialCapacity, required), (long)capacity * 2);
            if (newCapacity * sizeof(uint) > CheckedSizes.MaxBufferLength)
                throw CheckedSizes.CreateOverflowException(_scope.Limits);

            var larger = _scope.Rent((int)(newCapacity * sizeof(uint)), AllocationKind.DecoderState, clear: false);
            if (_arena is not null)
            {
                _arena.RawBuffer.AsSpan(0, _used * sizeof(uint)).CopyTo(larger.RawBuffer);
                _arena.Dispose();
            }

            _arena = larger;
        }

        var offset = _used;
        _used = (int)required;
        return offset;
    }

    private static InvalidImageContentException Invalid(string message) => new(message, ImageFormat.WebP);
}
