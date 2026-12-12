// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

/// <summary>Image composition and gradients using Photon 0.3.3 and Palette 0.6.1 semantics.</summary>
public static class Multiple
{
    /// <summary>Composite a watermark at a signed offset, clipping it to the destination.</summary>
    public static void Watermark(PhotonImage image, PhotonImage watermark, long x, long y)
    {
        if (x >= image.Width || y >= image.Height || x <= -watermark.Width || y <= -watermark.Height) return;
        var back = image.Buffer;
        var front = image == watermark ? watermark.Pixels.ToArray() : watermark.Buffer;
        var right = (int)Math.Min(image.Width, x + watermark.Width);
        var bottom = (int)Math.Min(image.Height, y + watermark.Height);
        for (var row = Math.Max(0, (int)y); row < bottom; row++)
        for (var col = Math.Max(0, (int)x); col < right; col++)
        {
            var i = (row * image.Width + col) * 4;
            var j = ((row - (int)y) * watermark.Width + col - (int)x) * 4;
            var f = front[j + 3] / 255f;
            if (f == 0) continue;
            if (f == 1)
            {
                front.AsSpan(j, 4).CopyTo(back.AsSpan(i));
                continue;
            }
            var b = back[i + 3] / 255f;
            var alpha = b + f - b * f;
            for (var c = 0; c < 3; c++)
                back[i + c] = ColourSpaces.ToByte(255f * ((front[j + c] / 255f * f + back[i + c] / 255f * b * (1 - f)) / alpha));
            back[i + 3] = ColourSpaces.ToByte(alpha * 255f);
        }
    }

    private enum Mode
    {
        Over, Atop, Xor, Plus, Multiply, Burn, Difference, SoftLight, Screen, HardLight,
        Dodge, Exclusion, Lighten, Darken, Overlay
    }

    /// <summary>Blend the upper-left region of a second image into the first using a Photon mode name.</summary>
    public static void Blend(PhotonImage image, PhotonImage second, string mode)
    {
        if (image.Width > second.Width || image.Height > second.Height)
            throw new ArgumentException("The second image must cover the first.", nameof(second));
        var name = mode.ToLowerInvariant();
        var operation = name switch
        {
            "over" => Mode.Over, "atop" => Mode.Atop, "xor" => Mode.Xor, "plus" => Mode.Plus,
            "multiply" => Mode.Multiply, "burn" => Mode.Burn, "difference" => Mode.Difference,
            "soft_light" or "soft light" or "softlight" => Mode.SoftLight,
            "screen" => Mode.Screen, "hard_light" or "hard light" or "hardlight" => Mode.HardLight,
            "dodge" => Mode.Dodge, "exclusion" => Mode.Exclusion, "lighten" => Mode.Lighten,
            "darken" => Mode.Darken, _ => Mode.Overlay
        };
        // Photon reverses the arguments for explicit overlay, but not for fallback overlay.
        var reverse = name == "overlay";
        var src = reverse ? image.Buffer : second.Buffer;
        var dst = reverse ? second.Buffer : image.Buffer;
        var result = image.Buffer;
        for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
        {
            var i = (y * image.Width + x) * 4;
            var j = (y * second.Width + x) * 4;
            var si = reverse ? i : j;
            var di = reverse ? j : i;
            var s = src[si + 3] / 255f;
            var d = dst[di + 3] / 255f;
            var alpha = Math.Clamp(operation switch
            {
                Mode.Atop => d,
                Mode.Plus => s + d,
                Mode.Xor => s + d - 2 * s * d,
                _ => s + d - s * d
            }, 0f, 1f);
            for (var c = 0; c < 3; c++)
            {
                var a = src[si + c] / 255f * s;
                var b = dst[di + c] / 255f * d;
                result[i + c] = alpha == 0 ? (byte)0 : ColourSpaces.ToByte(255f * (Composite(operation, a, b, s, d) / alpha));
            }
            result[i + 3] = ColourSpaces.ToByte(alpha * 255f);
        }
    }

    // Premultiplied components. Preserve the f32 evaluation order up to truncation.
    private static float Composite(Mode mode, float a, float b, float s, float d)
    {
        var left = a * (1 - d);
        var right = b * (1 - s);
        switch (mode)
        {
            case Mode.Over: return a + right;
            case Mode.Atop: return a * d + right;
            case Mode.Xor: return left + right;
            case Mode.Plus: return a + b;
            case Mode.Multiply: return a * b + left + right;
            case Mode.Screen: return a + b - a * b;
            case Mode.Darken: return Math.Min(a * d, b * s) + left + right;
            case Mode.Lighten: return Math.Max(a * d, b * s) + left + right;
            case Mode.Difference: return a + b - 2 * Math.Min(a * d, b * s);
            case Mode.Exclusion: return a + b - 2 * a * b;
            case Mode.Dodge:
                if (a == s) return b == 0 ? left : s * d + left + right;
                return s * d * (d == 0 ? 1 : Math.Min(1, b / d * s / (s - a))) + left + right;
            case Mode.Burn:
                if (a == 0) return b == d ? s * d + right : right;
                return s * d * (d == 0 ? 0 : 1 - Math.Min(1, (1 - b / d) * s / a)) + left + right;
            case Mode.SoftLight:
                var m = d == 0 ? 0 : b / d;
                if (2 * a <= s) return b * (s + (2 * a - s) * (1 - m)) + left + right;
                var curve = 4 * b <= d ? m * m * m * 16 - m * m * 12 - m * 3 : MathF.Sqrt(m) - m;
                return d * (2 * a - s) * curve + a - a * d + b;
            default:
                return (mode == Mode.HardLight ? a * 2 <= s : b * 2 <= d)
                    ? 2 * a * b + left + right
                    : a * (1 + d) + b * (1 + s) - 2 * a * b - s * d;
        }
    }

    /// <summary>Create an opaque horizontal red-blue-green gradient interpolated in linear RGB.</summary>
    public static PhotonImage CreateGradient(int width, int height)
    {
        var image = new PhotonImage(width, height);
        if (width == 0 || height == 0) return image;
        var p = image.Buffer;
        // Palette interpolates and transfers in f64, then converts to Srgba<f32> before scaling.
        var step = width == 1 ? 0 : 1d / (width - 1);
        for (var x = 0; x < width; x++)
        {
            var t = step * x;
            var f = t < .5 ? t * 2 : (t - .5) * 2;
            p[x * 4] = Encode(t < .5 ? 1 - f * .9 : .1);
            p[x * 4 + 1] = Encode(t < .5 ? .1 : .1 + f * .9);
            p[x * 4 + 2] = Encode(t < .5 ? .1 + f * .9 : 1 - f * .9);
            p[x * 4 + 3] = 255;
        }
        for (var y = 1; y < height; y++) Array.Copy(p, 0, p, y * width * 4, width * 4);
        return image;
    }

    private static byte Encode(double x) => (byte)(255f * (float)(Math.Pow(x, 1 / 2.4) * 1.055 - .055));

    /// <summary>Blend a horizontal gradient into the image in overlay mode.</summary>
    public static void ApplyGradient(PhotonImage image) => Blend(image, CreateGradient(image.Width, image.Height), "overlay");
}
