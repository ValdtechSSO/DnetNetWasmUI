// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1CoefficientContexts
{
    public const int LevelStride = 32 + Av1TileScratch.LevelMapPadding;

    public const int IndexShift = 5;

    public const int OffsetMask = (1 << IndexShift) - 1;

    private static readonly ushort[][] Positions = CreatePositions();

    public static ReadOnlySpan<ushort> GetPositions(int txSz) => Positions[txSz];

    private static ushort[][] CreatePositions()
    {
        var result = new ushort[Av1Constants.TxSizesAll][];
        for (var txSz = 0; txSz < result.Length; txSz++)
        {
            var adjTxSz = Av1Tables.AdjustedTxSize[txSz];
            var bwl = Av1Tables.TxWidthLog2[adjTxSz];
            var height = Av1Tables.TxHeight[adjTxSz];
            var positions = new ushort[height << bwl];
            for (var pos = 0; pos < positions.Length; pos++)
            {
                var row = pos >> bwl;
                var col = pos & ((1 << bwl) - 1);
                var offset = Av1Tables.CoeffBaseCtxOffset[(((txSz * 5) + Math.Min(row, 4)) * 5) + Math.Min(col, 4)];
                positions[pos] = (ushort)((((row * LevelStride) + col) << IndexShift) | offset);
            }

            result[txSz] = positions;
        }

        return result;
    }
}
