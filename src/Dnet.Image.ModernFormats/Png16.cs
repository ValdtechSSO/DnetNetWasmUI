using System.IO.Compression;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    private static InvalidDataException BadPng() => new("Invalid PNG header, transparency or compressed samples.");

    private static ImageDocument16 ReadPng(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        if (file.Length < 33) throw BadPng();
        int width = ReadInt32BigEndian(file[16..]), height = ReadInt32BigEndian(file[20..]);
        limits.Check(width, height);
        ValidateSize(width, height, 1);
        var frames = new List<ImageFrame16>();
        ushort[]? canvas = null;
        int depth = file[24];
        int precision = file[25] == 3 ? 8 : depth;
        var tags = PngDocument.Read(file, limits, true, (header, common, data, info) =>
        {
            int w = width, h = height, x = 0, y = 0, numerator = 0, denominator = 1000;
            int dispose = 0;
            bool over = false;
            if (!info.IsEmpty)
            {
                w = ReadInt32BigEndian(info[4..]);
                h = ReadInt32BigEndian(info[8..]);
                x = ReadInt32BigEndian(info[12..]);
                y = ReadInt32BigEndian(info[16..]);
                numerator = ReadUInt16BigEndian(info[20..]);
                denominator = ReadUInt16BigEndian(info[22..]);
                if (denominator == 0) denominator = 100;
                dispose = info[24];
                over = info[25] == 1;
            }
            ushort[] pixels;
            if (depth == 16)
                pixels = ReadPngRows(header, common, data, w, h);
            else
            {
                var image = PngDocument.DecodeRectangle(header, common, data, info);
                pixels = new ushort[image.Pixels.Length];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = (ushort)(image.Pixels[i] * 257);
            }

            // Published frames are immutable. Reuse an entire source rectangle directly when possible.
            if (over || w != width || h != height)
            {
                var target = canvas == null ? new ushort[width * height * 4] : canvas.AsSpan().ToArray();
                for (int row = 0; row < h; row++)
                {
                    var src = pixels.AsSpan(row * w * 4, w * 4);
                    var dst = target.AsSpan(((y + row) * width + x) * 4, w * 4);
                    if (over) OverPng(src, dst);
                    else src.CopyTo(dst);
                }
                if (over) precision = 16;
                pixels = target;
            }
            frames.Add(new ImageFrame16(width, height, pixels, numerator, denominator));
            if (dispose == 0) canvas = pixels;
            else if (dispose == 1)
            {
                canvas = w == width && h == height ? null : pixels.AsSpan().ToArray();
                if (canvas != null)
                    for (int row = 0; row < h; row++) canvas.AsSpan(((y + row) * width + x) * 4, w * 4).Clear();
            }
            // PREVIOUS leaves the pre-frame canvas unchanged, including on the first frame.
        }, out int plays, out var colour);
        if (colour != null && colour[3] != 1) throw new NotSupportedException("Limited-range PNG is unsupported.");
        return Upright(frames, precision, plays, tags, colour == null ? null : new(colour[0], colour[1], 0, true));
    }

    private static void OverPng(ReadOnlySpan<ushort> src, Span<ushort> dst)
    {
        for (int i = 0; i < src.Length; i += 4)
        {
            long a = src[i + 3];
            if (a == 0) continue;
            long b = dst[i + 3] * (65535 - a), total = a * 65535 + b;
            for (int c = i; c < i + 3; c++)
                dst[c] = (ushort)((src[c] * a * 65535 + dst[c] * b + total / 2) / total);
            dst[i + 3] = (ushort)((total + 32767) / 65535);
        }
    }

    private static ushort[] ReadPngRows(ReadOnlySpan<byte> header, ReadOnlySpan<byte> common,
        MemoryStream data, int width, int height)
    {
        int type = header[9];
        int stride = type switch { 0 => 2, 2 => 6, 4 => 4, 6 => 8, _ => throw BadPng() };
        if (header[10] != 0 || header[11] != 0 || header[12] > 1 || data.Length < 6) throw BadPng();
        ReadOnlySpan<byte> key = default;
        bool palette = false;
        while (!common.IsEmpty)
        {
            int length = ReadInt32BigEndian(common);
            if (common.Slice(4, 4).SequenceEqual("tRNS"u8))
            {
                if (!key.IsEmpty || type is 4 or 6 || length != stride) throw BadPng();
                key = common.Slice(8, length);
            }
            else
            {
                if (palette || type is 0 or 4 || length == 0 || length % 3 != 0 || !key.IsEmpty) throw BadPng();
                palette = true;
            }
            common = common[(length + 12)..];
        }

        ushort[] samples = new ushort[width * height * 4];
        var bytes = data.GetBuffer();
        int size = (int)data.Length;
        var fast = header[12] == 0 && ImageInflater.Supports(bytes.AsSpan(0, size)) ? new ImageInflater(bytes, 0, size) : null;
        data.Position = 0;
        using var stream = fast == null ? new ZLibStream(data, CompressionMode.Decompress, leaveOpen: true) : null;
        uint adler = 1;
        ReadOnlySpan<byte> passes = [0,0,8,8, 4,0,8,8, 0,4,4,8, 2,0,4,4, 0,2,2,4, 1,0,2,2, 0,1,1,2, 0,0,1,1];
        for (int pass = header[12] == 0 ? 28 : 0; pass < (header[12] == 0 ? 32 : 28); pass += 4)
        {
            int x0 = passes[pass], y0 = passes[pass + 1], dx = passes[pass + 2], dy = passes[pass + 3];
            if (x0 >= width || y0 >= height) continue;
            int length = (width - x0 + dx - 1) / dx * stride;
            var buffer = new byte[1 + length + ImageInflater.Padding];
            var prior = new byte[length];
            for (int y = y0; y < height; y += dy)
            {
                if (fast != null) fast.Read(buffer, length + 1);
                else
                {
                    var line = buffer.AsSpan(0, length + 1);
                    int offset = 0;
                    while (offset < line.Length)
                    {
                        int n = stream!.Read(line[offset..]);
                        if (n == 0) throw BadPng();
                        offset += n;
                    }
                    adler = PngEncoder.Adler32(line, adler);
                }
                var row = buffer.AsSpan(1, length);
                PngDecoder.Unfilter(buffer[0], row, prior, stride);
                for (int x = x0, i = 0; x < width; x += dx, i += stride)
                {
                    int j = (y * width + x) * 4;
                    ushort first = ReadUInt16BigEndian(row[i..]);
                    samples[j] = first;
                    samples[j + 1] = type is 2 or 6 ? ReadUInt16BigEndian(row[(i + 2)..]) : first;
                    samples[j + 2] = type is 2 or 6 ? ReadUInt16BigEndian(row[(i + 4)..]) : first;
                    samples[j + 3] = type is 4 or 6 ? ReadUInt16BigEndian(row[(i + stride - 2)..]) :
                        !key.IsEmpty && row.Slice(i, stride).SequenceEqual(key) ? (ushort)0 : ushort.MaxValue;
                }
                row.CopyTo(prior);
            }
        }
        if (fast != null) fast.Finish();
        else if (stream!.ReadByte() != -1 || adler != ReadUInt32BigEndian(bytes.AsSpan(size - 4))) throw BadPng();
        return samples;
    }

    private byte[] WritePng(ImageMetadata metadata, bool animated, CicpColorDescription? colour)
    {
        using var output = new MemoryStream();
        output.Write(PngDocument.Signature);
        var header = new byte[13];
        WriteInt32BigEndian(header, Width);
        WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 16;
        header[9] = 6;
        PngDocument.Chunk(output, "IHDR"u8, header);
        // The pixels have already been converted to full-range RGB by the decoder.
        if (colour != null) PngDocument.Chunk(output, "cICP"u8, [colour.ColorPrimaries, colour.TransferCharacteristics, 0, 1]);
        PngDocument.WriteMetadata(output, metadata);
        if (animated)
        {
            var control = new byte[8];
            WriteInt32BigEndian(control, FrameCount);
            WriteInt32BigEndian(control.AsSpan(4), PlayCount);
            PngDocument.Chunk(output, "acTL"u8, control);
        }
        int sequence = 0;
        var info = new byte[26];
        header.AsSpan(0, 8).CopyTo(info.AsSpan(4));
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = frames[i];
            if (animated)
            {
                WriteInt32BigEndian(info, sequence++);
                PngDocument.WriteDelay(info, frame.Numerator, frame.Denominator);
                PngDocument.Chunk(output, "fcTL"u8, info);
            }
            var compressed = CompressPng(frame.Pixels, i == 0 ? 0 : 4);
            if (i != 0) WriteInt32BigEndian(compressed, sequence++);
            PngDocument.Chunk(output, i == 0 ? "IDAT"u8 : "fdAT"u8, compressed);
        }
        PngDocument.Chunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    private byte[] CompressPng(ReadOnlySpan<ushort> pixels, int prefix)
    {
        var bits = new BitStream();
        foreach (byte value in PngEncoder.Header) bits.Write(value, 8);
        bits.Write(PngEncoder.HeaderTail, PngEncoder.HeaderTailBits);
        var row = new byte[Width * 8 + 1];
        var prior = new byte[row.Length];
        var filtered = new byte[row.Length];
        uint adler = 1;
        for (int y = 0; y < Height; y++)
        {
            for (int i = 0; i < Width * 4; i++)
                WriteUInt16BigEndian(row.AsSpan(1 + i * 2), pixels[y * Width * 4 + i]);
            // Filter bytes, not samples. Sub works well for smooth gradients, Up for repeated scanlines.
            bool same = y != 0 && row.AsSpan().SequenceEqual(prior);
            filtered[0] = same ? (byte)2 : (byte)1;
            if (same) filtered.AsSpan(1).Clear();
            else
            {
                row.AsSpan(1, 8).CopyTo(filtered.AsSpan(1));
                for (int i = 9; i < row.Length; i++) filtered[i] = (byte)(row[i] - row[i - 8]);
            }
            adler = PngEncoder.Adler32(filtered, adler);
            PngEncoder.Compress(bits, filtered);
            (row, prior) = (prior, row);
        }
        bits.Write(PngEncoder.Codes[256], PngEncoder.Lengths[256]);
        var payload = bits.Finish();
        // High-entropy samples can expand under the fixed Huffman tree. Bound the output by stored DEFLATE blocks.
        int rawSize = row.Length * Height;
        if (payload.Count > rawSize + 2 + 5 * ((rawSize + 65534) / 65535))
        {
            var raw = new byte[rawSize];
            for (int y = 0; y < Height; y++)
            {
                var line = raw.AsSpan(y * row.Length + 1, row.Length - 1);
                for (int i = 0; i < Width * 4; i++)
                    WriteUInt16BigEndian(line[(i * 2)..], pixels[y * Width * 4 + i]);
            }
            payload = PngEncoder.Store(raw);
            adler = PngEncoder.Adler32(raw);
        }
        var result = new byte[prefix + payload.Count + 4];
        payload.CopyTo(result, prefix);
        WriteUInt32BigEndian(result.AsSpan(prefix + payload.Count), adler);
        return result;
    }
}
