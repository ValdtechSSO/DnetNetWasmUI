namespace Dnet.Image.ColorManagement;

/// <summary>Explicit D65 colour conversions for straight-alpha, eight-bit image buffers. Out-of-gamut channels are clipped.</summary>
public static class RgbConversion
{
    /// <summary>Convert sRGB pixels to Display P3 and return an independent image.</summary>
    public static RgbaImage SrgbToDisplayP3(RgbaImage source) => Convert(source, true);

    /// <summary>Convert Display P3 pixels to sRGB and return an independent image.</summary>
    public static RgbaImage DisplayP3ToSrgb(RgbaImage source) => Convert(source, false);

    private static readonly double[] Linear = BuildTransfer();

    private static double[] BuildTransfer()
    {
        var table = new double[256];
        for (int i = 0; i < table.Length; i++)
        {
            double x = i / 255d;
            table[i] = x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return table;
    }

    private static byte Encode(double value)
    {
        if (value <= 0) return 0;
        if (value >= 1) return 255;
        double encoded = value <= 0.0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
        return (byte)(255 * encoded + 0.5);
    }

    private static RgbaImage Convert(RgbaImage source, bool toP3)
    {
        // Products of the linear RGB -> XYZ D65 -> linear RGB matrices.
        // https://www.w3.org/TR/css-color-4/#color-conversion-code
        double rr = toP3 ? 0.822461968714362 : 1.224940176280560;
        double gr = toP3 ? 0.033194198850962 : -0.042056954709688;
        double br = toP3 ? 0.017082630721120 : -0.019637554590334;
        double bg = toP3 ? 0.072397440663963 : -0.078636045550632;
        var pixels = source.Pixels.ToArray();
        for (int p = 0; p < pixels.Length; p += 4)
        {
            double r = Linear[pixels[p]], g = Linear[pixels[p + 1]], b = Linear[pixels[p + 2]];
            pixels[p] = Encode(g + rr * (r - g));
            pixels[p + 1] = Encode(g + gr * (r - g));
            pixels[p + 2] = Encode(b + br * (r - b) + bg * (g - b));
        }
        return RgbaImage.TakeOwnership(pixels, source.Width, source.Height);
    }
}
