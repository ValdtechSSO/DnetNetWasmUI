// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class JpegXlCoefficientContexts
{
    public const int GroupBlocks = 32;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetBlockContextIndex(int channel, int order, int quantContextCount, int quantIndex, int lfContextCount, int lfIndex)
    {
        // The map is ordered Y, X, B
        var channelIndex = channel < 2 ? channel ^ 1 : 2;
        return (((((channelIndex * JpegXlVarDctTables.OrderCount) + order) * quantContextCount) + quantIndex) * lfContextCount) + lfIndex;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int PredictNonZeros(ReadOnlySpan<byte> channelNonZeros, int x, int y)
    {
        var index = (y * GroupBlocks) + x;
        if (x == 0)
            return y == 0 ? 32 : channelNonZeros[index - GroupBlocks];

        if (y == 0)
            return channelNonZeros[index - 1];

        return (channelNonZeros[index - GroupBlocks] + channelNonZeros[index - 1] + 1) >> 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetNonZeroContext(int predicted, int blockContextCount, int blockContext)
        => ((predicted < 8 ? predicted : 4 + (predicted / 2)) * blockContextCount) + blockContext;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte GetStoredNonZeros(int nonZeroCount, int blockCount, int logBlockCount)
        => (byte)((nonZeroCount + blockCount - 1) >> logBlockCount);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetCoefficientContextOffset(int blockContextCount, int blockContext)
        => (JpegXlVarDctTables.NonZeroContextCount * blockContextCount) + (JpegXlVarDctTables.CoefficientContextCount * blockContext);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetInitialPrevious(int nonZeroCount, int size) => nonZeroCount > size / 16 ? 0 : 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetCoefficientContext(int remainingNonZeros, int rank, int blockCount, int logBlockCount, int previous)
    {
        var remaining = (remainingNonZeros + blockCount - 1) >> logBlockCount;
        return ((JpegXlVarDctTables.CoefficientNonZeroContext[remaining] + JpegXlVarDctTables.CoefficientFrequencyContext[rank >> logBlockCount]) * 2) + previous;
    }
}
