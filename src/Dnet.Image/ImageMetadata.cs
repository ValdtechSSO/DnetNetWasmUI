using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Dnet.Image;

/// <summary>Opaque EXIF (TIFF payload), XMP packet and ICC profile. Reading metadata does not change pixel colours.</summary>
public sealed class ImageMetadata
{
    private readonly byte[] exif;
    private readonly byte[] xmp;
    private readonly byte[] icc;

    /// <summary>Copy optional EXIF, XMP and ICC data without container-specific prefixes.</summary>
    public ImageMetadata(ReadOnlySpan<byte> exif = default, ReadOnlySpan<byte> xmp = default, ReadOnlySpan<byte> icc = default)
    {
        this.exif = exif.ToArray();
        this.xmp = xmp.ToArray();
        this.icc = icc.ToArray();
    }

    /// <summary>Raw TIFF bytes, without the JPEG EXIF prefix.</summary>
    public ReadOnlySpan<byte> Exif => exif;
    /// <summary>Raw XMP packet.</summary>
    public ReadOnlySpan<byte> Xmp => xmp;
    /// <summary>Uncompressed ICC profile bytes.</summary>
    public ReadOnlySpan<byte> Icc => icc;
    /// <summary>True when there are no embedded packets.</summary>
    public bool IsEmpty => exif.Length == 0 && xmp.Length == 0 && icc.Length == 0;
    /// <summary>IFD0 orientation, or 1 for an absent or malformed orientation tag.</summary>
    public int Orientation => OrientationOffset() is int offset ? exif[offset] : 1;

    /// <summary>EXIF camera manufacturer, if present.</summary>
    public string? CameraMake => TiffMetadata.Text(exif, 271, false);
    /// <summary>EXIF camera model, if present.</summary>
    public string? CameraModel => TiffMetadata.Text(exif, 272, false);
    /// <summary>Original capture time as stored in EXIF, without assuming a time zone.</summary>
    public string? DateTimeOriginal => TiffMetadata.Text(exif, 36867, true);
    /// <summary>EXIF lens model, if present.</summary>
    public string? LensModel => TiffMetadata.Text(exif, 42036, true);
    /// <summary>EXIF artist or photographer, if present.</summary>
    public string? Artist => TiffMetadata.Text(exif, 315, false);
    /// <summary>EXIF copyright text, if present.</summary>
    public string? Copyright => TiffMetadata.Text(exif, 33432, false);

    private int? OrientationOffset()
    {
        if (exif.Length < 8) return null;
        var little = exif.AsSpan().StartsWith("II*\0"u8);
        if (!little && !exif.AsSpan().StartsWith("MM\0*"u8)) return null;
        int Short(int i) => little ? BinaryPrimitives.ReadUInt16LittleEndian(exif.AsSpan(i))
                                    : BinaryPrimitives.ReadUInt16BigEndian(exif.AsSpan(i));
        var start = little ? BinaryPrimitives.ReadInt32LittleEndian(exif.AsSpan(4))
                           : BinaryPrimitives.ReadInt32BigEndian(exif.AsSpan(4));
        if (start < 8 || start > exif.Length - 2) return null;
        int count = Short(start);
        if (count > (exif.Length - start - 2) / 12) return null;
        for (int i = start + 2; i < start + 2 + count * 12; i += 12)
            if (Short(i) == 0x112 && Short(i + 2) == 3 && Short(i + 4) == (little ? 1 : 0)
                && Short(i + 6) == (little ? 0 : 1) && Short(i + 8) is >= 1 and <= 8)
                return i + (little ? 8 : 9);
        return null;
    }

    internal ImageMetadata Upright()
    {
        var copy = new ImageMetadata(exif, xmp, icc);
        if (OrientationOffset() is int index) copy.exif[index] = 1;
        return copy;
    }

    internal static RgbaImage Orient(RgbaImage image, int orientation)
    {
        int w = image.Width, h = image.Height;
        var result = orientation >= 5 ? new RgbaImage(h, w) : new RgbaImage(w, h);
        var source = MemoryMarshal.Cast<byte, uint>(image.Pixels);
        var target = MemoryMarshal.Cast<byte, uint>(result.Buffer.AsSpan());
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            int u = orientation is 2 or 3 or 7 or 8 ? w - 1 - x : x;
            int v = orientation is 3 or 4 or 6 or 7 ? h - 1 - y : y;
            target[orientation >= 5 ? u * h + v : v * w + u] = source[y * w + x];
        }
        return result;
    }
}

internal sealed class MetadataReader(int maximum)
{
    internal byte[] Exif = [], Xmp = [], Icc = [];
    internal int Remaining => maximum - Exif.Length - Xmp.Length - Icc.Length;
    internal void Set(ref byte[] target, ReadOnlySpan<byte> bytes)
    {
        if (target.Length != 0 || bytes.Length > Remaining) throw new InvalidDataException("Duplicate or oversized image metadata.");
        target = bytes.ToArray();
    }

    internal ImageMetadata Finish() => new(Exif, Xmp, Icc);
}
