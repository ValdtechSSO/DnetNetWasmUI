using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

/// <summary>One input and output pair on a full-range 16-bit tone curve.</summary>
public readonly record struct CurvePoint16(ushort Input, ushort Output);

/// <summary>Full-range colour sample in the document's transfer curve.</summary>
public readonly record struct Rgb16(ushort Red, ushort Green, ushort Blue);

/// <summary>Four 65,536-bin distributions over the document. Each included pixel is counted once per frame.</summary>
public sealed class PhotoHistogram16
{
    internal const int Length = 65536;
    internal readonly int[] Bins = new int[4 * Length];
    internal PhotoHistogram16() { }

    /// <summary>Red channel counts.</summary>
    public ReadOnlySpan<int> Red => Bins.AsSpan(0, Length);
    /// <summary>Green channel counts.</summary>
    public ReadOnlySpan<int> Green => Bins.AsSpan(Length, Length);
    /// <summary>Blue channel counts.</summary>
    public ReadOnlySpan<int> Blue => Bins.AsSpan(2 * Length, Length);
    /// <summary>Rounded Rec. 709 luma on encoded samples, regardless of the source primaries.</summary>
    public ReadOnlySpan<int> Luma => Bins.AsSpan(3 * Length, Length);
}

public sealed partial class ImageDocument16
{
    private const int Range = PhotoHistogram16.Length;

