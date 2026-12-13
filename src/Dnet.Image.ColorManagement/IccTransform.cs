namespace Dnet.Image.ColorManagement;

/// <summary>Rendering table selection for device profiles. Missing tables fall back to table zero.</summary>
public enum IccIntent
{
    /// <summary>Perceptual table, or luminance-preserving chroma reduction for matrix output.</summary>
    Perceptual,
    /// <summary>Media-relative colorimetric conversion.</summary>
    RelativeColorimetric,
    /// <summary>Saturation table, or media-relative clipping for matrix output.</summary>
    Saturation
}

/// <summary>Reusable ICC v2/v4 conversion between grayscale, RGB and CMYK device samples.</summary>
public sealed class IccTransform : IIccTransform16
{
    private readonly IccDevice source, destination;
    private readonly IccIntent intent;
    private readonly double scale;
    /// <summary>Number of input components excluding optional alpha.</summary>
    public int InputChannels => source.Channels;
    /// <summary>Number of output components excluding optional alpha.</summary>
    public int OutputChannels => destination.Channels;
    /// <inheritdoc/>
    public ReadOnlySpan<byte> DestinationIcc => destination.Bytes;

    /// <summary>Copy profiles up to 16 MiB each and prepare the selected conversion. CMYK uses zero for no ink.</summary>
    public IccTransform(ReadOnlySpan<byte> inputIcc, ReadOnlySpan<byte> outputIcc,
        IccIntent intent = IccIntent.RelativeColorimetric, bool blackPointCompensation = false)
    {
        if (intent is < IccIntent.Perceptual or > IccIntent.Saturation) throw new ArgumentOutOfRangeException(nameof(intent));
        this.intent = intent;
        source = new(inputIcc, true, intent, blackPointCompensation);
        destination = new(outputIcc, false, intent, blackPointCompensation);
        scale = (1 - destination.Black) / (1 - source.Black);
    }

    private int Length(int length, bool alpha)
    {
        int extra = alpha ? 1 : 0;
        int stride = InputChannels + extra;
        if (length % stride != 0) throw new ArgumentException("Expected whole interleaved pixels.");
        return checked(length / stride * (OutputChannels + extra));
    }

    /// <summary>Convert interleaved components, optionally copying a final straight alpha sample per pixel.</summary>
    public ushort[] Apply16(ReadOnlySpan<ushort> input, bool alpha = false)
    {
        var result = new ushort[Length(input.Length, alpha)];
        Convert(input, result, alpha);
        return result;
    }

    /// <summary>Convert 16-bit samples into an exact-sized destination, optionally copying a final alpha per pixel.
    /// Input and output may coincide only when the device channel counts are equal.</summary>
    public void Convert16(ReadOnlySpan<ushort> input, Span<ushort> output, bool alpha = false)
    {
        if (output.Length != Length(input.Length, alpha)) throw new ArgumentException("Expected a complete destination buffer.", nameof(output));
        if (input.Overlaps(output, out int offset) && (offset != 0 || InputChannels != OutputChannels))
            throw new ArgumentException("Partial buffer overlap is unsupported.", nameof(output));
        Convert(input, output, alpha);
    }

    // The parallel worker owns the entire strip. Convert decodes all four
    // input samples before writing three, so the write cursor never reaches
    // the next unread pixel. Public Convert16 still rejects partial overlap.
    internal void CompactCmyk16(Span<ushort> strip)
    {
        if (InputChannels != 4 || OutputChannels != 3)
            throw new InvalidOperationException("Expected a CMYK to RGB transform.");
        int length = Length(strip.Length, false);
        Convert(strip, strip[..length], false);
    }

    /// <summary>Convert byte samples in bounded blocks, rounding at the output boundary.</summary>
    public byte[] Apply8(ReadOnlySpan<byte> input, bool alpha = false)
    {
        var result = new byte[Length(input.Length, alpha)];
        ConvertBytes(input, result, alpha, jpeg: false);
        return result;
    }

