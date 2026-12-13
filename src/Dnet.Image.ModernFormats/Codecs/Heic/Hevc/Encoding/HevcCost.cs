// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Numerics;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class HevcCost
{
    public const int Scale = 256;

    // The fractional bits of the logarithms that the costs are sums of
    private const int LogBits = 16;

    // The bits that the flushing of a codeword writes after the ones that tell its interval (Figure 9-15)
    private const int FlushBits = 2;

    // BinCosts[ ( context << 1 ) | binVal ], a context being ( pStateIdx << 1 ) | valMps
    private static readonly ushort[] BinCosts = CreateBinCosts();
    private static readonly int[] TerminateCosts = CreateTerminateCosts();

    public static int GetBinCost(byte context, int binVal)
    {
        Debug.Assert(binVal is 0 or 1 && context < 128);
        return BinCosts[(context << 1) | binVal];
    }

    public static int GetBypassCost(int count) => count * Scale;

    public static int GetTerminateCost(int binVal)
    {
        Debug.Assert(binVal is 0 or 1);
        return TerminateCosts[binVal];
    }

    public static int GetUECost(uint value) => HevcBitWriter.GetUELength(value) * Scale;

    public static int GetSECost(int value) => HevcBitWriter.GetSELength(value) * Scale;

    public static int GetExpGolombLength(uint value, int k)
    {
        Debug.Assert(k is >= 0 and < 31 && value < 1u << 31);
        var length = 0;
        while (value >= 1u << k)
        {
            length++;
            value -= 1u << k;
            k++;
        }

        return length + 1 + k;
    }

    public static int GetExpGolombCost(uint value, int k) => GetExpGolombLength(value, k) * Scale;

    private static ushort[] CreateBinCosts()
    {
        var costs = new ushort[256];
        var rangeTabLps = HevcCabacTables.RangeTabLps;
        for (var pStateIdx = 0; pStateIdx < 64; pStateIdx++)
        {
            long mps = 0;
            long lps = 0;
            for (var range = 256u; range < 512; range++)
            {
                // Equation 9-64: qRangeIdx = ( ivlCurrRange >> 6 ) & 3
                var ivlLpsRange = (uint)rangeTabLps[(pStateIdx << 2) + (int)((range >> 6) & 3)];
                var log = Log2(range);
                mps += log - Log2(range - ivlLpsRange);
                lps += log - Log2(ivlLpsRange);
            }

            // The mean of 256 costs in bits is their sum in units of 1/256 bit
            for (var valMps = 0; valMps < 2; valMps++)
            {
                var context = (pStateIdx << 1) | valMps;
                costs[(context << 1) | valMps] = ToCost(mps);
                costs[(context << 1) | (1 - valMps)] = ToCost(lps);
            }
        }

        return costs;
    }

    private static int[] CreateTerminateCosts()
    {
        long zero = 0;
        long one = 0;
        for (var range = 256u; range < 512; range++)
        {
            // The interval of a bin equal to 1 has a range of 2
            var log = Log2(range);
            zero += log - Log2(range - 2);
            one += log - Log2(2);
        }

        return [ToCost(zero), ToCost(one) + (FlushBits * Scale)];
    }

    private static ushort ToCost(long sum) => (ushort)((sum + (1L << (LogBits - 1))) >> LogBits);

    // The binary logarithm of a positive integer, with LogBits fractional bits: the exponent, then the logarithm of the
    // mantissa in [1, 2) one bit at a time, since squaring a number doubles its logarithm
    private static long Log2(uint value)
    {
        var exponent = BitOperations.Log2(value);
        var x = (ulong)value << (32 - exponent);
        long log = exponent;
        for (var bit = 0; bit < LogBits; bit++)
        {
            x = (ulong)(((UInt128)x * x) >> 32);
            log <<= 1;
            if (x >= 2UL << 32)
            {
                log |= 1;
                x >>= 1;
            }
        }

        return log;
    }
}
