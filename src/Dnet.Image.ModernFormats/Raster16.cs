using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Load PNG, APNG or classic TIFF as oriented RGBA16 without reducing high-precision samples.</summary>
    public static ImageDocument16 Load(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null)
    {
        limits ??= new ImageDecodeLimits();
        if (data.Length > limits.MaxInputBytes || limits.MaxMetadataBytes < 0)
            throw new InvalidDataException("Image exceeds the input limit or has invalid limits.");
        if (data.StartsWith(PngDocument.Signature)) return ReadPng(data, limits);
        if (data.StartsWith("II*\0"u8) || data.StartsWith("MM\0*"u8)) return ReadTiff(data, limits);
        throw new NotSupportedException("Expected PNG, APNG or classic TIFF.");
    }

    /// <summary>Write full-range 16-bit RGBA as PNG, APNG or classic TIFF. Strip metadata explicitly to discard colour and camera tags.</summary>
    public byte[] Encode(ImageFileFormat format, bool stripMetadata = false)
    {
        ValidateSize(Width, Height);
        if (FrameCount > 256) throw new NotSupportedException("The raster encoder accepts up to 256 frames.");
        var metadata = stripMetadata ? new ImageMetadata() : Metadata;
        if ((long)metadata.Exif.Length + metadata.Xmp.Length + metadata.Icc.Length > 4 * 1024 * 1024)
            throw new NotSupportedException("Raster metadata exceeds 4 MiB.");
        if (!stripMetadata && (ContentLightLevel != null || MasteringDisplay != null ||
            format == ImageFileFormat.Tiff && Cicp != null))
            throw new NotSupportedException("Cannot preserve this colour description. Strip metadata explicitly to omit it.");
        return format switch
        {
            ImageFileFormat.Png when FrameCount != 1 || PlayCount != 1 || frames[0].Numerator != 0 =>
                throw new NotSupportedException("Use APNG to preserve animation or timing."),
            ImageFileFormat.Png or ImageFileFormat.Apng => WritePng(metadata, format == ImageFileFormat.Apng, stripMetadata ? null : Cicp),
            ImageFileFormat.Tiff => WriteTiff(metadata),
            _ => throw new NotSupportedException("Expected PNG, APNG or classic TIFF.")
        };
    }

    private static ImageDocument16 ReadTiff(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        var pages = new List<ImageFrame16>();
        int depth = 1;
        var tags = TiffDocument.Read(file, limits, (data, dir, w, h) =>
        {
            ValidateSize(w, h, pages.Count + 1);
            var pixels = new ushort[w * h * 4];
            depth = Math.Max(depth, TiffDocument.DecodePage(data, dir, w, h, limits, default, pixels));
            pages.Add(new ImageFrame16(w, h, pixels, 0, 1000));
        });
        return Upright(pages, depth, 1, tags, null);
    }

    private byte[] WriteTiff(ImageMetadata metadata)
    {
        if (PlayCount != 1) throw new NotSupportedException("TIFF pages cannot represent animation loops.");
        foreach (var frame in frames)
            if (frame.Numerator != 0) throw new NotSupportedException("TIFF pages cannot represent animation delays.");
        bool little = metadata.Exif.IsEmpty || metadata.Exif.StartsWith("II*\0"u8);
        using var output = new MemoryStream(checked(8 + FrameCount * (Width * Height * 8 + 164)));
        output.Write(little ? "II*\0\0\0\0\0"u8 : "MM\0*\0\0\0\0"u8);
        int link = 4;
        for (int i = 0; i < frames.Length; i++)
        {
            link = TiffDocument.WritePage(output, metadata, little, link, i, Width, Height, 16,
                MemoryMarshal.AsBytes(frames[i].Pixels));
        }
        return output.ToArray();
    }

    private static ImageDocument16 Upright(List<ImageFrame16> frames, int depth, int plays, ImageMetadata tags,
        CicpColorDescription? cicp)
    {
        int orientation = tags.Orientation;
        var doc = new ImageDocument16(frames.ToArray(), depth, plays, orientation == 1 ? tags : tags.Upright(), cicp);
        int w = doc.Width, h = doc.Height;
        return orientation switch
        {
            2 => doc.FlipH(),
            3 => doc.Reorder(w, h, w * h - 1, -1, -w),
            4 => doc.FlipV(),
            5 => doc.Reorder(h, w, 0, w, 1),
            6 => doc.Reorder(h, w, w * (h - 1), -w, 1),
            7 => doc.Reorder(h, w, w * h - 1, -w, -1),
            8 => doc.Reorder(h, w, w - 1, w, -1),
            _ => doc
        };
    }
}
