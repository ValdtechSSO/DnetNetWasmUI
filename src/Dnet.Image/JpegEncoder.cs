// Adapted from image 0.24.9 jpeg/encoder.rs and jpeg/transform.rs.
// Based in part on the work of the Independent JPEG Group. See THIRD-PARTY-NOTICES.md.
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image;

internal sealed partial class JpegEncoder
{
    private readonly List<byte> bytes = [];
    internal ReadOnlySpan<byte> EncodedBytes => CollectionsMarshal.AsSpan(bytes);
    private ulong pending;
    private int bitCount;

    internal static byte[] Encode(RgbaImage image, int quality) =>
        new JpegEncoder().EncodeInto(image, quality).ToArray();

    // Borrowed until the next Start. Only the worker consumes this view directly.
    internal ReadOnlySpan<byte> EncodeInto(RgbaImage image, int quality)
    {
        image.ValidateDimensions(65535);
        Start(image.Width, image.Height, Math.Clamp(quality, 1, 100));
        Append(image);
        End();
        return CollectionsMarshal.AsSpan(bytes);
    }

    private byte[] luma = [], chroma = [];
    private Code[] dcY = [], acY = [], dcC = [], acC = [];
    private readonly int[] y = new int[64], cb = new int[64], cr = new int[64];
    private int[]? lumaDivisors, chromaDivisors;
    private int prevY, prevCb, prevCr, previousQuality;

    internal void Start(int width, int height, int quality)
    {
        bytes.Clear();
        bitCount = prevY = prevCb = prevCr = 0;
        pending = 0;
        bytes.AddRange([0xff, 0xd8]);
        Segment(0xe0, [74, 70, 73, 70, 0, 1, 2, 0, 0, 1, 0, 1, 0, 0]);
        Segment(0xc0, [8, (byte)(height >> 8), (byte)height, (byte)(width >> 8),
            (byte)width, 3, 1, 17, 0, 2, 17, 1, 3, 17, 1]);
        if (previousQuality != quality)
        {
            var scale = quality < 50 ? 5000 / quality : 200 - quality * 2;
            luma = QuantizationTable(LumaQtable, scale);
            chroma = QuantizationTable(ChromaQtable, scale);
            if (PackedSimd.IsSupported)
            {
                lumaDivisors = Array.ConvertAll(luma, static x => (int)x);
                chromaDivisors = Array.ConvertAll(chroma, static x => (int)x);
            }
            previousQuality = quality;
        }
        WriteTable(0, luma);
        WriteTable(1, chroma);
        dcY = HuffmanTable(dcY, 0, LumaDcCodeLengths, LumaDcValues);
        acY = HuffmanTable(acY, 16, LumaAcCodeLengths, LumaAcValues);
        dcC = HuffmanTable(dcC, 1, ChromaDcCodeLengths, ChromaDcValues);
        acC = HuffmanTable(acC, 17, ChromaAcCodeLengths, ChromaAcValues);
        Segment(0xda, [3, 1, 0, 2, 17, 3, 17, 0, 63, 0]);
    }

    internal void Append(RgbaImage image)
    {
        for (var top = 0; top < image.Height; top += 8)
        {
            for (var left = 0; left < image.Width; left += 8)
            {
                ReadBlock(image, left, top, y, cb, cr);
                prevY = Block(y, prevY, luma, dcY, acY);
                prevCb = Block(cb, prevCb, chroma, dcC, acC);
                prevCr = Block(cr, prevCr, chroma, dcC, acC);
            }
        }
    }

    internal void End()
    {
        Bits(127, 7);
        while (bitCount >= 8)
        {
            bitCount -= 8;
            Stuff((byte)(pending >> bitCount));
        }
        bytes.Add(0xff);
        bytes.Add(0xd9);
    }

    internal void FlushTo(Stream output)
    {
        output.Write(CollectionsMarshal.AsSpan(bytes));
        bytes.Clear();
    }