    /// <summary>Count full-range channel values across all frames. Fully transparent pixels are excluded by default.</summary>
    public PhotoHistogram16 Histogram(bool includeTransparent = false)
    {
        var result = new PhotoHistogram16();
        var bins = result.Bins;
        foreach (var frame in frames)
        {
            var pixels = frame.Pixels;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (!includeTransparent && pixels[i + 3] == 0) continue;
                int r = pixels[i], g = pixels[i + 1], b = pixels[i + 2];
                bins[r]++;
                bins[Range + g]++;
                bins[2 * Range + b]++;
                bins[3 * Range + (2126 * r + 7152 * g + 722 * b + 5000) / 10000]++;
            }
        }
        return result;
    }

    /// <summary>Clip and rescale encoded samples, applying inverse gamma before mapping to the output range.</summary>
    public ImageDocument16 Levels(ushort black, ushort white, double gamma = 1,
        ushort outputBlack = 0, ushort outputWhite = ushort.MaxValue, PhotoChannel channel = PhotoChannel.Rgb)
    {
        ValidateChannel(channel);
        if (black >= white) throw new ArgumentOutOfRangeException(nameof(white));
        if (gamma <= 0 || !double.IsFinite(gamma)) throw new ArgumentOutOfRangeException(nameof(gamma));
        if (black == 0 && white == ushort.MaxValue && gamma == 1 && outputBlack == black && outputWhite == white)
            return this;

        return Map(LevelTable(black, white, gamma, outputBlack, outputWhite), channel);
    }

    private static ushort[] LevelTable(ushort black, ushort white, double gamma, ushort outputBlack, ushort outputWhite)
    {
        var table = new ushort[Range];
        table.AsSpan(0, black).Fill(outputBlack);
        table.AsSpan(white).Fill(outputWhite);
        for (int i = black; i < white; i++)
        {
            double x = (double)(i - black) / (white - black);
            table[i] = RoundSample(outputBlack + (outputWhite - outputBlack) * (gamma == 1 ? x : Math.Pow(x, 1 / gamma)));
        }
        return table;
    }

    /// <summary>Apply a shape-preserving cubic curve to encoded samples. Endpoint values extend to 0 and 65,535.</summary>
    public ImageDocument16 Curves(ReadOnlySpan<CurvePoint16> points, PhotoChannel channel = PhotoChannel.Rgb)
    {
        ValidateChannel(channel);
        if (points.Length is < 2 or > Range) throw new ArgumentOutOfRangeException(nameof(points));
        for (int i = 1; i < points.Length; i++)
            if (points[i].Input <= points[i - 1].Input)
                throw new ArgumentException("Curve inputs must increase strictly.", nameof(points));

        var table = new ushort[Range];
        table.AsSpan(0, points[0].Input).Fill(points[0].Output);
        table.AsSpan(points[^1].Input).Fill(points[^1].Output);
        // Match Photography.Curves. Limit tangents at extrema to avoid overshoot.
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
                table[x] = RoundSample(y);
            }
            left = right;
            slope = next;
        }
        return Map(table, channel);
    }

    private static double Slope(CurvePoint16 a, CurvePoint16 b) => (double)(b.Output - a.Output) / (b.Input - a.Input);
    private static ushort RoundSample(double value) => (ushort)Math.Clamp(value + 0.5, 0, ushort.MaxValue);

    /// <summary>Adjust linear light by -16 to +16 stops using the source transfer curve. Untagged RGB uses sRGB.</summary>
    public ImageDocument16 Exposure(double stops)
    {
        if (!double.IsFinite(stops) || stops is < -16 or > 16) throw new ArgumentOutOfRangeException(nameof(stops));
        if (stops == 0) return this;
        var gain = Math.Pow(2, stops);
        return ApplyGains(WorkingSpace(), gain, gain, gain);
    }

    /// <summary>Apply opposite linear-light gains to red and blue, from -100 (cool) to +100 (warm).</summary>
    public ImageDocument16 Temperature(double amount)
    {
        if (!double.IsFinite(amount) || amount is < -100 or > 100) throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount == 0) return this;
        double red = Math.Pow(2, amount / 100);
        return ApplyGains(WorkingSpace(), red, 1, 1 / red);
    }

    /// <summary>Neutralise an encoded RGB sample or estimate a single alpha-weighted gray world across all frames.</summary>
    public ImageDocument16 WhiteBalance(Rgb16? neutral = null)
    {
        var space = WorkingSpace();
        var red = space.Linear(0);
        var green = space.Linear(1);
        var blue = space.Linear(2);
        double r = 0, g = 0, b = 0;
        if (neutral is Rgb16 sample)
        {
            r = red[sample.Red];
            g = green[sample.Green];
            b = blue[sample.Blue];
            if (r == 0 || g == 0 || b == 0)
                throw new ArgumentOutOfRangeException(nameof(neutral), "A neutral reference needs three nonzero channels.");
        }
        else
        {
            foreach (var frame in frames)
            {
                var pixels = frame.Pixels;
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    int alpha = pixels[i + 3];
                    r += red[pixels[i]] * alpha;
                    g += green[pixels[i + 1]] * alpha;
                    b += blue[pixels[i + 2]] * alpha;
                }
            }
            if (r == 0 || g == 0 || b == 0) return this;
        }
        if (r == g && g == b) return this;
        double mean = (r + g + b) / 3;
        return ApplyGains(space, mean / r, mean / g, mean / b);
    }

    private byte TransferOrSrgb => Cicp is null or { TransferCharacteristics: 2 }
        ? CicpTransfer.Srgb : Cicp.TransferCharacteristics;

    private static ushort[]? Gain(WorkingColour space, int channel, double gain)
    {
        if (gain == 1) return null;
        var linear = space.Linear(channel);
        var table = new ushort[Range];
        if (space.Transfer == CicpTransfer.Pq)
        {
            // Both the input and the rounding boundaries are monotone. Walk them once
            // instead of evaluating two powers for each output code and each gain.
            var boundaries = PqRounding.Boundaries;
            int code = 0;
            for (int i = 0; i < Range; i++)
            {
                double scaled = linear[i] * gain;
                while (code < boundaries.Length && scaled >= boundaries[code]) code++;
                table[i] = (ushort)code;
            }
            return table;
        }
        for (int i = 0; i < Range; i++)
            table[i] = space.Encode(channel, linear[i] * gain);
        return table;
    }

    private static class PqRounding
    {
        internal static readonly double[] Boundaries = Create();

        private static double[] Create()
        {
            var boundaries = new double[ushort.MaxValue];
            for (int i = 0; i < boundaries.Length; i++)
                boundaries[i] = CicpTransfer.Decode(CicpTransfer.Pq, (i + 0.5) / ushort.MaxValue);
            return boundaries;
        }
    }

    private ImageDocument16 ApplyGains(WorkingColour space, double red, double green, double blue)
    {
        var r = Gain(space, 0, red);
        var g = green == red && space.SameCurve(0, 1) ? r : Gain(space, 1, green);
        var b = blue == red && space.SameCurve(0, 2) ? r :
            blue == green && space.SameCurve(1, 2) ? g : Gain(space, 2, blue);
        return MapRgb(r, g, b);
    }

    /// <summary>Apply exposure, temperature and RGB levels in order in one pixel pass. Retain the rounding and clipping of each stage.</summary>
    public ImageDocument16 AdjustPhoto(double exposureStops, double temperature, ushort black = 0,
        ushort white = 65535, double gamma = 1)
    {
        if (!double.IsFinite(exposureStops) || exposureStops is < -16 or > 16)
            throw new ArgumentOutOfRangeException(nameof(exposureStops));
        if (!double.IsFinite(temperature) || temperature is < -100 or > 100)
            throw new ArgumentOutOfRangeException(nameof(temperature));
        if (exposureStops == 0 && temperature == 0) return Levels(black, white, gamma);
        if (black >= white) throw new ArgumentOutOfRangeException(nameof(white));
        if (gamma <= 0 || !double.IsFinite(gamma)) throw new ArgumentOutOfRangeException(nameof(gamma));
        var space = WorkingSpace();
        double gain = Math.Pow(2, exposureStops), warm = Math.Pow(2, temperature / 100);
        var levels = LevelTable(black, white, gamma, 0, 65535);
        var r = Gain(space, 0, gain);
        var g = space.SameCurve(0, 1) ? r : Gain(space, 1, gain);
        var b = space.SameCurve(0, 2) ? r : space.SameCurve(1, 2) ? g : Gain(space, 2, gain);
        return MapRgb(Compose(r, Gain(space, 0, warm)), Compose(g, null), Compose(b, Gain(space, 2, 1 / warm)));

        ushort[] Compose(ushort[]? exposure, ushort[]? tint)
        {
            if (exposure == null && tint == null) return levels;
            var result = new ushort[Range];
            for (int i = 0; i < Range; i++)
            {
                int code = exposure == null ? i : exposure[i];
                result[i] = levels[tint == null ? code : tint[code]];
            }
            return result;
        }
    }

    private static void ValidateChannel(PhotoChannel channel)
    {
        if (channel is < PhotoChannel.Rgb or > PhotoChannel.Blue) throw new ArgumentOutOfRangeException(nameof(channel));
    }

    private ImageDocument16 Map(ushort[] table, PhotoChannel channel) => MapRgb(
        channel is PhotoChannel.Rgb or PhotoChannel.Red ? table : null,
        channel is PhotoChannel.Rgb or PhotoChannel.Green ? table : null,
        channel is PhotoChannel.Rgb or PhotoChannel.Blue ? table : null);

    private ImageDocument16 MapRgb(ushort[]? red, ushort[]? green, ushort[]? blue)
    {
        var result = new ImageFrame16[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = frames[i];
            var src = frame.Pixels;
            var dst = new ushort[src.Length];
            for (int p = 0; p < src.Length; p += 4)
            {
                dst[p] = red == null ? src[p] : red[src[p]];
                dst[p + 1] = green == null ? src[p + 1] : green[src[p + 1]];
                dst[p + 2] = blue == null ? src[p + 2] : blue[src[p + 2]];
                dst[p + 3] = src[p + 3];
            }
            result[i] = new ImageFrame16(Width, Height, dst, frame.Numerator, frame.Denominator);
        }
        // New samples may be between source codes. Require an explicit depth for narrower exports.
        return new ImageDocument16(result, 16, PlayCount, Metadata, Cicp, null, MasteringDisplay);
    }
}
