using System.Runtime.InteropServices;
using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

public static partial class ModernImage
{
    /// <summary>Encode RGBA frames. Omit quality for lossless output, or set 0–100 for lossy colour. Effort ranges from 0 to 9.</summary>
    public static byte[] Encode(ImageDocument document, ModernFormat format, int? quality = null, int effort = 2) =>
        format switch
        {
            ModernFormat.WebP => EncodeWebP(document, quality, effort),
            ModernFormat.Avif => EncodeAvif(document, quality, effort),
            ModernFormat.Heic => EncodeHeic(document, quality, effort),
            ModernFormat.JpegXl => EncodeJpegXl(document, quality, effort),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };

    /// <summary>Encode a still or animated AVIF. Omit quality for lossless output. Alpha is always lossless.</summary>
    public static byte[] EncodeAvif(ImageDocument document, int? quality = null, int effort = 2) =>
        EncodeDocument(document, quality, effort, new AvifWriteBinding());

    /// <summary>Encode a still or animated HEIC. Omit quality for lossless output. Alpha is always lossless.</summary>
    public static byte[] EncodeHeic(ImageDocument document, int? quality = null, int effort = 2) =>
        EncodeDocument(document, quality, effort, new HeicWriteBinding());

    /// <summary>Encode a still or animated JPEG XL. Omit quality for lossless output. Alpha is always lossless.</summary>
    public static byte[] EncodeJpegXl(ImageDocument document, int? quality = null, int effort = 2)
    {
        var input = new EncodingInput(document, quality, effort);
        try { return JpegXlOutput.Write(input); }
        catch (ImageException e) { throw new NotSupportedException(e.Message, e); }
    }

    /// <summary>Encode full-range RGBA16 with reversible compression. AVIF and HEIC accept 10 or 12 bits, JPEG XL also accepts 16. Lower depths round to the nearest code value.</summary>
    public static byte[] Encode16(ImageDocument16 document, ModernFormat format, int? bitDepth = null, int effort = 2)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (format is not (ModernFormat.Avif or ModernFormat.Heic or ModernFormat.JpegXl))
            throw new ArgumentOutOfRangeException(nameof(format));
        int depth = bitDepth ?? (format == ModernFormat.JpegXl ? 16 : document.BitDepth switch
        {
            <= 10 => 10,
            <= 12 => 12,
            _ => throw new NotSupportedException("Choose 10 or 12 bits explicitly to reduce precision, or use JPEG XL.")
        });
        if (depth is not (10 or 12) && !(format == ModernFormat.JpegXl && depth == 16))
            throw new ArgumentOutOfRangeException(nameof(bitDepth));
        var input = new EncodingInput(document, depth, effort);
        try
        {
            if (format == ModernFormat.JpegXl) return JpegXlOutput.Write(input);
            return HeifOutput.Write(input, format == ModernFormat.Avif ? new AvifWriteBinding() : new HeicWriteBinding());
        }
        catch (ImageException e) { throw new NotSupportedException(e.Message, e); }
    }

    private static byte[] EncodeDocument(ImageDocument document, int? quality, int effort, HeifWriteBinding binding)
    {
        var input = new EncodingInput(document, quality, effort);
        try { return HeifOutput.Write(input, binding); }
        catch (ImageException e) { throw new NotSupportedException(e.Message, e); }
    }
}

internal sealed class EncodingInput
{
    internal ImageDocument? Standard { get; }
    internal ImageDocument16? Wide { get; }
    internal int Depth { get; }
    internal int Width => Standard?.Width ?? Wide!.Width;
    internal int Height => Standard?.Height ?? Wide!.Height;
    internal int FrameCount => Standard?.FrameCount ?? Wide!.FrameCount;
    internal int PlayCount => Standard?.PlayCount ?? Wide!.PlayCount;
    internal ImageMetadata Metadata => Standard?.Metadata ?? Wide!.Metadata;
    internal ReadOnlySpan<byte> Pixels(int index) => Standard != null
        ? Standard[index].Image.Pixels : MemoryMarshal.AsBytes(Wide![index].Pixels);
    internal int? Quality { get; }
    internal int Effort { get; }
    internal bool HasAlpha { get; }
    internal bool Animated => Durations.Length != 0;
    internal uint Timescale { get; }
    internal uint[] Durations { get; } = [];
    internal AllocationScope Scope { get; } = new(ImageResourceLimits.Default);

    internal EncodingInput(ImageDocument document, int? quality, int effort, bool webP = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (quality is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(quality));
        Validate(document.Width, document.Height, document.FrameCount, document.Metadata, effort);
        Quality = quality;
        Effort = effort;
        Depth = 8;
        Standard = document.Metadata.Orientation == 1 ? document : document.AutoOrient();
        if (!webP) (Timescale, Durations) = Timing();
        for (int i = 0; i < document.FrameCount && !HasAlpha; i++)
        {
            var pixels = document[i].Image.Pixels;
            for (int p = 3; p < pixels.Length; p += 4)
                if (pixels[p] != 255) { HasAlpha = true; break; }
        }
    }

    internal EncodingInput(ImageDocument16 document, int depth, int effort)
    {
        Validate(document.Width, document.Height, document.FrameCount, document.Metadata, effort);
        Wide = document;
        Depth = depth;
        Effort = effort;
        (Timescale, Durations) = Timing();
        for (int i = 0; i < document.FrameCount && !HasAlpha; i++)
        {
            var pixels = document[i].Pixels;
            for (int p = 3; p < pixels.Length; p += 4)
                if (pixels[p] != ushort.MaxValue) { HasAlpha = true; break; }
        }
    }

    private static void Validate(int width, int height, int count, ImageMetadata metadata, int effort)
    {
        if (effort is < 0 or > 9) throw new ArgumentOutOfRangeException(nameof(effort));
        if (width > 32768 || height > 32768 ||
            (long)width * height * count > 64 * 1024 * 1024 ||
            count > 256)
            throw new NotSupportedException("Document exceeds the modern encoder's size or frame limit.");
        if ((long)metadata.Icc.Length + metadata.Exif.Length + metadata.Xmp.Length > 4 * 1024 * 1024)
            throw new NotSupportedException("Metadata exceeds 4 MiB.");
    }

    private (int Numerator, int Denominator) Delay(int i) => Standard != null
        ? (Standard[i].Numerator, Standard[i].Denominator) : (Wide![i].Numerator, Wide[i].Denominator);

    // Use the least common multiple of the reduced denominators. Never silently round a frame delay.
    private (uint, uint[]) Timing()
    {
        if (FrameCount == 1) return (0, []);
        long rate = 1;
        for (int i = 0; i < FrameCount; i++)
        {
            var frame = Delay(i);
            long denominator = frame.Denominator / Gcd(frame.Numerator, frame.Denominator);
            rate = rate / Gcd(rate, denominator) * denominator;
            if (rate > int.MaxValue) throw new NotSupportedException("Animation time base is too precise.");
        }
        var durations = new uint[FrameCount];
        for (int i = 0; i < durations.Length; i++)
        {
            var frame = Delay(i);
            long ticks = frame.Numerator * rate / frame.Denominator;
            if (ticks is <= 0 or > int.MaxValue)
                throw new NotSupportedException("Each animation frame needs a positive representable duration.");
            durations[i] = (uint)ticks;
        }
        return ((uint)rate, durations);
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}
