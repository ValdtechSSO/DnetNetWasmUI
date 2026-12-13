namespace Dnet.Image;

/// <summary>Image containers supported by ImageDocument.</summary>
public enum ImageFileFormat
{
    /// <summary>Static PNG.</summary>
    Png,
    /// <summary>Animated PNG.</summary>
    Apng,
    /// <summary>Sequential or progressive JPEG input and baseline JPEG output.</summary>
    Jpeg,
    /// <summary>Lossless WebP profile, including animated frames.</summary>
    WebP,
    /// <summary>GIF with indexed colours and binary transparency.</summary>
    Gif,
    /// <summary>Windows bitmap.</summary>
    Bmp,
    /// <summary>Quite OK Image Format.</summary>
    Qoi,
    /// <summary>Binary Netpbm portable pixmap.</summary>
    Ppm,
    /// <summary>True-colour Targa.</summary>
    Tga,
    /// <summary>Classic TIFF with one or more equally sized pages.</summary>
    Tiff,
    /// <summary>Photoshop PSD composite image.</summary>
    Psd
}

/// <summary>Bounds checked before allocating decoded frames or retaining metadata.</summary>
public sealed class ImageDecodeLimits
{
    /// <summary>Maximum encoded file size in bytes.</summary>
    public int MaxInputBytes { get; init; } = 128 * 1024 * 1024;
    /// <summary>Maximum number of full-size RGBA pixels across all frames.</summary>
    public int MaxPixels { get; init; } = 64 * 1024 * 1024;
    /// <summary>Maximum number of frames, including a still image.</summary>
    public int MaxFrames { get; init; } = 256;
    /// <summary>Maximum combined EXIF, XMP and decompressed ICC bytes.</summary>
    public int MaxMetadataBytes { get; init; } = 4 * 1024 * 1024;

    internal void Check(int width, int height, int frames = 1)
    {
        if (width <= 0 || height <= 0 || frames <= 0) throw new InvalidDataException("Invalid image dimensions or frame count.");
        if (frames > MaxFrames || (long)width * height > Math.Min(MaxPixels, 64 * 1024 * 1024) / frames)
            throw new InvalidDataException("Image exceeds the decoded pixel or frame limit.");
    }
}

/// <summary>One fully composited RGBA frame. Delay is a fraction of a second.</summary>
public sealed class ImageFrame
{
    /// <summary>Independent full-canvas pixels when decoded.</summary>
    public RgbaImage Image { get; }
    /// <summary>Numerator of the frame delay in seconds.</summary>
    public int Numerator { get; }
    /// <summary>Denominator of the frame delay in seconds.</summary>
    public int Denominator { get; }

    /// <summary>Create a frame from an image without copying. The default time unit is milliseconds.</summary>
    public ImageFrame(RgbaImage image, int numerator = 0, int denominator = 1000)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        Image = image;
        Numerator = numerator;
        Denominator = denominator;
    }

    internal int Ticks(int rate, int max)
    {
        var ticks = (long)Numerator * rate;
        if (ticks % Denominator != 0 || ticks / Denominator > max)
            throw new NotSupportedException("The selected format cannot represent this frame delay exactly.");
        return (int)(ticks / Denominator);
    }
}

/// <summary>A still image, multipage TIFF or animation with full-canvas frames and optional embedded metadata.</summary>
public sealed class ImageDocument
{
    private readonly ImageFrame[] frames;
    /// <summary>Number of frames in playback order or pages in directory order.</summary>
    public int FrameCount => frames.Length;
    /// <summary>Frame at the specified zero-based position.</summary>
    public ImageFrame this[int index] => frames[index];
    /// <summary>Number of plays. Zero means infinite playback.</summary>
    public int PlayCount { get; }
    /// <summary>Embedded metadata retained independently of the input buffer.</summary>
    public ImageMetadata Metadata { get; }
    /// <summary>Canvas width in pixels.</summary>
    public int Width => frames[0].Image.Width;
    /// <summary>Canvas height in pixels.</summary>
    public int Height => frames[0].Image.Height;

    /// <summary>Wrap a still image without copying its pixels.</summary>
    public ImageDocument(RgbaImage image, ImageMetadata? metadata = null) : this([new ImageFrame(image)], 1, metadata) { }

    /// <summary>Build a document from equally sized frames, retaining the supplied images.</summary>
    public ImageDocument(ImageFrame[] frames, int playCount = 1, ImageMetadata? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentOutOfRangeException.ThrowIfNegative(playCount);
        if (frames.Length == 0) throw new ArgumentException("Expected at least one frame.", nameof(frames));
        this.frames = frames.AsSpan().ToArray();
        foreach (var frame in this.frames)
            if (frame == null || frame.Image.Width != Width || frame.Image.Height != Height || Width == 0 || Height == 0)
                throw new ArgumentException("Expected equally sized nonempty frames.", nameof(frames));
        PlayCount = playCount;
        Metadata = metadata ?? new ImageMetadata();
    }

