using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

public static partial class ModernImage
{
    /// <summary>Decode an AVIF, HEIC, WebP or JPEG XL file into oriented, independent RGBA8 frames.</summary>
    /// <exception cref="InvalidDataException">Malformed or truncated image, or a decoding limit was exceeded.</exception>
    /// <exception cref="NotSupportedException">Unknown format or unsupported codec feature.</exception>
    public static ImageDocument Decode(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null)
        => Decode(data, limits, ImageResourceLimits.DefaultMaxLiveAllocationBytes);

    /// <summary>Decode RGBA8 with a byte ceiling on simultaneously live codec scratch buffers.
    /// Use MaxPixels separately to bound output frames.</summary>
    public static ImageDocument Decode(ReadOnlySpan<byte> data, ImageDecodeLimits? limits, long maxWorkingBytes)
    {
        if (Detect(data) == ModernFormat.WebP) return DecodeWebP(data, limits, maxWorkingBytes);
        return Decode(data, Begin(data, limits, maxWorkingBytes: maxWorkingBytes)).Standard!;
    }

    /// <summary>Decode integer samples up to 16 bits into full-range RGBA16, preserving transfer characteristics and HDR metadata.</summary>
    public static ImageDocument16 Decode16(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null) =>
        Decode(data, Begin(data, limits, wide: true)).Wide!;

    /// <summary>Decode RGBA16 with a byte ceiling on simultaneously live codec scratch buffers.
    /// Output storage requires eight bytes per pixel and is bounded separately by MaxPixels.</summary>
    public static ImageDocument16 Decode16(ReadOnlySpan<byte> data, ImageDecodeLimits? limits, long maxWorkingBytes) =>
        Decode(data, Begin(data, limits, wide: true, maxWorkingBytes: maxWorkingBytes)).Wide!;

    /// <summary>Decode standard Base64 containing an AVIF, HEIC or JPEG XL file into RGBA16 frames.</summary>
    public static ImageDocument16 Base64ToImage16(string base64, ImageDecodeLimits? limits = null)
    {
        CheckBase64Length(base64.Length, limits);
        return Decode16(ImageBase64.Base64ToVec(base64), limits);
    }

    /// <summary>Decode standard Base64 from UTF-8 bytes into RGBA16 frames, preserving animation and HDR metadata.</summary>
    public static ImageDocument16 Base64ToImage16(ReadOnlySpan<byte> base64, ImageDecodeLimits? limits = null)
    {
        CheckBase64Length(base64.Length, limits);
        return Decode16(ImageBase64.Base64ToVec(base64), limits);
    }

    // Reject oversized input before allocating the decoded buffer. Begin checks the exact byte count.
    private static void CheckBase64Length(int length, ImageDecodeLimits? limits)
    {
        long max = limits?.MaxInputBytes ?? new ImageDecodeLimits().MaxInputBytes;
        if (length > (max + 2) / 3 * 4) throw new InvalidDataException("Base64 image exceeds the input limit.");
    }

    private static DecodedResult Decode(ReadOnlySpan<byte> data, ImageCodecContext context)
    {
        return Detect(data) switch
        {
            ModernFormat.Avif => DecodeHeif(data, context, [AvifBinding.Instance, HeicBinding.Instance]),
            ModernFormat.Heic => DecodeHeif(data, context, [HeicBinding.Instance, AvifBinding.Instance]),
            ModernFormat.JpegXl => DecodeJpegXl(data, context),
            _ => throw new NotSupportedException("Expected AVIF, HEIC or JPEG XL.")
        };
    }

    /// <summary>Decode AVIF only, allowing an AOT build to omit the HEVC and JPEG XL decoders.</summary>
    public static ImageDocument DecodeAvif(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null) =>
        DecodeHeif(data, Begin(data, limits), [AvifBinding.Instance]).Standard!;

    /// <summary>Decode HEIC only, allowing an AOT build to omit the AV1 and JPEG XL decoders.</summary>
    public static ImageDocument DecodeHeic(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null) =>
        DecodeHeif(data, Begin(data, limits), [HeicBinding.Instance]).Standard!;

    /// <summary>Decode raw or boxed JPEG XL only, allowing an AOT build to omit the HEIF decoders.</summary>
    public static ImageDocument DecodeJpegXl(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null) =>
        DecodeJpegXl(data, Begin(data, limits)).Standard!;

    private static ImageCodecContext Begin(ReadOnlySpan<byte> data, ImageDecodeLimits? limits, bool wide = false,
        long maxWorkingBytes = ImageResourceLimits.DefaultMaxLiveAllocationBytes)
    {
        limits ??= new ImageDecodeLimits();
        if (data.IsEmpty || data.Length > limits.MaxInputBytes)
            throw new InvalidDataException("Empty image or encoded size exceeds the input limit.");
        return new ImageCodecContext(limits, maxWorkingBytes) { Wide = wide };
    }

    private static DecodedResult DecodeJpegXl(ReadOnlySpan<byte> data, ImageCodecContext context)
    {
        using var decoder = new JpegXlDecoder(new ImageDecodeRequest(), context);
        using var parser = new JpegXlStructureParser(context, StructureWalk.Decode, decoder);
        return Parse(parser, decoder, data);
    }

    private static DecodedResult DecodeHeif(ReadOnlySpan<byte> data, ImageCodecContext context, HeifCodecBinding[] candidates)
    {
        using var decoder = new HeifDecoder(new ImageDecodeRequest(), context);
        using var parser = new HeifStructureParser(context, candidates, StructureWalk.Decode, decoder);
        return Parse(parser, decoder, data);
    }

    private static DecodedResult Parse(ImageParser parser, IImageDecodeObserver decoder, ReadOnlySpan<byte> data)
    {
        try
        {
            if (!parser.Parse(data, isEndOfInput: true, out int consumed).IsComplete)
                throw parser.CreateTruncatedException(consumed);
            return decoder.GetResult();
        }
        catch (UnsupportedImageFeatureException e)
        {
            throw new NotSupportedException(e.Message, e);
        }
        catch (Exception e) when (e is ImageException or OverflowException)
        {
            throw new InvalidDataException(e.Message, e);
        }
    }
}
