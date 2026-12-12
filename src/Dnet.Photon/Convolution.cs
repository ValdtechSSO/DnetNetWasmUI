// C# adaptation of photon-rs 0.3.3 conv.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Photon;

/// <summary>Neighbourhood filters on packed RGBA images.</summary>
public static class Convolution
{
    /// <summary>Apply Photon's 3 by 3 box blur, including its border and alpha behaviour.</summary>
    public static void BoxBlur(PhotonImage image)
    {
        if (PackedSimd.IsSupported)
        {
            Apply(image, [1, 1, 1, 1, 1, 1, 1, 1, 1]);
            return;
        }
        var source = image.Buffer;
        if (source.Length == 0) return;
        var target = new byte[source.Length];
        var stride = image.Width * 4;
        var hasAlpha = false;
        for (var y = 1; y < image.Height - 1; y++)
        {
            for (var x = 1; x < image.Width - 1; x++)
            {
                var pixel = y * stride + x * 4;
                for (var c = 0; c < 4; c++)
                {
                    var top = pixel + c - stride;
                    var mid = pixel + c;
                    var bottom = pixel + c + stride;
                    var sum = source[top - 4] + source[top] + source[top + 4]
                        + source[mid - 4] + source[mid] + source[mid + 4]
                        + source[bottom - 4] + source[bottom] + source[bottom + 4];
                    target[mid] = (byte)(sum / 9);
                }
                hasAlpha |= target[pixel + 3] != 0;
            }
        }

        Finish(image, target, hasAlpha);
    }

    private static void Finish(PhotonImage image, byte[] target, bool hasAlpha)
    {
        var source = image.Buffer;
        var stride = image.Width * 4;
        // Photon restores original alpha except in the final row and column if every output alpha is zero.
        if (!hasAlpha)
            for (var y = 0; y < image.Height - 1; y++)
                for (var x = 0; x < image.Width - 1; x++)
                {
                    var alpha = y * stride + x * 4 + 3;
                    target[alpha] = source[alpha];
                }

        target.CopyTo(source, 0);
    }

    /// <summary>Apply Photon's asymmetric noise reduction kernel.</summary>
    public static void NoiseReduction(PhotonImage image) => Apply(image, [0, -1, 7, -1, 5, 9, 0, 7, 9]);

    /// <summary>Sharpen the image.</summary>
    public static void Sharpen(PhotonImage image) => Apply(image, [0, -1, 0, -1, 5, -1, 0, -1, 0]);

    /// <summary>Detect edges using all eight neighbours.</summary>
    public static void EdgeDetection(PhotonImage image) => Apply(image, [-1, -1, -1, -1, 8, -1, -1, -1, -1]);

    /// <summary>Keep interior pixels, applying the usual convolution border rules.</summary>
    public static void Identity(PhotonImage image)
    {
        if (image.Buffer.Length == 0) return;
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        int w = image.Width, h = image.Height;
        uint alpha = BitConverter.IsLittleEndian ? 0xff000000u : 0xffu;
        // An empty interior also triggers Photon's alpha fallback.
        uint keep = alpha;
        for (var y = 1; y < h - 1 && keep != 0; y++)
            for (var i = y * w + 1; i < (y + 1) * w - 1; i++)
                if ((pixels[i] & alpha) != 0) { keep = 0; break; }
        for (var x = 0; x < w; x++) pixels[x] &= keep;
        for (var i = 0; i < pixels.Length; i += w)
        {
            pixels[i] &= keep;
            pixels[i + w - 1] = 0;
        }
        pixels[^w..].Clear();
    }

    /// <summary>Detect horizontal lines.</summary>
    public static void DetectHorizontalLines(PhotonImage image) => Apply(image, [-1, -1, -1, 2, 2, 2, -1, -1, -1]);

    /// <summary>Detect vertical lines.</summary>
    public static void DetectVerticalLines(PhotonImage image) => Apply(image, [-1, 2, -1, -1, 2, -1, -1, 2, -1]);

