// Adapted from Dnet.Image and photon-rs 0.3.3 monochrome.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Add unsigned channel offsets to the integer RGB mean and preserve alpha.</summary>
    public ImageDocument16 Monochrome(ushort red, ushort green, ushort blue) => TintedMean(new(red, green, blue));

    /// <summary>Replace RGB with the integer channel mean.</summary>
    public ImageDocument16 Grayscale() => TintedMean();

    /// <summary>Set red and green from weighted luma plus the offsets. Keep the original blue and alpha.</summary>
    public ImageDocument16 Sepia() => ProcessFrames(Width, Height, 16, (src, dst) =>
    {
        for (int i = 0; i < src.Length; i += 4)
        {
            int luma = WeightedGrey(src[i], src[i + 1], src[i + 2]);
            dst[i] = ClampSample(luma + 100 * 257);
            dst[i + 1] = ClampSample(luma + 50 * 257);
            dst[i + 2] = src[i + 2];
            dst[i + 3] = src[i + 3];
        }
    });

    private static int WeightedGrey(int r, int g, int b) => (30 * r + 59 * g + 11 * b) / 100;

    /// <summary>Use the 30/59/11 weighted mean of encoded RGB.</summary>
    public ImageDocument16 GrayscaleHumanCorrected() => Grey(GreyMethod.Luma);

    /// <summary>Average the lightest and darkest RGB channels.</summary>
    public ImageDocument16 Desaturate() => Grey(GreyMethod.Midpoint);

    /// <summary>Replace RGB with the minimum channel value.</summary>
    public ImageDocument16 DecomposeMin() => Grey(GreyMethod.Minimum);

    /// <summary>Replace RGB with the maximum channel value.</summary>
    public ImageDocument16 DecomposeMax() => Grey(GreyMethod.Maximum);

    /// <summary>Add the half-step shade offset to the mean and make the result opaque. Accepts 0 through 65,536.</summary>
    public ImageDocument16 GrayscaleShades(int numShades)
    {
        if ((uint)numShades > 65536) throw new ArgumentOutOfRangeException(nameof(numShades));
        return Grey(GreyMethod.Shades, numShades);
    }

    /// <summary>Map weighted intensities at or above the threshold to white and the rest to black.</summary>
    public ImageDocument16 Threshold(ushort threshold) => Grey(GreyMethod.Threshold, threshold);

    private enum GreyMethod { Luma, Midpoint, Minimum, Maximum, Shades, Threshold }

    private ImageDocument16 Grey(GreyMethod method, int level = 0)
    {
        int depth = method is GreyMethod.Minimum or GreyMethod.Maximum or GreyMethod.Threshold ? BitDepth : 16;
        // As in Photon, zero shades subtracts half the range and one shade produces white.
        double shift = level == 1 ? 65535 : 32767.5 / (level - 1);
        return ProcessFrames(Width, Height, depth, (src, dst) =>
        {
            int start = 0;
            if (PackedSimd.IsSupported && method is GreyMethod.Minimum or GreyMethod.Maximum or GreyMethod.Midpoint)
            {
                // Rotate only RGB, so the extrema of the three lanes keep the original alpha.
                var gbr = PairOrder(0x0706010005040302UL);
                var brg = PairOrder(0x0706030201000504UL);
                var input = MemoryMarshal.Cast<ushort, Vector128<byte>>(src);
                var output = MemoryMarshal.Cast<ushort, Vector128<ushort>>(dst);
                for (int j = 0; j < input.Length; j++)
                {
                    var x = input[j].AsUInt16();
                    var y = PackedSimd.Swizzle(input[j], gbr).AsUInt16();
                    var z = PackedSimd.Swizzle(input[j], brg).AsUInt16();
                    var lo = PackedSimd.Min(x, PackedSimd.Min(y, z));
                    var hi = PackedSimd.Max(x, PackedSimd.Max(y, z));
                    // Floor the average without adding two full-range samples directly.
                    output[j] = method == GreyMethod.Minimum ? lo : method == GreyMethod.Maximum ? hi :
                        lo + ((hi - lo) >> 1);
                }
                start = input.Length * 8;
            }
            for (int i = start; i < src.Length; i += 4)
            {
                int r = src[i], g = src[i + 1], b = src[i + 2];
                int value = method switch
                {
                    GreyMethod.Luma => WeightedGrey(r, g, b),
                    GreyMethod.Minimum => Math.Min(r, Math.Min(g, b)),
                    GreyMethod.Maximum => Math.Max(r, Math.Max(g, b)),
                    GreyMethod.Midpoint => (Math.Min(r, Math.Min(g, b)) + Math.Max(r, Math.Max(g, b))) / 2,
                    GreyMethod.Shades => ClampSample((int)((r + g + b) / 3d + shift)),
                    // Photon uses 0.072 for blue here, unlike the duotone gradient.
                    _ => 2126 * r + 7152 * g + 720 * b >= level * 10000 ? 65535 : 0
                };
                dst[i] = dst[i + 1] = dst[i + 2] = (ushort)value;
                dst[i + 3] = method == GreyMethod.Shades ? ushort.MaxValue : src[i + 3];
            }
        });
    }

    /// <summary>Use red as opaque greyscale.</summary>
    public ImageDocument16 RGrayscale() => SingleChannelGrayscale(0);

    /// <summary>Use green as opaque greyscale.</summary>
    public ImageDocument16 GGrayscale() => SingleChannelGrayscale(1);

    /// <summary>Use blue as opaque greyscale.</summary>
    public ImageDocument16 BGrayscale() => SingleChannelGrayscale(2);

    /// <summary>Use channel 0 through 3 (RGBA) as opaque greyscale.</summary>
    public ImageDocument16 SingleChannelGrayscale(int channel)
    {
        if ((uint)channel > 3) throw new ArgumentOutOfRangeException(nameof(channel));
        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            int start = 0;
            if (PackedSimd.IsSupported)
            {
                var order = PairOrder(0x0100010001000100UL + (ulong)channel * 0x0202020202020202UL);
                var alpha = Vector128.Create(0xffff000000000000UL).AsByte();
                var input = MemoryMarshal.Cast<ushort, Vector128<byte>>(src);
                var output = MemoryMarshal.Cast<ushort, Vector128<byte>>(dst);
                for (int j = 0; j < input.Length; j++)
                    output[j] = PackedSimd.Swizzle(input[j], order) | alpha;
                start = input.Length * 8;
            }
            for (int i = start; i < src.Length; i += 4)
            {
                dst[i] = dst[i + 1] = dst[i + 2] = src[i + channel];
                dst[i + 3] = ushort.MaxValue;
            }
        });
    }
}
