using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

// PSD v1 stores a flattened composite after the resource and layer sections.
// This codec uses that composite only. It never interprets or executes layer effects.
internal static class PsdDocument
{
    private static InvalidDataException Invalid() => new("Malformed Photoshop document.");

    private static ReadOnlySpan<byte> Section(ref ReadOnlySpan<byte> input)
    {
        if (input.Length < 4) throw Invalid();
        int n = ReadInt32BigEndian(input);
        if ((uint)n > input.Length - 4) throw Invalid();
        var result = input.Slice(4, n);
        input = input[(4 + n)..];
        return result;
    }

    private static ImageMetadata ReadResources(ReadOnlySpan<byte> data, int max)
    {
        var tags = new MetadataReader(max);
        while (!data.IsEmpty)
        {
            if (data.Length < 12 || !data.StartsWith("8BIM"u8)) throw Invalid();
            int id = ReadUInt16BigEndian(data[4..]);
            int start = 6 + ((data[6] + 2) & ~1);
            if (start > data.Length) throw Invalid();
            data = data[start..];
            var packet = Section(ref data);
            if ((packet.Length & 1) != 0)
            {
                if (data.IsEmpty) throw Invalid();
                data = data[1..];
            }
            if (id == 1039) tags.Set(ref tags.Icc, packet);
            if (id == 1058) tags.Set(ref tags.Exif, packet);
            if (id == 1060) tags.Set(ref tags.Xmp, packet);
        }
        return tags.Finish();
    }

    internal static ImageDocument Decode(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        if (file.Length < 40) throw Invalid();
        if (ReadUInt16BigEndian(file[4..]) != 1) throw new NotSupportedException("Expected a version 1 PSD.");
        int channels = ReadUInt16BigEndian(file[12..]);
        int h = ReadInt32BigEndian(file[14..]), w = ReadInt32BigEndian(file[18..]);
        limits.Check(w, h);
        int depth = ReadUInt16BigEndian(file[22..]), mode = ReadUInt16BigEndian(file[24..]);
        int colours = mode == 1 ? 1 : 3;
        if (w > 30000 || h > 30000 || mode is not (1 or 3) || depth is not (8 or 16) ||
            channels < colours || channels > colours + 1)
            throw new NotSupportedException("Expected 8-bit or 16-bit grayscale or RGB PSD with at most one extra channel.");

        var data = file[26..];
        Section(ref data);
        var metadata = ReadResources(Section(ref data), limits.MaxMetadataBytes);
        Section(ref data);
        if (data.Length < 2) throw Invalid();
        int compression = ReadUInt16BigEndian(data);
        data = data[2..];
        int stride = w * (depth / 8), rows = h * channels, size = rows * stride;
        ReadOnlySpan<byte> lengths = default;
        if (compression == 1)
        {
            if (data.Length < rows * 2) throw Invalid();
            lengths = data[..(rows * 2)];
            data = data[lengths.Length..];
        }
        else if (compression is 2 or 3)
        {
            var inflated = new byte[size];
            RasterCompression.Inflate(data, inflated);
            data = inflated;
        }
        else if (compression != 0) throw new NotSupportedException("Unknown PSD compression.");
        if (compression != 1 && data.Length != size) throw Invalid();

        var image = new RgbaImage(w, h);
        var row = new byte[stride];
        for (int line = 0; line < rows; line++)
        {
            int channel = line / h;
            int n = compression == 1 ? ReadUInt16BigEndian(lengths[(line * 2)..]) : stride;
            if (n > data.Length) throw Invalid();
            if (compression == 1) RasterCompression.PackBits(data[..n], row);
            else data[..n].CopyTo(row);
            data = data[n..];
            int value = 0, dest = line % h * w * 4;
            for (int x = 0; x < w; x++, dest += 4)
            {
                int sample = depth == 8 ? row[x] : ReadUInt16BigEndian(row.AsSpan(x * 2));
                value = compression == 3 ? (value + sample) & ((1 << depth) - 1) : sample;
                byte component = depth == 8 ? (byte)value : (byte)((value + 128) / 257);
                if (channels == colours) image.Buffer[dest + 3] = 255;
                if (channel == colours) image.Buffer[dest + 3] = component;
                else if (mode == 1) image.Buffer[dest] = image.Buffer[dest + 1] = image.Buffer[dest + 2] = component;
                else image.Buffer[dest + channel] = component;
            }
        }
        if (!data.IsEmpty) throw Invalid();
        return new ImageDocument(image, metadata);
    }

    internal static byte[] Encode(RgbaImage image, ImageMetadata metadata)
    {
        image.ValidateDimensions(30000);
        int channels = 3;
        for (int i = 3; i < image.Pixels.Length; i += 4)
            if (image.Pixels[i] != 255) { channels = 4; break; }
        using var output = new MemoryStream();
        var header = new byte[34];
        "8BPS"u8.CopyTo(header);
        header[5] = 1;
        header[13] = (byte)channels;
        WriteInt32BigEndian(header.AsSpan(14), image.Height);
        WriteInt32BigEndian(header.AsSpan(18), image.Width);
        header[23] = 8;
        header[25] = 3;
        output.Write(header);
        WriteResource(output, 1039, metadata.Icc);
        WriteResource(output, 1058, metadata.Exif);
        WriteResource(output, 1060, metadata.Xmp);
        WriteInt32BigEndian(output.GetBuffer().AsSpan(30), (int)output.Position - header.Length);
        output.Write([0,0,0,0, 0,0]); // No layer section, uncompressed composite.
        var row = new byte[image.Width];
        for (int c = 0; c < channels; c++)
        for (int y = 0; y < image.Height; y++)
        {
            int start = y * image.Width * 4 + c;
            for (int x = 0; x < row.Length; x++) row[x] = image.Pixels[start + 4 * x];
            output.Write(row);
        }
        return output.ToArray();
    }

    private static void WriteResource(MemoryStream output, ushort id, ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return;
        Span<byte> header = stackalloc byte[12];
        "8BIM"u8.CopyTo(header);
        WriteUInt16BigEndian(header[4..], id);
        header[6] = header[7] = 0;
        WriteInt32BigEndian(header[8..], bytes.Length);
        output.Write(header);
        output.Write(bytes);
        if ((bytes.Length & 1) != 0) output.WriteByte(0);
    }
}
