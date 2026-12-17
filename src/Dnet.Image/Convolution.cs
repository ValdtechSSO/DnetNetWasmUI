// C# adaptation of photon-rs 0.3.3 conv.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image;

/// <summary>Neighbourhood filters on packed RGBA images.</summary>
public static class Convolution
{
    /// <summary>Apply the 3 by 3 box blur, including its border and alpha behaviour.</summary>
    public static void BoxBlur(RgbaImage image) => Apply(image, [1, 1, 1, 1, 1, 1, 1, 1, 1], true);

    // The scalar box blur keeps its sums in whole numbers.
    private static bool BoxRows(ReadOnlySpan<byte> source, Span<byte> target, int stride)
    {
        var hasAlpha = false;
        for (var row = stride; row < source.Length - stride; row += stride)
        {
            for (var pixel = row + 4; pixel < row + stride - 4; pixel += 4)
            {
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
        return hasAlpha;
    }

    private static void RestoreAlpha(RgbaImage image, byte[] target, bool hasAlpha)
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
    }

    private static uint AlphaMask => BitConverter.IsLittleEndian ? 0xff000000u : 0xffu;

    // No filter writes the border. It becomes transparent black, except that the first row and
    // column keep their alpha when Photon's fallback restores the original alpha.
    private static void Border(Span<uint> pixels, int width, uint keep)
    {
        for (var x = 0; x < width; x++) pixels[x] &= keep;
        for (var i = 0; i < pixels.Length; i += width)
        {
            pixels[i] &= keep;
            pixels[i + width - 1] = 0;
        }
        pixels[^width..].Clear();
    }

    /// <summary>Apply the asymmetric noise reduction kernel.</summary>
    public static void NoiseReduction(RgbaImage image) => Apply(image, [0, -1, 7, -1, 5, 9, 0, 7, 9]);

    /// <summary>Sharpen the image.</summary>
    public static void Sharpen(RgbaImage image) => Apply(image, [0, -1, 0, -1, 5, -1, 0, -1, 0]);

    /// <summary>Detect edges using all eight neighbours.</summary>
    public static void EdgeDetection(RgbaImage image) => Apply(image, [-1, -1, -1, -1, 8, -1, -1, -1, -1]);

    /// <summary>Keep interior pixels, applying the usual convolution border rules.</summary>
    public static void Identity(RgbaImage image)
    {
        if (image.Buffer.Length == 0) return;
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        int w = image.Width, h = image.Height;
        uint alpha = AlphaMask;
        // An empty interior also triggers Photon's alpha fallback.
        uint keep = alpha;
        for (var y = 1; y < h - 1 && keep != 0; y++)
            for (var i = y * w + 1; i < (y + 1) * w - 1; i++)
                if ((pixels[i] & alpha) != 0) { keep = 0; break; }
        Border(pixels, w, keep);
    }

    /// <summary>Detect horizontal lines.</summary>
    public static void DetectHorizontalLines(RgbaImage image) => Apply(image, [-1, -1, -1, 2, 2, 2, -1, -1, -1]);

    /// <summary>Detect vertical lines.</summary>
    public static void DetectVerticalLines(RgbaImage image) => Apply(image, [-1, 2, -1, -1, 2, -1, -1, 2, -1]);

    /// <summary>Detect lines at 45 degrees.</summary>
    public static void Detect45DegLines(RgbaImage image) => Apply(image, [-1, -1, 2, -1, 2, -1, 2, -1, -1]);

    /// <summary>Detect lines at 135 degrees.</summary>
    public static void Detect135DegLines(RgbaImage image) => Apply(image, [2, -1, -1, -1, 2, -1, -1, -1, 2]);

    /// <summary>Apply the four-neighbour Laplacian.</summary>
    public static void Laplace(RgbaImage image) => Apply(image, [0, -1, 0, -1, 4, -1, 0, -1, 0]);

    /// <summary>Apply the fractional edge detector.</summary>
    public static void EdgeOne(RgbaImage image) => Apply(image, [0, -2.2f, -0.6f, -0.4f, 2.8f, -0.3f, -0.8f, -1, 2.7f]);

    /// <summary>Apply diagonal embossing.</summary>
    public static void Emboss(RgbaImage image) => Apply(image, [-2, -1, 0, -1, 1, 1, 0, 1, 2]);

    /// <summary>Detect horizontal edges with Sobel.</summary>
    public static void SobelHorizontal(RgbaImage image) => Apply(image, SobelRows);

    /// <summary>Apply the horizontal Prewitt kernel.</summary>
    public static void PrewittHorizontal(RgbaImage image) => Apply(image, [5, -3, -3, 5, 0, -3, 5, -3, -3]);

    /// <summary>Detect vertical edges with Sobel.</summary>
    public static void SobelVertical(RgbaImage image) => Apply(image, SobelColumns);

    private static ReadOnlySpan<float> SobelRows => [-1, -2, -1, 0, 0, 0, 1, 2, 1];
    private static ReadOnlySpan<float> SobelColumns => [-1, 0, 1, -2, 0, 2, -1, 0, 1];

    // Preserve the order of f32 additions, including EdgeOne's nearly zero divisor.
    private static float Divisor(ReadOnlySpan<float> kernel)
    {
        float divisor = 0;
        foreach (var weight in kernel) divisor += weight;
        return divisor == 0 ? 1 : divisor;
    }

    private static void Apply(RgbaImage image, ReadOnlySpan<float> kernel, bool box = false)
    {
        var pixels = image.Buffer;
        if (pixels.Length == 0) return;
        int width = image.Width, height = image.Height, stride = width * 4;
        uint alpha = AlphaMask;
        var hasAlpha = false;
        if (width >= 3 && height >= 3)
        {
            float divisor = Divisor(kernel);
            // A filtered row replaces its source, which the row below still needs. Each strip of
            // source rows is copied, with the row above and the row below it, to row storage
            // borrowed from the image, and is filtered from that copy straight into the image.
            int capacity = Math.Clamp(image.FilterRowLimit / stride, 3, height);
            var window = image.FilterRows(capacity * stride);
            pixels.AsSpan(0, 2 * stride).CopyTo(window);
            for (int first = 1, count; first < height - 1; first += count)
            {
                count = Math.Min(capacity - 2, height - 1 - first);
                var source = window.AsSpan(0, (count + 2) * stride);
                pixels.AsSpan((first + 1) * stride, count * stride).CopyTo(source[(2 * stride)..]);
                var target = pixels.AsSpan((first - 1) * stride, source.Length);
                bool seen = Rows(source, target, kernel, width, divisor, box);
                if (seen && !hasAlpha)
                {
                    // Every output alpha above was zero, and the original alpha was kept in its
                    // place for Photon's fallback. The fallback no longer applies.
                    hasAlpha = true;
                    foreach (ref uint pixel in MemoryMarshal.Cast<byte, uint>(pixels.AsSpan(0, first * stride))) pixel &= ~alpha;
                }
                else if (!hasAlpha)
                    for (var row = stride; row <= count * stride; row += stride)
                        for (var i = row + 7; i < row + stride - 4; i += 4)
                            target[i] = source[i];
                // The last two source rows of this strip are the first two of the next.
                source.Slice(count * stride, 2 * stride).CopyTo(window);
            }
        }
        Border(MemoryMarshal.Cast<byte, uint>(pixels.AsSpan()), width, hasAlpha ? 0 : alpha);
    }

    // Writes the filtered pixels to a zeroed array of the image's size and leaves the image unchanged.
    private static void Filter(RgbaImage image, ReadOnlySpan<float> kernel, byte[] target)
    {
        var hasAlpha = image.Width >= 3 && image.Height >= 3
            && Rows(image.Buffer, target, kernel, image.Width, Divisor(kernel), false);
        RestoreAlpha(image, target, hasAlpha);
    }

    // Filters the interior rows of the source into the same rows of the target, which may be
    // other storage, and reports whether any output alpha is nonzero. Both have at least three rows.
    private static bool Rows(ReadOnlySpan<byte> source, Span<byte> target, ReadOnlySpan<float> kernel, int width,
        float divisor, bool box)
    {
        var stride = width * 4;
        var hasAlpha = false;
        var vectorBytes = 0;
        if (PackedSimd.IsSupported)
        {
            if (divisor is not (1 or 9 or 35)) return ApplyFloat(source, target, kernel, width, divisor);
            // All these fixed kernels have integral coefficients and fit signed 16-bit lanes.
            vectorBytes = (width - 2) / 4 * 16;
            hasAlpha = ApplyInteger(source, target, kernel, stride, vectorBytes, (int)divisor);
        }
        else if (box) return BoxRows(source, target, stride);
        for (var row = stride; row < source.Length - stride; row += stride)
        {
            var end = row + stride - 4;
            for (var i = row + 4 + vectorBytes; i < end; i++)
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
        return hasAlpha;
    }

    private static bool ApplyInteger(ReadOnlySpan<byte> source, Span<byte> target, ReadOnlySpan<float> kernel, int stride, int vectorBytes, int divisor)
    {
        // Sharpen and Laplace share four negative unit neighbours.
        if (divisor == 1 && kernel[4] is 4 or 5)
            return ApplyCross(source, target, stride, vectorBytes, (short)kernel[4]);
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
                    var bytes = MemoryMarshal.Read<Vector128<byte>>(source[(i + offsets[j])..]);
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
                MemoryMarshal.Write(target[i..], in packed);
                seen |= packed;
            }
        }
        return PackedSimd.AnyTrue(seen.AsUInt32() & Vector128.Create(0xff000000u));
    }