    private static void ReadBlock(RgbaImage image, int left, int top, int[] y, int[] cb, int[] cr)
    {
        if (PackedSimd.IsSupported && left + 8 <= image.Width && top + 8 <= image.Height)
        {
            var luma = MemoryMarshal.Cast<int, Vector128<int>>(y.AsSpan());
            var blue = MemoryMarshal.Cast<int, Vector128<int>>(cb.AsSpan());
            var red = MemoryMarshal.Cast<int, Vector128<int>>(cr.AsSpan());
            var mask = Vector128.Create(255);
            var half = Vector128.Create(.5f);
            var bias = Vector128.Create(128f);
            for (int row = 0; row < 8; row++)
            {
                var pixels = MemoryMarshal.Cast<byte, Vector128<int>>(image.Pixels.Slice(((top + row) * image.Width + left) * 4, 32));
                for (int j = 0; j < 2; j++)
                {
                    var v = pixels[j];
                    var r = PackedSimd.ConvertToSingle(v & mask);
                    var g = PackedSimd.ConvertToSingle((v >> 8) & mask);
                    var b = PackedSimd.ConvertToSingle((v >> 16) & mask);
                    int i = row * 2 + j;
                    luma[i] = PackedSimd.ConvertToInt32Saturate(r * Vector128.Create(76.245f / 255)
                        + g * Vector128.Create(149.685f / 255) + b * Vector128.Create(29.07f / 255));
                    blue[i] = PackedSimd.ConvertToInt32Saturate(r * Vector128.Create(-43.0185f / 255)
                        - g * Vector128.Create(84.4815f / 255) + b * half + bias);
                    red[i] = PackedSimd.ConvertToInt32Saturate(r * half
                        - g * Vector128.Create(106.7685f / 255) - b * Vector128.Create(20.7315f / 255) + bias);
                }
            }
            return;
        }
        for (var i = 0; i < 64; i++)
        {
            var x = Math.Min(left + i % 8, image.Width - 1);
            var row = Math.Min(top + i / 8, image.Height - 1);
            var p = (row * image.Width + x) * 4;
            var r = image.Buffer[p];
            var g = image.Buffer[p + 1];
            var b = image.Buffer[p + 2];
            y[i] = (int)(76.245f / 255 * r + 149.685f / 255 * g + 29.07f / 255 * b);
            cb[i] = (int)(-43.0185f / 255 * r - 84.4815f / 255 * g + 0.5f * b + 128);
            cr[i] = (int)(0.5f * r - 106.7685f / 255 * g - 20.7315f / 255 * b + 128);
        }
    }

    private void Segment(byte marker, byte[] payload)
    {
        bytes.Add(0xff);
        bytes.Add(marker);
        bytes.Add((byte)((payload.Length + 2) >> 8));
        bytes.Add((byte)(payload.Length + 2));
        bytes.AddRange(payload);
    }

    private static byte[] QuantizationTable(byte[] basis, int scale)
    {
        var table = new byte[64];
        for (var i = 0; i < 64; i++)
        {
            table[i] = (byte)Math.Clamp((basis[i] * scale + 50) / 100, 1, 255);
        }
        return table;
    }

    private void WriteTable(byte id, byte[] table)
    {
        var payload = new byte[65];
        payload[0] = id;
        for (var i = 0; i < 64; i++) payload[i + 1] = table[ZigZag[i]];
        Segment(0xdb, payload);
    }

    private readonly record struct Code(int Value, int Length);

