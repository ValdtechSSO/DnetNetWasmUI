// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1Cdf
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Update(Span<ushort> cdf, int symbol)
    {
        var n = cdf.Length - 1;
        var counter = cdf[n];
        var rate = 3 + (counter > 15 ? 1 : 0) + (counter > 31 ? 1 : 0) + Math.Min(BitOperations.Log2((uint)n), 2);
        for (var i = 0; i < n - 1; i++)
        {
            // tmp is 0 before the coded symbol and 32768 from it
            if (i < symbol)
            {
                cdf[i] -= (ushort)(cdf[i] >> rate);
            }
            else
            {
                cdf[i] += (ushort)(((1 << 15) - cdf[i]) >> rate);
            }
        }

        if (counter < 32)
            cdf[n] = (ushort)(counter + 1);
    }
}
