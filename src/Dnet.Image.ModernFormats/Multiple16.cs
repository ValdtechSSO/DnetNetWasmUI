// Adapted from Dnet.Image, photon-rs 0.3.3 and Palette 0.6.1. See THIRD-PARTY-NOTICES.md.
using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    private enum BlendMode
    {
        Over, Atop, Xor, Plus, Multiply, Burn, Difference, SoftLight, Screen, HardLight,
        Dodge, Exclusion, Lighten, Darken, Overlay
    }

    /// <summary>Blend a covering layer in encoded RGB using the specified blend mode. A still layer is reused for every frame.</summary>
    public ImageDocument16 Blend(ImageDocument16 second, string mode)
    {
        ArgumentNullException.ThrowIfNull(second);
        ArgumentNullException.ThrowIfNull(mode);
        if (Width > second.Width || Height > second.Height)
            throw new ArgumentException("The second document must cover the first.", nameof(second));
        var name = mode.ToLowerInvariant();
        var operation = name switch
        {
            "over" => BlendMode.Over, "atop" => BlendMode.Atop, "xor" => BlendMode.Xor, "plus" => BlendMode.Plus,
            "multiply" => BlendMode.Multiply, "burn" => BlendMode.Burn, "difference" => BlendMode.Difference,
            "soft_light" or "soft light" or "softlight" => BlendMode.SoftLight,
            "screen" => BlendMode.Screen, "hard_light" or "hard light" or "hardlight" => BlendMode.HardLight,
            "dodge" => BlendMode.Dodge, "exclusion" => BlendMode.Exclusion, "lighten" => BlendMode.Lighten,
            "darken" => BlendMode.Darken, _ => BlendMode.Overlay
        };
        // Photon reverses the arguments for explicit overlay, but not for fallback overlay.
        var reverse = name == "overlay";
        return CompositeFrames(second, operation, reverse, 0, 0, false);
    }

    /// <summary>Composite a watermark over each frame, clipping to the canvas at signed offsets.</summary>
    public ImageDocument16 Watermark(ImageDocument16 watermark, long x, long y)
    {
        ArgumentNullException.ThrowIfNull(watermark);
        if (x >= Width || y >= Height || x <= -watermark.Width || y <= -watermark.Height) return this;
        return CompositeFrames(watermark, BlendMode.Over, false, (int)x, (int)y, true);
    }

    private ImageDocument16 CompositeFrames(ImageDocument16 layer, BlendMode mode, bool reverse,
        int x, int y, bool watermark)
    {
        if (!Metadata.Icc.SequenceEqual(layer.Metadata.Icc) || ColourPrimaries != layer.ColourPrimaries ||
            TransferOrSrgb != layer.TransferOrSrgb)
            throw new ArgumentException("Layer and canvas must use the same RGB encoding.", nameof(layer));
        if (layer.FrameCount != 1)
        {
            if (layer.FrameCount != FrameCount || layer.PlayCount != PlayCount)
                throw new ArgumentException("Animation counts must match.", nameof(layer));
            for (int i = 0; i < FrameCount; i++)
                if ((long)this[i].Numerator * layer[i].Denominator != (long)layer[i].Numerator * this[i].Denominator)
                    throw new ArgumentException("Animation delays must match.", nameof(layer));
        }
        int right = (int)Math.Min(Width, (long)x + layer.Width);
        int bottom = (int)Math.Min(Height, (long)y + layer.Height);
        int frame = 0;
        return ProcessFrames(Width, Height, 16, (canvas, output) =>
        {
            var other = layer[layer.FrameCount == 1 ? 0 : frame++].Pixels;
            var src = reverse ? canvas : other;
            var dst = reverse ? other : canvas;
            if (watermark) canvas.CopyTo(output);
            for (int row = Math.Max(0, y); row < bottom; row++)
            for (int col = Math.Max(0, x); col < right; col++)
            {
                int i = (row * Width + col) * 4;
                int j = ((row - y) * layer.Width + (col - x)) * 4;
                int si = reverse ? i : j, di = reverse ? j : i;
                double s = src[si + 3] / 65535d, d = dst[di + 3] / 65535d;
                if (watermark && s == 0) continue;
                double alpha = mode switch
                {
                    BlendMode.Atop => d,
                    BlendMode.Plus => Math.Min(1, s + d),
                    BlendMode.Xor => s * (1 - d) + d * (1 - s),
                    _ => s + d * (1 - s)
                };
                output[i + 3] = RoundSample(alpha * 65535);
                if (alpha == 0) continue;
                for (int c = 0; c < 3; c++)
                {
                    double a = src[si + c] / 65535d * s;
                    double b = dst[di + c] / 65535d * d;
                    output[i + c] = RoundSample(65535 * Composite(mode, a, b, s, d) / alpha);
                }
            }
        });
    }

    // Premultiply only for composition. The document always exposes straight RGBA.
    private static double Composite(BlendMode mode, double a, double b, double s, double d)
    {
        var left = a * (1 - d);
        var right = b * (1 - s);
        switch (mode)
        {
            case BlendMode.Over: return a + right;
            case BlendMode.Atop: return a * d + right;
            case BlendMode.Xor: return left + right;
            case BlendMode.Plus: return a + b;
            case BlendMode.Multiply: return a * b + left + right;
            case BlendMode.Screen: return a + b - a * b;
            case BlendMode.Darken: return Math.Min(a * d, b * s) + left + right;
            case BlendMode.Lighten: return Math.Max(a * d, b * s) + left + right;
            case BlendMode.Difference: return a + b - 2 * Math.Min(a * d, b * s);
            case BlendMode.Exclusion: return a + b - 2 * a * b;
            case BlendMode.Dodge:
                if (a == s) return b == 0 ? left : s * d + left + right;
                return s * d * (d == 0 ? 1 : Math.Min(1, b / d * s / (s - a))) + left + right;
            case BlendMode.Burn:
                if (a == 0) return b == d ? s * d + right : right;
                return s * d * (d == 0 ? 0 : 1 - Math.Min(1, (1 - b / d) * s / a)) + left + right;
            case BlendMode.SoftLight:
                var m = d == 0 ? 0 : b / d;
                if (2 * a <= s) return b * (s + (2 * a - s) * (1 - m)) + left + right;
                var curve = 4 * b <= d ? m * m * m * 16 - m * m * 12 - m * 3 : Math.Sqrt(m) - m;
                return d * (2 * a - s) * curve + a - a * d + b;
            default:
                return (mode == BlendMode.HardLight ? a * 2 <= s : b * 2 <= d)
                    ? 2 * a * b + left + right
                    : a * (1 + d) + b * (1 + s) - 2 * a * b - s * d;
        }
    }

    /// <summary>Create an opaque horizontal red-blue-green gradient interpolated in linear sRGB.</summary>
    public static ImageDocument16 CreateGradient(int width, int height) => Gradient(width, height, null, new WorkingColour(CicpTransfer.Srgb));

    /// <summary>Blend a linear RGB gradient in the document's own encoding using the overlay mode.</summary>
    public ImageDocument16 ApplyGradient() => Blend(Gradient(Width, Height, Cicp, WorkingSpace(), Metadata), "overlay");

    private static ImageDocument16 Gradient(int width, int height, CicpColorDescription? cicp, WorkingColour space, ImageMetadata? metadata = null)
    {
        ValidateSize(width, height, 1);
        var pixels = new ushort[width * height * 4];
        for (int x = 0; x < width; x++)
        {
            double t = width == 1 ? 0 : (double)x / (width - 1);
            double f = t < 0.5 ? t * 2 : (t - 0.5) * 2;
            pixels[4 * x] = space.Encode(0, t < 0.5 ? 1 - f * 0.9 : 0.1);
            pixels[4 * x + 1] = space.Encode(1, t < 0.5 ? 0.1 : 0.1 + f * 0.9);
            pixels[4 * x + 2] = space.Encode(2, t < 0.5 ? 0.1 + f * 0.9 : 1 - f * 0.9);
            pixels[4 * x + 3] = ushort.MaxValue;
        }
        for (int row = 1; row < height; row++)
            pixels.AsSpan(0, width * 4).CopyTo(pixels.AsSpan(row * width * 4));
        return new ImageDocument16([new ImageFrame16(width, height, pixels, 0, 1000)], metadata: metadata, cicp: cicp);
    }
}
