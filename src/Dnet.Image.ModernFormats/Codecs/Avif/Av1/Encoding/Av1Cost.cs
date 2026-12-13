// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Numerics;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1Cost
{
    public const int Scale = 256;

    private const int ProbabilityBits = 15;
    private const int MantissaBits = 8;

    // The symbol decoder gives every symbol at least EC_MIN_PROB of the 32768 units of probability
    private const int MinimumProbability = Av1Constants.EcMinProb;

    // Log2Table[ i ] is log2( 1 + i / 256 ) in units of 1/256
    private static readonly byte[] Log2Table = CreateLog2Table();

    // The cost of every probability from 0 to 32768: the search reads one for every symbol it costs
    private static readonly ushort[] CostTable = CreateCostTable();

    public static int GetSymbolCost(ReadOnlySpan<ushort> cdf, int symbol)
    {
        var probability = symbol is 0 ? cdf[0] : cdf[symbol] - cdf[symbol - 1];
        return GetCost(probability);
    }

    public static int GetCost(int probability) => (uint)probability <= 1 << ProbabilityBits ? CostTable[probability] : ComputeCost(probability);

    private static int ComputeCost(int probability)
    {
        var p = (uint)Math.Clamp(probability, MinimumProbability, 1 << ProbabilityBits);
        var exponent = BitOperations.Log2(p);

        // p is 2^exponent * ( 1 + index / 256 ), index truncated
        var index = (int)(((p << (ProbabilityBits - exponent)) >> (ProbabilityBits - MantissaBits)) & ((1 << MantissaBits) - 1));
        return ((ProbabilityBits - exponent) * Scale) - Log2Table[index];
    }

    public static int GetLiteralCost(int count) => count * Scale;

    private static ushort[] CreateCostTable()
    {
        var table = new ushort[(1 << ProbabilityBits) + 1];
        for (var probability = 0; probability < table.Length; probability++)
        {
            table[probability] = (ushort)ComputeCost(probability);
        }

        return table;
    }

    private static byte[] CreateLog2Table()
    {
        var table = new byte[1 << MantissaBits];
        for (var i = 0; i < table.Length; i++)
        {
            // The binary logarithm of x in [1, 2), one fractional bit at a time: squaring x doubles its logarithm
            var x = (ulong)((1 << MantissaBits) + i) << (32 - MantissaBits);
            var log = 0;
            for (var bit = 0; bit < 16; bit++)
            {
                x = (ulong)(((UInt128)x * x) >> 32);
                log <<= 1;
                if (x >= 2UL << 32)
                {
                    log |= 1;
                    x >>= 1;
                }
            }

            // From 16 to 8 fractional bits, rounded to nearest
            table[i] = (byte)Math.Min(byte.MaxValue, (log + 128) >> 8);
        }

        return table;
    }
}