    /// <summary>Convert 8-bit samples into an exact-sized destination, optionally copying a final alpha per pixel.
    /// Input and output may coincide only when the device channel counts are equal.</summary>
    public void Convert8(ReadOnlySpan<byte> input, Span<byte> output, bool alpha = false)
    {
        if (output.Length != Length(input.Length, alpha)) throw new ArgumentException("Expected a complete destination buffer.", nameof(output));
        if (input.Overlaps(output, out int offset) && (offset != 0 || InputChannels != OutputChannels))
            throw new ArgumentException("Partial buffer overlap is unsupported.", nameof(output));
        ConvertBytes(input, output, alpha, jpeg: false);
    }

    // The JPEG decoder always supplies four bytes per pixel. The fourth may
    // be K instead of alpha. Read the entire block before overwriting it.
    internal void ConvertJpegInPlace(Span<byte> pixels) => ConvertBytes(pixels, pixels, alpha: false, jpeg: true);

    private void ConvertBytes(ReadOnlySpan<byte> input, Span<byte> output, bool alpha, bool jpeg)
    {
        Span<ushort> chunk = stackalloc ushort[320];
        Span<ushort> converted = stackalloc ushort[320];
        int step = InputChannels + (alpha ? 1 : 0), target = OutputChannels + (alpha ? 1 : 0);
        int read = jpeg ? 4 : step, write = jpeg ? 4 : target;
        while (!input.IsEmpty)
        {
            int count = Math.Min(64, input.Length / read);
            if (read == step)
                for (int i = 0; i < count * step; i++) chunk[i] = (ushort)(257 * input[i]);
            else
                for (int i = 0; i < count; i++)
                for (int c = 0; c < step; c++)
                    chunk[i * step + c] = (ushort)(257 * input[i * 4 + c]);
            Convert(chunk[..(count * step)], converted, alpha);
            if (!jpeg)
                for (int i = 0; i < count * target; i++) output[i] = Rgba64.Round(converted[i]);
            else
                for (int i = 0; i < count; i++)
                {
                    output[4 * i] = Rgba64.Round(converted[3 * i]);
                    output[4 * i + 1] = Rgba64.Round(converted[3 * i + 1]);
                    output[4 * i + 2] = Rgba64.Round(converted[3 * i + 2]);
                    output[4 * i + 3] = 255;
                }
            input = input[(count * read)..];
            output = output[(count * write)..];
        }
    }

    private void Convert(ReadOnlySpan<ushort> input, Span<ushort> output, bool alpha)
    {
        Span<double> xyz = stackalloc double[4];
        int read = InputChannels + (alpha ? 1 : 0), write = OutputChannels + (alpha ? 1 : 0);
        while (!input.IsEmpty)
        {
            source.Decode(input, xyz);
            if (scale != 1)
            {
                xyz[0] = scale * xyz[0] + (1 - scale) * IccDevice.X;
                xyz[1] = scale * xyz[1] + (1 - scale);
                xyz[2] = scale * xyz[2] + (1 - scale) * IccDevice.Z;
            }
            destination.Encode(xyz, output, intent);
            if (alpha) output[OutputChannels] = input[InputChannels];
            input = input[read..];
            output = output[write..];
        }
    }

    private void RequireRgb()
    {
        if (InputChannels != 3 || OutputChannels != 3)
            throw new NotSupportedException("RGBA documents require RGB profiles at both ends. Use Apply16 for device samples.");
    }

    /// <inheritdoc/>
    public void ValidateSource(ImageMetadata metadata, byte colorPrimaries, byte transferCharacteristics)
    {
        RequireRgb();
        RgbTransform16.ValidateTags(source.Bytes, metadata, colorPrimaries, transferCharacteristics);
    }

    /// <summary>Convert RGBA16 samples in place. Both profiles must be RGB.</summary>
    public void ApplyInPlace(Span<ushort> rgba)
    {
        RequireRgb();
        Length(rgba.Length, true);
        Convert(rgba, rgba, true);
    }
}
