// Adapted from png 0.17.14 and fdeflate 0.3.6. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image;

internal static class PngEncoder
{
    internal static readonly byte[] Lengths =
    [
        2, 3, 4, 5, 5, 6, 6, 7, 7, 7, 8, 8, 8, 8, 8, 9,
        9, 9, 9, 9, 9, 9, 10, 10, 10, 10, 10, 10, 10, 10, 10, 11,
        11, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11,
        10, 11, 10, 10, 10, 10, 10, 10, 10, 10, 10, 9, 9, 9, 9, 9,
        8, 9, 8, 8, 8, 8, 8, 7, 7, 7, 6, 6, 6, 5, 4, 3,
        12, 12, 12, 9, 9, 11, 10, 11, 11, 10, 11, 11, 11, 11, 11, 11,
        12, 11, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 9,
    ];

    internal static readonly int[] Codes = BitStream.Codes(Lengths, 12);
    // Fetch code and bit count together in the literal loop.
    private static readonly uint[] Literals = BuildLiterals();

    private static uint[] BuildLiterals()
    {
        var table = new uint[256];
        for (int i = 0; i < table.Length; i++) table[i] = ((uint)Codes[i] << 8) | Lengths[i];
        return table;
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    // Zlib header and the dynamic DEFLATE block describing the fixed fdeflate codebook.
    internal static ReadOnlySpan<byte> Header => [
        120, 1, 237, 192, 3, 160, 36, 89, 150, 198, 241, 255, 119, 238, 141, 200, 204, 167,
        114, 75, 99, 174, 109, 219, 182, 109, 219, 182, 109, 219, 182, 109, 105, 140, 158, 150,
        74, 175, 158, 50, 51, 34, 238, 249, 118, 183, 106, 122, 166, 135, 59, 107, 213
    ];
    internal const int HeaderTail = 15;
    internal const int HeaderTailBits = 5;

    internal static byte[] Encode(RgbaImage image) => EncodeInto(image, new BitStream()).ToArray();

    // IDAT starts at byte 41. Keep the payload in place, including when a
    // stored block replaces the trial compression. Only the worker borrows it.
    internal static ReadOnlySpan<byte> EncodeInto(RgbaImage image, BitStream bits, int capacity = 0)
    {
        const int payload = 41;
        bits.Reset(payload, capacity);
        var stride = checked(image.Width * 4 + 1);
        int rawSize = checked(stride * image.Height);
        int rowBytes = stride - 1;
        // Preserve the reference decision even at exact multiples of 65,535.
        long storedSize = (rawSize - 1L) / 65535 * 65540 + rawSize % 65535 + 11;
        var lines = new Scanlines(stride);
        uint adler = 1;
        foreach (var b in Header) bits.Write(b, 8);
        bits.Write(HeaderTail, HeaderTailBits);
        ReadOnlySpan<byte> prior = default;
        for (var y = 0; y < image.Height; y++)
        {
            var current = image.Pixels.Slice(y * rowBytes, rowBytes);
            var row = lines.Filter(current, prior);
            adler = Adler32(row, adler);
            Compress(bits, row);
            if (bits.CompleteBytes - payload + 4L > storedSize) break;
            prior = current;
        }
        bits.Write(Codes[256], Lengths[256]);
        var compressed = bits.Finish();
        int compressedSize = compressed.Count - payload;
        bool store = compressedSize + 4L > storedSize;
        int length = store ? checked(rawSize + 2 + 5 * (1 + (rawSize - 1) / 65535)) : compressedSize;
        CollectionsMarshal.SetCount(compressed, checked(61 + length));
        Span<byte> result = CollectionsMarshal.AsSpan(compressed);
        if (store) adler = StorePixels(result.Slice(payload, length), image.Pixels, rowBytes, rawSize);
        Complete(result, image.Width, image.Height, adler);
        return result;
    }

    internal static void Complete(Span<byte> result, int width, int height, uint adler)
    {
        const int payload = 41;
        int length = result.Length - 61;
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        signature.CopyTo(result);
        BinaryPrimitives.WriteInt32BigEndian(result[16..], width);
        BinaryPrimitives.WriteInt32BigEndian(result[20..], height);
        result[24] = 8;
        result[25] = 6;
        result[26..29].Clear();
        Chunk(result, 8, "IHDR"u8, 13);
        BinaryPrimitives.WriteUInt32BigEndian(result[(payload + length)..], adler);
        Chunk(result, 33, "IDAT"u8, length + 4);
        Chunk(result, result.Length - 12, "IEND"u8, 0);
    }

    // For high-entropy images, write stored DEFLATE blocks straight into
    // IDAT. A block can end anywhere, including just after a filter byte.
    private static uint StorePixels(Span<byte> output, ReadOnlySpan<byte> pixels, int rowBytes, int rawSize)
    {
        output[0] = 0x78;
        output[1] = 1;
        output = output[2..];
        int left = 0;
        uint adler = 1;
        while (rawSize > 0)
        {
            int length = Math.Min(65535, rawSize);
            rawSize -= length;
            output[0] = (byte)(rawSize == 0 ? 1 : 0);
            BinaryPrimitives.WriteUInt16LittleEndian(output[1..], (ushort)length);
            BinaryPrimitives.WriteUInt16LittleEndian(output[3..], (ushort)~length);
            var block = output.Slice(5, length);
            for (int i = 0; i < length;)
            {
                if (left == 0)
                {
                    block[i++] = 0; // No prediction for stored scanlines.
                    left = rowBytes;
                }
                int count = Math.Min(left, length - i);
                pixels[..count].CopyTo(block[i..]);
                pixels = pixels[count..];
                left -= count;
                i += count;
            }
            adler = Adler32(block, adler);
            output = output[(5 + length)..];
        }
        return adler;
    }

    // Keep only the four candidate scanlines. The leading byte identifies
    // the PNG filter and is included in the compressed data and Adler-32.
    internal sealed class Scanlines(int stride)
    {
        private readonly byte[] sub = new byte[stride];
        private readonly byte[] up = new byte[stride];
        private readonly byte[] average = new byte[stride];
        private readonly byte[] paeth = new byte[stride];

        internal byte[] Filter(ReadOnlySpan<byte> current, ReadOnlySpan<byte> prior)
        {
            long s = 0, u = 0, m = 0, p = 0;
            int x = 0;
            // The first pixel has no left neighbour. Process it and any tail
            // with the same scalar code used on platforms without WASM SIMD.
            // Limit each vector accumulator to 2^24 contributions of at most 128.
            int end = PackedSimd.IsSupported && !prior.IsEmpty && current.Length >= 20
                && current.Length <= 1 << 26 ? 4 : current.Length;
            while (true)
            {
                for (; x < end; x++)
                {
                    int value = current[x];
                    int a = x < 4 ? 0 : current[x - 4];
                    int b = prior.IsEmpty ? 0 : prior[x];
                    int c = x < 4 || prior.IsEmpty ? 0 : prior[x - 4];
                    s += Score(sub[x + 1] = (byte)(value - a));
                    u += Score(up[x + 1] = (byte)(value - b));
                    m += Score(average[x + 1] = (byte)(value - ((a + b) >> 1)));
                    p += Score(paeth[x + 1] = (byte)(value - Paeth(a, b, c)));
                }
                if (end == current.Length) break;

                var src = MemoryMarshal.Cast<byte, Vector128<byte>>(current[4..]);
                var left = MemoryMarshal.Cast<byte, Vector128<byte>>(current);
                var above = MemoryMarshal.Cast<byte, Vector128<byte>>(prior[4..]);
                var diagonal = MemoryMarshal.Cast<byte, Vector128<byte>>(prior);
                var f1 = MemoryMarshal.Cast<byte, Vector128<byte>>(sub.AsSpan(5));
                var f2 = MemoryMarshal.Cast<byte, Vector128<byte>>(up.AsSpan(5));
                var f3 = MemoryMarshal.Cast<byte, Vector128<byte>>(average.AsSpan(5));
                var f4 = MemoryMarshal.Cast<byte, Vector128<byte>>(paeth.AsSpan(5));
                var ss = Vector128<uint>.Zero;
                var su = ss;
                var sm = ss;
                var sp = ss;
                for (int i = 0; i < src.Length; i++)
                {
                    var v = src[i];
                    var a = left[i];
                    var b = above[i];
                    var c = diagonal[i];
                    ss += Costs(f1[i] = v - a);
                    su += Costs(f2[i] = v - b);
                    sm += Costs(f3[i] = v - ~PackedSimd.AverageRounded(~a, ~b));

                    // Paeth's distances to a and b are |b-c| and |a-c|.
                    // c wins only strictly between a and b, where its distance
                    // is the difference of those distances. All terms fit bytes.
                    var da = PackedSimd.Max(b, c) - PackedSimd.Min(b, c);
                    var db = PackedSimd.Max(a, c) - PackedSimd.Min(a, c);
                    var lo = PackedSimd.Min(da, db);
                    var hi = PackedSimd.Max(da, db);
                    var span = PackedSimd.Max(a, b) - PackedSimd.Min(a, b);
                    var middle = PackedSimd.CompareGreaterThan(span, hi) & PackedSimd.CompareLessThan(hi - lo, lo);
                    var endpoint = PackedSimd.BitwiseSelect(a, b, PackedSimd.CompareLessThanOrEqual(da, db));
                    sp += Costs(f4[i] = v - PackedSimd.BitwiseSelect(c, endpoint, middle));
                }
                s += SumWide(ss);
                u += SumWide(su);
                m += SumWide(sm);
                p += SumWide(sp);
                x += 16 * src.Length;
                end = current.Length;
            }
            // png 0.17 selects the last filter on a tie.
            sub[0] = 1;
            up[0] = 2;
            average[0] = 3;
            paeth[0] = 4;
            if (p <= s && p <= u && p <= m) return paeth;
            if (m <= s && m <= u) return average;
            return u <= s ? up : sub;
        }

        private static int Score(byte delta) => Math.Min((int)delta, 256 - delta);

        private static Vector128<uint> Costs(Vector128<byte> delta) =>
            PackedSimd.AddPairwiseWidening(PackedSimd.AddPairwiseWidening(PackedSimd.Abs(delta.AsSByte()).AsByte()));

        private static long SumWide(Vector128<uint> v) =>
            (long)PackedSimd.ExtractScalar(v, 0) + PackedSimd.ExtractScalar(v, 1)
            + PackedSimd.ExtractScalar(v, 2) + PackedSimd.ExtractScalar(v, 3);
    }

    internal static int Paeth(int left, int up, int diagonal)
    {
        var a = Math.Abs(up - diagonal);
        var b = Math.Abs(left - diagonal);
        var c = Math.Abs(left + up - 2 * diagonal);
        if (a <= b && a <= c) return left;
        return b <= c ? up : diagonal;
    }

    internal static void Compress(BitStream bits, ReadOnlySpan<byte> row)
    {
        // fdeflate only replaces zero runs reaching an eight-byte boundary
        // in the aligned prefix. Shorter runs are identical to literal codes.
        int aligned = row.Length & ~7;
        int literals = 0;
        for (int boundary = 8; boundary <= aligned; boundary += 8)
        {
            if (row[boundary - 1] != 0) continue;
            int start = boundary - 1;
            while (start > literals && row[start - 1] == 0) start--;
            int end = boundary;
            while (end < aligned && BinaryPrimitives.ReadUInt64LittleEndian(row[end..]) == 0) end += 8;
            while (end < aligned && row[end] == 0) end++;
            int remaining = end - start - 1;
            if (remaining <= 4) continue;

            // Emit the first zero as a literal, then copy it at distance one.
            bits.WriteLiterals(row[literals..(start + 1)], Literals);
            literals = end;
            boundary = end & ~7;
            while (remaining >= 258)
            {
                bits.Write(Codes[285], Lengths[285] + 1);
                remaining -= 258;
            }
            if (remaining <= 4)
            {
                bits.Write(0, remaining * 2);
                continue;
            }
            var extra = 0;
            var length = remaining - 3;
            while ((length >> extra) >= 8) extra++;
            var symbol = 257 + (length >> extra) + 4 * extra;
            bits.Write(Codes[symbol], Lengths[symbol]);
            bits.Write(length & ((1 << extra) - 1), extra + 1);
        }
        bits.WriteLiterals(row[literals..], Literals);
    }

    internal static List<byte> Store(byte[] rows)
    {
        var bytes = new List<byte>(rows.Length + 7) { 0x78, 1 };
        for (var i = 0; i < rows.Length;)
        {
            var count = Math.Min(65535, rows.Length - i);
            bytes.Add((byte)(i + count == rows.Length ? 1 : 0));
            bytes.Add((byte)count);
            bytes.Add((byte)(count >> 8));
            bytes.Add((byte)~count);
            bytes.Add((byte)(~count >> 8));
            bytes.AddRange(rows.AsSpan(i, count));
            i += count;
        }
        return bytes;
    }

    internal static uint Adler32(ReadOnlySpan<byte> rows, uint previous = 1)
    {
        uint a = previous & 65535, b = previous >> 16;
        for (var i = 0; i < rows.Length;)
        {
            var end = i + Math.Min(5552, rows.Length - i);
            if (PackedSimd.IsSupported && end - i >= 16)
            {
                // In a 16-byte group each byte contributes to B for all remaining
                // positions in that group and 16 times per subsequent group.
                var groups = MemoryMarshal.Cast<byte, Vector128<byte>>(rows[i..end]);
                var upper = Vector128.Create((short)16, 15, 14, 13, 12, 11, 10, 9);
                var lower = Vector128.Create((short)8, 7, 6, 5, 4, 3, 2, 1);
                var sum = Vector128<uint>.Zero;
                var prefix = sum;
                var weighted = sum;
                foreach (var group in groups)
                {
                    prefix += sum;
                    sum += PackedSimd.AddPairwiseWidening(PackedSimd.AddPairwiseWidening(group));
                    var lo = PackedSimd.ZeroExtendWideningLower(group).AsInt16();
                    var hi = PackedSimd.ZeroExtendWideningUpper(group).AsInt16();
                    weighted += (PackedSimd.Dot(lo, upper) + PackedSimd.Dot(hi, lower)).AsUInt32();
                }
                var bytes = (uint)groups.Length * 16;
                b += bytes * a + Sum((prefix << 4) + weighted);
                a += Sum(sum);
                i += (int)bytes;
            }
            while (i < end)
            {
                a += rows[i++];
                b += a;
            }
            a %= 65521;
            b %= 65521;
        }
        return (b << 16) | a;
    }

    private static uint Sum(Vector128<uint> value) =>
        PackedSimd.ExtractScalar(value, 0) + PackedSimd.ExtractScalar(value, 1)
        + PackedSimd.ExtractScalar(value, 2) + PackedSimd.ExtractScalar(value, 3);

    private static uint[] BuildCrcTable()
    {
        var table = new uint[8 * 256];
        for (uint i = 0; i < 256; i++)
        {
            var crc = i;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320u);
            table[i] = crc;
        }
        for (var i = 256; i < table.Length; i++)
        {
            var crc = table[i - 256];
            table[i] = (crc >> 8) ^ table[(byte)crc];
        }
        return table;
    }

