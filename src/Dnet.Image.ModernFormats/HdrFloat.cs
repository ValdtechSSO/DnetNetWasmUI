using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

/// <summary>Global luminance operators applied after linear-light editing.</summary>
public enum ToneMapper
{
    /// <summary>Map the reference white to 50% linear intensity.</summary>
    Reinhard,
    /// <summary>ACES-inspired five-coefficient filmic approximation, applied to luminance.</summary>
    AcesFit,
    /// <summary>Hable filmic curve normalized at 11.2 times reference white.</summary>
    Hable
}

/// <summary>Full-canvas linear RGB in nits, followed by straight alpha in [0,1]. Negative components are legal.</summary>
public sealed class ImageFrameFloat
{
    private readonly float[] samples;
    /// <summary>Canvas width.</summary>
    public int Width { get; }
    /// <summary>Canvas height.</summary>
    public int Height { get; }
    /// <summary>Frame duration numerator in seconds.</summary>
    public int Numerator { get; }
    /// <summary>Frame duration denominator.</summary>
    public int Denominator { get; }
    /// <summary>Interleaved RGBA samples in the document primaries.</summary>
    public ReadOnlySpan<float> Pixels => samples;

    /// <summary>Copy a linear frame, validating its dimensions, samples and timing.</summary>
    public ImageFrameFloat(ReadOnlySpan<float> rgba, int width, int height, int numerator = 0, int denominator = 1000)
        : this(width, height, rgba.ToArray(), numerator, denominator) { }

    internal ImageFrameFloat(int width, int height, float[] pixels, int numerator, int denominator)
    {
        if (width <= 0 || height <= 0 || (long)width * height * 4 != pixels.Length)
            throw new ArgumentException("Expected full-canvas RGBA samples.");
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        for (int i = 0; i < pixels.Length; i++)
            if (!float.IsFinite(pixels[i]) || ((i & 3) == 3 && pixels[i] is < 0 or > 1))
                throw new ArgumentException("Expected finite RGB and normalized alpha.");
        Width = width;
        Height = height;
        Numerator = numerator;
        Denominator = denominator;
        samples = pixels;
    }
}

/// <summary>Immutable display-linear HDR frames. Floating-point edits never pass through an integer transfer curve.</summary>
public sealed class ImageDocumentFloat
{
    private readonly ImageFrameFloat[] frames;
    private readonly double[] xyz = new double[9], srgb = new double[9];
    /// <summary>Source CICP colour primaries, retained throughout editing.</summary>
    public byte ColorPrimaries { get; }
    /// <summary>Width in pixels.</summary>
    public int Width => frames[0].Width;
    /// <summary>Height in pixels.</summary>
    public int Height => frames[0].Height;
    /// <summary>Frame count including a single still.</summary>
    public int FrameCount => frames.Length;
    /// <summary>Zero means continuous playback.</summary>
    public int PlayCount { get; }
    /// <summary>Frames in presentation order.</summary>
    public ImageFrameFloat this[int index] => frames[index];