    /// <summary>Detect lines at 45 degrees.</summary>
    public static void Detect45DegLines(PhotonImage image) => Apply(image, [-1, -1, 2, -1, 2, -1, 2, -1, -1]);

    /// <summary>Detect lines at 135 degrees.</summary>
    public static void Detect135DegLines(PhotonImage image) => Apply(image, [2, -1, -1, -1, 2, -1, -1, -1, 2]);

    /// <summary>Apply the four-neighbour Laplacian.</summary>
    public static void Laplace(PhotonImage image) => Apply(image, [0, -1, 0, -1, 4, -1, 0, -1, 0]);

    /// <summary>Apply Photon's fractional edge detector.</summary>
    public static void EdgeOne(PhotonImage image) => Apply(image, [0, -2.2f, -0.6f, -0.4f, 2.8f, -0.3f, -0.8f, -1, 2.7f]);

    /// <summary>Apply diagonal embossing.</summary>
    public static void Emboss(PhotonImage image) => Apply(image, [-2, -1, 0, -1, 1, 1, 0, 1, 2]);

    /// <summary>Detect horizontal edges with Sobel.</summary>
    public static void SobelHorizontal(PhotonImage image) => Apply(image, [-1, -2, -1, 0, 0, 0, 1, 2, 1]);

    /// <summary>Apply Photon's horizontal Prewitt kernel.</summary>
    public static void PrewittHorizontal(PhotonImage image) => Apply(image, [5, -3, -3, 5, 0, -3, 5, -3, -3]);

    /// <summary>Detect vertical edges with Sobel.</summary>
    public static void SobelVertical(PhotonImage image) => Apply(image, [-1, 0, 1, -2, 0, 2, -1, 0, 1]);

    private static void Apply(PhotonImage image, ReadOnlySpan<float> kernel)
    {
        var source = image.Buffer;
        if (source.Length == 0) return;
        var target = new byte[source.Length];
        // Preserve the order of f32 additions, including EdgeOne's nearly zero divisor.
        float divisor = 0;
        foreach (var weight in kernel) divisor += weight;
        if (divisor == 0) divisor = 1;
        var stride = image.Width * 4;
        var hasAlpha = false;
        var vectorBytes = 0;
        if (PackedSimd.IsSupported && image.Width >= 3 && image.Height >= 3)
        {
            if (divisor is 1 or 9 or 35)
            {
                // All these fixed kernels have integral coefficients and fit signed 16-bit lanes.
                vectorBytes = (image.Width - 2) / 4 * 16;
                hasAlpha = ApplyInteger(source, target, kernel, stride, vectorBytes, (int)divisor);
            }
            else
            {
                hasAlpha = ApplyFloat(source, target, kernel, image.Width, divisor);
                Finish(image, target, hasAlpha);
                return;
            }
        }
        for (var y = 1; y < image.Height - 1; y++)
        {
            var end = (y + 1) * stride - 4;
            for (var i = y * stride + 4 + vectorBytes; i < end; i++)
            {
                var top = i - stride;
                var bottom = i + stride;
                float sum = source[top - 4] * kernel[0] + source[top] * kernel[1] + source[top + 4] * kernel[2]
                    + source[i - 4] * kernel[3] + source[i] * kernel[4] + source[i + 4] * kernel[5]
                    + source[bottom - 4] * kernel[6] + source[bottom] * kernel[7] + source[bottom + 4] * kernel[8];
                target[i] = (byte)Math.Clamp(sum / divisor, 0f, 255f);
                hasAlpha |= (i & 3) == 3 && target[i] != 0;
            }
        }
        Finish(image, target, hasAlpha);
    }

