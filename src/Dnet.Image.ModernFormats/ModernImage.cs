using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.ModernFormats;

/// <summary>Image types identified by signature or a specific file type brand.</summary>
public enum ModernFormat
{
    /// <summary>Unrecognised or insufficient data.</summary>
    Unknown,
    /// <summary>AV1 image or sequence.</summary>
    Avif,
    /// <summary>HEVC image or sequence.</summary>
    Heic,
    /// <summary>JPEG XL in a container or as a raw codestream.</summary>
    JpegXl,
    /// <summary>WebP lossless or lossy, including animations.</summary>
    WebP
}

/// <summary>Managed AVIF, HEIC, WebP and JPEG XL identification and decoding.</summary>
public static partial class ModernImage
{
    internal static ReadOnlySpan<byte> Signature => [0,0,0,12, 74,88,76,32, 13,10,135,10];
    internal static bool IsCodestream(ReadOnlySpan<byte> data) => data.Length >= 2 && data[0] == 255 && data[1] == 10;

    /// <summary>Identify a WebP or JPEG XL signature or an AVIF or HEIC file type box. A recognised header does not validate the rest of the file.</summary>
    public static ModernFormat Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8)) return ModernFormat.WebP;
        if (IsCodestream(data) || data.StartsWith(Signature)) return ModernFormat.JpegXl;
        if (!TryReadBox(data, out var type, out var brands, out _) || !type.SequenceEqual("ftyp"u8)
            || brands.Length < 8 || brands.Length % 4 != 0) return ModernFormat.Unknown;
        for (int i = 0; i < brands.Length; i += 4)
        {
            if (i == 4) continue; // minor version
            var brand = brands.Slice(i, 4);
            if (brand.SequenceEqual("avif"u8) || brand.SequenceEqual("avis"u8)) return ModernFormat.Avif;
            if (brand.SequenceEqual("heic"u8) || brand.SequenceEqual("heix"u8)
                || brand.SequenceEqual("heim"u8) || brand.SequenceEqual("heis"u8)
                || brand.SequenceEqual("hevm"u8) || brand.SequenceEqual("hevs"u8)
                || brand.SequenceEqual("hevc"u8) || brand.SequenceEqual("hevx"u8)) return ModernFormat.Heic;
        }
        return ModernFormat.Unknown;
    }

    internal static bool TryReadBox(ReadOnlySpan<byte> data, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> content, out int consumed)
    {
        type = content = default;
        consumed = 0;
        if (data.Length < 8) return false;
        int header = 8;
        ulong size = ReadUInt32BigEndian(data);
        if (size == 0) size = (ulong)data.Length;
        else if (size == 1)
        {
            if (data.Length < 16) return false;
            header = 16;
            size = ReadUInt64BigEndian(data[8..]);
        }
        if (size < (ulong)header || size > (ulong)data.Length) return false;
        type = data.Slice(4, 4);
        content = data.Slice(header, (int)size - header);
        consumed = (int)size;
        return true;
    }
}
