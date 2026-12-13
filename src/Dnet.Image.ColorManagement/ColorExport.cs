namespace Dnet.Image.ColorManagement;

/// <summary>Convert the pixels and replace the ICC profile in a single document operation.</summary>
public static class ColorExport
{
    /// <summary>Decode a JPEG using its embedded device profile or an explicit fallback. Preserve EXIF and XMP.
    /// The output profile must be RGB. Four-component files are converted from their original inks.</summary>
    public static ImageDocument DecodeJpeg(ReadOnlySpan<byte> file, IccProfile destination,
        ReadOnlySpan<byte> untaggedSource = default, IccIntent intent = IccIntent.RelativeColorimetric,
        bool blackPointCompensation = false, ImageDecodeLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        limits ??= new ImageDecodeLimits();
        if (file.Length > limits.MaxInputBytes || limits.MaxMetadataBytes < 0 ||
            file.Length < 4 || file[0] != 255 || file[1] != 216) throw new InvalidDataException("Invalid JPEG or input limit.");
        var metadata = JpegDocument.ReadTags(file, limits);
        var profile = metadata.Icc.IsEmpty ? untaggedSource : metadata.Icc;
        if (profile.IsEmpty) throw new ArgumentException("Supply a device profile for untagged JPEG input.", nameof(untaggedSource));
        var transform = new IccTransform(profile, destination.Bytes, intent, blackPointCompensation);
        var decoder = new JpegDecoder(file.ToArray()) { PreserveInks = true };
        var decoded = decoder.Decode();
        if (decoder.DeviceChannels != transform.InputChannels)
            throw new InvalidDataException("ICC channel count does not match the JPEG.");
        transform.ConvertJpegInPlace(decoded.Buffer);
        return new ImageDocument(decoded, new ImageMetadata(metadata.Exif, metadata.Xmp, destination.Bytes));
    }

    /// <summary>Convert all frames, preserving playback information. Embedded ICC takes precedence over the untagged fallback.</summary>
    public static ImageDocument Convert(ImageDocument document, IccProfile destination,
        IccProfile? untaggedSource = null, bool keepExifAndXmp = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(destination);
        var metadata = document.Metadata;
        var source = IccProfile.FromMetadata(metadata, untaggedSource);
        var transform = new RgbTransform(source, destination);
        var frames = new ImageFrame[document.FrameCount];
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = document[i];
            frames[i] = new ImageFrame(transform.Apply(frame.Image), frame.Numerator, frame.Denominator);
        }
        var tags = keepExifAndXmp ? new ImageMetadata(metadata.Exif, metadata.Xmp, destination.Bytes)
                                 : new ImageMetadata(icc: destination.Bytes);
        return new ImageDocument(frames, document.PlayCount, tags);
    }

    /// <summary>Convert and encode an ICC-tagged document. Untagged sources default to sRGB. JPEG ignores alpha.</summary>
    public static byte[] Encode(ImageDocument document, ImageFileFormat format, IccProfile destination,
        int quality = 95, IccProfile? untaggedSource = null, bool keepExifAndXmp = true)
    {
        if (format is not (ImageFileFormat.Png or ImageFileFormat.Apng or ImageFileFormat.Jpeg or ImageFileFormat.WebP
            or ImageFileFormat.Tiff or ImageFileFormat.Psd))
            throw new NotSupportedException("Choose a format that can carry the destination ICC profile.");
        return Convert(document, destination, untaggedSource, keepExifAndXmp).Encode(format, quality);
    }
}
