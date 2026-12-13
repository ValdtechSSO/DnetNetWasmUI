using System.Buffers.Binary;

namespace Dnet.Image;

internal static class JpegDocument
{
    private static ReadOnlySpan<byte> ExifTag => "Exif\0\0"u8;
    private static ReadOnlySpan<byte> XmpTag => "http://ns.adobe.com/xap/1.0/\0"u8;
    private static ReadOnlySpan<byte> IccTag => "ICC_PROFILE\0"u8;

    internal static ImageDocument Decode(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        var metadata = ReadTags(file, limits);
        return new ImageDocument(new JpegDecoder(file.ToArray()).Decode(), metadata);
    }

    internal static ImageMetadata ReadTags(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        var tags = new MetadataReader(limits.MaxMetadataBytes);
        byte[][]? parts = null;
        int size = 0;
        for (var p = 2; p < file.Length;)
        {
            if (file[p] != 255) throw new InvalidDataException("Missing JPEG marker.");
            while (p < file.Length && file[p] == 255) p++;
            if (p > file.Length - 3) throw new InvalidDataException("Truncated JPEG marker.");
            var marker = file[p++];
            if (marker == 0xda) break;
            var count = BinaryPrimitives.ReadUInt16BigEndian(file[p..]);
            if (count < 2 || count > file.Length - p) throw new InvalidDataException("Invalid JPEG marker length.");
            var body = file.Slice(p + 2, count - 2);
            p += count;
            if (marker is 0xc0 or 0xc1 or 0xc2)
            {
                if (body.Length < 6) throw new InvalidDataException("Truncated JPEG frame header.");
                limits.Check(BinaryPrimitives.ReadUInt16BigEndian(body[3..]), BinaryPrimitives.ReadUInt16BigEndian(body[1..]));
            }
            if (marker == 0xe1 && body.StartsWith(ExifTag)) tags.Set(ref tags.Exif, body[ExifTag.Length..]);
            if (marker == 0xe1 && body.StartsWith(XmpTag)) tags.Set(ref tags.Xmp, body[XmpTag.Length..]);
            if (marker != 0xe2 || !body.StartsWith(IccTag)) continue;
            if (body.Length < 14) throw new InvalidDataException("Truncated ICC block.");
            parts ??= new byte[body[13]][];
            var slot = body[12] - 1;
            if (body[13] != parts.Length || (uint)slot >= parts.Length || parts[slot] != null || body.Length - 14 > tags.Remaining - size)
                throw new InvalidDataException("Invalid ICC block.");
            parts[slot] = body[14..].ToArray();
            size += parts[slot].Length;
        }
        if (parts != null)
        {
            if (size > tags.Remaining) throw new InvalidDataException("ICC profile exceeds limit.");
            tags.Icc = new byte[size];
            var pos = 0;
            foreach (var part in parts)
            {
                if (part == null) throw new InvalidDataException("Incomplete ICC profile.");
                part.CopyTo(tags.Icc, pos);
                pos += part.Length;
            }
        }
        return tags.Finish();
    }

    internal static byte[] Encode(RgbaImage image, ImageMetadata tags, int quality)
    {
        var jpeg = image.GetBytesJpeg(quality);
        if (tags.IsEmpty) return jpeg;
        using var output = new MemoryStream();
        // Keep JFIF immediately after SOI.
        var start = jpeg.AsSpan(2).StartsWith((ReadOnlySpan<byte>)[255,224])
            ? 4 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(4)) : 2;
        output.Write(jpeg.AsSpan(0, start));
        const int block = 65533 - 14;
        int parts = (tags.Icc.Length - 1) / block + 1;
        Write(0xe1, ExifTag, tags.Exif);
        Write(0xe1, XmpTag, tags.Xmp);
        if (parts > 255) throw new NotSupportedException("ICC profile too large for JPEG.");
        for (int i = 0; i < tags.Icc.Length; i += block)
            Write(0xe2, IccTag, tags.Icc.Slice(i, Math.Min(block, tags.Icc.Length - i)), i / block + 1);
        output.Write(jpeg.AsSpan(start));
        return output.ToArray();

        void Write(byte id, ReadOnlySpan<byte> tag, ReadOnlySpan<byte> data, int index = 0)
        {
            if (data.IsEmpty) return;
            var length = 2 + tag.Length + data.Length + (index > 0 ? 2 : 0);
            if (length > 65535) throw new NotSupportedException("Metadata exceeds JPEG segment capacity.");
            output.Write([255, id, (byte)(length >> 8), (byte)length]);
            output.Write(tag);
            if (index > 0) output.Write([(byte)index, (byte)parts]);
            output.Write(data);
        }
    }
}
