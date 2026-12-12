using System.Buffers.Binary;
using System.IO.Compression;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Conversion for ordinary PDF image streams. PNG uses the same
// per-row predictor bytes as PDF predictors 10–15.
internal static class PdfImage
{
    internal static DocumentImage? Decode(Dict dict, int index, Func<Dict, ReadOnlyMemory<byte>> read,
        Func<object?, object?> resolve)
    {
        if (dict.Get("/BitsPerComponent") is not "8" ||
            !int.TryParse(dict.Get("/Width") as string, out int width) || width <= 0 ||
            !int.TryParse(dict.Get("/Height") as string, out int height) || height <= 0 ||
            (long)width * height > 16_000_000) return null;
        var space = resolve(dict.Get("/ColorSpace"));
        byte[]? palette = null;
        if (space is List<object> colors && colors is ["/Indexed", var basis, string last, var lookup])
        {
            if (resolve(dict.Get("/Decode")) is { } decode &&
                (decode is not List<object> range || range is not [string low, string high] ||
                 !double.TryParse(low, System.Globalization.CultureInfo.InvariantCulture, out double min) || min != 0 ||
                 PdfText.Number(high) != 255)) return null;
            if (!int.TryParse(last, out int max) || max is < 0 or > 255) return null;
            palette = Palette(resolve(basis), max + 1, resolve(lookup), read);
            if (palette == null) return null;
        }
        else if (dict.ContainsKey("/Decode")) return null;
        int channels = palette != null ? 1 : space switch { "/DeviceGray" => 1, "/DeviceRGB" => 3, "/DeviceCMYK" => 4, _ => 0 };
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
        if (channels == 4 && predictor) return null;
        using var output = new MemoryStream();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = (byte)(palette != null ? 3 : channels == 1 ? 0 : 2);
        Chunk(output, "IHDR"u8, header);
        if (palette != null) Chunk(output, "PLTE"u8, palette);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Fastest, true))
        {
            if (predictor) z.Write(pixels);
            else if (channels == 4)
            {
                var row = new byte[width * 3];
                for (int y = 0; y < height; y++)
                {
                    var source = pixels.Slice(y * stride, stride);
                    for (int x = 0; x < width; x++)
                        for (int c = 0; c < 3; c++)
                            row[x * 3 + c] = (byte)(((255 - source[x * 4 + c]) * (255 - source[x * 4 + 3]) + 127) / 255);
                    z.WriteByte(0);
                    z.Write(row);
                }
            }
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

    // Keep pixel indices unchanged. Only the small palette needs conversion.
    // DeviceCMYK is approximated without a printer profile.
    private static byte[]? Palette(object? basis, int entries, object? lookup, Func<Dict, ReadOnlyMemory<byte>> read)
    {
        int components = basis switch { "/DeviceRGB" => 3, "/DeviceCMYK" => 4, "/DeviceGray" => 1, _ => 0 };
        if (components == 0) return null;
        ReadOnlyMemory<byte> data = lookup switch
        {
            Dict stream when stream.Get("/Filter") is null or "/FlateDecode" or "/Fl" => read(stream),
            string literal when literal.StartsWith('(') && literal.Length <= 1025 => System.Text.Encoding.Latin1.GetBytes(literal[1..]),
            _ => default
        };
        if (data.Length < entries * components) return null;
        var input = data.Span;
        var rgb = new byte[entries * 3];
        for (int i = 0; i < entries; i++)
        {
            var color = input.Slice(i * components, components);
            for (int c = 0; c < 3; c++)
                rgb[3 * i + c] = components switch
                {
                    1 => color[0],
                    3 => color[c],
                    _ => (byte)(((255 - color[c]) * (255 - color[3]) + 127) / 255)
                };
        }
        return rgb;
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
