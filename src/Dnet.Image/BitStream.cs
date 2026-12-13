using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Dnet.Image;

// Both VP8L and DEFLATE pack canonical Huffman codes least-significant bit first.
internal sealed class BitStream
{
    private readonly List<byte> bytes = [];
    private uint pending;
    private int count;

    // Leave room for a container header. The caller fills it after the
    // payload is complete and must consume the result before the next reset.
    internal void Reset(int prefix, int capacity)
    {
        pending = 0;
        count = 0;
        bytes.Clear();
        if (bytes.Capacity < capacity) bytes.Capacity = capacity;
        CollectionsMarshal.SetCount(bytes, prefix);
    }

    internal int CompleteBytes => bytes.Count;
    internal int PendingBits => count;

    internal void Write(int value, int length)
    {
        pending |= (uint)value << count;
        count += length;
        while (count >= 8)
        {
            bytes.Add((byte)pending);
            pending >>= 8;
            count -= 8;
        }
    }

    // Append canonical Huffman literals to the current DEFLATE block. Four
    // codes of at most 12 bits plus the previous tail fit in a 64-bit word.
    internal void WriteLiterals(ReadOnlySpan<byte> source, uint[] literals)
    {
        int end = source.Length & ~3;
        if (end > 0)
        {
            int start = bytes.Count;
            // Each group advances by at most six bytes. The last wide store
            // may extend past its encoded bytes, which are trimmed below.
            CollectionsMarshal.SetCount(bytes, checked(start + end + end / 2 + 2));
            Span<byte> output = CollectionsMarshal.AsSpan(bytes);
            int position = start, shift = count;
            ulong tail = pending;
            for (int i = 0; i < end; i += 4)
            {
                uint a = literals[source[i]], b = literals[source[i + 1]];
                uint c = literals[source[i + 2]], d = literals[source[i + 3]];
                uint lo = (a >> 8) | ((b >> 8) << (byte)a);
                uint hi = (c >> 8) | ((d >> 8) << (byte)c);
                int first = (byte)(a + b);
                ulong word = tail | ((lo | ((ulong)hi << first)) << shift);
                BinaryPrimitives.WriteUInt64LittleEndian(output[position..], word);
                shift += first + (byte)(c + d);
                position += shift >> 3;
                tail = word >> (shift & ~7);
                shift &= 7;
            }
            CollectionsMarshal.SetCount(bytes, position);
            pending = (uint)tail;
            count = shift;
        }
        for (int i = end; i < source.Length; i++)
        {
            uint entry = literals[source[i]];
            Write((int)(entry >> 8), (byte)entry);
        }
    }

    // With a uniform eight-bit alphabet the four reversed codes can be
    // written as one word. Carry the original header alignment across blocks.
    internal void WriteFixedRgba(ReadOnlySpan<byte> rgba, uint[] codes)
    {
        int start = bytes.Count;
        CollectionsMarshal.SetCount(bytes, start + rgba.Length);
        Span<byte> target = CollectionsMarshal.AsSpan(bytes)[start..];
        int shift = count;
        uint tail = pending;
        for (int i = 0; i < rgba.Length; i += 4)
        {
            uint word = codes[rgba[i + 1]] | (codes[rgba[i]] << 8)
                | (codes[rgba[i + 2]] << 16) | (codes[rgba[i + 3]] << 24);
            BinaryPrimitives.WriteUInt32LittleEndian(target[i..], tail | (word << shift));
            tail = shift == 0 ? 0 : word >> (32 - shift);
        }
        pending = tail;
    }

    // Keep an odd trailing byte for RIFF word alignment.
    internal void Drain(Stream output)
    {
        int n = bytes.Count & ~1;
        output.Write(CollectionsMarshal.AsSpan(bytes)[..n]);
        if (n < bytes.Count) bytes[0] = bytes[n];
        CollectionsMarshal.SetCount(bytes, bytes.Count - n);
    }

    internal List<byte> Finish()
    {
        if (count > 0) bytes.Add((byte)pending);
        return bytes;
    }

    internal static int[] Codes(byte[] lengths, int limit)
    {
        var codes = new int[lengths.Length];
        var code = 0;
        for (var length = 1; length <= limit; length++)
        {
            for (var i = 0; i < lengths.Length; i++)
            {
                if (lengths[i] != length) continue;
                var reversed = 0;
                for (var bit = 0; bit < length; bit++) reversed = (reversed << 1) | ((code >> bit) & 1);
                codes[i] = reversed;
                code++;
            }
            code <<= 1;
        }
        return codes;
    }
}
