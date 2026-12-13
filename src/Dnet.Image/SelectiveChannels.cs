// Adapted from photon-rs 0.3.3 channels.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using static Dnet.Image.ColourSpaces;

namespace Dnet.Image;

public static partial class Channels
{
    /// <summary>Rotate the hue of nearby colours in degrees using the unscaled sRGB input.</summary>
    public static void SelectiveHueRotate(RgbaImage image, Rgb reference, float degrees) =>
        Select(image, reference, Adjustment.ShiftHue, degrees);

    /// <summary>Lighten colours near the reference in LCh.</summary>
    public static void SelectiveLighten(RgbaImage image, Rgb reference, float amount) =>
        Select(image, reference, Adjustment.Lighten, amount);

    /// <summary>Increase chroma near the reference in LCh.</summary>
    public static void SelectiveSaturate(RgbaImage image, Rgb reference, float amount) =>
        Select(image, reference, Adjustment.Saturate, amount);

    /// <summary>Reduce chroma near the reference in LCh.</summary>
    public static void SelectiveDesaturate(RgbaImage image, Rgb reference, float amount) =>
        Select(image, reference, Adjustment.Desaturate, amount);

    private static void Select(RgbaImage image, Rgb reference, Adjustment mode, float amount)
    {
        var lab = PixelLab(reference.Red, reference.Green, reference.Blue);
        var pixels = image.Buffer;
        var words = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        var cache = new ColourCache(image);
        for (var p = 0; p < words.Length; p++)
        {
            if (cache.TryApply(ref words[p], out var key, out var slot)) continue;
            int i = p * 4;
            bool selected = DistanceSquared(lab, pixels, i) < 39 * 39;
            if (selected) AdjustSelected(pixels, i, mode, amount);
            cache.Store(slot, key, words[p], selected);
        }
    }

    /// <summary>Move colours near the reference towards the replacement by the specified fraction, preserving alpha.</summary>
    public static void SelectiveColorConvert(RgbaImage image, Rgb reference, Rgb replacement, float fraction)
    {
        var lab = PixelLab(reference.Red, reference.Green, reference.Blue);
        var pixels = image.Buffer;
        var words = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        var cache = new ColourCache(image);
        for (var p = 0; p < words.Length; p++)
        {
            if (cache.TryApply(ref words[p], out var key, out var slot)) continue;
            int i = p * 4;
            bool selected = DistanceSquared(lab, pixels, i) < 39 * 39;
            if (selected)
            {
                pixels[i] = ToByte(pixels[i] + fraction * (replacement.Red - pixels[i]));
                pixels[i + 1] = ToByte(pixels[i + 1] + fraction * (replacement.Green - pixels[i + 1]));
                pixels[i + 2] = ToByte(pixels[i + 2] + fraction * (replacement.Blue - pixels[i + 2]));
            }
            cache.Store(slot, key, words[p]);
        }
    }

    /// <summary>Make pixels at least 30 Lab units from the reference opaque greyscale, retaining the result in place.</summary>
    public static void SelectiveGreyscale(RgbaImage image, Rgb reference)
    {
        var lab = PixelLab(reference.Red, reference.Green, reference.Blue);
        var pixels = image.Buffer;
        var words = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        var cache = new ColourCache(image);
        for (var p = 0; p < words.Length; p++)
        {
            if (cache.TryApply(ref words[p], out var key, out var slot)) continue;
            int i = p * 4;
            bool selected = DistanceSquared(lab, pixels, i) >= 30 * 30;
            if (selected)
            {
                var grey = (byte)(pixels[i] * 0.3f + pixels[i + 1] * 0.59f + pixels[i + 2] * 0.11f);
                pixels[i] = pixels[i + 1] = pixels[i + 2] = grey;
                pixels[i + 3] = 255;
            }
            cache.Store(slot, key, words[p], selected);
        }
    }

    // Photon tests floor(sqrt(sum)) + 1 against 40 or 30. Comparing the squared
    // distance avoids a square root and retains the original strict boundaries.
    private static float DistanceSquared(Lab reference, byte[] pixels, int index)
    {
        var pixel = PixelLab(pixels[index], pixels[index + 1], pixels[index + 2]);
        var l = pixel.L - reference.L;
        var a = pixel.A - reference.A;
        var b = pixel.B - reference.B;
        return l * l + a * a + b * b;
    }
}