    internal static void Chunk(Span<byte> png, int offset, ReadOnlySpan<byte> name, int length)
    {
        BinaryPrimitives.WriteInt32BigEndian(png[offset..], length);
        name.CopyTo(png[(offset + 4)..]);
        BinaryPrimitives.WriteUInt32BigEndian(png[(offset + 8 + length)..], Crc(png.Slice(offset + 4, length + 4)));
    }

    internal static uint Crc(ReadOnlySpan<byte> bytes, uint previous = 0)
    {
        var crc = ~previous;
        // Slicing-by-eight shortens the serial dependency chain on large IDAT chunks.
        var t = CrcTable;
        var i = 0;
        for (; i <= bytes.Length - 8; i += 8)
        {
            var a = crc ^ BinaryPrimitives.ReadUInt32LittleEndian(bytes[i..]);
            var b = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(i + 4)..]);
            crc = t[1792 + (byte)a] ^ t[1536 + (byte)(a >> 8)] ^ t[1280 + (byte)(a >> 16)] ^ t[1024 + (a >> 24)]
                ^ t[768 + (byte)b] ^ t[512 + (byte)(b >> 8)] ^ t[256 + (byte)(b >> 16)] ^ t[b >> 24];
        }
        for (; i < bytes.Length; i++) crc = (crc >> 8) ^ t[(byte)(crc ^ bytes[i])];
        return ~crc;
    }
}
