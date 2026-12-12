// Adapted from png 0.17.14 and fdeflate 0.3.6. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Photon;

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
    private static readonly uint[] CrcTable = BuildCrcTable();

    // Zlib header and the dynamic DEFLATE block describing the fixed fdeflate codebook.
    internal static ReadOnlySpan<byte> Header => [
        120, 1, 237, 192, 3, 160, 36, 89, 150, 198, 241, 255, 119, 238, 141, 200, 204, 167,
        114, 75, 99, 174, 109, 219, 182, 109, 219, 182, 109, 219, 182, 109, 105, 140, 158, 150,
        74, 175, 158, 50, 51, 34, 238, 249, 118, 183, 106, 122, 166, 135, 59, 107, 213
    ];
    internal const int HeaderTail = 15;
    internal const int HeaderTailBits = 5;

    internal static byte[] Encode(PhotonImage image)
    {
        var stride = checked(image.Width * 4 + 1);
        var rows = new byte[checked(stride * image.Height)];
        var bits = new BitStream();
        foreach (var b in Header) bits.Write(b, 8);
        bits.Write(HeaderTail, HeaderTailBits);
        var candidate = new byte[stride - 1];
        for (var y = 0; y < image.Height; y++)
        {
            var row = rows.AsSpan(y * stride, stride);
            Filter(image.Buffer, y * candidate.Length, candidate, row);
            Compress(bits, row);
        }
        bits.Write(Codes[256], Lengths[256]);
        var compressed = bits.Finish();
        var storedSize = (rows.Length - 1L) / 65535 * 65540 + rows.Length % 65535 + 11;
        if (compressed.Count + 4 > storedSize)
        {
            for (var y = 0; y < image.Height; y++)
            {
                rows[y * stride] = 0;
                image.Pixels.Slice(y * candidate.Length, candidate.Length).CopyTo(rows.AsSpan(y * stride + 1));
            }
            compressed = Store(rows);
        }
        var result = new byte[checked(61 + compressed.Count)];
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        signature.CopyTo(result);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(16), image.Width);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(20), image.Height);
        result[24] = 8;
        result[25] = 6;
        Chunk(result, 8, "IHDR"u8, 13);
        compressed.CopyTo(result, 41);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(41 + compressed.Count), Adler32(rows));
        Chunk(result, 33, "IDAT"u8, compressed.Count + 4);
        Chunk(result, result.Length - 12, "IEND"u8, 0);
        return result;
    }

    private static void Filter(byte[] pixels, int start, byte[] candidate, Span<byte> row)
    {
        long best = long.MaxValue;
        var stride = candidate.Length;
        for (var type = 1; type <= 4; type++)
        {
            long score = 0;
            for (var x = 0; x < stride; x++)
            {
                var i = start + x;
                var left = x >= 4 ? pixels[i - 4] : 0;
                var up = start != 0 ? pixels[i - stride] : 0;
                var prediction = type switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    _ => Paeth(left, up, start != 0 && x >= 4 ? pixels[i - stride - 4] : 0)
                };
                var delta = (byte)(pixels[i] - prediction);
                candidate[x] = delta;
                score += Math.Min((int)delta, 256 - delta);
            }
            if (score > best) continue;
            best = score;
            row[0] = (byte)type;
            candidate.AsSpan().CopyTo(row[1..]);
        }
    }

    internal static int Paeth(int left, int up, int diagonal)
    {
        var a = Math.Abs(up - diagonal);
        var b = Math.Abs(left - diagonal);
        var c = Math.Abs(left + up - 2 * diagonal);
        if (a <= b && a <= c) return left;
        return b <= c ? up : diagonal;
    }

    private static void Compress(BitStream bits, ReadOnlySpan<byte> row)
    {
        // fdeflate coalesces only zero runs reaching the end of an eight-byte group.
        var aligned = row.Length & ~7;
        for (var i = 0; i < row.Length;)
        {
            var start = i;
            var value = row[i++];
            bits.Write(Codes[value], Lengths[value]);
            if (value != 0 || i > aligned) continue;
            while (i < aligned && row[i] == 0) i++;
            var remaining = i - start - 1;
            if (i / 8 == start / 8)
            {
                bits.Write(0, remaining * 2);
                continue;
            }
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
    }

    private static List<byte> Store(byte[] rows)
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

    private static void Chunk(byte[] png, int offset, ReadOnlySpan<byte> name, int length)
    {
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(offset), length);
        name.CopyTo(png.AsSpan(offset + 4));
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(offset + 8 + length), Crc(png.AsSpan(offset + 4, length + 4)));
    }

    internal static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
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
