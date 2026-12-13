using System.IO.Compression;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

internal static class PngDocument
{
    internal static ReadOnlySpan<byte> Signature => [137,80,78,71,13,10,26,10];
    private static ReadOnlySpan<byte> XmpKey => "XML:com.adobe.xmp\0"u8;
    private static InvalidDataException Invalid() => new("Invalid PNG chunk or animation sequence.");

    internal static ImageFileFormat Format(ReadOnlySpan<byte> bytes)
    {
        for (var p = 8; p <= bytes.Length - 12;)
        {
            var size = ReadInt32BigEndian(bytes[p..]);
            if ((uint)size > bytes.Length - p - 12) throw Invalid();
            var name = bytes.Slice(p + 4, 4);
            if (name.SequenceEqual("acTL"u8)) return ImageFileFormat.Apng;
            if (name.SequenceEqual("IDAT"u8)) break;
            p += size + 12;
        }
        return ImageFileFormat.Png;
    }

    internal static void Chunk(MemoryStream output, ReadOnlySpan<byte> name, ReadOnlySpan<byte> bytes)
    {
        int start = checked((int)output.Position);
        output.Write([0,0,0,0]);
        output.Write(name);
        output.Write(bytes);
        output.Write([0,0,0,0]);
        PngEncoder.Chunk(output.GetBuffer(), start, name, bytes.Length);
    }

