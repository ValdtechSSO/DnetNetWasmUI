// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Photon;

/// <summary>Photon's in-place tint, grayscale and threshold operations.</summary>
public static class Monochrome
{
    /// <summary>Add per-channel offsets to the integer RGB mean.</summary>
    public static void Apply(PhotonImage image, uint red, uint green, uint blue)
    {
        var p = image.Buffer;
        var start = 0;
        if (PackedSimd.IsSupported && (red | green | blue) <= 255)
        {
            var blocks = MemoryMarshal.Cast<byte, Vector128<uint>>(p.AsSpan());
            var offsets = Vector128.Create(red | (green << 8) | (blue << 16)).AsByte();
            var mask = Vector128.Create(255u);
            for (var i = 0; i < blocks.Length; i++)
            {
                var pixel = blocks[i];
                var sum = (pixel & mask) + ((pixel >> 8) & mask) + ((pixel >> 16) & mask);
                // floor(sum / 3) is exact for every possible RGB sum (0..765).
                var grey = (sum * Vector128.Create(683u)) >> 11;
                var rgba = (grey * Vector128.Create(0x010101u)) | (pixel & Vector128.Create(0xff000000u));
                blocks[i] = PackedSimd.AddSaturate(rgba.AsByte(), offsets).AsUInt32();
            }
            start = blocks.Length * 16;
        }
        for (var i = start; i < p.Length; i += 4)
        {
            var mean = (uint)(p[i] + p[i + 1] + p[i + 2]) / 3;
            p[i] = (byte)Math.Min(255u, mean + red);
            p[i + 1] = (byte)Math.Min(255u, mean + green);
            p[i + 2] = (byte)Math.Min(255u, mean + blue);
        }
    }

    private static byte Luma(byte r, byte g, byte b) => (byte)(r * .3f + g * .59f + b * .11f);

    /// <summary>Tint red and green, retaining the original blue and alpha channels.</summary>
    public static void Sepia(PhotonImage image)
    {
        var p = image.Buffer;
        for (var i = 0; i < p.Length; i += 4)
        {
            var value = Luma(p[i], p[i + 1], p[i + 2]);
            p[i] = (byte)Math.Min(255, value + 100);
            p[i + 1] = (byte)Math.Min(255, value + 50);
        }
    }

    /// <summary>Replace RGB with the channel mean.</summary>
    public static void Grayscale(PhotonImage image) => Apply(image, 0, 0, 0);

    /// <summary>Replace RGB with perceptually weighted luma.</summary>
    public static void GrayscaleHumanCorrected(PhotonImage image) => Convert(image, Method.Luma);

    /// <summary>Average the lightest and darkest channels.</summary>
    public static void Desaturate(PhotonImage image) => Convert(image, Method.Midpoint);

    /// <summary>Use the darkest channel.</summary>
    public static void DecomposeMin(PhotonImage image) => Convert(image, Method.Minimum);

    /// <summary>Use the lightest channel.</summary>
    public static void DecomposeMax(PhotonImage image) => Convert(image, Method.Maximum);

    /// <summary>Use Photon's half-step shade offset and set alpha to 255.</summary>
    public static void GrayscaleShades(PhotonImage image, byte numShades) => Convert(image, Method.Shades, numShades);

    /// <summary>Use red as opaque grayscale.</summary>
    public static void RGrayscale(PhotonImage image) => SingleChannelGrayscale(image, 0);

    /// <summary>Use green as opaque grayscale.</summary>
    public static void GGrayscale(PhotonImage image) => SingleChannelGrayscale(image, 1);

    /// <summary>Use blue as opaque grayscale.</summary>
    public static void BGrayscale(PhotonImage image) => SingleChannelGrayscale(image, 2);

    /// <summary>Use channel 0 through 3 (RGBA) as opaque grayscale.</summary>
    public static void SingleChannelGrayscale(PhotonImage image, int channel)
    {
        if ((uint)channel > 3) throw new ArgumentOutOfRangeException(nameof(channel));
        var p = image.Buffer;
        for (var i = 0; i < p.Length; i += 4)
        {
            p[i] = p[i + 1] = p[i + 2] = p[i + channel];
            p[i + 3] = 255;
        }
    }

    /// <summary>Map weighted intensities at or above the threshold to white and the rest to black.</summary>
    public static void Threshold(PhotonImage image, uint threshold) => Convert(image, Method.Threshold, threshold);

    private enum Method { Luma, Midpoint, Minimum, Maximum, Shades, Threshold }

    private static void Convert(PhotonImage image, Method method, float level = 0)
    {
        var step = 255f / (level - 1f);
        var p = image.Buffer;
        var start = 0;
        if (PackedSimd.IsSupported && method != Method.Shades)
        {
            var blocks = MemoryMarshal.Cast<byte, Vector128<uint>>(p.AsSpan());
            var mask = Vector128.Create(255u);
            var wr = Vector128.Create(method == Method.Luma ? .3f : .2126f);
            var wg = Vector128.Create(method == Method.Luma ? .59f : .7152f);
            var wb = Vector128.Create(method == Method.Luma ? .11f : .072f);
            for (var i = 0; i < blocks.Length; i++)
            {
                var pixel = blocks[i];
                var r = pixel & mask;
                var g = (pixel >> 8) & mask;
                var b = (pixel >> 16) & mask;
                Vector128<uint> value;
                if (method is Method.Luma or Method.Threshold)
                {
                    var luma = PackedSimd.ConvertToSingle(r) * wr + PackedSimd.ConvertToSingle(g) * wg
                        + PackedSimd.ConvertToSingle(b) * wb;
                    value = method == Method.Luma ? PackedSimd.ConvertToUInt32Saturate(luma)
                        : PackedSimd.CompareGreaterThanOrEqual(luma, Vector128.Create(level)).AsUInt32() & mask;
                }
                else
                {
                    var min = PackedSimd.Min(r, PackedSimd.Min(g, b));
                    var max = PackedSimd.Max(r, PackedSimd.Max(g, b));
                    value = method == Method.Minimum ? min : method == Method.Maximum ? max : (min + max) >> 1;
                }
                blocks[i] = (value * Vector128.Create(0x010101u)) | (pixel & Vector128.Create(0xff000000u));
            }
            start = blocks.Length * 16;
        }
        for (var i = start; i < p.Length; i += 4)
        {
            var r = p[i];
            var g = p[i + 1];
            var b = p[i + 2];
            var min = Math.Min(r, Math.Min(g, b));
            var max = Math.Max(r, Math.Max(g, b));
            p[i] = p[i + 1] = p[i + 2] = method switch
            {
                Method.Luma => Luma(r, g, b),
                Method.Minimum => min,
                Method.Maximum => max,
                Method.Midpoint => (byte)((min + max) / 2),
                Method.Shades => ColourSpaces.ToByte(((r + g + b) / 3f / step + .5f) * step),
                _ => (byte)(r * .2126f + g * .7152f + b * .072f >= level ? 255 : 0)
            };
            if (method == Method.Shades) p[i + 3] = 255;
        }
    }
}