    /// <summary>Build a linear document. Primaries default to BT.2020.</summary>
    public ImageDocumentFloat(ImageFrameFloat[] frames, byte colorPrimaries = 9, int playCount = 1)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentOutOfRangeException.ThrowIfNegative(playCount);
        if (frames.Length == 0) throw new ArgumentException("Expected at least one frame.", nameof(frames));
        this.frames = frames.AsSpan().ToArray();
        foreach (var frame in this.frames)
            if (frame == null || frame.Width != Width || frame.Height != Height)
                throw new ArgumentException("Expected equally sized frames.", nameof(frames));
        ColorPrimaries = colorPrimaries;
        PlayCount = playCount;
        ImageDocument16.GetMatrices(colorPrimaries, xyz, srgb);
    }

    private static void CheckNits(double nits)
    {
        if (!(nits > 0 && nits <= float.MaxValue)) throw new ArgumentOutOfRangeException(nameof(nits));
    }

    /// <summary>Decode PQ or HLG with system gamma 1.2. Timing is retained. Encoded metadata is not copied.</summary>
    public static ImageDocumentFloat FromHdr(ImageDocument16 source, double hlgPeakNits = 1000)
    {
        ArgumentNullException.ThrowIfNull(source);
        CheckNits(hlgPeakNits);
        if (!source.IsHdr || !source.Metadata.Icc.IsEmpty)
            throw new NotSupportedException("Expected PQ or HLG without ICC.");
        var tag = source.Cicp!;
        var curve = CicpTransfer.GetDecode16(tag.TransferCharacteristics);
        Span<double> xyz = stackalloc double[9];
        ImageDocument16.GetMatrices(tag.ColorPrimaries, xyz, stackalloc double[9]);
        var output = new ImageFrameFloat[source.FrameCount];
        for (int f = 0; f < output.Length; f++)
        {
            var frame = source[f];
            var src = frame.Pixels;
            var dst = new float[src.Length];
            for (int p = 0; p < src.Length; p += 4)
            {
                double r = curve[src[p]], g = curve[src[p + 1]], b = curve[src[p + 2]];
                double scale = tag.TransferCharacteristics == CicpTransfer.Pq ? 10000 :
                    hlgPeakNits * Math.Pow(Math.Max(0, xyz[3] * r + xyz[4] * g + xyz[5] * b), .2);
                dst[p] = (float)(r * scale);
                dst[p + 1] = (float)(g * scale);
                dst[p + 2] = (float)(b * scale);
                dst[p + 3] = src[p + 3] / 65535f;
            }
            output[f] = new(frame.Width, frame.Height, dst, frame.Numerator, frame.Denominator);
        }
        return new(output, tag.ColorPrimaries, source.PlayCount);
    }

    /// <summary>Apply a linear exposure shift in stops and independent white-balance gains, without clipping.</summary>
    public ImageDocumentFloat Adjust(double stops, double red = 1, double green = 1, double blue = 1)
    {
        if (!(stops >= -64 && stops <= 64)) throw new ArgumentOutOfRangeException(nameof(stops));
        if (!(red >= 0 && green >= 0 && blue >= 0 && double.IsFinite(red + green + blue)))
            throw new ArgumentException("Expected finite nonnegative gains.");
        double scale = Math.Pow(2, stops);
        var output = new ImageFrameFloat[FrameCount];
        for (int f = 0; f < output.Length; f++)
        {
            var frame = frames[f];
            var dst = frame.Pixels.ToArray();
            for (int p = 0; p < dst.Length; p += 4)
            {
                dst[p] = (float)(dst[p] * scale * red);
                dst[p + 1] = (float)(dst[p + 1] * scale * green);
                dst[p + 2] = (float)(dst[p + 2] * scale * blue);
            }
            output[f] = new(Width, Height, dst, frame.Numerator, frame.Denominator);
        }
        return new(output, ColorPrimaries, PlayCount);
    }

    /// <summary>Encode to PQ (16) or HLG (18), clipping only at the encoding boundary.</summary>
    public ImageDocument16 ToHdr16(byte transfer = 16, double hlgPeakNits = 1000)
    {
        if (!CicpTransfer.IsHdr(transfer)) throw new ArgumentOutOfRangeException(nameof(transfer));
        CheckNits(hlgPeakNits);
        return Render(transfer, default, hlgPeakNits);
    }

    /// <summary>Map luminance to SDR, preserving chromaticity until gamut clipping and encoding to sRGB.</summary>
    public ImageDocument16 ToneMapToSrgb16(ToneMapper mapper = ToneMapper.Reinhard, double referenceWhiteNits = 203)
    {
        if (mapper is < ToneMapper.Reinhard or > ToneMapper.Hable) throw new ArgumentOutOfRangeException(nameof(mapper));
        CheckNits(referenceWhiteNits);
        return Render(CicpTransfer.Srgb, mapper, referenceWhiteNits);
    }

    private static double Hable(double x) =>
        (x * (.15 * x + .05) + .004) / (x * (.15 * x + .50) + .06) - 1d / 15;

    private ImageDocument16 Render(byte transfer, ToneMapper mapper, double nits)
    {
        bool sdr = transfer == CicpTransfer.Srgb;
        var output = new ImageFrame16[FrameCount];
        for (int f = 0; f < output.Length; f++)
        {
            var frame = frames[f];
            var src = frame.Pixels;
            var dst = new ushort[src.Length];
            for (int p = 0; p < src.Length; p += 4)
            {
                double r = src[p], g = src[p + 1], b = src[p + 2];
                double y = Math.Max(0, xyz[3] * r + xyz[4] * g + xyz[5] * b);
                double gain;
                if (sdr)
                {
                    double x = y / nits;
                    double target = mapper switch
                    {
                        ToneMapper.AcesFit => x * (2.51 * x + .03) / (x * (2.43 * x + .59) + .14),
                        ToneMapper.Hable => Hable(x) / Hable(11.2),
                        _ => x / (1 + x)
                    };
                    gain = y == 0 ? 0 : Math.Clamp(target, 0, 1) / y;
                }
                else gain = transfer == CicpTransfer.Pq ? .0001 : y == 0 ? 0 : Math.Pow(y / nits, 1 / 1.2) / y;
                for (int c = 0; c < 3; c++)
                {
                    int j = 3 * c;
                    double linear = sdr ? srgb[j] * r + srgb[j + 1] * g + srgb[j + 2] * b : src[p + c];
                    dst[p + c] = (ushort)(65535 * CicpTransfer.Encode(transfer, Math.Clamp(linear * gain, 0, 1)) + .5);
                }
                dst[p + 3] = (ushort)(65535d * src[p + 3] + .5);
            }
            output[f] = new(Width, Height, dst, frame.Numerator, frame.Denominator);
        }
        return new(output, playCount: PlayCount, cicp: new(sdr ? (byte)1 : ColorPrimaries, transfer, 0, true));
    }
}
