using System.Runtime.InteropServices;

namespace Dnet.Image;

/// <summary>Colour components affected by a levels or curves adjustment.</summary>
public enum PhotoChannel
{
    /// <summary>Apply the same mapping to each colour component.</summary>
    Rgb,
    /// <summary>Red only.</summary>
    Red,
    /// <summary>Green only.</summary>
    Green,
    /// <summary>Blue only.</summary>
    Blue
}

/// <summary>One input and output pair on an eight-bit tone curve.</summary>
public readonly record struct CurvePoint(byte Input, byte Output);

/// <summary>Snapshot of four 256-bin distributions. Each included pixel contributes one count per distribution.</summary>
public sealed class PhotoHistogram
{
    internal readonly int[] Bins = new int[4 * 256];
    internal PhotoHistogram() { }

    /// <summary>Red channel counts.</summary>
    public ReadOnlySpan<int> Red => Bins.AsSpan(0, 256);
    /// <summary>Green channel counts.</summary>
    public ReadOnlySpan<int> Green => Bins.AsSpan(256, 256);
    /// <summary>Blue channel counts.</summary>
    public ReadOnlySpan<int> Blue => Bins.AsSpan(512, 256);
    /// <summary>Rounded Rec. 709 luma counts on encoded RGB values.</summary>
    public ReadOnlySpan<int> Luma => Bins.AsSpan(768, 256);
}

