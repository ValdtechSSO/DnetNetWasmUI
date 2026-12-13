// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class JpegXlFeaturePolicy
{
    public const int MaxIntegerBitsPerSample = 24;

    public static void EnsureSupported(JpegXlImageHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        EnsureSupportedDepth(header.BitDepth, "color");
        if (!header.IsXybEncoded && header.ColorEncoding.ColorSpace == JpegXlColorEncoding.ColorSpaceXyb)
            throw JpegXlFormat.Unsupported("The JPEG XL image stores XYB samples that are not to be converted.", "XYB samples");

        if (header.LoopCount > int.MaxValue)
            throw JpegXlFormat.Unsupported("The JPEG XL animation is played more than 2,147,483,647 times.", "play count");

        var alphaSeen = false;
        var blackSeen = false;
        foreach (var channel in header.ExtraChannels)
        {
            switch (channel.Type)
            {
                case JpegXlExtraChannelInfo.TypeBlack when !blackSeen:
                    // The first black channel makes the color channels cyan, magenta and yellow; the others are auxiliary data
                    blackSeen = true;
                    if (header.ColorEncoding.IsGray)
                        throw JpegXlFormat.Invalid("a grayscale image has a black channel.");

                    if (header.IsXybEncoded)
                        throw JpegXlFormat.Unsupported("The JPEG XL image has a black channel (CMYK) and its color channels are stored in XYB.", "CMYK stored in XYB");

                    if (header.BitDepth.IsFloat || header.BitDepth.BitsPerSample > 16 || channel.BitDepth.IsFloat || channel.BitDepth.BitsPerSample > 16)
                        throw JpegXlFormat.Unsupported("The JPEG XL image has a black channel (CMYK) and floating-point samples or samples of more than 16 bits: inks are converted from integers of 16 bits at most.", "CMYK with floating-point samples or samples of more than 16 bits");

                    break;

                case JpegXlExtraChannelInfo.TypeSpotColor:
                    throw JpegXlFormat.Unsupported("The JPEG XL image has a spot color channel.", "spot color");

                case JpegXlExtraChannelInfo.TypeAlpha when !alphaSeen:
                    // The first alpha channel is the transparency of the image; the others are auxiliary data
                    alphaSeen = true;
                    EnsureSupportedDepth(channel.BitDepth, "alpha");
                    break;
            }
        }

        // Only the color channels are multiplied by alpha, not the black channel: the inks of such an image are not well-defined
        if (blackSeen && header.IsAlphaPremultiplied)
            throw JpegXlFormat.Unsupported("The JPEG XL image has a black channel (CMYK) and premultiplied alpha.", "CMYK with premultiplied alpha");

        if (blackSeen && alphaSeen && (header.ExtraChannels[header.AlphaChannelIndex].BitDepth is { IsFloat: true } or { BitsPerSample: > 16 }))
            throw JpegXlFormat.Unsupported("The JPEG XL image has a black channel (CMYK) and floating-point alpha samples or alpha samples of more than 16 bits.", "CMYK with floating-point samples or samples of more than 16 bits");
    }

    public static bool IsSixteenBit(JpegXlImageHeader header)
    {
        var alpha = header.AlphaChannelIndex;
        var black = header.BlackChannelIndex;
        return header.BitDepth.BitsPerSample > 8
            || (alpha >= 0 && header.ExtraChannels[alpha].BitDepth.BitsPerSample > 8)
            || (black >= 0 && header.ExtraChannels[black].BitDepth.BitsPerSample > 8);
    }

    public static bool IsFloatingPoint(JpegXlImageHeader header)
    {
        static bool NeedsFloat(JpegXlBitDepth depth) => depth.IsFloat || depth.BitsPerSample > 16;

        var alpha = header.AlphaChannelIndex;
        return NeedsFloat(header.BitDepth) || (alpha >= 0 && NeedsFloat(header.ExtraChannels[alpha].BitDepth));
    }

    public static bool IsHalfPrecision(JpegXlImageHeader header)
    {
        static bool IsHalf(JpegXlBitDepth depth) => depth is { BitsPerSample: 16, ExponentBits: 5 };

        var alpha = header.AlphaChannelIndex;
        return IsHalf(header.BitDepth) && (alpha < 0 || IsHalf(header.ExtraChannels[alpha].BitDepth));
    }

    public static CicpColorDescription? GetCicp(JpegXlColorEncoding encoding, out bool hasCodePoints)
    {
        hasCodePoints = true;
        if (encoding.IsSrgb || encoding.IsLinearSrgb)
            return null;

        hasCodePoints = false;
        if (encoding.WantIcc || encoding.HasGamma || encoding.ColorSpace is not (JpegXlColorEncoding.ColorSpaceRgb or JpegXlColorEncoding.ColorSpaceGray))
            return null;

        // The primaries of ITU-T H.273 include their white point: P3 has two code points, the others are D65
        byte primaries;
        if (encoding.IsGray)
        {
            if (encoding.WhitePoint != JpegXlColorEncoding.WhitePointD65)
                return null;

            primaries = 1;
        }
        else
        {
            switch (encoding.Primaries, encoding.WhitePoint)
            {
                case (JpegXlColorEncoding.PrimariesSrgb, JpegXlColorEncoding.WhitePointD65):
                    primaries = 1;
                    break;
                case (JpegXlColorEncoding.PrimariesRec2100, JpegXlColorEncoding.WhitePointD65):
                    primaries = 9;
                    break;
                case (JpegXlColorEncoding.PrimariesP3, JpegXlColorEncoding.WhitePointDci):
                    primaries = 11;
                    break;
                case (JpegXlColorEncoding.PrimariesP3, JpegXlColorEncoding.WhitePointD65):
                    primaries = 12;
                    break;
                default:
                    return null;
            }
        }

        // The transfer functions of JPEG XL are numbered with the code points of H.273; the samples are full-range R'G'B'
        hasCodePoints = true;
        return new CicpColorDescription(primaries, (byte)encoding.TransferFunction, matrixCoefficients: 0, fullRange: true);
    }

    public static ContentLightLevel? GetContentLightLevel(JpegXlImageHeader header, CicpColorDescription? cicp)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (cicp is not { TransferCharacteristics: CicpTransfer.Pq })
            return null;

        // A level is a whole number of candelas per square meter, where 0 means unknown
        var level = MathF.Round(header.IntensityTarget, MidpointRounding.AwayFromZero);
        return IsDeclaredIntensityTarget(level) ? new ContentLightLevel((ushort)level, maxPictureAverageLightLevel: 0) : null;
    }

    public static bool CanStore(ContentLightLevel lightLevel, CicpColorDescription? cicp)
    {
        ArgumentNullException.ThrowIfNull(lightLevel);
        float level = lightLevel.MaxContentLightLevel;
        return cicp is { TransferCharacteristics: CicpTransfer.Pq } && lightLevel.MaxPictureAverageLightLevel == 0 && IsDeclaredIntensityTarget(level) && (float)(Half)level == level;
    }

    private static bool IsDeclaredIntensityTarget(float level) => level is >= 1 and < 10_000 && level != JpegXlImageHeader.DefaultIntensityTarget;

    private static void EnsureSupportedDepth(JpegXlBitDepth depth, string channel)
    {
        // Floating-point samples have 23 bits of mantissa at most: a single-precision number holds them all
        if (!depth.IsFloat && depth.BitsPerSample > MaxIntegerBitsPerSample)
            throw JpegXlFormat.Unsupported($"The JPEG XL image has {depth.BitsPerSample.ToString(CultureInfo.InvariantCulture)}-bit {channel} samples: integer samples of more than 24 bits do not fit a single-precision number.", "samples of more than 24 bits");
    }
}
