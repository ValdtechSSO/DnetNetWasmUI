namespace Dnet.Image;

/// <summary>A reusable colour conversion shared by optional RGBA16 codecs and colour engines.</summary>
public interface IIccTransform16
{
    /// <summary>ICC profile describing the converted samples.</summary>
    ReadOnlySpan<byte> DestinationIcc { get; }

    /// <summary>Reject incompatible source tags before processing. CICP value 2 means unspecified.</summary>
    void ValidateSource(ImageMetadata metadata, byte colorPrimaries, byte transferCharacteristics);

    /// <summary>Convert straight RGBA16 samples in place, preserving alpha.</summary>
    void ApplyInPlace(Span<ushort> rgba);
}
