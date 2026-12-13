using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

/// <summary>A full-canvas, straight-alpha RGBA frame. Each channel uses the entire 0–65535 range.</summary>
public sealed class ImageFrame16
{
    private readonly ushort[] pixels;

    /// <summary>Width in pixels.</summary>
    public int Width { get; }
    /// <summary>Height in pixels.</summary>
    public int Height { get; }
    /// <summary>Interleaved RGBA samples in row order, with the original transfer curve.</summary>
    public ReadOnlySpan<ushort> Pixels => pixels;
    /// <summary>Numerator of the frame delay in seconds.</summary>
    public int Numerator { get; }
    /// <summary>Denominator of the frame delay in seconds.</summary>
    public int Denominator { get; }

    /// <summary>Copy full-range RGBA16 samples and an optional frame duration.</summary>
    public ImageFrame16(ReadOnlySpan<ushort> rgba, int width, int height, int numerator = 0, int denominator = 1000)
        : this(width, height, rgba.ToArray(), numerator, denominator) { }

    /// <summary>Adopt an exclusively owned RGBA16 array without copying it. The caller must stop using the array.</summary>
    public static ImageFrame16 TakeOwnership(ushort[] rgba, int width, int height, int numerator = 0, int denominator = 1000)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        return new ImageFrame16(width, height, rgba, numerator, denominator);
    }

    internal ImageFrame16(int width, int height, ushort[] owned, int numerator, int denominator)
    {
        if (width <= 0 || height <= 0 || (long)width * height * 4 != owned.Length)
            throw new ArgumentException("Expected four samples per pixel and positive dimensions.");
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        Width = width;
        Height = height;
        pixels = owned;
        Numerator = numerator;
        Denominator = denominator;
    }
}

/// <summary>Oriented RGBA16 frames with their colour description, HDR display data and embedded metadata.</summary>
public sealed partial class ImageDocument16
{
    private readonly ImageFrame16[] frames;
    /// <summary>Canvas width in pixels.</summary>
    public int Width => frames[0].Width;
    /// <summary>Canvas height in pixels.</summary>
    public int Height => frames[0].Height;
    /// <summary>Number of frames, including a single still.</summary>
    public int FrameCount => frames.Length;
    /// <summary>Frame in presentation order.</summary>
    public ImageFrame16 this[int index] => frames[index];
    /// <summary>Highest source channel depth, promoted to 16 after processing RGB. In memory each channel always uses 16 bits.</summary>
    public int BitDepth { get; }
    /// <summary>Number of plays. Zero means infinite repetition.</summary>
    public int PlayCount { get; }
    /// <summary>EXIF, XMP and ICC data.</summary>
    public ImageMetadata Metadata { get; }
    /// <summary>Source colour description, when available. The source matrix and range have already been applied.</summary>
    public CicpColorDescription? Cicp { get; }
    /// <summary>Content light levels, if declared.</summary>
    public ContentLightLevel? ContentLightLevel { get; }
    /// <summary>Mastering display colour volume, if declared.</summary>
    public MasteringDisplayColorVolume? MasteringDisplay { get; }
    /// <summary>True for PQ or HLG transfer characteristics, independent of sample precision.</summary>
    public bool IsHdr => Cicp != null && CicpTransfer.IsHdr(Cicp.TransferCharacteristics);

    /// <summary>Create a document from full-range RGBA16 frames. Supply upright pixels and normalized EXIF orientation.</summary>
    public ImageDocument16(ImageFrame16[] frames, int bitDepth = 16, int playCount = 1, ImageMetadata? metadata = null,
        CicpColorDescription? cicp = null, ContentLightLevel? contentLightLevel = null, MasteringDisplayColorVolume? masteringDisplay = null)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Length == 0) throw new ArgumentException("Expected at least one frame.", nameof(frames));
        if (bitDepth is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(bitDepth));
        ArgumentOutOfRangeException.ThrowIfNegative(playCount);
        if (metadata is { Orientation: not 1 })
            throw new ArgumentException("RGBA16 frames must have upright EXIF orientation.", nameof(metadata));
        this.frames = frames.AsSpan().ToArray();
        foreach (var frame in this.frames)
            if (frame == null || frame.Width != Width || frame.Height != Height)
                throw new ArgumentException("Expected equally sized frames.", nameof(frames));
        BitDepth = bitDepth;
        PlayCount = playCount;
        Metadata = metadata ?? new ImageMetadata();
        Cicp = cicp;
        ContentLightLevel = contentLightLevel;
        MasteringDisplay = masteringDisplay;
    }

    /// <summary>Round each channel to 8 bits without changing its transfer curve or applying tone mapping.</summary>
    public ImageDocument ToRgba8()
    {
        var result = new ImageFrame[FrameCount];
        for (int i = 0; i < result.Length; i++)
        {
            var frame = frames[i];
            var samples = frame.Pixels;
            byte[] bytes = new byte[samples.Length];
            for (int j = 0; j < bytes.Length; j++) bytes[j] = (byte)((samples[j] + 128) / 257);
            result[i] = new ImageFrame(RgbaImage.TakeOwnership(bytes, Width, Height), frame.Numerator, frame.Denominator);
        }
        return new ImageDocument(result, PlayCount, Metadata);
    }
}
