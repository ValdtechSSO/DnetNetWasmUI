using System.Runtime.InteropServices;
using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

public static partial class ModernImage
{
    /// <summary>Decode VP8, VP8L or mixed animated WebP into oriented RGBA8 frames, including compressed alpha.</summary>
    public static ImageDocument DecodeWebP(ReadOnlySpan<byte> data, ImageDecodeLimits? limits = null) =>
        DecodeWebP(data, limits, ImageResourceLimits.DefaultMaxLiveAllocationBytes);

    private static ImageDocument DecodeWebP(ReadOnlySpan<byte> data, ImageDecodeLimits? limits, long maxWorkingBytes)
    {
        limits ??= new ImageDecodeLimits();
        if (data.Length > limits.MaxInputBytes || limits.MaxMetadataBytes < 0 || data.Length < 12 ||
            !data.StartsWith("RIFF"u8) || !data[8..].StartsWith("WEBP"u8))
            throw new InvalidDataException("Invalid WebP file or input limit exceeded.");
        try
        {
            var scope = new AllocationScope(new ImageResourceLimits { MaxLiveAllocationBytes = maxWorkingBytes });
            var doc = WebPDocument.Decode(data, limits, (payload, alpha, lossless, w, h, budget) =>
                WebPFrame(payload, alpha, lossless, w, h, budget, scope));
            return doc.Metadata.Orientation == 1 ? doc : doc.AutoOrient();
        }
        catch (UnsupportedImageFeatureException e) { throw new NotSupportedException(e.Message, e); }
        catch (Exception e) when (e is ImageException or OverflowException) { throw new InvalidDataException(e.Message, e); }
    }

    private static RgbaImage WebPFrame(ReadOnlySpan<byte> data, ReadOnlySpan<byte> alpha, bool lossless,
        int width, int height, ImageDecodeLimits limits, AllocationScope scope)
    {
        if (lossless)
        {
            var header = Vp8LDecoder.ReadHeader(data);
            Check(header.Width, header.Height);
            using var decoded = Vp8LDecoder.Decode(scope, data.ToArray(), 0, data.Length, default, out _);
            var argb = MemoryMarshal.Cast<byte, uint>(decoded.Span);
            var image = new RgbaImage(header.Width, header.Height);
            var rgba = image.Buffer;
            for (int i = 0; i < header.Width * header.Height; i++)
            {
                uint value = argb[i];
                rgba[4 * i] = (byte)(value >> 16);
                rgba[4 * i + 1] = (byte)(value >> 8);
                rgba[4 * i + 2] = (byte)value;
                rgba[4 * i + 3] = (byte)(value >> 24);
            }
            return image;
        }

        var frame = Vp8Decoder.ReadFrameHeader(data, data.Length);
        Check(frame.Width, frame.Height);
        int w = frame.Width, h = frame.Height;
        using var plane = alpha.IsEmpty ? null : WebPAlphaDecoder.Decode(scope, alpha.ToArray(), 0, alpha.Length, w, h, default);
        using var decoder = Vp8Decoder.Open(scope, data.ToArray(), 0, data.Length, default);
        var scratch = new byte[2 * w];
        var result = new RgbaImage(w, h);
        while (decoder.DecodeRows(out int first, out int end))
            for (int y = first; y < end; y++)
                WebPYuvConverter.ConvertRow(decoder.Planes, decoder.LumaOrigin, y,
                    plane == null ? default : plane.Span.Slice(y * w, w),
                    result.Buffer.AsSpan(y * w * 4, w * 4), scratch, 4);
        return result;

        void Check(int w, int h)
        {
            limits.Check(w, h);
            if (width != 0 && (width != w || height != h))
                throw new InvalidDataException("WebP frame dimensions disagree with the container.");
        }
    }

    /// <summary>Encode still or animated WebP. Omit quality for lossless VP8L or specify 0–100 for VP8 with exact alpha.</summary>
    public static byte[] EncodeWebP(ImageDocument document, int? quality = null, int effort = 2)
    {
        var input = new EncodingInput(document, quality, effort, webP: true);
        if (quality == null) return input.Standard!.Encode(ImageFileFormat.WebP);
        if (input.Width > 16383 || input.Height > 16383)
            throw new NotSupportedException("VP8 dimensions cannot exceed 16,383.");
        try { return WebPDocument.Encode(input.Standard!, input.Metadata, EncodeFrame, input.HasAlpha); }
        catch (ImageException e) { throw new NotSupportedException(e.Message, e); }

        byte[] EncodeFrame(RgbaImage frame)
        {
            using var output = new MemoryStream();
            if (input.HasAlpha) WebPDocument.Chunk(output, "ALPH"u8, WebPEncoder.EncodeAlpha(frame));
            using var payload = Vp8Encoder.Encode(input.Scope, frame.Pixels, frame.Width, frame.Height,
                quality.Value, effort, default);
            WebPDocument.Chunk(output, "VP8 "u8, payload.WrittenSpan);
            return output.ToArray();
        }
    }
}
