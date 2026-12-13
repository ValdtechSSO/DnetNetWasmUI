// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1Simd
{
    public static bool IsSupported => AdvSimd.Arm64.IsSupported || Sse41.IsSupported;

    // pmuldq multiplies the lanes 0 and 2: the lanes 0 and 1 (or 2 and 3) are first duplicated into the lanes 0 to 3
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplyWideningLower(Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningLower(left.GetLower(), right.GetLower());

        return Sse41.Multiply(Sse2.Shuffle(left, 0x50), Sse2.Shuffle(right, 0x50));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplyWideningUpper(Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpper(left, right);

        return Sse41.Multiply(Sse2.Shuffle(left, 0xFA), Sse2.Shuffle(right, 0xFA));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplyWideningLowerAndAdd(Vector128<long> addend, Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningLowerAndAdd(addend, left.GetLower(), right.GetLower());

        return addend + MultiplyWideningLower(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplyWideningUpperAndAdd(Vector128<long> addend, Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpperAndAdd(addend, left, right);

        return addend + MultiplyWideningUpper(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplyWideningLowerAndSubtract(Vector128<long> minuend, Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningLowerAndSubtract(minuend, left.GetLower(), right.GetLower());

        return minuend - MultiplyWideningLower(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplyWideningUpperAndSubtract(Vector128<long> minuend, Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpperAndSubtract(minuend, left, right);

        return minuend - MultiplyWideningUpper(left, right);
    }

    // pmuldq multiplies the lanes 0 and 2, and the lanes 1 and 3 once shifted into them
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> AddSquaresWidening(Vector128<long> addend, Vector128<int> value)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpperAndAdd(AdvSimd.MultiplyWideningLowerAndAdd(addend, value.GetLower(), value.GetLower()), value, value);

        var odd = Sse2.ShiftRightLogical(value.AsInt64(), 32).AsInt32();
        return addend + Sse41.Multiply(value, value) + Sse41.Multiply(odd, odd);
    }

    // pmuldq multiplies the lanes 0 and 2: with a broadcast factor, no lane needs to be moved, and the other lanes are
    // shifted into the lanes 0 and 2 once for every factor
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplySplitFirst(Vector128<int> value, Vector128<int> factor)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningLower(value.GetLower(), factor.GetLower());

        return Sse41.Multiply(value, factor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplySplitSecond(Vector128<int> value, Vector128<int> factor)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpper(value, factor);

        return Sse41.Multiply(Sse2.ShiftRightLogical(value.AsInt64(), 32).AsInt32(), factor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplySplitFirstAndAdd(Vector128<long> addend, Vector128<int> value, Vector128<int> factor)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningLowerAndAdd(addend, value.GetLower(), factor.GetLower());

        return addend + MultiplySplitFirst(value, factor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplySplitSecondAndAdd(Vector128<long> addend, Vector128<int> value, Vector128<int> factor)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpperAndAdd(addend, value, factor);

        return addend + MultiplySplitSecond(value, factor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplySplitFirstAndSubtract(Vector128<long> minuend, Vector128<int> value, Vector128<int> factor)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningLowerAndSubtract(minuend, value.GetLower(), factor.GetLower());

        return minuend - MultiplySplitFirst(value, factor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<long> MultiplySplitSecondAndSubtract(Vector128<long> minuend, Vector128<int> value, Vector128<int> factor)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpperAndSubtract(minuend, value, factor);

        return minuend - MultiplySplitSecond(value, factor);
    }

    // The lanes 1 and 3 are the upper halves of the 64-bit lanes of second shifted left by 20 bits: their bits 12 to 43
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> RoundNarrow12Split(Vector128<long> first, Vector128<long> second)
    {
        if (AdvSimd.Arm64.IsSupported)
            return RoundNarrow12(first, second);

        var rounding = Vector128.Create(1L << 11);
        return Sse41.Blend(Vector128.ShiftRightLogical(first + rounding, 12).AsInt16(), Vector128.ShiftLeft(second + rounding, 20).AsInt16(), 0xCC).AsInt32();
    }

    // The 32 bits that the narrowing keeps are the bits 12 to 43 of the rounded value: a logical shift gives them too, and
    // x64 has no arithmetic shift of 64-bit lanes before AVX-512
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> RoundNarrow12(Vector128<long> low, Vector128<long> high)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.ExtractNarrowingUpper(AdvSimd.ExtractNarrowingLower(AdvSimd.ShiftRightArithmeticRounded(low, 12)), AdvSimd.ShiftRightArithmeticRounded(high, 12));

        var rounding = Vector128.Create(1L << 11);
        return Vector128.Narrow(Vector128.ShiftRightLogical(low + rounding, 12), Vector128.ShiftRightLogical(high + rounding, 12));
    }

    // Without a rounding shift: the shifted value plus the last bit that the shift drops, which cannot overflow
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> ShiftRightArithmeticRounded(Vector128<int> value, int shift)
    {
        if (AdvSimd.Arm64.IsSupported)
        {
            switch (shift)
            {
                case 1:
                    return AdvSimd.ShiftRightArithmeticRounded(value, 1);
                case 2:
                    return AdvSimd.ShiftRightArithmeticRounded(value, 2);
                case 4:
                    return AdvSimd.ShiftRightArithmeticRounded(value, 4);
            }
        }

        return (value >> shift) + ((value >> (shift - 1)) & Vector128<int>.One);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> AddSaturate(Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.AddSaturate(left, right);

        return Vector128.AddSaturate(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> SubtractSaturate(Vector128<int> left, Vector128<int> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.SubtractSaturate(left, right);

        return Vector128.SubtractSaturate(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> UnzipEven(Vector128<int> first, Vector128<int> second)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.UnzipEven(first, second);

        return Sse.Shuffle(first.AsSingle(), second.AsSingle(), 0b10_00_10_00).AsInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> UnzipOdd(Vector128<int> first, Vector128<int> second)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.UnzipOdd(first, second);

        return Sse.Shuffle(first.AsSingle(), second.AsSingle(), 0b11_01_11_01).AsInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> ZipLow(Vector128<int> first, Vector128<int> second)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.ZipLow(first, second);

        return Sse2.UnpackLow(first, second);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> ZipHigh(Vector128<int> first, Vector128<int> second)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.ZipHigh(first, second);

        return Sse2.UnpackHigh(first, second);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Transpose(Vector128<int> v0, Vector128<int> v1, Vector128<int> v2, Vector128<int> v3, out Vector128<int> r0, out Vector128<int> r1, out Vector128<int> r2, out Vector128<int> r3)
    {
        if (AdvSimd.Arm64.IsSupported)
        {
            var t0 = AdvSimd.Arm64.TransposeEven(v0, v1).AsInt64();
            var t1 = AdvSimd.Arm64.TransposeOdd(v0, v1).AsInt64();
            var t2 = AdvSimd.Arm64.TransposeEven(v2, v3).AsInt64();
            var t3 = AdvSimd.Arm64.TransposeOdd(v2, v3).AsInt64();
            r0 = AdvSimd.Arm64.TransposeEven(t0, t2).AsInt32();
            r1 = AdvSimd.Arm64.TransposeEven(t1, t3).AsInt32();
            r2 = AdvSimd.Arm64.TransposeOdd(t0, t2).AsInt32();
            r3 = AdvSimd.Arm64.TransposeOdd(t1, t3).AsInt32();
        }
        else
        {
            var t0 = Sse2.UnpackLow(v0, v1).AsInt64();
            var t1 = Sse2.UnpackLow(v2, v3).AsInt64();
            var t2 = Sse2.UnpackHigh(v0, v1).AsInt64();
            var t3 = Sse2.UnpackHigh(v2, v3).AsInt64();
            r0 = Sse2.UnpackLow(t0, t1).AsInt32();
            r1 = Sse2.UnpackHigh(t0, t1).AsInt32();
            r2 = Sse2.UnpackLow(t2, t3).AsInt32();
            r3 = Sse2.UnpackHigh(t2, t3).AsInt32();
        }
    }

    // pmullw and pmulhw give the low and the high 16 bits of the products, which the unpacking joins
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> MultiplyWideningLower(Vector128<short> left, Vector128<short> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningLower(left.GetLower(), right.GetLower());

        return Sse2.UnpackLow(Sse2.MultiplyLow(left, right), Sse2.MultiplyHigh(left, right)).AsInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> MultiplyWideningUpper(Vector128<short> left, Vector128<short> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.MultiplyWideningUpper(left, right);

        return Sse2.UnpackHigh(Sse2.MultiplyLow(left, right), Sse2.MultiplyHigh(left, right)).AsInt32();
    }

    // pmaddwd adds the products of the pairs of lanes
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DotProduct(Vector128<short> left, Vector128<short> right)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.AddAcross(AdvSimd.MultiplyWideningUpperAndAdd(AdvSimd.MultiplyWideningLower(left.GetLower(), right.GetLower()), left, right)).ToScalar();

        return Vector128.Sum(Sse2.MultiplyAddAdjacent(left, right));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static short AddAcross(Vector128<short> value)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.AddAcross(value).ToScalar();

        return Vector128.Sum(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int AddAcross(Vector128<int> value)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.AddAcross(value).ToScalar();

        return Vector128.Sum(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<short> AddPairwise(Vector128<short> value)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.AddPairwise(value, Vector128<short>.Zero);

        return Ssse3.HorizontalAdd(value, Vector128<short>.Zero);
    }

    // pmaddwd multiplies the signed 16-bit lanes by ones and adds the pairs of products: the lanes are not negative as
    // signed values, so the products are the lanes
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> AddPairwiseWidening(Vector128<ushort> value)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.AddPairwiseWidening(value).AsInt32();

        return Sse2.MultiplyAddAdjacent(value.AsInt16(), Vector128<short>.One);
    }

    // palignr shifts the concatenation of its operands right by a number of bytes, an immediate
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<short> ExtractVector128(Vector128<short> upper, Vector128<short> lower, [ConstantExpected(Max = (byte)7)] byte index)
    {
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.ExtractVector128(upper, lower, index);

        return index switch
        {
            0 => upper,
            1 => Ssse3.AlignRight(lower, upper, 2),
            2 => Ssse3.AlignRight(lower, upper, 4),
            3 => Ssse3.AlignRight(lower, upper, 6),
            4 => Ssse3.AlignRight(lower, upper, 8),
            5 => Ssse3.AlignRight(lower, upper, 10),
            6 => Ssse3.AlignRight(lower, upper, 12),
            _ => Ssse3.AlignRight(lower, upper, 14),
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void LoadTransposed(ReadOnlySpan<ushort> samples, int first, int lineStep, Span<Vector128<int>> columns)
    {
        var r0 = Vector128.Create(samples.Slice(first, 8));
        var r1 = Vector128.Create(samples.Slice(first + lineStep, 8));
        var r2 = Vector128.Create(samples.Slice(first + (2 * lineStep), 8));
        var r3 = Vector128.Create(samples.Slice(first + (3 * lineStep), 8));
        if (AdvSimd.Arm64.IsSupported)
        {
            var t0 = AdvSimd.Arm64.TransposeEven(r0, r1).AsUInt32();
            var t1 = AdvSimd.Arm64.TransposeOdd(r0, r1).AsUInt32();
            var t2 = AdvSimd.Arm64.TransposeEven(r2, r3).AsUInt32();
            var t3 = AdvSimd.Arm64.TransposeOdd(r2, r3).AsUInt32();

            // Columns 0 and 4, 2 and 6, 1 and 5, 3 and 7
            var u0 = AdvSimd.Arm64.TransposeEven(t0, t2).AsUInt16();
            var u1 = AdvSimd.Arm64.TransposeOdd(t0, t2).AsUInt16();
            var u2 = AdvSimd.Arm64.TransposeEven(t1, t3).AsUInt16();
            var u3 = AdvSimd.Arm64.TransposeOdd(t1, t3).AsUInt16();
            columns[0] = Vector128.WidenLower(u0).AsInt32();
            columns[4] = Vector128.WidenUpper(u0).AsInt32();
            columns[2] = Vector128.WidenLower(u1).AsInt32();
            columns[6] = Vector128.WidenUpper(u1).AsInt32();
            columns[1] = Vector128.WidenLower(u2).AsInt32();
            columns[5] = Vector128.WidenUpper(u2).AsInt32();
            columns[3] = Vector128.WidenLower(u3).AsInt32();
            columns[7] = Vector128.WidenUpper(u3).AsInt32();
            return;
        }

        Transpose(
            Vector128.WidenLower(r0).AsInt32(),
            Vector128.WidenLower(r1).AsInt32(),
            Vector128.WidenLower(r2).AsInt32(),
            Vector128.WidenLower(r3).AsInt32(),
            out columns[0],
            out columns[1],
            out columns[2],
            out columns[3]);
        Transpose(
            Vector128.WidenUpper(r0).AsInt32(),
            Vector128.WidenUpper(r1).AsInt32(),
            Vector128.WidenUpper(r2).AsInt32(),
            Vector128.WidenUpper(r3).AsInt32(),
            out columns[4],
            out columns[5],
            out columns[6],
            out columns[7]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StoreTransposed(Span<ushort> samples, int first, int lineStep, ReadOnlySpan<Vector128<int>> columns)
    {
        if (AdvSimd.Arm64.IsSupported)
        {
            var u0 = Vector128.Narrow(columns[0].AsUInt32(), columns[4].AsUInt32()).AsUInt32();
            var u1 = Vector128.Narrow(columns[2].AsUInt32(), columns[6].AsUInt32()).AsUInt32();
            var u2 = Vector128.Narrow(columns[1].AsUInt32(), columns[5].AsUInt32()).AsUInt32();
            var u3 = Vector128.Narrow(columns[3].AsUInt32(), columns[7].AsUInt32()).AsUInt32();
            var t0 = AdvSimd.Arm64.TransposeEven(u0, u1).AsUInt16();
            var t2 = AdvSimd.Arm64.TransposeOdd(u0, u1).AsUInt16();
            var t1 = AdvSimd.Arm64.TransposeEven(u2, u3).AsUInt16();
            var t3 = AdvSimd.Arm64.TransposeOdd(u2, u3).AsUInt16();
            AdvSimd.Arm64.TransposeEven(t0, t1).CopyTo(samples.Slice(first, 8));
            AdvSimd.Arm64.TransposeOdd(t0, t1).CopyTo(samples.Slice(first + lineStep, 8));
            AdvSimd.Arm64.TransposeEven(t2, t3).CopyTo(samples.Slice(first + (2 * lineStep), 8));
            AdvSimd.Arm64.TransposeOdd(t2, t3).CopyTo(samples.Slice(first + (3 * lineStep), 8));
            return;
        }

        Transpose(columns[0], columns[1], columns[2], columns[3], out var low0, out var low1, out var low2, out var low3);
        Transpose(columns[4], columns[5], columns[6], columns[7], out var high0, out var high1, out var high2, out var high3);
        Vector128.Narrow(low0.AsUInt32(), high0.AsUInt32()).CopyTo(samples.Slice(first, 8));
        Vector128.Narrow(low1.AsUInt32(), high1.AsUInt32()).CopyTo(samples.Slice(first + lineStep, 8));
        Vector128.Narrow(low2.AsUInt32(), high2.AsUInt32()).CopyTo(samples.Slice(first + (2 * lineStep), 8));
        Vector128.Narrow(low3.AsUInt32(), high3.AsUInt32()).CopyTo(samples.Slice(first + (3 * lineStep), 8));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void LoadTransposed8(ReadOnlySpan<ushort> samples, int first, int lineStep, Span<Vector128<short>> columns)
    {
        Transpose(
            Vector128.Create(samples.Slice(first, 8)).AsInt16(),
            Vector128.Create(samples.Slice(first + lineStep, 8)).AsInt16(),
            Vector128.Create(samples.Slice(first + (2 * lineStep), 8)).AsInt16(),
            Vector128.Create(samples.Slice(first + (3 * lineStep), 8)).AsInt16(),
            Vector128.Create(samples.Slice(first + (4 * lineStep), 8)).AsInt16(),
            Vector128.Create(samples.Slice(first + (5 * lineStep), 8)).AsInt16(),
            Vector128.Create(samples.Slice(first + (6 * lineStep), 8)).AsInt16(),
            Vector128.Create(samples.Slice(first + (7 * lineStep), 8)).AsInt16(),
            out columns[0],
            out columns[1],
            out columns[2],
            out columns[3],
            out columns[4],
            out columns[5],
            out columns[6],
            out columns[7]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StoreTransposed8(Span<ushort> samples, int first, int lineStep, ReadOnlySpan<Vector128<short>> columns)
    {
        Transpose(columns[0], columns[1], columns[2], columns[3], columns[4], columns[5], columns[6], columns[7], out var r0, out var r1, out var r2, out var r3, out var r4, out var r5, out var r6, out var r7);
        r0.AsUInt16().CopyTo(samples.Slice(first, 8));
        r1.AsUInt16().CopyTo(samples.Slice(first + lineStep, 8));
        r2.AsUInt16().CopyTo(samples.Slice(first + (2 * lineStep), 8));
        r3.AsUInt16().CopyTo(samples.Slice(first + (3 * lineStep), 8));
        r4.AsUInt16().CopyTo(samples.Slice(first + (4 * lineStep), 8));
        r5.AsUInt16().CopyTo(samples.Slice(first + (5 * lineStep), 8));
        r6.AsUInt16().CopyTo(samples.Slice(first + (6 * lineStep), 8));
        r7.AsUInt16().CopyTo(samples.Slice(first + (7 * lineStep), 8));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Transpose(Vector128<short> v0, Vector128<short> v1, Vector128<short> v2, Vector128<short> v3, Vector128<short> v4, Vector128<short> v5, Vector128<short> v6, Vector128<short> v7, out Vector128<short> r0, out Vector128<short> r1, out Vector128<short> r2, out Vector128<short> r3, out Vector128<short> r4, out Vector128<short> r5, out Vector128<short> r6, out Vector128<short> r7)
    {
        if (AdvSimd.Arm64.IsSupported)
        {
            // The pairs of rows, then the pairs of pairs, then the halves: t0 holds the even lanes of rows 0 and 1, u0 the
            // lanes 0 and 4 of rows 0 to 3
            var t0 = AdvSimd.Arm64.TransposeEven(v0, v1).AsInt32();
            var t1 = AdvSimd.Arm64.TransposeOdd(v0, v1).AsInt32();
            var t2 = AdvSimd.Arm64.TransposeEven(v2, v3).AsInt32();
            var t3 = AdvSimd.Arm64.TransposeOdd(v2, v3).AsInt32();
            var t4 = AdvSimd.Arm64.TransposeEven(v4, v5).AsInt32();
            var t5 = AdvSimd.Arm64.TransposeOdd(v4, v5).AsInt32();
            var t6 = AdvSimd.Arm64.TransposeEven(v6, v7).AsInt32();
            var t7 = AdvSimd.Arm64.TransposeOdd(v6, v7).AsInt32();
            var u0 = AdvSimd.Arm64.TransposeEven(t0, t2).AsInt64();
            var u2 = AdvSimd.Arm64.TransposeOdd(t0, t2).AsInt64();
            var u1 = AdvSimd.Arm64.TransposeEven(t1, t3).AsInt64();
            var u3 = AdvSimd.Arm64.TransposeOdd(t1, t3).AsInt64();
            var u4 = AdvSimd.Arm64.TransposeEven(t4, t6).AsInt64();
            var u6 = AdvSimd.Arm64.TransposeOdd(t4, t6).AsInt64();
            var u5 = AdvSimd.Arm64.TransposeEven(t5, t7).AsInt64();
            var u7 = AdvSimd.Arm64.TransposeOdd(t5, t7).AsInt64();
            r0 = AdvSimd.Arm64.TransposeEven(u0, u4).AsInt16();
            r4 = AdvSimd.Arm64.TransposeOdd(u0, u4).AsInt16();
            r1 = AdvSimd.Arm64.TransposeEven(u1, u5).AsInt16();
            r5 = AdvSimd.Arm64.TransposeOdd(u1, u5).AsInt16();
            r2 = AdvSimd.Arm64.TransposeEven(u2, u6).AsInt16();
            r6 = AdvSimd.Arm64.TransposeOdd(u2, u6).AsInt16();
            r3 = AdvSimd.Arm64.TransposeEven(u3, u7).AsInt16();
            r7 = AdvSimd.Arm64.TransposeOdd(u3, u7).AsInt16();
            return;
        }

        // The lanes 0 to 3 and 4 to 7 of the pairs of rows, then the pairs of pairs, then the halves: a0 holds the lanes 0 to 3
        // of rows 0 and 1, b0 the lanes 0 and 1 of rows 0 to 3
        var a0 = Sse2.UnpackLow(v0, v1).AsInt32();
        var a1 = Sse2.UnpackHigh(v0, v1).AsInt32();
        var a2 = Sse2.UnpackLow(v2, v3).AsInt32();
        var a3 = Sse2.UnpackHigh(v2, v3).AsInt32();
        var a4 = Sse2.UnpackLow(v4, v5).AsInt32();
        var a5 = Sse2.UnpackHigh(v4, v5).AsInt32();
        var a6 = Sse2.UnpackLow(v6, v7).AsInt32();
        var a7 = Sse2.UnpackHigh(v6, v7).AsInt32();
        var b0 = Sse2.UnpackLow(a0, a2).AsInt64();
        var b1 = Sse2.UnpackHigh(a0, a2).AsInt64();
        var b2 = Sse2.UnpackLow(a1, a3).AsInt64();
        var b3 = Sse2.UnpackHigh(a1, a3).AsInt64();
        var b4 = Sse2.UnpackLow(a4, a6).AsInt64();
        var b5 = Sse2.UnpackHigh(a4, a6).AsInt64();
        var b6 = Sse2.UnpackLow(a5, a7).AsInt64();
        var b7 = Sse2.UnpackHigh(a5, a7).AsInt64();
        r0 = Sse2.UnpackLow(b0, b4).AsInt16();
        r1 = Sse2.UnpackHigh(b0, b4).AsInt16();
        r2 = Sse2.UnpackLow(b1, b5).AsInt16();
        r3 = Sse2.UnpackHigh(b1, b5).AsInt16();
        r4 = Sse2.UnpackLow(b2, b6).AsInt16();
        r5 = Sse2.UnpackHigh(b2, b6).AsInt16();
        r6 = Sse2.UnpackLow(b3, b7).AsInt16();
        r7 = Sse2.UnpackHigh(b3, b7).AsInt16();
    }
}