    internal static byte[] Encode(ImageDocument doc, ImageMetadata metadata, bool animated)
    {
        var png = doc[0].Image.GetBytes();
        if (!animated && metadata.IsEmpty) return png;
        using var output = new MemoryStream();
        output.Write(png.AsSpan(0, 33));
        WriteMetadata(output, metadata);
        if (!animated)
        {
            output.Write(png.AsSpan(33));
            return output.ToArray();
        }
        var control = new byte[8];
        WriteInt32BigEndian(control, doc.FrameCount);
        WriteInt32BigEndian(control.AsSpan(4), doc.PlayCount);
        Chunk(output, "acTL"u8, control);
        int sequence = 0;
        var info = new byte[26];
        WriteInt32BigEndian(info.AsSpan(4), doc.Width);
        WriteInt32BigEndian(info.AsSpan(8), doc.Height);
        for (int i = 0; i < doc.FrameCount; i++)
        {
            var frame = doc[i];
            WriteDelay(info, frame.Numerator, frame.Denominator);
            WriteInt32BigEndian(info, sequence++);
            Chunk(output, "fcTL"u8, info);
            if (i == 0) output.Write(png.AsSpan(33, png.Length - 45));
            else
            {
                // PngEncoder emits one IDAT. Replace its type with a sequence
                // number and wrap the unchanged zlib payload in fdAT.
                var next = frame.Image.GetBytes();
                WriteInt32BigEndian(next.AsSpan(37), sequence++);
                Chunk(output, "fdAT"u8, next.AsSpan(37, next.Length - 53));
            }
        }
        Chunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    internal static void WriteMetadata(MemoryStream output, ImageMetadata metadata)
    {
        if (!metadata.Exif.IsEmpty) Chunk(output, "eXIf"u8, metadata.Exif);
        if (!metadata.Xmp.IsEmpty)
        {
            var packet = new byte[XmpKey.Length + 4 + metadata.Xmp.Length];
            XmpKey.CopyTo(packet);
            metadata.Xmp.CopyTo(packet.AsSpan(XmpKey.Length + 4));
            Chunk(output, "iTXt"u8, packet);
        }
        if (!metadata.Icc.IsEmpty)
        {
            var zlib = PngEncoder.Store(metadata.Icc.ToArray());
            var profile = new byte[5 + zlib.Count + 4];
            "ICC\0\0"u8.CopyTo(profile);
            zlib.CopyTo(profile, 5);
            WriteUInt32BigEndian(profile.AsSpan(5 + zlib.Count), PngEncoder.Adler32(metadata.Icc));
            Chunk(output, "iCCP"u8, profile);
        }
    }

    internal static void WriteDelay(Span<byte> info, int a, int b)
    {
        if (a > 65535 || b > 65535)
        {
            int gcd = a, divisor = b;
            while (divisor != 0) (gcd, divisor) = (divisor, gcd % divisor);
            a /= gcd;
            b /= gcd;
            if (a > 65535 || b > 65535) throw new NotSupportedException("APNG cannot store this delay.");
        }
        WriteUInt16BigEndian(info[20..], (ushort)a);
        WriteUInt16BigEndian(info[22..], (ushort)b);
    }

    internal static ImageDocument Decode(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        var frames = new List<ImageFrame>();
        FrameCanvas? canvas = null;
        var metadata = Read(file, limits, false, (header, common, data, info) =>
        {
            canvas ??= new FrameCanvas(ReadInt32BigEndian(header), ReadInt32BigEndian(header[4..]));
            int x = ReadInt32BigEndian(info[12..]), y = ReadInt32BigEndian(info[16..]);
            var image = canvas.Draw(DecodeRectangle(header, common, data, info), x, y, info[25] == 1, info[24]);
            int denominator = ReadUInt16BigEndian(info[22..]);
            frames.Add(new ImageFrame(image, ReadUInt16BigEndian(info[20..]), denominator == 0 ? 100 : denominator));
        }, out int plays, out _);
        if (frames.Count == 0) return new ImageDocument(PngDecoder.Decode(file.ToArray()), metadata);
        return new ImageDocument(frames.ToArray(), plays, metadata);
    }

    internal static RgbaImage DecodeRectangle(ReadOnlySpan<byte> header, ReadOnlySpan<byte> common,
        MemoryStream data, ReadOnlySpan<byte> info)
    {
        var dimensions = header.ToArray();
        if (!info.IsEmpty) info.Slice(4, 8).CopyTo(dimensions);
        using var png = new MemoryStream();
        png.Write(Signature);
        Chunk(png, "IHDR"u8, dimensions);
        png.Write(common);
        Chunk(png, "IDAT"u8, data.GetBuffer().AsSpan(0, (int)data.Length));
        Chunk(png, "IEND"u8, []);
        return PngDecoder.Decode(png.ToArray());
    }

    internal delegate void FrameReader(ReadOnlySpan<byte> header, ReadOnlySpan<byte> common,
        MemoryStream data, ReadOnlySpan<byte> info);

    // Empty frame control denotes a still image. The RGBA8 decoder reads stills directly from the file.
    internal static ImageMetadata Read(ReadOnlySpan<byte> file, ImageDecodeLimits limits, bool includeStill,
        FrameReader read, out int plays, out byte[]? cicp)
    {
        cicp = null;
        plays = 1;
        if (file.Length < 45 || ReadInt32BigEndian(file[8..]) != 13 || !file.Slice(12, 4).SequenceEqual("IHDR"u8)) throw Invalid();
        var header = file.Slice(16, 13).ToArray();
        int width = ReadInt32BigEndian(header), height = ReadInt32BigEndian(header.AsSpan(4));
        limits.Check(width, height);
        int count = 0, completed = 0, sequence = 0;
        bool seenIdat = false, ended = false, firstIsDefault = false;
        var tags = new MetadataReader(limits.MaxMetadataBytes);
        byte[]? info = null;
        using var shared = new MemoryStream();
        using var compressed = new MemoryStream();
        for (var p = 8; p <= file.Length - 12;)
        {
            int length = ReadInt32BigEndian(file[p..]);
            if ((uint)length > file.Length - p - 12) throw Invalid();
            var name = file.Slice(p + 4, 4);
            var body = file.Slice(p + 8, length);
            if (PngEncoder.Crc(file.Slice(p + 4, length + 4)) != ReadUInt32BigEndian(file[(p + 8 + length)..])) throw Invalid();
            if (name.SequenceEqual("acTL"u8))
            {
                if (count != 0 || seenIdat || length != 8) throw Invalid();
                count = ReadInt32BigEndian(body);
                plays = ReadInt32BigEndian(body[4..]);
                if (plays < 0) throw Invalid();
                limits.Check(width, height, count);
            }
            else if (name.SequenceEqual("fcTL"u8))
            {
                if (length != 26 || count == 0 || ReadInt32BigEndian(body) != sequence++ || body[24] > 2 || body[25] > 1)
                    throw Invalid();
                if (info != null) FinishFrame();
                if (completed >= count) throw Invalid();
                if (!seenIdat)
                {
                    if (completed != 0 || ReadInt32BigEndian(body[4..]) != width || ReadInt32BigEndian(body[8..]) != height)
                        throw Invalid();
                    firstIsDefault = true;
                }
                info = body.ToArray();
            }
            else if (name.SequenceEqual("IDAT"u8))
            {
                if (completed > 0 || info != null && !firstIsDefault) throw Invalid();
                seenIdat = true;
                if (info != null || includeStill && count == 0) compressed.Write(body);
            }
            else if (name.SequenceEqual("fdAT"u8))
            {
                if (length < 4 || !seenIdat || info == null || firstIsDefault && completed == 0 ||
                    ReadInt32BigEndian(body) != sequence++) throw Invalid();
                compressed.Write(body[4..]);
            }
            else if (name.SequenceEqual("PLTE"u8) || name.SequenceEqual("tRNS"u8))
            {
                if (seenIdat || length > 768 || shared.Length > 1024) throw Invalid();
                shared.Write(file.Slice(p, length + 12));
            }
            else if (name.SequenceEqual("cICP"u8) && includeStill)
            {
                if (seenIdat || cicp != null || length != 4 || body[2] != 0 || body[3] > 1) throw Invalid();
                cicp = body.ToArray();
            }
            else if (name.SequenceEqual("eXIf"u8)) tags.Set(ref tags.Exif, body);
            else if (name.SequenceEqual("iCCP"u8))
            {
                var end = body.IndexOf((byte)0);
                if (end < 1 || end > 79 || end + 2 >= length || body[end + 1] != 0) throw Invalid();
                tags.Set(ref tags.Icc, Inflate(body[(end + 2)..], tags.Remaining));
            }
            else if (name.SequenceEqual("iTXt"u8) && body.StartsWith(XmpKey))
            {
                var text = body[XmpKey.Length..];
                if (text.Length < 4 || text[0] > 1 || text[1] != 0) throw Invalid();
                bool deflated = text[0] == 1;
                text = text[2..];
                for (int i = 0; i < 2; i++)
                {
                    int end = text.IndexOf((byte)0);
                    if (end < 0) throw Invalid();
                    text = text[(end + 1)..];
                }
                tags.Set(ref tags.Xmp, deflated ? Inflate(text, tags.Remaining) : text);
            }
            else if (name.SequenceEqual("IEND"u8))
            {
                if (length != 0 || p + 12 != file.Length) throw Invalid();
                ended = true;
                break;
            }
            else if (p != 8 && (name[0] & 32) == 0) throw Invalid();
            p += 12 + length;
        }
        if (!ended || !seenIdat) throw Invalid();
        if (count == 0 && includeStill)
        {
            if (compressed.Length == 0) throw Invalid();
            read(header, shared.GetBuffer().AsSpan(0, (int)shared.Length), compressed, default);
        }
        if (info != null) FinishFrame();
        if (completed != count) throw Invalid();
        return tags.Finish();

        void FinishFrame()
        {
            if (info == null || compressed.Length == 0) throw Invalid();
            var f = info.AsSpan();
            int w = ReadInt32BigEndian(f[4..]), h = ReadInt32BigEndian(f[8..]);
            int x = ReadInt32BigEndian(f[12..]), y = ReadInt32BigEndian(f[16..]);
            if (x < 0 || y < 0 || w <= 0 || h <= 0 || w > width - x || h > height - y) throw Invalid();
            read(header, shared.GetBuffer().AsSpan(0, (int)shared.Length), compressed, f);
            completed++;
            compressed.SetLength(0);
        }
    }

    private static byte[] Inflate(ReadOnlySpan<byte> data, int max)
    {
        using var input = new MemoryStream(data.ToArray());
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = zlib.Read(buffer)) != 0)
        {
            if (output.Length + n > max) throw new InvalidDataException("PNG metadata exceeds its limit.");
            output.Write(buffer, 0, n);
        }
        return output.ToArray();
    }
}