    private static bool ApplyCross(ReadOnlySpan<byte> source, Span<byte> target, int stride, int vectorBytes, short centre)
    {
        var seen = Vector128<byte>.Zero;
        var weight = Vector128.Create(centre);
        for (var row = stride; row < source.Length - stride; row += stride)
        for (var i = row + 4; i < row + 4 + vectorBytes; i += 16)
        {
            var top = MemoryMarshal.Read<Vector128<byte>>(source[(i - stride)..]);
            var bottom = MemoryMarshal.Read<Vector128<byte>>(source[(i + stride)..]);
            var left = MemoryMarshal.Read<Vector128<byte>>(source[(i - 4)..]);
            var right = MemoryMarshal.Read<Vector128<byte>>(source[(i + 4)..]);
            var middle = MemoryMarshal.Read<Vector128<byte>>(source[i..]);
            var lo = PackedSimd.ZeroExtendWideningLower(middle).AsInt16() * weight
                - (PackedSimd.ZeroExtendWideningLower(top) + PackedSimd.ZeroExtendWideningLower(bottom)
                + PackedSimd.ZeroExtendWideningLower(left) + PackedSimd.ZeroExtendWideningLower(right)).AsInt16();
            var hi = PackedSimd.ZeroExtendWideningUpper(middle).AsInt16() * weight
                - (PackedSimd.ZeroExtendWideningUpper(top) + PackedSimd.ZeroExtendWideningUpper(bottom)
                + PackedSimd.ZeroExtendWideningUpper(left) + PackedSimd.ZeroExtendWideningUpper(right)).AsInt16();
            var packed = PackedSimd.ConvertNarrowingSaturateUnsigned(lo, hi);
            MemoryMarshal.Write(target[i..], in packed);
            seen |= packed;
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

    private static bool ApplyFloat(ReadOnlySpan<byte> source, Span<byte> target, ReadOnlySpan<float> k, int width, float divisor)
    {
        // EdgeOne must accumulate the original float weights in order. Vectorise
        // across channels instead of reordering the sum or rounding coefficients.
        var pixels = MemoryMarshal.Cast<byte, uint>(source);
        var output = MemoryMarshal.Cast<byte, uint>(target);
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
    public static void SobelGlobal(RgbaImage image)
    {
        var pixels = image.Buffer;
        if (pixels.Length == 0) return;
        // Both gradients read the original pixels. The horizontal one is written to its own
        // array and leaves the image unchanged; the vertical one then replaces the image in place.
        var horizontal = new byte[pixels.Length];
        Filter(image, SobelRows, horizontal);
        Apply(image, SobelColumns);
        for (var i = 0; i < pixels.Length; i++)
        {
            var x = horizontal[i];
            var y = pixels[i];
            pixels[i] = (byte)Math.Min(255, Math.Sqrt(x * x + y * y));
        }
    }

    /// <summary>Blur RGB with three separable box passes, preserving alpha and limiting the radius to the image.</summary>
    public static void GaussianBlur(RgbaImage image, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        if (image.Buffer.Length == 0) return;
        radius = Math.Min(radius, Math.Min(image.Width, image.Height) / 2 - 1);
        // The WASM implementation traps on a one-pixel axis. There is no valid positive radius.
        if (radius <= 0) return;
        var stride = image.Width * 4;
        var diameter = radius * 2 + 1;
        var scale = 1f / diameter;
        var window = image.FilterRows(stride * diameter);
        var sums = image.FilterColumns(stride);
        var pixels = image.Buffer;
        // For integer sigma, boxes_for_gauss selects the same odd width on all three passes.
        // Consume a horizontal row before overwriting any of its source pixels.
        for (var pass = 0; pass < 3; pass++)
        {
            sums.AsSpan(0, stride).Clear();
            for (int y = 0; y < image.Height + radius; y++)
            {
                int incoming = Math.Min(y, image.Height - 1) % diameter * stride;
                if (y < image.Height)
                    BlurRow(pixels, y * stride, window, incoming, radius, stride, scale);
                if (y < radius)
                {
                    var weight = y == 0 ? radius + 1 : 1;
                    for (int i = 0; i < stride; i++) sums[i] += window[incoming + i] * weight;
                    continue;
                }
                int leaving = Math.Max(0, y - 2 * radius) % diameter * stride;
                int output = (y - radius) * stride;
                int start = 0;
                if (PackedSimd.IsSupported)
                {
                    var factor = Vector128.Create(scale);
                    var mask = Vector128.Create(0xff000000u).AsByte();
                    var total = MemoryMarshal.Cast<int, Vector128<int>>(sums.AsSpan());
                    var add = MemoryMarshal.Cast<byte, Vector128<byte>>(window.AsSpan(incoming, stride));
                    var sub = MemoryMarshal.Cast<byte, Vector128<byte>>(window.AsSpan(leaving, stride));
                    var dst = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels.AsSpan(output, stride));
                    for (int j = 0; j < dst.Length; j++)
                    {
                        var lo = BlurPair(total, 4 * j, PackedSimd.ZeroExtendWideningLower(add[j]),
                            PackedSimd.ZeroExtendWideningLower(sub[j]), factor);
                        var hi = BlurPair(total, 4 * j + 2, PackedSimd.ZeroExtendWideningUpper(add[j]),
                            PackedSimd.ZeroExtendWideningUpper(sub[j]), factor);
                        var rgb = PackedSimd.ConvertNarrowingSaturateUnsigned(lo, hi);
                        dst[j] = (rgb & ~mask) | (dst[j] & mask);
                    }
                    start = dst.Length * 16;
                }
                for (int i = start; i < stride; i += 4)
                for (int c = i; c < i + 3; c++)
                {
                    int value = sums[c] + window[incoming + c];
                    pixels[output + c] = (byte)(value * scale);
                    sums[c] = value - window[leaving + c];
                }
            }
        }
    }

    private static Vector128<short> BlurPair(Span<Vector128<int>> sums, int i, Vector128<ushort> add,
        Vector128<ushort> sub, Vector128<float> scale)
    {
        var lo = sums[i] + PackedSimd.ZeroExtendWideningLower(add).AsInt32();
        var hi = sums[i + 1] + PackedSimd.ZeroExtendWideningUpper(add).AsInt32();
        sums[i] = lo - PackedSimd.ZeroExtendWideningLower(sub).AsInt32();
        sums[i + 1] = hi - PackedSimd.ZeroExtendWideningUpper(sub).AsInt32();
        return PackedSimd.ConvertNarrowingSaturateSigned(
            PackedSimd.ConvertToInt32Saturate(PackedSimd.ConvertToSingle(lo) * scale),
            PackedSimd.ConvertToInt32Saturate(PackedSimd.ConvertToSingle(hi) * scale));
    }

    private static void BlurRow(byte[] source, int row, byte[] target, int offset, int radius, int stride, float scale)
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
        if (PackedSimd.IsSupported)
        {
            var input = MemoryMarshal.Cast<byte, uint>(source.AsSpan(row, stride));
            var output = MemoryMarshal.Cast<byte, uint>(target.AsSpan(offset, stride));
            var factor = Vector128.Create(scale);
            var sum = Vector128.Create(red, green, blue, 0);
            var dst = MemoryMarshal.Cast<uint, Vector128<byte>>(output);
            int i = 0;
            while (i < input.Length)
            {
                // In the interior, widen the four entering and leaving
                // pixels together. Each signed difference fits in 16 bits.
                if (i >= radius && i + radius + 4 < input.Length && (i & 3) == 0)
                {
                    var add = MemoryMarshal.Read<Vector128<byte>>(source.AsSpan(row + (i + radius + 1) * 4));
                    var sub = MemoryMarshal.Read<Vector128<byte>>(source.AsSpan(row + (i - radius) * 4));
                    var lo = (PackedSimd.ZeroExtendWideningLower(add) - PackedSimd.ZeroExtendWideningLower(sub)).AsInt16();
                    var hi = (PackedSimd.ZeroExtendWideningUpper(add) - PackedSimd.ZeroExtendWideningUpper(sub)).AsInt16();
                    var b = sum + PackedSimd.SignExtendWideningLower(lo);
                    var c = b + PackedSimd.SignExtendWideningUpper(lo);
                    var d = c + PackedSimd.SignExtendWideningLower(hi);
                    var first = PackedSimd.ConvertNarrowingSaturateSigned(Scale(sum, factor), Scale(b, factor));
                    var second = PackedSimd.ConvertNarrowingSaturateSigned(Scale(c, factor), Scale(d, factor));
                    dst[i >> 2] = PackedSimd.ConvertNarrowingSaturateUnsigned(first, second);
                    sum = d + PackedSimd.SignExtendWideningUpper(hi);
                    i += 4;
                    continue;
                }
                var value = Scale(sum, factor);
                var pair = PackedSimd.ConvertNarrowingSaturateSigned(value, value);
                output[i] = PackedSimd.ConvertNarrowingSaturateUnsigned(pair, pair).AsUInt32().GetElement(0);
                sum += Expand(input[Math.Min(i + radius + 1, input.Length - 1)]) - Expand(input[Math.Max(0, i - radius)]);
                i++;
            }
            return;
        }

        static Vector128<int> Scale(Vector128<int> value, Vector128<float> scale) =>
            PackedSimd.ConvertToInt32Saturate(PackedSimd.ConvertToSingle(value) * scale);

        static Vector128<int> Expand(uint p) => PackedSimd.ZeroExtendWideningLower(
            PackedSimd.ZeroExtendWideningLower(Vector128.Create(p).AsByte())).AsInt32();

        for (var i = row; i < end; i += 4, offset += 4)
        {
            target[offset] = (byte)(red * scale);
            target[offset + 1] = (byte)(green * scale);
            target[offset + 2] = (byte)(blue * scale);
            var add = i + Math.Min((radius + 1) * 4, end - 4 - i);
            var remove = Math.Max(i - radius * 4, row);
            red += source[add] - source[remove];
            green += source[add + 1] - source[remove + 1];
            blue += source[add + 2] - source[remove + 2];
        }
    }
}
