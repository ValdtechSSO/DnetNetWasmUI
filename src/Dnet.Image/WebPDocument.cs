using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

// Shared RIFF container. The optional codec supplies frame readers and writers
// so core-only consumers do not pull in VP8 or the general VP8L decoder.
internal static class WebPDocument
{
    private static InvalidDataException Invalid() => new("Invalid WebP container.");
    private static int Read24(ReadOnlySpan<byte> b) => b[0] | b[1] << 8 | b[2] << 16;
    private static void Put24(Span<byte> b, int n)
    {
        b[0] = (byte)n;
        b[1] = (byte)(n >> 8);
        b[2] = (byte)(n >> 16);
    }

    internal static void Chunk(MemoryStream output, ReadOnlySpan<byte> name, ReadOnlySpan<byte> data)
    {
        output.Write(name);
        Span<byte> size = stackalloc byte[4];
        WriteInt32LittleEndian(size, data.Length);
        output.Write(size);
        output.Write(data);
        if ((data.Length & 1) != 0) output.WriteByte(0);
    }

    internal static byte[] Encode(ImageDocument doc, ImageMetadata tags,
        Func<RgbaImage, byte[]>? encode = null, bool hasAlpha = true)
    {
        bool animation = doc.FrameCount > 1 || doc.PlayCount != 1 || doc[0].Numerator != 0;
        if (encode == null && !animation && tags.IsEmpty) return doc[0].Image.GetBytesWebP();
        if (doc.PlayCount > 65535) throw new NotSupportedException("WebP play count exceeds 65535.");
        using var output = new MemoryStream();
        output.Write("RIFF\0\0\0\0WEBP"u8);
        var vp8x = new byte[10];
        vp8x[0] = (byte)((hasAlpha ? 16 : 0) | (tags.Icc.IsEmpty ? 0 : 32) | (tags.Exif.IsEmpty ? 0 : 8) |
            (tags.Xmp.IsEmpty ? 0 : 4) | (animation ? 2 : 0));
        Put24(vp8x.AsSpan(4), doc.Width - 1);
        Put24(vp8x.AsSpan(7), doc.Height - 1);
        Chunk(output, "VP8X"u8, vp8x);
        if (!tags.Icc.IsEmpty) Chunk(output, "ICCP"u8, tags.Icc);
        if (animation)
        {
            var anim = new byte[6];
            WriteUInt16LittleEndian(anim.AsSpan(4), (ushort)doc.PlayCount);
            Chunk(output, "ANIM"u8, anim);
        }
        for (int i = 0; i < doc.FrameCount; i++)
        {
            var frame = doc[i];
            var encoded = encode == null ? frame.Image.GetBytesWebP().AsSpan(12) : encode(frame.Image).AsSpan();
            if (!animation) output.Write(encoded);
            else
            {
                var body = new byte[16 + encoded.Length];
                Put24(body.AsSpan(6), doc.Width - 1);
                Put24(body.AsSpan(9), doc.Height - 1);
                Put24(body.AsSpan(12), frame.Ticks(1000, 0xffffff));
                body[15] = 2; // Replace the entire canvas.
                encoded.CopyTo(body.AsSpan(16));
                Chunk(output, "ANMF"u8, body);
            }
        }
        if (!tags.Exif.IsEmpty) Chunk(output, "EXIF"u8, tags.Exif);
        if (!tags.Xmp.IsEmpty) Chunk(output, "XMP "u8, tags.Xmp);
        var result = output.ToArray();
        WriteInt32LittleEndian(result.AsSpan(4), result.Length - 8);
        return result;
    }

    internal delegate RgbaImage ReadPixels(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> alpha,
        bool lossless, int width, int height, ImageDecodeLimits limits);

