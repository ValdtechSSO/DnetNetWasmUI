using System.Buffers.Binary;
using System.IO.Compression;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Lossless conversion for ordinary PDF image streams. PNG uses the same
// per-row predictor bytes as PDF predictors 10–15.
internal static class PdfImage
{
    internal static DocumentImage? Decode(Dict dict, int index, Func<Dict, ReadOnlyMemory<byte>> read)
    {
        if (dict.Get("/BitsPerComponent") is not "8" || dict.ContainsKey("/Decode") ||
            !int.TryParse(dict.Get("/Width") as string, out int width) || width <= 0 ||
            !int.TryParse(dict.Get("/Height") as string, out int height) || height <= 0 ||
            (long)width * height > 16_000_000) return null;
        int channels = dict.Get("/ColorSpace") switch { "/DeviceGray" => 1, "/DeviceRGB" => 3, _ => 0 };
        if (channels == 0) return null;
        bool predictor = false;
        if (dict.Get("/DecodeParms") is Dict parms && parms.Get("/Predictor") is string code && code != "1")
        {
            if (!int.TryParse(code, out int value) || value is < 10 or > 15) return null;
            predictor = true;
        }
        int stride = width * channels;
        var pixels = read(dict).Span;
        if (pixels.Length != height * (stride + (predictor ? 1 : 0))) return null;
        using var output = new MemoryStream();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = (byte)(channels == 1 ? 0 : 2);
        Chunk(output, "IHDR"u8, header);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Fastest, true))
        {
            if (predictor) z.Write(pixels);
            else for (int y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(pixels.Slice(y * stride, stride));
            }
        }
        Chunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        Chunk(output, "IEND"u8, []);
        return new("image-" + index + ".png", "image/png", output.ToArray());
    }

    private static void Chunk(Stream result, ReadOnlySpan<byte> tag, ReadOnlySpan<byte> bytes)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, bytes.Length);
        result.Write(word);
        result.Write(tag);
        result.Write(bytes);
        uint crc = uint.MaxValue;
        Update(tag);
        Update(bytes);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~crc);
        result.Write(word);

        void Update(ReadOnlySpan<byte> part)
        {
            foreach (byte value in part)
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xedb88320u;
            }
        }
    }
}
