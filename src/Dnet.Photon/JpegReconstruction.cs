// Adapted from photon-rs 0.3.3 and jpeg-decoder 0.3.1 (see THIRD-PARTY-NOTICES.md).
namespace Dnet.Photon;

public static partial class Transform
{
    /// <summary>Return the opaque pixels of a JPEG round trip at the given quality, clamped to 1 through 100.</summary>
    public static PhotonImage Compress(PhotonImage image, int quality)
    {
        image.ValidateDimensions(65535);
        return JpegEncoder.Reconstruct(image, Math.Clamp(quality, 1, 100));
    }
}

internal sealed partial class JpegEncoder
{
    // Huffman encoding is lossless. Reconstruct from the same quantized blocks without writing a temporary file.
    internal static PhotonImage Reconstruct(PhotonImage image, int quality)
    {
        var scale = quality < 50 ? 5000 / quality : 200 - quality * 2;
        var luma = QuantizationTable(LumaQtable, scale);
        var chroma = QuantizationTable(ChromaQtable, scale);
        var output = new PhotonImage(image.Width, image.Height);
        int[] y = new int[64], cb = new int[64], cr = new int[64];
        for (var top = 0; top < image.Height; top += 8)
        {
            for (var left = 0; left < image.Width; left += 8)
            {
                ReadBlock(image, left, top, y, cb, cr);
                ReconstructBlock(y, luma);
                ReconstructBlock(cb, chroma);
                ReconstructBlock(cr, chroma);
                for (var row = 0; row < 8 && top + row < image.Height; row++)
                {
                    for (var col = 0; col < 8 && left + col < image.Width; col++)
                    {
                        var i = row * 8 + col;
                        var p = ((top + row) * image.Width + left + col) * 4;
                        WritePixel(output.Buffer, p, y[i], cb[i], cr[i]);
                    }
                }
            }
        }
        return output;
    }

    private static int ColorFactor(float factor) => (int)(factor * (1 << 20) + 0.5f);
    internal static void WritePixel(byte[] pixels, int p, int y, int cb, int cr)
    {
        var light = (y << 20) + (1 << 19);
        var blue = cb - 128;
        var red = cr - 128;
        pixels[p] = ClampColor(light + ColorFactor(1.402f) * red);
        pixels[p + 1] = ClampColor(light - ColorFactor(0.34414f) * blue - ColorFactor(0.71414f) * red);
        pixels[p + 2] = ClampColor(light + ColorFactor(1.772f) * blue);
        pixels[p + 3] = 255;
    }

    private static byte ClampColor(int value) => (byte)Math.Clamp(value >> 20, 0, 255);

    private static void ReconstructBlock(int[] block, byte[] table)
    {
        Quantize(block, table);
        DecodeBlock(block, table);
    }

    internal static void DecodeBlock(int[] block, byte[] table)
    {
        for (var i = 0; i < 64; i++) block[i] *= table[i];
        for (var i = 0; i < 8; i++) InverseDct(block, i, 8, 512, 10);
        for (var i = 0; i < 8; i++) InverseDct(block, i * 8, 1, 65536 + (128 << 17), 17);
        for (var i = 0; i < 64; i++) block[i] = Math.Clamp(block[i], 0, 255);
    }

    private static int Factor(float factor) => (int)(factor * 4096f + 0.5f);

    private static void InverseDct(int[] data, int start, int step, int bias, int shift)
    {
        var s0 = data[start];
        var s1 = data[start + step];
        var s2 = data[start + 2 * step];
        var s3 = data[start + 3 * step];
        var s4 = data[start + 4 * step];
        var s5 = data[start + 5 * step];
        var s6 = data[start + 6 * step];
        var s7 = data[start + 7 * step];

        var even = (s2 + s6) * Factor(0.5411961f);
        var a = even + s6 * Factor(-1.847759065f);
        var b = even + s2 * Factor(0.765366865f);
        var c = ((s0 + s4) << 12) + bias;
        var d = ((s0 - s4) << 12) + bias;

        var odd = (s7 + s3 + s5 + s1) * Factor(1.175875602f);
        var p1 = odd + (s7 + s1) * Factor(-0.899976223f);
        var p2 = odd + (s5 + s3) * Factor(-2.562915447f);
        var p3 = (s7 + s3) * Factor(-1.961570560f);
        var p4 = (s5 + s1) * Factor(-0.390180644f);
        var t0 = s7 * Factor(0.298631336f) + p1 + p3;
        var t1 = s5 * Factor(2.053119869f) + p2 + p4;
        var t2 = s3 * Factor(3.072711026f) + p2 + p3;
        var t3 = s1 * Factor(1.501321110f) + p1 + p4;

        data[start] = (c + b + t3) >> shift;
        data[start + step] = (d + a + t2) >> shift;
        data[start + 2 * step] = (d - a + t1) >> shift;
        data[start + 3 * step] = (c - b + t0) >> shift;
        data[start + 4 * step] = (c - b - t0) >> shift;
        data[start + 5 * step] = (d - a - t1) >> shift;
        data[start + 6 * step] = (d + a - t2) >> shift;
        data[start + 7 * step] = (c + b - t3) >> shift;
    }
}