    private Code[] HuffmanTable(Code[] previous, byte id, byte[] counts, byte[] symbols)
    {
        Segment(0xc4, [id, .. counts, .. symbols]);
        if (previous.Length != 0) return previous;
        var table = new Code[256];
        int code = 0, index = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            for (var j = 0; j < counts[i]; j++)
                table[symbols[index++]] = new Code(code++, i + 1);
            code <<= 1;
        }
        return table;
    }

    private void Bits(int value, int length)
    {
        pending = (pending << length) | (uint)value;
        bitCount += length;
        if (bitCount < 32) return;
        bitCount -= 32;
        uint word = (uint)(pending >> bitCount);
        // JPEG stuffs 00 after every FF byte. Detect whole words without FF.
        if (((~word - 0x01010101u) & word & 0x80808080u) == 0)
        {
            bytes.Add((byte)(word >> 24));
            bytes.Add((byte)(word >> 16));
            bytes.Add((byte)(word >> 8));
            bytes.Add((byte)word);
        }
        else
        {
            for (int i = 24; i >= 0; i -= 8) Stuff((byte)(word >> i));
        }
    }

    private void Stuff(byte value)
    {
        bytes.Add(value);
        if (value == 255) bytes.Add(0);
    }

    private void Coefficient(Code[] table, int zeros, int value)
    {
        int size = 32 - BitOperations.LeadingZeroCount((uint)Math.Abs(value));
        var code = table[(zeros << 4) + size];
        // Negative coefficients use the one's complement of the magnitude.
        int amplitude = (value + (value >> 31)) & ((1 << size) - 1);
        Bits((code.Value << size) | amplitude, code.Length + size);
    }

    private static ulong Quantize(int[] data, byte[] quantization, int[]? divisors = null)
    {
        for (int i = 0; i < 8; i++) Dct(data, i * 8, 1);
        if (PackedSimd.IsSupported) DctColumns(MemoryMarshal.Cast<int, Vector128<int>>(data.AsSpan()));
        else for (int i = 0; i < 8; i++) Dct(data, i, 8);
        if (divisors != null && PackedSimd.IsSupported)
        {
            // The unsigned 8-bit DCT has small integer coefficients. Division
            // by a table entry in [1,255] cannot round a noninteger quotient
            // up to the next integer in binary32 (gap at least 1/255).
            var values = MemoryMarshal.Cast<int, Vector128<int>>(data.AsSpan());
            var factors = MemoryMarshal.Cast<int, Vector128<int>>(divisors.AsSpan());
            for (int i = 0; i < values.Length; i++)
            {
                var value = values[i];
                var sign = value >> 31;
                var d = factors[i];
                var numerator = (PackedSimd.Abs(value).AsInt32() >> 3) + (d >> 1);
                var magnitude = PackedSimd.ConvertToInt32Saturate(PackedSimd.ConvertToSingle(numerator)
                    / PackedSimd.ConvertToSingle(d));
                values[i] = (magnitude ^ sign) - sign;
            }
            // Saturating signed narrowing preserves zero and the sign of
            // every coefficient. Each shuffle selects two rows of the
            // 8x8 block, with out-of-range indices producing zero.
            var a = PackCoefficients(values, 0);
            var b = PackCoefficients(values, 4);
            var c = PackCoefficients(values, 8);
            var dRows = PackCoefficients(values, 12);
            var order = MemoryMarshal.Cast<byte, Vector128<byte>>(ZigZag.AsSpan());
            ulong nonzero = 0;
            for (int i = 3; i >= 0; i--)
            {
                var indices = order[i];
                var scan = PackedSimd.Swizzle(a, indices)
                    | PackedSimd.Swizzle(b, indices - Vector128.Create((byte)16))
                    | PackedSimd.Swizzle(c, indices - Vector128.Create((byte)32))
                    | PackedSimd.Swizzle(dRows, indices - Vector128.Create((byte)48));
                var empty = PackedSimd.CompareEqual(scan, Vector128<byte>.Zero);
                nonzero = (nonzero << 16) | (uint)(PackedSimd.Bitmask(empty) ^ 65535);
            }
            return nonzero;
        }
        // In scan order, one set bit per nonzero coefficient lets the entropy
        // encoder skip whole zero runs instead of branching on each sample.
        ulong mask = 0;
        for (int i = 63; i >= 0; i--)
        {
            int k = ZigZag[i];
            int value = data[k] / 8;
            int divisor = quantization[k];
            int magnitude = (Math.Abs(value) + (divisor >> 1)) / divisor;
            int sign = value >> 31;
            data[k] = (magnitude ^ sign) - sign;
            mask = (mask << 1) | ((uint)-magnitude >> 31);
        }
        return mask;
    }

    private static Vector128<byte> PackCoefficients(Span<Vector128<int>> values, int i) =>
        PackedSimd.ConvertNarrowingSaturateSigned(
            PackedSimd.ConvertNarrowingSaturateSigned(values[i], values[i + 1]),
            PackedSimd.ConvertNarrowingSaturateSigned(values[i + 2], values[i + 3])).AsByte();

    private int Block(int[] data, int previous, byte[] quantization, Code[] dc, Code[] ac)
    {
        ulong mask = Quantize(data, quantization, quantization == luma ? lumaDivisors : chromaDivisors);
        Coefficient(dc, 0, data[0] - previous);
        mask &= ~1UL;
        int next = 1;
        while (mask != 0)
        {
            int index = BitOperations.TrailingZeroCount(mask);
            int zeros = index - next;
            while (zeros >= 16)
            {
                Bits(ac[240].Value, ac[240].Length);
                zeros -= 16;
            }
            Coefficient(ac, zeros, data[ZigZag[index]]);
            next = index + 1;
            mask &= mask - 1;
        }
        if (next < 64) Bits(ac[0].Value, ac[0].Length);
        return data[0];
    }

    // Four independent columns per vector. Keep the integer order and
    // different even/odd rounding constants of the scalar column pass.
    private static void DctColumns(Span<Vector128<int>> data)
    {
        for (int i = 0; i < 2; i++)
        {
            var a = data[i] + data[i + 14];
            var b = data[i + 2] + data[i + 12];
            var c = data[i + 4] + data[i + 10];
            var d = data[i + 6] + data[i + 8];
            var u = data[i] - data[i + 14];
            var v = data[i + 2] - data[i + 12];
            var w = data[i + 4] - data[i + 10];
            var z = data[i + 6] - data[i + 8];

            var sum = a + d + Vector128.Create(2);
            data[i] = (sum + b + c) >> 2;
            data[i + 8] = (sum - b - c) >> 2;
            var even = (a - d + b - c) * Vector128.Create(4433) + Vector128.Create(16384);
            data[i + 4] = (even + (a - d) * Vector128.Create(6270)) >> 15;
            data[i + 12] = (even - (b - c) * Vector128.Create(15137)) >> 15;

            var odd = (u + v + w + z) * Vector128.Create(9633) + Vector128.Create(1024);
            var first = odd - (u + w) * Vector128.Create(3196);
            var second = odd - (v + z) * Vector128.Create(16069);
            var outer = (u + z) * Vector128.Create(-7373);
            var inner = (v + w) * Vector128.Create(-20995);
            data[i + 2] = (u * Vector128.Create(12299) + outer + first) >> 15;
            data[i + 6] = (v * Vector128.Create(25172) + inner + second) >> 15;
            data[i + 10] = (w * Vector128.Create(16819) + inner + first) >> 15;
            data[i + 14] = (z * Vector128.Create(2446) + outer + second) >> 15;
        }
    }

    // The row pass shifts unsigned samples by 128. The column pass removes two scale bits.
    // image 0.24.9 uses the row rounding bias for odd coefficients in both passes.
    private static void Dct(int[] data, int i, int step)
    {
        var a = data[i] + data[i + 7 * step];
        var b = data[i + step] + data[i + 6 * step];
        var c = data[i + 2 * step] + data[i + 5 * step];
        var d = data[i + 3 * step] + data[i + 4 * step];
        var u = data[i] - data[i + 7 * step];
        var v = data[i + step] - data[i + 6 * step];
        var w = data[i + 2 * step] - data[i + 5 * step];
        var z = data[i + 3 * step] - data[i + 4 * step];

        var row = step == 1;
        var shift = row ? 11 : 15;
        var sum = a + d + (row ? 0 : 2);
        data[i] = row ? (sum + b + c - 1024) << 2 : (sum + b + c) >> 2;
        data[i + 4 * step] = row ? (sum - b - c) << 2 : (sum - b - c) >> 2;
        var even = (a - d + b - c) * 4433 + (1 << (shift - 1));
        data[i + 2 * step] = (even + (a - d) * 6270) >> shift;
        data[i + 6 * step] = (even - (b - c) * 15137) >> shift;

        var odd = (u + v + w + z) * 9633 + 1024;
        var first = odd - (u + w) * 3196;
        var second = odd - (v + z) * 16069;
        var outer = (u + z) * -7373;
        var inner = (v + w) * -20995;
        data[i + step] = (u * 12299 + outer + first) >> shift;
        data[i + 3 * step] = (v * 25172 + inner + second) >> shift;
        data[i + 5 * step] = (w * 16819 + inner + first) >> shift;
        data[i + 7 * step] = (z * 2446 + outer + second) >> shift;
    }
}