/// <summary>Photographic adjustments for straight-alpha sRGB images. Adjustments modify RGB in place and preserve alpha.</summary>
public static class Photography
{
    /// <summary>Count RGB and luma values without changing the image. Fully transparent pixels are excluded by default.</summary>
    public static PhotoHistogram Histogram(RgbaImage image, bool includeTransparent = false)
    {
        var result = new PhotoHistogram();
        var bins = result.Bins;
        var pixels = image.Buffer;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (!includeTransparent && pixels[i + 3] == 0) continue;
            int r = pixels[i], g = pixels[i + 1], b = pixels[i + 2];
            bins[r]++;
            bins[256 + g]++;
            bins[512 + b]++;
            bins[768 + (2126 * r + 7152 * g + 722 * b + 5000) / 10000]++;
        }
        return result;
    }

    /// <summary>Clip and rescale input levels, apply inverse gamma, then map to the output range. Gamma above one brightens midtones.</summary>
    public static void Levels(RgbaImage image, byte black, byte white, double gamma = 1,
        byte outputBlack = 0, byte outputWhite = 255, PhotoChannel channel = PhotoChannel.Rgb)
    {
        if (black >= white) throw new ArgumentOutOfRangeException(nameof(white));
        if (gamma <= 0 || !double.IsFinite(gamma)) throw new ArgumentOutOfRangeException(nameof(gamma));
        Span<byte> table = stackalloc byte[256];
        for (int i = 0; i < 256; i++)
        {
            double x = Math.Clamp((double)(i - black) / (white - black), 0, 1);
            table[i] = Round(outputBlack + (outputWhite - outputBlack) * Math.Pow(x, 1 / gamma));
        }
        Map(image, table, channel);
    }

    /// <summary>Apply a smooth shape-preserving curve through two or more points with strictly increasing inputs. End values extend to 0 and 255.</summary>
    public static void Curves(RgbaImage image, ReadOnlySpan<CurvePoint> points, PhotoChannel channel = PhotoChannel.Rgb)
    {
        if (points.Length is < 2 or > 256) throw new ArgumentOutOfRangeException(nameof(points));
        for (int i = 1; i < points.Length; i++)
            if (points[i].Input <= points[i - 1].Input)
                throw new ArgumentException("Curve inputs must increase strictly.", nameof(points));

        Span<byte> table = stackalloc byte[256];
        table[..points[0].Input].Fill(points[0].Output);
        table[points[^1].Input..].Fill(points[^1].Output);

        // Cubic Hermite interpolation. A harmonic mean limits slopes between
        // neighbouring segments. A flat tangent at extrema prevents overshoot.
        double slope = Slope(points[0], points[1]), left = slope;
        for (int i = 1; i < points.Length; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            int width = b.Input - a.Input;
            double next = i + 1 < points.Length ? Slope(b, points[i + 1]) : slope;
            double right = slope * next <= 0 ? 0 : 2 * slope * next / (slope + next);
            for (int x = a.Input; x < b.Input; x++)
            {
                double t = (double)(x - a.Input) / width;
                double y = a.Output + (b.Output - a.Output) * t * t * (3 - 2 * t)
                    + width * t * (1 - t) * ((1 - t) * left - t * right);
                table[x] = Round(y);
            }
            left = right;
            slope = next;
        }
        Map(image, table, channel);
    }

    private static double Slope(CurvePoint a, CurvePoint b) => (double)(b.Output - a.Output) / (b.Input - a.Input);
    private static byte Round(double value) => (byte)Math.Clamp(value + 0.5, 0, 255);

    /// <summary>Adjust linear-light exposure in stops, from -16 to +16. One stop doubles the light.</summary>
    public static void Exposure(RgbaImage image, double stops)
    {
        if (!double.IsFinite(stops) || stops is < -16 or > 16) throw new ArgumentOutOfRangeException(nameof(stops));
        if (stops == 0) return;
        Span<byte> table = stackalloc byte[256];
        Gain(table, Math.Pow(2, stops));
        Map(image, table, PhotoChannel.Rgb);
    }

    /// <summary>Relative temperature from -100 (cool) to +100 (warm). Red and blue move by opposite stops around neutral green.</summary>
    public static void Temperature(RgbaImage image, double amount)
    {
        if (!double.IsFinite(amount) || amount is < -100 or > 100) throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount == 0) return;
        double red = Math.Pow(2, amount / 100);
        ApplyGains(image, red, 1, 1 / red);
    }

    /// <summary>Neutralise a sampled colour or use an alpha-weighted gray-world estimate. Automatic mode leaves images with a missing channel unchanged.</summary>
    public static void WhiteBalance(RgbaImage image, Rgb? neutral = null)
    {
        double r, g, b;
        var linear = Transfer.Linear;
        if (neutral is Rgb sample)
        {
            if (sample.Red == 0 || sample.Green == 0 || sample.Blue == 0)
                throw new ArgumentOutOfRangeException(nameof(neutral), "A neutral reference needs three nonzero channels.");
            r = linear[sample.Red];
            g = linear[sample.Green];
            b = linear[sample.Blue];
        }
        else
        {
            r = g = b = 0;
            var pixels = image.Buffer;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                r += linear[pixels[i]] * alpha;
                g += linear[pixels[i + 1]] * alpha;
                b += linear[pixels[i + 2]] * alpha;
            }
            if (r == 0 || g == 0 || b == 0) return;
        }
        if (r == g && g == b) return;
        double mean = (r + g + b) / 3;
        ApplyGains(image, mean / r, mean / g, mean / b);
    }

    // Keep the transfer table out of applications that only use histograms or tone curves.
    private static class Transfer
    {
        internal static readonly double[] Linear = Build();
        private static double[] Build()
        {
            var table = new double[256];
            for (int i = 0; i < 256; i++)
            {
                double s = i / 255d;
                table[i] = s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return table;
        }
    }

    private static void Gain(Span<byte> table, double gain)
    {
        var linear = Transfer.Linear;
        for (int i = 0; i < 256; i++)
        {
            double x = Math.Min(1, linear[i] * gain);
            table[i] = Round(255 * (x <= 0.0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055));
        }
    }

    private static void ApplyGains(RgbaImage image, double r, double g, double b)
    {
        Span<byte> red = stackalloc byte[256];
        Span<byte> green = stackalloc byte[256];
        Span<byte> blue = stackalloc byte[256];
        Gain(red, r);
        Gain(green, g);
        Gain(blue, b);
        MapRgb(image, red, green, blue);
    }

    private static void Map(RgbaImage image, ReadOnlySpan<byte> table, PhotoChannel channel)
    {
        if (channel == PhotoChannel.Rgb)
        {
            MapRgb(image, table, table, table);
            return;
        }
        if (channel is < PhotoChannel.Red or > PhotoChannel.Blue) throw new ArgumentOutOfRangeException(nameof(channel));
        var pixels = image.Buffer;
        for (int i = (int)channel - 1; i < pixels.Length; i += 4)
            pixels[i] = table[pixels[i]];
    }

    private static void MapRgb(RgbaImage image, ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue)
    {
        // Pack channel contributions once for a single RGBA load and store per pixel.
        int r = BitConverter.IsLittleEndian ? 0 : 24;
        int g = BitConverter.IsLittleEndian ? 8 : 16;
        int b = BitConverter.IsLittleEndian ? 16 : 8;
        uint alpha = BitConverter.IsLittleEndian ? 0xff000000u : 0xffu;
        Span<uint> reds = stackalloc uint[256];
        Span<uint> greens = stackalloc uint[256];
        Span<uint> blues = stackalloc uint[256];
        for (int i = 0; i < 256; i++)
        {
            reds[i] = (uint)red[i] << r;
            greens[i] = (uint)green[i] << g;
            blues[i] = (uint)blue[i] << b;
        }
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        for (int i = 0; i < pixels.Length; i++)
        {
            uint pixel = pixels[i];
            pixels[i] = (pixel & alpha) | reds[(byte)(pixel >> r)]
                | greens[(byte)(pixel >> g)] | blues[(byte)(pixel >> b)];
        }
    }
}