    /// <summary>Detect an encoded image from its bytes. Targa without a signature requires an explicit format.</summary>
    public static ImageFileFormat DetectFormat(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10])) return PngDocument.Format(data);
        if (data.StartsWith((ReadOnlySpan<byte>)[255,216])) return ImageFileFormat.Jpeg;
        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8)) return ImageFileFormat.WebP;
        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8)) return ImageFileFormat.Gif;
        if (data.StartsWith("BM"u8)) return ImageFileFormat.Bmp;
        if (data.StartsWith("qoif"u8)) return ImageFileFormat.Qoi;
        if (data.StartsWith("P6"u8)) return ImageFileFormat.Ppm;
        if (data.StartsWith("II*\0"u8) || data.StartsWith("MM\0*"u8)) return ImageFileFormat.Tiff;
        if (data.StartsWith("8BPS"u8)) return ImageFileFormat.Psd;
        if (data.EndsWith("TRUEVISION-XFILE.\0"u8)) return ImageFileFormat.Tga;
        throw new NotSupportedException("Unknown image format.");
    }

    /// <summary>Read a complete encoded image without mutating its storage. No file system or Base64 conversion is required.</summary>
    public static ImageDocument Load(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null, ImageFileFormat? format = null)
    {
        limits ??= new ImageDecodeLimits();
        if (data.Length > limits.MaxInputBytes || limits.MaxMetadataBytes < 0)
            throw new InvalidDataException("Image exceeds the input limit or has invalid limits.");
        var selected = format ?? DetectFormat(data);
        if (format.HasValue && selected != ImageFileFormat.Tga && DetectFormat(data) != selected)
            throw new InvalidDataException("File signature does not match the selected format.");
        return selected switch
        {
            ImageFileFormat.Png or ImageFileFormat.Apng => PngDocument.Decode(data, limits),
            ImageFileFormat.Jpeg => JpegDocument.Decode(data, limits),
            ImageFileFormat.WebP => WebPDocument.Decode(data, limits),
            ImageFileFormat.Tiff => TiffDocument.Decode(data, limits),
            ImageFileFormat.Psd => PsdDocument.Decode(data, limits),
            ImageFileFormat.Gif => GifDocument.Decode(data, limits),
            ImageFileFormat.Bmp => new ImageDocument(RasterCodec.DecodeBmp(data, limits)),
            ImageFileFormat.Qoi => new ImageDocument(QoiCodec.Decode(data, limits)),
            ImageFileFormat.Ppm => new ImageDocument(RasterCodec.DecodePpm(data, limits)),
            ImageFileFormat.Tga => new ImageDocument(RasterCodec.DecodeTga(data, limits)),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
    }

    /// <summary>Encode all frames. Set stripMetadata to discard embedded profiles and tags explicitly. JPEG ignores alpha.</summary>
    public byte[] Encode(ImageFileFormat format, int quality = 95, bool stripMetadata = false)
    {
        var metadata = stripMetadata ? new ImageMetadata() : Metadata;
        if (FrameCount > 1 && format is not (ImageFileFormat.Gif or ImageFileFormat.Apng or ImageFileFormat.WebP or ImageFileFormat.Tiff))
            throw new NotSupportedException("The selected format cannot store multiple frames.");
        if (!metadata.IsEmpty && format is not (ImageFileFormat.Png or ImageFileFormat.Apng or ImageFileFormat.Jpeg or ImageFileFormat.WebP or ImageFileFormat.Tiff or ImageFileFormat.Psd))
            throw new NotSupportedException("Choose a metadata-aware format or explicitly strip metadata.");
        var image = frames[0].Image;
        return format switch
        {
            ImageFileFormat.Png or ImageFileFormat.Apng => PngDocument.Encode(this, metadata, format == ImageFileFormat.Apng),
            ImageFileFormat.Jpeg => JpegDocument.Encode(image, metadata, quality),
            ImageFileFormat.WebP => WebPDocument.Encode(this, metadata),
            ImageFileFormat.Tiff => TiffDocument.Encode(this, metadata),
            ImageFileFormat.Psd => PsdDocument.Encode(image, metadata),
            ImageFileFormat.Gif => GifDocument.Encode(this),
            ImageFileFormat.Bmp => RasterCodec.EncodeBmp(image),
            ImageFileFormat.Qoi => QoiCodec.Encode(image),
            ImageFileFormat.Ppm => RasterCodec.EncodePpm(image),
            ImageFileFormat.Tga => RasterCodec.EncodeTga(image),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
    }

    /// <summary>Apply a transformation to every frame, retaining delays, playback count and metadata.</summary>
    public ImageDocument Map(Func<RgbaImage, RgbaImage> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        var result = new ImageFrame[FrameCount];
        for (var i = 0; i < result.Length; i++)
        {
            var frame = frames[i];
            result[i] = new ImageFrame(transform(frame.Image), frame.Numerator, frame.Denominator);
        }
        return new ImageDocument(result, PlayCount, Metadata);
    }

    /// <summary>Apply all eight EXIF orientations to the pixels and reset the EXIF orientation to 1. Returns this instance if already upright.</summary>
    public ImageDocument AutoOrient()
    {
        var orientation = Metadata.Orientation;
        if (orientation < 2) return this;
        var oriented = Map(image => ImageMetadata.Orient(image, orientation));
        return new ImageDocument(oriented.frames, PlayCount, Metadata.Upright());
    }
}
