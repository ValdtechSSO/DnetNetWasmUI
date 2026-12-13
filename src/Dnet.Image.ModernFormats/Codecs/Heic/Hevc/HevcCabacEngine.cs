// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal struct HevcCabacEngine
{
    public uint Range;

    public ulong Offset;

    public int ExtraBits;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int DecodeDecision(Span<byte> contexts, int ctxIdx, HevcCabacDecoder source)
    {
        ref var context = ref contexts[ctxIdx];
        var state = (uint)context;

        // rangeTabLps[ pStateIdx ][ qRangeIdx ]: pStateIdx is in the bits 1 to 6 of the context variable
        var ivlLpsRange = (uint)HevcCabacTables.RangeTabLps[(byte)(((state & 0x7E) << 1) | ((Range >> 6) & 3))];
        var range = Range - ivlLpsRange;
        var scaledRange = (ulong)range << ExtraBits;

        // All the bits are set when the bin is the least probable symbol: ivlOffset >= ivlCurrRange. Both values are less
        // than 2^50, so that the difference does not overflow
        var lps = (long)(scaledRange - Offset - 1) >> 63;
        Offset -= scaledRange & (ulong)lps;
        range ^= (range ^ ivlLpsRange) & (uint)lps;

        // Clause 9.3.4.3.2.2 "State transition process"
        context = HevcCabacTables.NextContextState[(byte)(state | (uint)(lps & 128))];

        // Clause 9.3.4.3.3 "Renormalization process in the arithmetic decoding engine": the range is at least 2
        var shift = BitOperations.LeadingZeroCount(range) - 23;
        Range = range << shift;
        ExtraBits -= shift;
        if (ExtraBits < 0)
        {
            (Offset, ExtraBits) = source.Refill(Offset, ExtraBits);
        }

        return (int)((state ^ (uint)lps) & 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int DecodeBypass(HevcCabacDecoder source)
    {
        if (--ExtraBits < 0)
        {
            (Offset, ExtraBits) = source.Refill(Offset, ExtraBits);
        }

        var scaledRange = (ulong)Range << ExtraBits;
        if (Offset >= scaledRange)
        {
            Offset -= scaledRange;
            return 1;
        }

        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int DecodeCoeffAbsLevelRemaining(int cRiceParam, HevcCabacDecoder source)
    {
        // The prefix is a unary code: the next bins are the binary digits of a quotient (DecodeBypassBits), and the prefix is
        // their number of leading ones, without a branch on each bin. The bins after the first 0 are not read
        if (ExtraBits < 16)
        {
            (Offset, ExtraBits) = source.ReadAhead(Offset, ExtraBits);
        }

        var prefix = 0;
        var ended = false;
        var peek = Math.Min(ExtraBits, 16);
        if (peek > 0)
        {
            var shift = ExtraBits - peek;
            var bins = (uint)((Offset >> shift) / Range);
            var ones = BitOperations.LeadingZeroCount(~(bins << (32 - peek)));
            ended = ones < peek;

            // The ones and the 0 that ends them, or all the bins when they are ones
            var unread = ended ? peek - ones - 1 : 0;
            Offset -= ((bins >> unread) * (ulong)Range) << (shift + unread);
            ExtraBits = shift + unread;
            prefix = ones;
        }

        while (!ended && DecodeBypass(source) is not 0)
        {
            // The longest codes are those of the largest transform coefficient levels: a longer prefix is not a value
            if (++prefix > 32)
                throw HevcErrors.Invalid("a transform coefficient level is out of range.");
        }

        long value;
        if (prefix <= 3)
        {
            value = (prefix << cRiceParam) + DecodeBypassBits(cRiceParam, source);
        }
        else
        {
            var length = prefix - 3 + cRiceParam;
            if (length > 30)
                throw HevcErrors.Invalid("a transform coefficient level is out of range.");

            value = (((1L << (prefix - 3)) + 3 - 1) << cRiceParam) + DecodeBypassBits(length, source);
            if (value > 2 * -(long)HevcInverseTransform.CoeffMin)
                throw HevcErrors.Invalid("a transform coefficient level is out of range.");
        }

        return (int)value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int DecodeBypassBits(int count, HevcCabacDecoder source)
    {
        Debug.Assert(count is >= 0 and <= 31);
        if (ExtraBits < count)
        {
            // The bits of the bins are read first: when the data end before them, the bins are past the end of the data
            (Offset, ExtraBits) = source.ReadAhead(Offset, ExtraBits);
            if (ExtraBits < count)
                throw HevcErrors.Truncated();
        }

        // The bins are the binary digits of ivlOffset / ivlCurrRange once the count bits are read into ivlOffset: each
        // bypass bin doubles ivlOffset, adds a bit, and subtracts ivlCurrRange when it is not smaller. ivlOffset stays below
        // ivlCurrRange, so the quotient has count bits.
        var shift = ExtraBits - count;
        var quotient = (Offset >> shift) / Range;
        Offset -= (quotient * Range) << shift;
        ExtraBits = shift;
        return (int)quotient;
    }
}
