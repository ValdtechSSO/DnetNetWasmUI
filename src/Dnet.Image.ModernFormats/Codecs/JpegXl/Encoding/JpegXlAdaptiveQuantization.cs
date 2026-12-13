// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Numerics;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class JpegXlAdaptiveQuantization
{
    public const int Margin = 5;

    public const int MaxQuantFactor = 256;

    public const float ScaleAtDistance1 = 0.765f;

    private const float InverseLog2E = 0.6931471805599453f;
    private const float GammaMultiplier = 226.77216153508914f;
    private const float GammaMultiplier2 = 1.0f / 73.377132366608819f;
    private const float GammaReturnMultiplier = GammaMultiplier2 * 18.6580932135f * InverseLog2E;
    private const float GammaOffset = 7.7825991679894591f;
    private const float GammaEpsilon = 1e-2f;
    private const float RatioNumeratorMultiplier = GammaReturnMultiplier * 3 * GammaMultiplier;
    private const float RatioOffset = (GammaOffset * InverseLog2E) + GammaEpsilon;
    private const float RatioDenominatorMultiplier = InverseLog2E * GammaMultiplier;

    // The XYB gamma is 3; the one of the eye is around 2.6: one more cubic root in the differences brings the two closer
    private const float MatchGammaOffset = 0.019f;
    private const float DifferenceLimit = 0.2f;
    private const float MaskedDifferenceOffset = 27.505837037000106f;

    private static readonly float MaskingMultiplier = MathF.Sqrt(211.66567973503678f * 1e8f);

    public static int GetScratchLength(int blocksWide, int blocksHigh) => checked(((2 * blocksWide) + 2) * ((2 * blocksHigh) + 2));

    public static void ComputeField(ReadOnlySpan<float> x, ReadOnlySpan<float> y, ReadOnlySpan<float> b, int stride, int blockX, int blockY, int blocksWide, int blocksHigh, int frameBlocksWide, int frameBlocksHigh, float distance, float scale, Span<float> scratch, Span<float> field, int fieldStride)
    {
        // The cells of the rectangle and one more on each side that the frame has: 4x4 samples each
        var leadX = blockX > 0 ? 1 : 0;
        var leadY = blockY > 0 ? 1 : 0;
        var cellsWide = (2 * blocksWide) + leadX + (blockX + blocksWide < frameBlocksWide ? 1 : 0);
        var cellsHigh = (2 * blocksHigh) + leadY + (blockY + blocksHigh < frameBlocksHigh ? 1 : 0);
        var cells = scratch[..(cellsWide * cellsHigh)];

        // The masked differences of the four rows of samples of a row of cells, computed a vector at a time, then summed
        // cell by cell in the order of the samples
        var rowLength = cellsWide * 4;
        Span<float> differences = 4 * rowLength <= 1024 ? stackalloc float[4 * rowLength] : new float[4 * rowLength];
        for (var cellY = 0; cellY < cellsHigh; cellY++)
        {
            for (var row = 0; row < 4; row++)
            {
                var position = ((Margin + ((cellY - leadY) * 4) + row) * stride) + Margin - (leadX * 4);
                GetMaskedDifferences(y, position, stride, differences.Slice(row * rowLength, rowLength));
            }

            for (var cellX = 0; cellX < cellsWide; cellX++)
            {
                var column0 = 0f;
                var column1 = 0f;
                var column2 = 0f;
                var column3 = 0f;
                for (var row = 0; row < 4; row++)
                {
                    var values = differences.Slice((row * rowLength) + (cellX * 4), 4);
                    column0 += values[0];
                    column1 += values[1];
                    column2 += values[2];
                    column3 += values[3];
                }

                cells[(cellY * cellsWide) + cellX] = (column0 + column1 + column2 + column3) * 0.25f;
            }
        }

        // The weights of the four smallest cells of a neighborhood: the smallest counts more at a low distance
        ReadOnlySpan<float> weightBase = [0.125f, 0.1f, 0.09f, 0.06f];
        ReadOnlySpan<float> weightAdd = [0.0f, -0.1f, -0.09f, -0.06f];
        const float WeightTotal = 0.29959705784054957f;
        var weightMix = distance < 2.0f ? (2.0f - distance) * (1.0f / 2.0f) : 0.0f;
        Span<float> weights = stackalloc float[4];
        var weightSum = 0.0f;
        for (var i = 0; i < 4; i++)
        {
            weights[i] = weightBase[i] + (weightMix * weightAdd[i]);
            weightSum += weights[i];
        }

        for (var i = 0; i < 4; i++)
        {
            weights[i] *= WeightTotal / weightSum;
        }

        // The modulations are damped at high distances
        const float DampenRampStart = 2.0f;
        const float DampenRampEnd = 14.0f;
        var baseLevel = 0.48f * scale;
        var dampen = 1.0f;
        if (distance >= DampenRampStart)
        {
            dampen = Math.Max(0, 1.0f - ((distance - DampenRampStart) / (DampenRampEnd - DampenRampStart)));
        }

        var multiplier = scale * dampen;
        var addend = (1.0f - dampen) * baseLevel;
        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                var masking = 0f;
                for (var half = 0; half < 4; half++)
                {
                    var cellX = (2 * bx) + (half & 1) + leadX;
                    var cellY = (2 * by) + (half >> 1) + leadY;
                    var left = cellX >= 1 ? cellX - 1 : cellX;
                    var right = cellX + 1 < cellsWide ? cellX + 1 : cellX;
                    var top = (cellY >= 1 ? cellY - 1 : cellY) * cellsWide;
                    var middle = cellY * cellsWide;
                    var bottom = (cellY + 1 < cellsHigh ? cellY + 1 : cellY) * cellsWide;
                    var smallest = new Smallest();
                    smallest.Add(cells[middle + cellX]);
                    smallest.Add(cells[middle + left]);
                    smallest.Add(cells[middle + right]);
                    smallest.Add(cells[top + left]);
                    smallest.Add(cells[top + cellX]);
                    smallest.Add(cells[top + right]);
                    smallest.Add(cells[bottom + left]);
                    smallest.Add(cells[bottom + cellX]);
                    smallest.Add(cells[bottom + right]);
                    masking += (weights[0] * smallest.First) + (weights[1] * smallest.Second) + (weights[2] * smallest.Third) + (weights[3] * smallest.Fourth);
                }

                var origin = ((Margin + (by * 8)) * stride) + Margin + (bx * 8);
                var exponent = ModulateByGamma(x, y, origin, stride, GetMask(masking));
                exponent = Math.Min(ModulateByHighFrequencies(y, origin, stride, exponent), ModulateByBlue(x, y, b, origin, stride, exponent));

                // The modulations are the ones of an exponent
                field[(by * fieldStride) + bx] = (MathF.Exp(exponent) * multiplier) + addend;
            }
        }
    }

    public static float GetTransformValue(ReadOnlySpan<float> field, int stride, int blocksWide, int blocksHigh, float distance)
    {
        var max = field[0];
        if (blocksWide * blocksHigh == 1)
            return max;

        var mean = 0.0f;
        for (var y = 0; y < blocksHigh; y++)
        {
            for (var x = 0; x < blocksWide; x++)
            {
                var value = field[(y * stride) + x];
                mean += value;
                max = Math.Max(value, max);
            }
        }

        mean /= blocksHigh * blocksWide;
        if (blocksHigh * blocksWide >= 4)
        {
            const float Limit = 1.54138f;
            const float Multiplier = 0.56391f;
            var mixer = distance > Limit ? Math.Max(0.0f, 1.0f - ((distance - Limit) * Multiplier)) : 1.0f;
            max = (max * mixer) + ((1.0f - mixer) * mean);
        }

        return max;
    }

    public static int GetGlobalScale(ReadOnlySpan<float> field, Span<float> scratch, int maximum)
    {
        const float FieldTarget = 5;
        scratch = scratch[..field.Length];
        field.CopyTo(scratch);
        scratch.Sort();
        var median = scratch[scratch.Length / 2];
        for (var i = 0; i < scratch.Length; i++)
        {
            scratch[i] = MathF.Abs(scratch[i] - median);
        }

        scratch.Sort();
        var deviation = scratch[scratch.Length / 2];
        var scale = 65536f * (median - deviation) / FieldTarget;
        if (float.IsNaN(scale) || scale < 1)
        {
            scale = 1;
        }

        return Math.Min((int)Math.Min(scale, 1 << 15), Math.Max(1, maximum));
    }

    public static int GetQuantFactor(float value, float inverseGlobalScale)
        => Math.Clamp((int)((value * inverseGlobalScale) + 0.5f), 1, MaxQuantFactor);

    private static float GetGammaRatio(float value, bool invert)
    {
        value = Math.Max(value, 0);
        var squared = value * value;
        var numerator = (RatioNumeratorMultiplier * squared) + GammaEpsilon;
        var denominator = (RatioDenominatorMultiplier * value * squared) + RatioOffset;
        return invert ? numerator / denominator : denominator / numerator;
    }

    private static float GetMaskedDifference(ReadOnlySpan<float> samples, int position, int stride)
    {
        var value = samples[position];
        var mean = 0.25f * (samples[position + stride] + samples[position - stride] + samples[position - 1] + samples[position + 1]);
        var difference = GetGammaRatio(value + MatchGammaOffset, invert: false) * (value - mean);
        difference *= difference;
        if (difference >= DifferenceLimit)
        {
            difference = DifferenceLimit;
        }

        return 0.25f * MathF.Sqrt((difference * MaskingMultiplier) + MaskedDifferenceOffset);
    }

    private static void GetMaskedDifferences(ReadOnlySpan<float> samples, int position, int stride, Span<float> differences)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var quarter = new Vector<float>(0.25f);
            var offset = new Vector<float>(MatchGammaOffset);
            var limit = new Vector<float>(DifferenceLimit);
            var multiplier = new Vector<float>(MaskingMultiplier);
            var sqrtOffset = new Vector<float>(MaskedDifferenceOffset);
            for (; i <= differences.Length - Vector<float>.Count; i += Vector<float>.Count)
            {
                var p = position + i;
                var value = new Vector<float>(samples[p..]);
                var mean = quarter * (new Vector<float>(samples[(p + stride)..]) + new Vector<float>(samples[(p - stride)..]) + new Vector<float>(samples[(p - 1)..]) + new Vector<float>(samples[(p + 1)..]));
                var difference = GetGammaRatio(value + offset, invert: false) * (value - mean);
                difference *= difference;
                difference = Vector.ConditionalSelect(Vector.GreaterThanOrEqual(difference, limit), limit, difference);
                (quarter * Vector.SquareRoot((difference * multiplier) + sqrtOffset)).CopyTo(differences[i..]);
            }
        }

        for (; i < differences.Length; i++)
        {
            differences[i] = GetMaskedDifference(samples, position + i, stride);
        }
    }

    private static Vector<float> GetGammaRatio(Vector<float> value, bool invert)
    {
        value = Vector.Max(value, Vector<float>.Zero);
        var squared = value * value;
        var numerator = (new Vector<float>(RatioNumeratorMultiplier) * squared) + new Vector<float>(GammaEpsilon);
        var denominator = (new Vector<float>(RatioDenominatorMultiplier) * value * squared) + new Vector<float>(RatioOffset);
        return invert ? numerator / denominator : denominator / numerator;
    }

    [StructLayout(LayoutKind.Auto)]
    private struct Smallest
    {
        public Smallest()
        {
            First = Second = Third = Fourth = float.MaxValue;
        }

        public float First { get; private set; }

        public float Second { get; private set; }

        public float Third { get; private set; }

        public float Fourth { get; private set; }

        public void Add(float value)
        {
            if (float.IsNaN(value))
            {
                value = float.PositiveInfinity;
            }

            Fourth = Math.Min(Fourth, Math.Max(Third, value));
            Third = Math.Min(Third, Math.Max(Second, value));
            Second = Math.Min(Second, Math.Max(First, value));
            First = Math.Min(First, value);
        }
    }

    private static float GetMask(float masking)
    {
        const float Base = -0.7647f;
        const float Multiplier4 = 9.4708735624378946f;
        const float Multiplier2 = 17.35036561631863f;
        const float Offset2 = 302.59587815579727f;
        const float Multiplier3 = 6.7943250517376494f;
        const float Offset3 = 3.7179635626140772f;
        const float Offset4 = 0.25f * Offset3;
        const float Multiplier0 = 0.80061762862741759f;
        var v1 = Math.Max(masking * Multiplier0, 1e-3f);
        var v2 = 1.0f / (v1 + Offset2);
        var v3 = 1.0f / ((v1 * v1) + Offset3);
        var v4 = 1.0f / ((v1 * v1) + Offset4);
        return Base + ((Multiplier4 * v4) + ((Multiplier2 * v2) + (Multiplier3 * v3)));
    }

    private static float ModulateByGamma(ReadOnlySpan<float> x, ReadOnlySpan<float> y, int origin, int stride, float exponent)
    {
        const float Bias = 0.16f;
        const float Gamma = 0.1005613337192697f;
        var ratio = 0.0f;
        Span<float> minus = stackalloc float[8];
        Span<float> plus = stackalloc float[8];
        for (var dy = 0; dy < 8; dy++)
        {
            var position = origin + (dy * stride);
            var dx = 0;
            if (Vector.IsHardwareAccelerated)
            {
                // The ratios a vector at a time, added in the order of the samples below
                for (; dx <= 8 - Vector<float>.Count; dx += Vector<float>.Count)
                {
                    var valueY = new Vector<float>(y[(position + dx)..]) + new Vector<float>(Bias);
                    var valueX = new Vector<float>(x[(position + dx)..]);
                    GetGammaRatio(valueY - valueX, invert: true).CopyTo(minus[dx..]);
                    GetGammaRatio(valueY + valueX, invert: true).CopyTo(plus[dx..]);
                }
            }

            for (; dx < 8; dx++)
            {
                var valueY = y[position + dx] + Bias;
                var valueX = x[position + dx];
                minus[dx] = GetGammaRatio(valueY - valueX, invert: true);
                plus[dx] = GetGammaRatio(valueY + valueX, invert: true);
            }

            for (dx = 0; dx < 8; dx++)
            {
                ratio += minus[dx];
                ratio += plus[dx];
            }
        }

        ratio *= 0.5f / 64;
        return (Gamma * MathF.Log2(ratio)) + exponent;
    }

    private static float ModulateByHighFrequencies(ReadOnlySpan<float> y, int origin, int stride, float exponent)
    {
        const float Limit = 0.0206f;
        const float Multiplier = -0.38f;
        const float Offset = 0.42f;
        var sum = 0.0f;
        for (var dy = 0; dy < 8; dy++)
        {
            var position = origin + (dy * stride);
            var below = dy == 7 ? position : position + stride;
            for (var dx = 0; dx < 8; dx++)
            {
                var value = y[position + dx];
                if (dx < 7)
                {
                    sum += Math.Min(Limit, MathF.Abs(value - y[position + dx + 1]));
                }

                sum += Math.Min(Limit, MathF.Abs(value - y[below + dx]));
            }
        }

        return (sum * Multiplier) + Offset + exponent;
    }

    private static float ModulateByBlue(ReadOnlySpan<float> x, ReadOnlySpan<float> y, ReadOnlySpan<float> b, int origin, int stride, float exponent)
    {
        const float Limit = 0.010474084867598155f;
        const float Offset = 0.0031994768654636393f;
        const float Multiplier = 0.90590804735610064f;
        const float MaxLimit = 15.463398341612438f;
        var sum = 0.0f;
        for (var dy = 0; dy < 8; dy++)
        {
            var position = origin + (dy * stride);
            for (var dx = 0; dx < 8; dx++)
            {
                var valueB = b[position + dx];
                var effectiveY = y[position + dx] + Offset + MathF.Abs(x[position + dx]);
                if (valueB > effectiveY)
                {
                    sum += Math.Min(valueB - effectiveY, Limit);
                }
            }
        }

        if (sum >= 32 * Limit)
        {
            sum = (64 * Limit) - sum;
        }

        if (sum >= MaxLimit * Limit)
        {
            sum = MaxLimit * Limit;
        }

        return (sum * Multiplier) + exponent;
    }
}
