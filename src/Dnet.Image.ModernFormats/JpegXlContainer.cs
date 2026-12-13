using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.ModernFormats;

/// <summary>Lossless access to the encoded JPEG XL stream and uncompressed EXIF and XMP boxes. This API does not decode pixels.</summary>
public static class JpegXlContainer
{
    private static ReadOnlySpan<byte> FileType => "\0\0\0\u0014ftypjxl \0\0\0\0jxl "u8;

    /// <summary>Wrap a raw level 5 codestream in a new container. An ICC profile must already be encoded in the codestream.</summary>
    public static byte[] Pack(ReadOnlySpan<byte> codestream, ImageMetadata? metadata = null)
    {
        if (!ModernImage.IsCodestream(codestream)) throw new InvalidDataException("Expected a raw JPEG XL codestream.");
        if (metadata != null && !metadata.Icc.IsEmpty)
            throw new NotSupportedException("JPEG XL stores ICC profiles inside the codestream.");
        return PackEncoded(codestream, metadata, level10: false);
    }

    internal static byte[] PackEncoded(ReadOnlySpan<byte> codestream, ImageMetadata? metadata, bool level10)
    {
        using var output = new MemoryStream();
        output.Write(ModernImage.Signature);
        output.Write(FileType);
        if (level10) WriteBox(output, "jxll"u8, [10], false);
        if (metadata != null)
        {
            if (!metadata.Exif.IsEmpty) WriteBox(output, "Exif"u8, metadata.Exif, true);
            if (!metadata.Xmp.IsEmpty) WriteBox(output, "xml "u8, metadata.Xmp, false);
        }
        WriteBox(output, "jxlc"u8, codestream, false);
        return output.ToArray();
    }

    private static void WriteBox(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> bytes, bool exif)
    {
        Span<byte> size = stackalloc byte[4];
        WriteInt32BigEndian(size, checked(bytes.Length + (exif ? 12 : 8)));
        output.Write(size);
        output.Write(type);
        if (exif) output.Write([0,0,0,0]);
        output.Write(bytes);
    }

    /// <summary>Extract a single jxlc codestream or concatenate ordered jxlp fragments. Returns copies of encoded data and selected metadata only.</summary>
    public static byte[] Unpack(ReadOnlySpan<byte> input, out ImageMetadata metadata, ImageDecodeLimits? limits = null)
    {
        limits ??= new ImageDecodeLimits();
        if (input.Length > limits.MaxInputBytes || limits.MaxMetadataBytes < 0)
            throw new InvalidDataException("Invalid JPEG XL input or limits.");
        if (!input.StartsWith(ModernImage.Signature) || !input[12..].StartsWith(FileType))
            throw new InvalidDataException("Expected a JPEG XL container.");
        input = input[32..];
        ReadOnlySpan<byte> exif = default, xmp = default;
        using var stream = new MemoryStream();
        bool complete = false, hasExif = false, hasXmp = false;
        uint next = 0;
        while (!input.IsEmpty)
        {
            if (!ModernImage.TryReadBox(input, out var type, out var data, out int consumed))
                throw new InvalidDataException("Invalid JPEG XL box length.");
            input = input[consumed..];
            if (type.SequenceEqual("jxlc"u8))
            {
                if (complete || next != 0) throw new InvalidDataException("Duplicate JPEG XL codestream.");
                stream.Write(data);
                complete = true;
            }
            else if (type.SequenceEqual("jxlp"u8))
            {
                if (complete || data.Length < 4) throw new InvalidDataException("Invalid JPEG XL fragment.");
                uint index = ReadUInt32BigEndian(data);
                if ((index & 0x7fffffff) != next++) throw new InvalidDataException("Out-of-order JPEG XL fragment.");
                complete = (index & 0x80000000) != 0;
                stream.Write(data[4..]);
            }
            else if (type.SequenceEqual("Exif"u8))
            {
                if (hasExif || data.Length < 4) throw new InvalidDataException("Duplicate or truncated EXIF box.");
                uint offset = ReadUInt32BigEndian(data);
                if (offset > data.Length - 4) throw new InvalidDataException("Invalid EXIF offset.");
                exif = data[(4 + (int)offset)..];
                hasExif = true;
            }
            else if (type.SequenceEqual("xml "u8))
            {
                if (hasXmp) throw new InvalidDataException("Duplicate XMP box.");
                xmp = data;
                hasXmp = true;
            }
            else if (type.SequenceEqual("brob"u8))
                throw new NotSupportedException("Compressed metadata boxes are not supported.");
            else if (type.SequenceEqual("jxll"u8) && !data.SequenceEqual((ReadOnlySpan<byte>)[5]))
                throw new NotSupportedException("Only JPEG XL level 5 containers are supported.");
        }
        if (!complete || !ModernImage.IsCodestream(stream.GetBuffer().AsSpan(0, (int)stream.Length)))
            throw new InvalidDataException("Missing or incomplete JPEG XL codestream.");
        if (exif.Length + xmp.Length > limits.MaxMetadataBytes)
            throw new InvalidDataException("JPEG XL metadata exceeds its limit.");
        metadata = new ImageMetadata(exif, xmp);
        return stream.ToArray();
    }
}