    private static bool ApplyInteger(byte[] source, byte[] target, ReadOnlySpan<float> kernel, int stride, int vectorBytes, int divisor)
    {
        // Keep only nonzero taps. A vector spans four interior RGBA pixels.
        Span<int> offsets = stackalloc int[9];
        Span<short> weights = stackalloc short[9];
        var count = 0;
        for (var j = 0; j < kernel.Length; j++)
        {
            if (kernel[j] == 0) continue;
            offsets[count] = (j / 3 - 1) * stride + (j % 3 - 1) * 4;
            weights[count++] = (short)kernel[j];
        }
        var reciprocal = Vector128.Create((ushort)(divisor == 9 ? 29128 : 7490));
        var seen = Vector128<byte>.Zero;
        for (var row = stride; row < source.Length - stride; row += stride)
        {
            var end = row + 4 + vectorBytes;
            for (var i = row + 4; i < end; i += 16)
            {
                var low = Vector128<short>.Zero;
                var high = Vector128<short>.Zero;
                for (var j = 0; j < count; j++)
                {
                    var bytes = MemoryMarshal.Read<Vector128<byte>>(source.AsSpan(i + offsets[j]));
                    var weight = Vector128.Create(weights[j]);
                    low += PackedSimd.ZeroExtendWideningLower(bytes).AsInt16() * weight;
                    high += PackedSimd.ZeroExtendWideningUpper(bytes).AsInt16() * weight;
                }
                if (divisor != 1)
                {
                    low = DividePositive(low, reciprocal);
                    high = DividePositive(high, reciprocal);
                }
                var packed = PackedSimd.ConvertNarrowingSaturateUnsigned(low, high);
                MemoryMarshal.Write(target.AsSpan(i), in packed);
                seen |= packed;
            }
        }
        return PackedSimd.AnyTrue(seen.AsUInt32() & Vector128.Create(0xff000000u));
    }

    // Saturation maps negative sums to zero. For BoxBlur (d=9) and NoiseReduction
    // (d=35), ceil(2^18/d)*d exceeds 2^18 by 8 and 6 respectively. Even at the
    // largest possible sum (37*255), the excess cannot change the integer quotient.
    private static Vector128<short> DividePositive(Vector128<short> sums, Vector128<ushort> reciprocal)
    {
        var value = PackedSimd.Max(sums, Vector128<short>.Zero).AsUInt16();
        var lo = PackedSimd.MultiplyWideningLower(value, reciprocal) >> 18;
        var hi = PackedSimd.MultiplyWideningUpper(value, reciprocal) >> 18;
        return PackedSimd.ConvertNarrowingSaturateSigned(lo.AsInt32(), hi.AsInt32());
    }