    internal static ImageDocument Decode(ReadOnlySpan<byte> file, ImageDecodeLimits limits, ReadPixels? read = null)
    {
        if (ReadInt32LittleEndian(file[4..]) != file.Length - 8) throw Invalid();
        var tags = new MetadataReader(limits.MaxMetadataBytes);
        var frames = new List<ImageFrame>();
        int width = 0, height = 0, plays = 1;
        bool animated = false, hasAnimationHeader = false;
        FrameCanvas? canvas = null;
        ReadOnlySpan<byte> alpha = default;
        uint background = 0;
        for (int p = 12; p < file.Length;)
        {
            if (file.Length - p < 8) throw Invalid();
            var name = file.Slice(p, 4);
            var n = ReadInt32LittleEndian(file[(p + 4)..]);
            if (n < 0 || n > file.Length - p - 8 - (n & 1)) throw Invalid();
            var body = file.Slice(p + 8, n);
            if (name.SequenceEqual("VP8X"u8))
            {
                if (p != 12 || n != 10) throw Invalid();
                width = Read24(body[4..]) + 1;
                height = Read24(body[7..]) + 1;
                limits.Check(width, height);
                animated = (body[0] & 2) != 0;
            }
            else if (name.SequenceEqual("ANIM"u8))
            {
                if (n != 6 || !animated || hasAnimationHeader) throw Invalid();
                background = ReadUInt32LittleEndian(body);
                if (background != 0 && read == null) throw new NotSupportedException("Use ModernImage.DecodeWebP for a coloured background.");
                hasAnimationHeader = true;
                plays = ReadUInt16LittleEndian(body[4..]);
            }
            else if (name.SequenceEqual("ANMF"u8))
            {
                if (!hasAnimationHeader || n < 24) throw Invalid();
                limits.Check(width, height, frames.Count + 1);
                int x = Read24(body) * 2, y = Read24(body[3..]) * 2;
                int w = Read24(body[6..]) + 1, h = Read24(body[9..]) + 1;
                if ((body[15] & 0xfc) != 0) throw Invalid();
                canvas ??= new FrameCanvas(width, height, background);
                canvas.Check(x, y, w, h);
                var frame = Frame(body[16..], w, h, limits, read);
                var image = canvas.Draw(frame, x, y, (body[15] & 2) == 0, body[15] & 1);
                frames.Add(new ImageFrame(image, Read24(body[12..])));
            }
            else if (name.SequenceEqual("ALPH"u8))
            {
                if (animated || width == 0 || !alpha.IsEmpty || n == 0 || frames.Count != 0) throw Invalid();
                alpha = body;
            }
            else if (name.SequenceEqual("VP8L"u8) || name.SequenceEqual("VP8 "u8))
            {
                if (animated || frames.Count != 0) throw Invalid();
                frames.Add(new ImageFrame(Pixels(file.Slice(p, 8 + n), alpha, width, height, limits, read)));
                alpha = default;
            }
            else if (name.SequenceEqual("EXIF"u8)) tags.Set(ref tags.Exif, body.StartsWith("Exif\0\0"u8) ? body[6..] : body);
            else if (name.SequenceEqual("XMP "u8)) tags.Set(ref tags.Xmp, body);
            else if (name.SequenceEqual("ICCP"u8)) tags.Set(ref tags.Icc, body);
            p += 8 + n + (n & 1);
        }
        if (frames.Count == 0 || !alpha.IsEmpty) throw Invalid();
        return new ImageDocument(frames.ToArray(), plays, tags.Finish());
    }

    private static RgbaImage Frame(ReadOnlySpan<byte> data, int width, int height, ImageDecodeLimits limits, ReadPixels? read)
    {
        ReadOnlySpan<byte> alpha = default;
        RgbaImage? frame = null;
        while (!data.IsEmpty)
        {
            if (data.Length < 8) throw Invalid();
            int size = ReadInt32LittleEndian(data[4..]);
            if (size < 0 || size > data.Length - 8 - (size & 1)) throw Invalid();
            if (data.StartsWith("ALPH"u8))
            {
                if (frame != null || !alpha.IsEmpty || size == 0) throw Invalid();
                alpha = data.Slice(8, size);
            }
            else if (data.StartsWith("VP8 "u8) || data.StartsWith("VP8L"u8))
            {
                if (frame != null) throw Invalid();
                frame = Pixels(data[..(size + 8)], alpha, width, height, limits, read);
            }
            data = data[(8 + size + (size & 1))..];
        }
        return frame ?? throw Invalid();
    }

    private static RgbaImage Pixels(ReadOnlySpan<byte> chunk, ReadOnlySpan<byte> alpha, int width, int height,
        ImageDecodeLimits limits, ReadPixels? read)
    {
        bool lossless = chunk.StartsWith("VP8L"u8);
        if (lossless && !alpha.IsEmpty) throw Invalid();
        if (read != null) return read(chunk[8..], alpha, lossless, width, height, limits);
        if (!lossless) throw new NotSupportedException("Use ModernImage.DecodeWebP for lossy WebP.");
        if (chunk.Length < 13 || chunk[8] != 47) throw Invalid();
        int n = ReadInt32LittleEndian(chunk[4..]);
        if (n < 5 || n > chunk.Length - 8 || chunk.Length - 8 - n > (n & 1)) throw Invalid();
        int bits = ReadInt32LittleEndian(chunk[9..]);
        int w = (bits & 16383) + 1, h = ((bits >> 14) & 16383) + 1;
        if (width != 0 && (w != width || h != height)) throw Invalid();
        limits.Check(w, h);
        var file = new byte[checked(12 + chunk.Length)];
        "RIFF\0\0\0\0WEBP"u8.CopyTo(file);
        WriteInt32LittleEndian(file.AsSpan(4), file.Length - 8);
        chunk.CopyTo(file.AsSpan(12));
        return new WebPDecoder(file).Decode();
    }
}
