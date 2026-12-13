namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Convert every frame, replacing source colour and display tags with the destination ICC profile.</summary>
    public ImageDocument16 ConvertIcc(IIccTransform16 transform, bool keepExifAndXmp = true)
    {
        ArgumentNullException.ThrowIfNull(transform);
        ValidateSize(Width, Height);
        transform.ValidateSource(Metadata, Cicp?.ColorPrimaries ?? 2, Cicp?.TransferCharacteristics ?? 2);
        var icc = transform.DestinationIcc;
        if (icc.IsEmpty) throw new ArgumentException("Expected a destination ICC profile.", nameof(transform));
        var metadata = keepExifAndXmp
            ? new ImageMetadata(Metadata.Exif, Metadata.Xmp, icc)
            : new ImageMetadata(icc: icc);
        var result = new ImageFrame16[FrameCount];
        for (int i = 0; i < result.Length; i++)
        {
            var frame = frames[i];
            var samples = frame.Pixels.ToArray();
            transform.ApplyInPlace(samples);
            result[i] = new ImageFrame16(Width, Height, samples, frame.Numerator, frame.Denominator);
        }
        return new ImageDocument16(result, 16, PlayCount, metadata);
    }
}
