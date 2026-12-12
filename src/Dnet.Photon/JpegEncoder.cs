// Adapted from image 0.24.9 jpeg/encoder.rs and jpeg/transform.rs.
// Based in part on the work of the Independent JPEG Group. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Photon;

internal sealed partial class JpegEncoder
{
    private readonly List<byte> bytes = [];
    private int pending;
    private int bitCount;

    internal static byte[] Encode(PhotonImage image, int quality)
    {
        var encoder = new JpegEncoder();
        var scale = quality < 50 ? 5000 / quality : 200 - quality * 2;
        encoder.bytes.AddRange([0xff, 0xd8]);
        encoder.Segment(0xe0, [74, 70, 73, 70, 0, 1, 2, 0, 0, 1, 0, 1, 0, 0]);
        encoder.Segment(0xc0, [8, (byte)(image.Height >> 8), (byte)image.Height, (byte)(image.Width >> 8),
            (byte)image.Width, 3, 1, 17, 0, 2, 17, 1, 3, 17, 1]);
        var luma = QuantizationTable(LumaQtable, scale);
        var chroma = QuantizationTable(ChromaQtable, scale);
        encoder.WriteTable(0, luma);
        encoder.WriteTable(1, chroma);
        var dcY = encoder.HuffmanTable(0, LumaDcCodeLengths, LumaDcValues);
        var acY = encoder.HuffmanTable(16, LumaAcCodeLengths, LumaAcValues);
        var dcC = encoder.HuffmanTable(1, ChromaDcCodeLengths, ChromaDcValues);
        var acC = encoder.HuffmanTable(17, ChromaAcCodeLengths, ChromaAcValues);
        encoder.Segment(0xda, [3, 1, 0, 2, 17, 3, 17, 0, 63, 0]);

        int[] y = new int[64], cb = new int[64], cr = new int[64];
        int prevY = 0, prevCb = 0, prevCr = 0;
        for (var top = 0; top < image.Height; top += 8)
        {
            for (var left = 0; left < image.Width; left += 8)
            {
                ReadBlock(image, left, top, y, cb, cr);
                prevY = encoder.Block(y, prevY, luma, dcY, acY);
                prevCb = encoder.Block(cb, prevCb, chroma, dcC, acC);
                prevCr = encoder.Block(cr, prevCr, chroma, dcC, acC);
            }
        }
        encoder.Bits(127, 7);
        encoder.bytes.Add(0xff);
        encoder.bytes.Add(0xd9);
        return encoder.bytes.ToArray();
    }

    private static void ReadBlock(PhotonImage image, int left, int top, int[] y, int[] cb, int[] cr)
    {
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

    private Code[] HuffmanTable(byte id, byte[] counts, byte[] symbols)
    {
        Segment(0xc4, [id, .. counts, .. symbols]);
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
        pending = (pending << length) | value;
        bitCount += length;
        while (bitCount >= 8)
        {
            bitCount -= 8;
            var next = (byte)(pending >> bitCount);
            bytes.Add(next);
            if (next == 255) bytes.Add(0);
        }
    }

    private void Coefficient(Code[] table, int zeros, int value)
    {
        var size = 0;
        for (var magnitude = Math.Abs(value); magnitude > 0; magnitude >>= 1) size++;
        var code = table[(zeros << 4) + size];
        Bits(code.Value, code.Length);
        if (size > 0) Bits(value < 0 ? value + (1 << size) - 1 : value, size);
    }

    private static void Quantize(int[] data, byte[] quantization)
    {
        for (var i = 0; i < 8; i++) Dct(data, i * 8, 1);
        for (var i = 0; i < 8; i++) Dct(data, i, 8);
        for (var i = 0; i < 64; i++)
        {
            var value = data[i] / 8;
            var half = quantization[i] / 2;
            data[i] = (value + (value < 0 ? -half : half)) / quantization[i];
        }
    }

    private int Block(int[] data, int previous, byte[] quantization, Code[] dc, Code[] ac)
    {
        Quantize(data, quantization);
        Coefficient(dc, 0, data[0] - previous);
        var zeros = 0;
        for (var i = 1; i < 64; i++)
        {
            var value = data[ZigZag[i]];
            if (value == 0)
            {
                zeros++;
                continue;
            }
            while (zeros >= 16)
            {
                Coefficient(ac, 15, 0);
                zeros -= 16;
            }
            Coefficient(ac, zeros, value);
            zeros = 0;
        }
        if (zeros > 0) Coefficient(ac, 0, 0);
        return data[0];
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