    private static Vector128<float> Expand(uint rgba)
    {
        var bytes = Vector128.Create(rgba).AsByte();
        return PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningLower(PackedSimd.ZeroExtendWideningLower(bytes)));
    }

    private static bool ApplyFloat(byte[] source, byte[] target, ReadOnlySpan<float> k, int width, float divisor)
    {
        // EdgeOne must accumulate the original float weights in order. Vectorise
        // across channels instead of reordering the sum or rounding coefficients.
        var pixels = MemoryMarshal.Cast<byte, uint>(source.AsSpan());
        var output = MemoryMarshal.Cast<byte, uint>(target.AsSpan());
        var scale = Vector128.Create(divisor);
        var seen = 0u;
        for (var row = width; row < pixels.Length - width; row += width)
        {
            for (var i = row + 1; i < row + width - 1; i++)
            {
                var top = i - width;
                var bottom = i + width;
                var sum = Expand(pixels[top - 1]) * k[0] + Expand(pixels[top]) * k[1] + Expand(pixels[top + 1]) * k[2]
                    + Expand(pixels[i - 1]) * k[3] + Expand(pixels[i]) * k[4] + Expand(pixels[i + 1]) * k[5]
                    + Expand(pixels[bottom - 1]) * k[6] + Expand(pixels[bottom]) * k[7] + Expand(pixels[bottom + 1]) * k[8];
                var values = PackedSimd.ConvertToInt32Saturate(sum / scale);
                var shorts = PackedSimd.ConvertNarrowingSaturateSigned(values, values);
                var result = PackedSimd.ConvertNarrowingSaturateUnsigned(shorts, shorts).AsUInt32();
                seen |= output[i] = PackedSimd.ExtractScalar(result, 0);
            }
        }
        return (seen >> 24) != 0;
    }

    /// <summary>Combine the two clipped Sobel results by magnitude, including alpha.</summary>
    public static void SobelGlobal(PhotonImage image)
    {
        var horizontal = new PhotonImage(image.Pixels, image.Width, image.Height);
        SobelHorizontal(horizontal);
        SobelVertical(image);
        for (var i = 0; i < image.Buffer.Length; i++)
        {
            var x = horizontal.Buffer[i];
            var y = image.Buffer[i];
            image.Buffer[i] = (byte)Math.Min(255, Math.Sqrt(x * x + y * y));
        }
    }

    /// <summary>Blur RGB with three separable box passes, preserving alpha and limiting the radius to the image.</summary>
    public static void GaussianBlur(PhotonImage image, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        if (image.Buffer.Length == 0) return;
        radius = Math.Min(radius, Math.Min(image.Width, image.Height) / 2 - 1);
        // The WASM implementation traps on a one-pixel axis. There is no valid positive radius.
        if (radius <= 0) return;
        var scratch = new byte[image.Buffer.Length];
        var stride = image.Width * 4;
        var scale = 1f / (radius * 2 + 1);
        var sums = new int[stride];
        // For integer sigma, boxes_for_gauss selects the same odd width on all three passes.
        for (var pass = 0; pass < 3; pass++)
        {
            BlurRows(image.Buffer, scratch, radius, stride, scale);
            BlurColumns(scratch, image.Buffer, radius, stride, scale, sums);
        }
    }

    private static void BlurRows(byte[] source, byte[] target, int radius, int stride, float scale)
    {
        for (var row = 0; row < source.Length; row += stride)
        {
            var end = row + stride;
            var red = (radius + 1) * source[row];
            var green = (radius + 1) * source[row + 1];
            var blue = (radius + 1) * source[row + 2];
            for (var j = row + 4; j <= row + radius * 4; j += 4)
            {
                red += source[j];
                green += source[j + 1];
                blue += source[j + 2];
            }
            for (var i = row; i < end; i += 4)
            {
                target[i] = (byte)(red * scale);
                target[i + 1] = (byte)(green * scale);
                target[i + 2] = (byte)(blue * scale);
                var add = i + Math.Min((radius + 1) * 4, end - 4 - i);
                var remove = Math.Max(i - radius * 4, row);
                red += source[add] - source[remove];
                green += source[add + 1] - source[remove + 1];
                blue += source[add + 2] - source[remove + 2];
            }
        }
    }

    private static void BlurColumns(byte[] source, byte[] target, int radius, int stride, float scale, int[] sums)
    {
        // Keep one rolling sum per column so both passes access contiguous memory.
        for (var i = 0; i < stride; i++) sums[i] = (radius + 1) * source[i];
        for (var row = stride; row <= radius * stride; row += stride)
            for (var i = 0; i < stride; i++) sums[i] += source[row + i];

        var last = source.Length - stride;
        for (var row = 0; row <= last; row += stride)
        {
            var add = row + Math.Min((radius + 1) * stride, last - row);
            var remove = Math.Max(row - radius * stride, 0);
            for (var i = 0; i < stride; i += 4)
            {
                target[row + i] = (byte)(sums[i] * scale);
                target[row + i + 1] = (byte)(sums[i + 1] * scale);
                target[row + i + 2] = (byte)(sums[i + 2] * scale);
                sums[i] += source[add + i] - source[remove + i];
                sums[i + 1] += source[add + i + 1] - source[remove + i + 1];
                sums[i + 2] += source[add + i + 2] - source[remove + i + 2];
            }
        }
    }
}
