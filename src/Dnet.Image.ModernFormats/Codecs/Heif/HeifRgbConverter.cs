// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeifRgbConverter
{
    private const long D = 10000;

    private readonly PixelFormat _layout;
    private readonly bool _monochrome;
    private readonly int _matrix;
    private readonly int _subX;
    private readonly int _subY;
    private readonly long _inputMax;
    private readonly long _max;
    private readonly long _yOffset;
    private readonly long _yRange;
    private readonly long _cOffset;
    private readonly long _cRange;
    private readonly long _kr;
    private readonly long _kb;
    private readonly bool _clearTransparentColors;
    private readonly bool _premultiplyAlpha;
    private readonly bool _cositedColumns;

    // The fast path of ConvertRows (ConvertRgba32Matrix): 8-bit RGBA, a matrix with Kr and Kb, no premultiplied alpha, and
    // planes of at most 12 bits. Its divisions are multiplications (RoundedDivisor), and the scaling of alpha a table
    private readonly bool _fast;
    private readonly RoundedDivisor _lumaDivisor;
    private readonly RoundedDivisor _uDivisor;
    private readonly RoundedDivisor _vDivisor;
    private readonly ushort[] _alphaScale = [];

    public HeifRgbConverter(PixelFormat layout, int bitDepth, int subsamplingX, int subsamplingY, int matrixCoefficients, bool fullRange, bool clearTransparentColors, bool cositedColumns, bool premultiplyAlpha = false)
    {
        if (layout is not (PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.Rgba32 or PixelFormat.Rgba64))
            throw new ArgumentOutOfRangeException(nameof(layout), layout, "The layout is not a layout of the converter.");

        _layout = layout;
        _monochrome = layout is PixelFormat.Gray8 or PixelFormat.Gray16;
        _matrix = matrixCoefficients;
        _subX = _monochrome ? 0 : subsamplingX;
        _subY = _monochrome ? 0 : subsamplingY;
        _cositedColumns = cositedColumns && _subX is 1;
        _inputMax = layout is PixelFormat.Gray16 or PixelFormat.Rgba64 ? 65535 : 255;
        _max = (1L << bitDepth) - 1;
        _cOffset = 1L << (bitDepth - 1);
        _clearTransparentColors = clearTransparentColors;
        _premultiplyAlpha = premultiplyAlpha;
        if (fullRange)
        {
            _yRange = _max;
            _cRange = _max;
        }
        else
        {
            _yOffset = 16L << (bitDepth - 8);
            _yRange = 219L << (bitDepth - 8);
            _cRange = 224L << (bitDepth - 8);
        }

        if (!_monochrome)
        {
            // Kr and Kb of the matrix coefficients, over 10000 (ITU-T H.273, table 4)
            (_kr, _kb) = matrixCoefficients switch
            {
                Av1Constants.McBt709 => (2126, 722),
                Av1Constants.McFcc => (3000, 1100),
                Av1Constants.McBt470BG or Av1Constants.McBt601 or Av1Constants.McUnspecified => (2990, 1140),
                Av1Constants.McSmpte240 => (2120, 870),
                Av1Constants.McBt2020Ncl => (2627, 593),
                Av1Constants.McIdentity or Av1Constants.McSmpteYcgco => (0L, 0L),
                _ => throw new ArgumentOutOfRangeException(nameof(matrixCoefficients), matrixCoefficients, "The matrix coefficients are not supported."),
            };

            if (matrixCoefficients is Av1Constants.McIdentity && (_subX is not 0 || _subY is not 0 || !fullRange))
                throw new ArgumentException("The identity matrix requires 4:4:4 samples in full range.", nameof(matrixCoefficients));
        }

        if (layout is PixelFormat.Rgba32 && !premultiplyAlpha && bitDepth <= 12 && matrixCoefficients is not (Av1Constants.McIdentity or Av1Constants.McSmpteYcgco))
        {
            // The denominators of Convert and FinishChroma, and the largest magnitudes of their numerators: the weighted sum
            // of a pixel and the numerator of its chroma are at most D * inputMax, and a chroma sample sums count of them
            _fast = true;
            var count = (_cositedColumns ? 4 : 1 + _subX) * (1 + _subY);
            _lumaDivisor = new RoundedDivisor(D * _inputMax, D * _inputMax * _yRange);
            _uDivisor = new RoundedDivisor(2 * (D - _kb) * count * _inputMax, count * D * _inputMax * _cRange);
            _vDivisor = new RoundedDivisor(2 * (D - _kr) * count * _inputMax, count * D * _inputMax * _cRange);
            _alphaScale = new ushort[256];
            for (var a = 0; a < 256; a++)
            {
                _alphaScale[a] = (ushort)RoundedDivide(a * _max, _inputMax);
            }
        }
    }

    public int RowsPerCall => 1 + _subY;

    public bool ConvertRows(ReadOnlySpan<byte> row0, ReadOnlySpan<byte> row1, Span<ushort> y0, Span<ushort> y1, Span<ushort> u, Span<ushort> v, Span<ushort> a0, Span<ushort> a1, bool hasSecondRow)
        => _fast
            ? ConvertRgba32Matrix(row0, row1, y0, y1, u, v, a0, a1, hasSecondRow)
            : ConvertRowsReference(row0, row1, y0, y1, u, v, a0, a1, hasSecondRow);

    internal bool ConvertRowsReference(ReadOnlySpan<byte> row0, ReadOnlySpan<byte> row1, Span<ushort> y0, Span<ushort> y1, Span<ushort> u, Span<ushort> v, Span<ushort> a0, Span<ushort> a1, bool hasSecondRow)
    {
        var width = y0.Length;
        var transparent = false;
        if (_monochrome)
        {
            for (var x = 0; x < width; x++)
            {
                long gray = _layout is PixelFormat.Gray8 ? row0[x] : MemoryMarshal.Cast<byte, ushort>(row0)[x];
                y0[x] = (ushort)(_yOffset + RoundedDivide(gray * _yRange, _inputMax));
            }

            return false;
        }

        var chromaWidth = (width + _subX) >> _subX;

        // The chroma of the odd column that precedes the chroma sample, for each row: the first column is repeated
        long previousU0 = 0;
        long previousV0 = 0;
        long previousU1 = 0;
        long previousV1 = 0;
        for (var cx = 0; cx < chromaWidth; cx++)
        {
            long uSum = 0;
            long vSum = 0;
            for (var dy = 0; dy <= _subY; dy++)
            {
                var row = dy is 0 ? row0 : row1;
                var luma = dy is 0 ? y0 : y1;
                var alpha = dy is 0 ? a0 : a1;
                var write = dy is 0 || hasSecondRow;
                for (var dx = 0; dx <= _subX; dx++)
                {
                    // The last column is repeated when the width is odd
                    var x = Math.Min((cx << _subX) + dx, width - 1);
                    ReadPixel(row, x, out var r, out var g, out var b, out var a);
                    if (a != _inputMax)
                    {
                        transparent = true;
                        if (_premultiplyAlpha)
                        {
                            // The color of a fully transparent pixel becomes black: nothing is left to clear
                            r = RoundedDivide(r * a, _inputMax);
                            g = RoundedDivide(g * a, _inputMax);
                            b = RoundedDivide(b * a, _inputMax);
                        }
                        else if (a is 0 && _clearTransparentColors)
                        {
                            r = g = b = 0;
                        }
                    }

                    Convert(r, g, b, out var luminance, out var uNumerator, out var vNumerator);
                    if (!_cositedColumns)
                    {
                        uSum += uNumerator;
                        vSum += vNumerator;
                    }
                    else if (dx is 0)
                    {
                        uSum += (2 * uNumerator) + (cx is 0 ? uNumerator : dy is 0 ? previousU0 : previousU1);
                        vSum += (2 * vNumerator) + (cx is 0 ? vNumerator : dy is 0 ? previousV0 : previousV1);
                    }
                    else
                    {
                        uSum += uNumerator;
                        vSum += vNumerator;
                        if (dy is 0)
                        {
                            (previousU0, previousV0) = (uNumerator, vNumerator);
                        }
                        else
                        {
                            (previousU1, previousV1) = (uNumerator, vNumerator);
                        }
                    }

                    if (write && (dx is 0 || ((cx << _subX) + dx) < width))
                    {
                        luma[x] = (ushort)luminance;
                        if (!alpha.IsEmpty)
                            alpha[x] = (ushort)RoundedDivide(a * _max, _inputMax);
                    }
                }
            }

            var count = (_cositedColumns ? 4 : 1 + _subX) * (1 + _subY);
            u[cx] = FinishChroma(uSum, count, isU: true);
            v[cx] = FinishChroma(vSum, count, isU: false);
        }

        return transparent;
    }

    // ConvertRowsReference for 8-bit RGBA pixels and a matrix with Kr and Kb, without premultiplied alpha: the same values
    // in the same order, with the parameters in locals and the divisions done by multiplications (RoundedDivisor)
    private bool ConvertRgba32Matrix(ReadOnlySpan<byte> row0, ReadOnlySpan<byte> row1, Span<ushort> y0, Span<ushort> y1, Span<ushort> u, Span<ushort> v, Span<ushort> a0, Span<ushort> a1, bool hasSecondRow)
    {
        var width = y0.Length;
        var subX = _subX;
        var subY = _subY;
        var chromaWidth = (width + subX) >> subX;
        var kr = _kr;
        var kg = D - _kr - _kb;
        var kb = _kb;
        var yOffset = _yOffset;
        var yRange = _yRange;
        var cOffset = _cOffset;
        var cRange = _cRange;
        var max = _max;
        var cosited = _cositedColumns;
        var clearTransparentColors = _clearTransparentColors;
        var lumaDivisor = _lumaDivisor;
        var uDivisor = _uDivisor;
        var vDivisor = _vDivisor;
        var alphaScale = _alphaScale;
        var transparent = false;

        // The chroma of the odd column that precedes the chroma sample, for each row: the first column is repeated
        long previousU0 = 0;
        long previousV0 = 0;
        long previousU1 = 0;
        long previousV1 = 0;
        for (var cx = 0; cx < chromaWidth; cx++)
        {
            long uSum = 0;
            long vSum = 0;
            for (var dy = 0; dy <= subY; dy++)
            {
                var row = dy is 0 ? row0 : row1;
                var luma = dy is 0 ? y0 : y1;
                var alpha = dy is 0 ? a0 : a1;
                var write = dy is 0 || hasSecondRow;
                for (var dx = 0; dx <= subX; dx++)
                {
                    // The last column is repeated when the width is odd
                    var x = Math.Min((cx << subX) + dx, width - 1);
                    var pixel = row.Slice(4 * x, 4);
                    long r = pixel[0];
                    long g = pixel[1];
                    long b = pixel[2];
                    var a = pixel[3];
                    if (a is not 255)
                    {
                        transparent = true;
                        if (a is 0 && clearTransparentColors)
                        {
                            r = g = b = 0;
                        }
                    }

                    // Convert, for the default matrices
                    var weighted = (kr * r) + (kg * g) + (kb * b);
                    var uNumerator = (b * D) - weighted;
                    var vNumerator = (r * D) - weighted;
                    if (!cosited)
                    {
                        uSum += uNumerator;
                        vSum += vNumerator;
                    }
                    else if (dx is 0)
                    {
                        uSum += (2 * uNumerator) + (cx is 0 ? uNumerator : dy is 0 ? previousU0 : previousU1);
                        vSum += (2 * vNumerator) + (cx is 0 ? vNumerator : dy is 0 ? previousV0 : previousV1);
                    }
                    else
                    {
                        uSum += uNumerator;
                        vSum += vNumerator;
                        if (dy is 0)
                        {
                            (previousU0, previousV0) = (uNumerator, vNumerator);
                        }
                        else
                        {
                            (previousU1, previousV1) = (uNumerator, vNumerator);
                        }
                    }

                    if (write && (dx is 0 || ((cx << subX) + dx) < width))
                    {
                        luma[x] = (ushort)Math.Clamp(yOffset + lumaDivisor.Divide(weighted * yRange), 0, max);
                        if (!alpha.IsEmpty)
                        {
                            alpha[x] = alphaScale[a];
                        }
                    }
                }
            }

            u[cx] = (ushort)Math.Clamp(cOffset + uDivisor.Divide(uSum * cRange), 0, max);
            v[cx] = (ushort)Math.Clamp(cOffset + vDivisor.Divide(vSum * cRange), 0, max);
        }

        return transparent;
    }

    // RoundedDivide by a denominator, for numerators of at most a given magnitude, without a division instruction: the doubled
    // numerator plus the denominator, made positive by a multiple of the doubled denominator, is divided by the doubled
    // denominator. The quotient is the high bits of the product by the inverse of the divisor rounded up: for a dividend
    // below 2^40 and an inverse rounded up to 2^-K with 2^K at least 2^40 times the divisor, the error is less than
    // 1 / divisor, which leaves the integer part unchanged
    [StructLayout(LayoutKind.Auto)]
    private readonly struct RoundedDivisor
    {
        private const int DividendBits = 40;

        private readonly ulong _multiplier;
        private readonly int _shift;
        private readonly long _offset;
        private readonly long _biasQuotient;

        public RoundedDivisor(long denominator, long maxMagnitude)
        {
            var divisor = 2 * denominator;
            _biasQuotient = (2 * maxMagnitude / divisor) + 1;
            _offset = denominator + (_biasQuotient * divisor);
            if ((2 * maxMagnitude) + _offset >= 1L << DividendBits)
                throw new ArgumentOutOfRangeException(nameof(maxMagnitude));

            var log2 = 64 - BitOperations.LeadingZeroCount((ulong)divisor - 1);
            var k = Math.Max(DividendBits + log2, 64);
            _multiplier = (ulong)(((UInt128.One << k) + (ulong)divisor - 1) / (ulong)divisor);
            _shift = k - 64;
        }

        // RoundedDivide( numerator, denominator )
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public long Divide(long numerator) => (long)(Math.BigMul((ulong)((2 * numerator) + _offset), _multiplier, out _) >> _shift) - _biasQuotient;
    }

    private void ReadPixel(ReadOnlySpan<byte> row, int x, out long r, out long g, out long b, out long a)
    {
        if (_layout is PixelFormat.Rgba32)
        {
            var pixel = row.Slice(4 * x, 4);
            (r, g, b, a) = (pixel[0], pixel[1], pixel[2], pixel[3]);
        }
        else
        {
            var pixel = MemoryMarshal.Cast<byte, ushort>(row).Slice(4 * x, 4);
            (r, g, b, a) = (pixel[0], pixel[1], pixel[2], pixel[3]);
        }
    }

    // The luma sample of a pixel, and the numerators of its chroma samples: FinishChroma divides their sum
    private void Convert(long r, long g, long b, out long luma, out long uNumerator, out long vNumerator)
    {
        switch (_matrix)
        {
            case Av1Constants.McIdentity:
                // Y is G, U is B and V is R
                luma = RoundedDivide(g * _max, _inputMax);
                uNumerator = b;
                vNumerator = r;
                break;
            case Av1Constants.McSmpteYcgco:
                // Y = (R + 2G + B) / 4, Cg = (2G - R - B) / 4 in U and Co = (R - B) / 2 in V
                luma = _yOffset + RoundedDivide((r + (2 * g) + b) * _yRange, 4 * _inputMax);
                uNumerator = (2 * g) - r - b;
                vNumerator = 2 * (r - b);
                break;
            default:
                // E'Y = Kr R + Kg G + Kb B, E'PB = (B - E'Y) / (2 (1 - Kb)) and E'PR = (R - E'Y) / (2 (1 - Kr))
                var weighted = (_kr * r) + ((D - _kr - _kb) * g) + (_kb * b);
                luma = _yOffset + RoundedDivide(weighted * _yRange, D * _inputMax);
                uNumerator = (b * D) - weighted;
                vNumerator = (r * D) - weighted;
                break;
        }

        luma = Math.Clamp(luma, 0, _max);
    }

    private ushort FinishChroma(long sum, int count, bool isU)
    {
        long value;
        switch (_matrix)
        {
            case Av1Constants.McIdentity:
                value = RoundedDivide(sum * _max, count * _inputMax);
                break;
            case Av1Constants.McSmpteYcgco:
                value = _cOffset + RoundedDivide(sum * _cRange, 4L * count * _inputMax);
                break;
            default:
                value = _cOffset + RoundedDivide(sum * _cRange, 2 * (D - (isU ? _kb : _kr)) * count * _inputMax);
                break;
        }

        return (ushort)Math.Clamp(value, 0, _max);
    }

    // The quotient rounded to nearest, halves up: the denominator is positive
    private static long RoundedDivide(long numerator, long denominator)
    {
        var doubled = (2 * numerator) + denominator;
        var quotient = doubled / (2 * denominator);
        return doubled < 0 && doubled % (2 * denominator) is not 0 ? quotient - 1 : quotient;
    }
}
