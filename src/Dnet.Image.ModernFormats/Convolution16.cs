// Adapted from Dnet.Image and photon-rs 0.3.3 conv.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Average the nine straight RGBA neighbours using the convolution border rules.</summary>
    public ImageDocument16 BoxBlur() => Filter([1,1,1, 1,1,1, 1,1,1]);

    /// <summary>Apply the asymmetric noise reduction kernel.</summary>
    public ImageDocument16 NoiseReduction() => Filter([0,-1,7, -1,5,9, 0,7,9]);

    /// <summary>Sharpen using the four axial neighbours.</summary>
    public ImageDocument16 Sharpen() => Axial(5);

    // Laplace and sharpen share the cross stencil. Skip the four corners and the division.
    private ImageDocument16 Axial(int centre) => ProcessFrames(Width, Height, 16, (src, dst) =>
    {
        int stride = Width * 4;
        bool hasAlpha = false;
        for (int y = 1; y < Height - 1; y++)
        {
            int end = (y + 1) * stride - 4;
            int start = y * stride + 4;
            if (PackedSimd.IsSupported && Width >= 4)
            {
                var mid = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src[start..end]);
                int length = mid.Length * 8;
                var left = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src.Slice(start - 4, length));
                var right = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src.Slice(start + 4, length));
                var up = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src.Slice(start - stride, length));
                var down = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src.Slice(start + stride, length));
                var output = MemoryMarshal.Cast<ushort, Vector128<ushort>>(dst[start..end]);
                var factor = Vector128.Create((uint)centre);
                var seen = Vector128<ushort>.Zero;
                for (int j = 0; j < mid.Length; j++)
                {
                    var lo = PackedSimd.ZeroExtendWideningLower(mid[j]) * factor
                        - PackedSimd.ZeroExtendWideningLower(left[j]) - PackedSimd.ZeroExtendWideningLower(right[j])
                        - PackedSimd.ZeroExtendWideningLower(up[j]) - PackedSimd.ZeroExtendWideningLower(down[j]);
                    var hi = PackedSimd.ZeroExtendWideningUpper(mid[j]) * factor
                        - PackedSimd.ZeroExtendWideningUpper(left[j]) - PackedSimd.ZeroExtendWideningUpper(right[j])
                        - PackedSimd.ZeroExtendWideningUpper(up[j]) - PackedSimd.ZeroExtendWideningUpper(down[j]);
                    seen |= output[j] = PackedSimd.ConvertNarrowingSaturateUnsigned(lo.AsInt32(), hi.AsInt32());
                }
                hasAlpha |= PackedSimd.AnyTrue(seen.AsUInt64() & Vector128.Create(0xffff000000000000UL));
                start += length;
            }
            for (int i = start; i < end; i++)
            {
                int value = centre * src[i] - src[i - stride] - src[i - 4] - src[i + 4] - src[i + stride];
                dst[i] = (ushort)Math.Clamp(value, 0, ushort.MaxValue);
                hasAlpha |= (i & 3) == 3 && dst[i] != 0;
            }
        }
        if (!hasAlpha) RestoreAlpha(src, dst);
    });

    /// <summary>Detect edges using all eight neighbours.</summary>
    public ImageDocument16 EdgeDetection() => Filter([-1,-1,-1, -1,8,-1, -1,-1,-1]);

    /// <summary>Keep the interior while applying the border and alpha rules.</summary>
    public ImageDocument16 Identity() => Filter([0,0,0, 0,1,0, 0,0,0]);

    /// <summary>Detect horizontal lines.</summary>
    public ImageDocument16 DetectHorizontalLines() => Filter([-1,-1,-1, 2,2,2, -1,-1,-1]);

    /// <summary>Detect vertical lines.</summary>
    public ImageDocument16 DetectVerticalLines() => Filter([-1,2,-1, -1,2,-1, -1,2,-1]);

    /// <summary>Detect lines at 45 degrees.</summary>
    public ImageDocument16 Detect45DegLines() => Filter([-1,-1,2, -1,2,-1, 2,-1,-1]);

    /// <summary>Detect lines at 135 degrees.</summary>
    public ImageDocument16 Detect135DegLines() => Filter([2,-1,-1, -1,2,-1, -1,-1,2]);

    /// <summary>Apply the four-neighbour Laplacian.</summary>
    public ImageDocument16 Laplace() => Axial(4);

    /// <summary>Apply the fractional edge kernel with exact tenths.</summary>
    public ImageDocument16 EdgeOne() => Filter([0,-22,-6, -4,28,-3, -8,-10,27]);

    /// <summary>Apply the emboss kernel.</summary>
    public ImageDocument16 Emboss() => Filter([-2,-1,0, -1,1,1, 0,1,2]);

    private static ReadOnlySpan<int> Horizontal => [-1,-2,-1, 0,0,0, 1,2,1];
    private static ReadOnlySpan<int> Vertical => [-1,0,1, -2,0,2, -1,0,1];

    /// <summary>Return the positive horizontal Sobel response.</summary>
    public ImageDocument16 SobelHorizontal() => Filter(Horizontal);

    /// <summary>Apply the horizontal Prewitt kernel.</summary>
    public ImageDocument16 PrewittHorizontal() => Filter([5,-3,-3, 5,0,-3, 5,-3,-3]);

    /// <summary>Return the positive vertical Sobel response.</summary>
    public ImageDocument16 SobelVertical() => Filter(Vertical);

    /// <summary>Combine the clipped horizontal and vertical Sobel responses by magnitude, including alpha.</summary>
    public ImageDocument16 SobelGlobal() => ProcessFrames(Width, Height, 16,
        (src, dst) => SobelBand(src, dst, Width, Height, -1));

    // A nonnegative mask describes alpha across the entire frame. With the
    // mask known, the output can start two rows before the input in the same
    // buffer. Row y then replaces y-2, which no later response will read.
    // Unknown masks require disjoint spans for the final alpha pass.
    internal static void SobelBand(ReadOnlySpan<ushort> src, Span<ushort> dst, int width, int height, int mask)
    {
        int stride = width * 4;
        dst[..stride].Clear();
        if (height == 1) return;
        FinishRow(src, dst, 0, stride, mask);
        bool horizontalAlpha = false, verticalAlpha = false;
#if !IMAGE_SCALAR_REFERENCE
        if (PackedSimd.IsSupported && width >= 3)
        {
            var input = MemoryMarshal.Cast<ushort, ulong>(src);
            var output = MemoryMarshal.Cast<ushort, ulong>(dst);
            var seenH = Vector128<int>.Zero;
            var seenV = Vector128<int>.Zero;
            for (int y = 1; y < height - 1; y++)
            {
                // Separable Sobel. Keep the two columns shared with the next
                // pixel in registers and widen only the incoming column.
                int first = y * width;
                var top = Expand(input[first - width]);
                var bottom = Expand(input[first + width]);
                var leftDiff = bottom - top;
                var leftSum = top + bottom + (Expand(input[first]) << 1);
                top = Expand(input[first - width + 1]);
                bottom = Expand(input[first + width + 1]);
                var centreDiff = bottom - top;
                var centreSum = top + bottom + (Expand(input[first + 1]) << 1);
                for (int i = first + 1; i < first + width - 1; i++)
                {
                    top = Expand(input[i - width + 1]);
                    bottom = Expand(input[i + width + 1]);
                    var rightDiff = bottom - top;
                    var rightSum = top + bottom + (Expand(input[i + 1]) << 1);
                    var h = Clip(leftDiff + (centreDiff << 1) + rightDiff);
                    var v = Clip(rightSum - leftSum);
                    leftDiff = centreDiff;
                    centreDiff = rightDiff;
                    leftSum = centreSum;
                    centreSum = rightSum;
                    seenH |= h;
                    seenV |= v;
                    // Keep both squares and the square root in binary64, even at full range.
                    var lo = Pair(h, v);
                    var hi = Pair(Vector128.Create(h.AsUInt64().GetElement(1), 0UL).AsInt32(),
                        Vector128.Create(v.AsUInt64().GetElement(1), 0UL).AsInt32());
                    var result = Vector128.Create(lo, hi).AsInt32();
                    output[i] = PackedSimd.ConvertNarrowingSaturateUnsigned(result, result).AsUInt64().GetElement(0);
                }
                FinishRow(src, dst, y, stride, mask);
            }
            horizontalAlpha = seenH.GetElement(3) != 0;
            verticalAlpha = seenV.GetElement(3) != 0;
        }
        else
#endif
        {
            for (int y = 1; y < height - 1; y++)
            {
                int end = (y + 1) * stride - 4;
                for (int i = y * stride + 4; i < end; i++)
                {
                    int diagonal = src[i + stride + 4] - src[i - stride - 4];
                    int opposite = src[i + stride - 4] - src[i - stride + 4];
                    int h = Math.Clamp(diagonal + opposite + 2 * (src[i + stride] - src[i - stride]), 0, 65535);
                    int v = Math.Clamp(diagonal - opposite + 2 * (src[i + 4] - src[i - 4]), 0, 65535);
                    dst[i] = Magnitude(h, v);
                    if ((i & 3) == 3)
                    {
                        horizontalAlpha |= h != 0;
                        verticalAlpha |= v != 0;
                    }
                }
                FinishRow(src, dst, y, stride, mask);
            }
        }
        dst[^stride..].Clear();
        if (mask >= 0 || (horizontalAlpha && verticalAlpha)) return;
        for (int y = 0; y < height - 1; y++)
            RestoreAlpha(src, dst, y, stride, horizontalAlpha || verticalAlpha);

        static void FinishRow(ReadOnlySpan<ushort> src, Span<ushort> dst, int y, int stride, int mask)
        {
            dst.Slice(y * stride, 4).Clear();
            dst.Slice((y + 1) * stride - 4, 4).Clear();
            if (mask is >= 0 and < 3) RestoreAlpha(src, dst, y, stride, mask != 0);
        }

        // If a pass had zero alpha response everywhere it restores the original
        // alpha. The stored magnitude contains the other response exactly.
        static void RestoreAlpha(ReadOnlySpan<ushort> src, Span<ushort> dst, int y, int stride, bool oneAxis)
        {
            for (int i = y * stride + 3; i < (y + 1) * stride - 4; i += 4)
                dst[i] = Magnitude(src[i], oneAxis ? dst[i] : src[i]);
        }

        static ushort Magnitude(double h, double v) => (ushort)Math.Min(65535, Math.Sqrt(h * h + v * v));
    }

    private static Vector128<int> Expand(ulong pixel) =>
        PackedSimd.ZeroExtendWideningLower(Vector128.Create(pixel, 0UL).AsUInt16()).AsInt32();

    private static Vector128<int> Clip(Vector128<int> v) =>
        PackedSimd.Min(PackedSimd.Max(v, Vector128<int>.Zero), Vector128.Create(65535));

    private static ulong Pair(Vector128<int> h, Vector128<int> v)
    {
        var a = PackedSimd.ConvertToDoubleLower(h);
        var b = PackedSimd.ConvertToDoubleLower(v);
        return PackedSimd.ConvertToInt32Saturate(PackedSimd.Sqrt(a * a + b * b)).AsUInt64().GetElement(0);
    }

    private ImageDocument16 Filter(ReadOnlySpan<int> kernel)
    {
        // Copy only the nine coefficients, once per document, for the frame callback.
        var coefficients = kernel.ToArray();
        return ProcessFrames(Width, Height, 16, (src, dst) => Convolve(src, dst, coefficients));
    }

    private void Convolve(ReadOnlySpan<ushort> src, Span<ushort> dst, ReadOnlySpan<int> k)
    {
        int divisor = 0;
        foreach (int value in k) divisor += value;
        if (divisor == 0) divisor = 1;
        int stride = Width * 4;
        bool hasAlpha = false;
        for (int y = 1; y < Height - 1; y++)
        {
            int end = (y + 1) * stride - 4;
            for (int i = y * stride + 4; i < end; i++)
            {
                int top = i - stride, bottom = i + stride;
                // Even the largest sum of absolute weights (108) fits Int32 at full range.
                int sum = src[top - 4] * k[0] + src[top] * k[1] + src[top + 4] * k[2]
                    + src[i - 4] * k[3] + src[i] * k[4] + src[i + 4] * k[5]
                    + src[bottom - 4] * k[6] + src[bottom] * k[7] + src[bottom + 4] * k[8];
                dst[i] = (ushort)Math.Clamp(sum / divisor, 0, ushort.MaxValue);
                hasAlpha |= (i & 3) == 3 && dst[i] != 0;
            }
        }
        if (!hasAlpha) RestoreAlpha(src, dst);
    }

    private void RestoreAlpha(ReadOnlySpan<ushort> src, Span<ushort> dst)
    {
        // Photon restores alpha up to, but excluding, the final row and column.
        int stride = Width * 4;
        for (int y = 0; y < Height - 1; y++)
            for (int i = y * stride + 3; i < (y + 1) * stride - 4; i += 4)
                dst[i] = src[i];
    }

    /// <summary>Use three separable box passes with clamped edges, preserving the original alpha.</summary>
    public ImageDocument16 GaussianBlur(int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        radius = Math.Min(radius, Math.Min(Width, Height) / 2 - 1);
        if (radius <= 0) return this;
        ValidateSize(Width, Height);
        int stride = Width * 4;
        int divisor = 2 * radius + 1;
        // A rolling window of horizontally blurred rows suffices. The incoming
        // row is always read before its destination is overwritten, even in-place.
        var window = new ushort[stride * divisor];
        var sums = new int[stride];
        return ProcessFrames(Width, Height, 16, (src, dst) =>
            BlurBand(src, dst, Width, Height, radius, window, sums));
    }

    internal static void BlurBand(ReadOnlySpan<ushort> src, Span<ushort> dst, int width, int height,
        int radius, ushort[] window, int[] sums)
    {
        int stride = width * 4;
        int divisor = 2 * radius + 1;
        // Exact floor(sum / divisor) for a 16-bit mean. Rounding the reciprocal
        // up adds less than 2^-17 to the quotient for non-negative Int32 sums,
        // smaller than the minimum gap 1/divisor. The product fits UInt64.
        ulong reciprocal = ((1UL << 48) + (uint)divisor - 1) / (uint)divisor;
        for (int pass = 0; pass < 3; pass++)
        {
            ReadOnlySpan<ushort> input = pass == 0 ? src : dst;
            Array.Clear(sums);
            for (int row = 0; row < height + radius; row++)
            {
                int incoming = Math.Min(height - 1, row) % divisor * stride;
                if (row < height)
                {
                    int first = row * stride, last = first + stride - 4;
                    int red = (radius + 1) * input[first];
                    int green = (radius + 1) * input[first + 1];
                    int blue = (radius + 1) * input[first + 2];
                    for (int i = first + 4; i <= first + radius * 4; i += 4)
                    {
                        red += input[i];
                        green += input[i + 1];
                        blue += input[i + 2];
                    }
                    int target = incoming;
                    for (int p = first; p <= last; p += 4, target += 4)
                    {
                        window[target] = (ushort)((uint)red * reciprocal >> 48);
                        window[target + 1] = (ushort)((uint)green * reciprocal >> 48);
                        window[target + 2] = (ushort)((uint)blue * reciprocal >> 48);
                        int add = Math.Min(last, p + 4 * (radius + 1)), subtract = Math.Max(first, p - 4 * radius);
                        red += input[add] - input[subtract];
                        green += input[add + 1] - input[subtract + 1];
                        blue += input[add + 2] - input[subtract + 2];
                    }
                }
                if (row < radius)
                {
                    int weight = row == 0 ? radius + 1 : 1;
                    for (int i = 0; i < stride; i++) sums[i] += weight * window[incoming + i];
                    continue;
                }
                int leaving = Math.Max(0, row - 2 * radius) % divisor * stride;
                int output = (row - radius) * stride;
                // For d <= 255 each sum fits exactly in binary32. A noninteger
                // mean is at least 1/d from the next integer, more than half
                // an ulp below 65536. Truncation therefore equals integer division.
                int start = 0;
#if !IMAGE_SCALAR_REFERENCE
                if (PackedSimd.IsSupported && divisor <= 255)
                {
                    var div = Vector128.Create((float)divisor);
                    var total = MemoryMarshal.Cast<int, Vector128<int>>(sums.AsSpan());
                    var add = MemoryMarshal.Cast<ushort, Vector128<ushort>>(window.AsSpan(incoming, stride));
                    var sub = MemoryMarshal.Cast<ushort, Vector128<ushort>>(window.AsSpan(leaving, stride));
                    var write = MemoryMarshal.Cast<ushort, Vector128<ushort>>(dst.Slice(output, stride));
                    var original = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src.Slice(output, stride));
                    var alpha = Vector128.Create(0xffff000000000000UL).AsUInt16();
                    for (int j = 0; j < add.Length; j++)
                    {
                        var lo = total[2 * j] + PackedSimd.ZeroExtendWideningLower(add[j]).AsInt32();
                        var hi = total[2 * j + 1] + PackedSimd.ZeroExtendWideningUpper(add[j]).AsInt32();
                        total[2 * j] = lo - PackedSimd.ZeroExtendWideningLower(sub[j]).AsInt32();
                        total[2 * j + 1] = hi - PackedSimd.ZeroExtendWideningUpper(sub[j]).AsInt32();
                        var rgb = PackedSimd.ConvertNarrowingSaturateUnsigned(
                            PackedSimd.ConvertToInt32Saturate(PackedSimd.ConvertToSingle(lo) / div),
                            PackedSimd.ConvertToInt32Saturate(PackedSimd.ConvertToSingle(hi) / div));
                        write[j] = (rgb & ~alpha) | (original[j] & alpha);
                    }
                    start = add.Length * 8;
                }
#endif
                for (int i = start; i < stride; i += 4)
                {
                    int r = sums[i] + window[incoming + i];
                    int g = sums[i + 1] + window[incoming + i + 1];
                    int b = sums[i + 2] + window[incoming + i + 2];
                    dst[output + i] = (ushort)((uint)r * reciprocal >> 48);
                    dst[output + i + 1] = (ushort)((uint)g * reciprocal >> 48);
                    dst[output + i + 2] = (ushort)((uint)b * reciprocal >> 48);
                    if (pass == 0) dst[output + i + 3] = src[output + i + 3];
                    sums[i] = r - window[leaving + i];
                    sums[i + 1] = g - window[leaving + i + 1];
                    sums[i + 2] = b - window[leaving + i + 2];
                }
            }
        }
    }
}
