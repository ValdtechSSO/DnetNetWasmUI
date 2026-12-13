// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcCabacEncoder
{
    // The bits of ivlLow that the specification keeps
    private const int RegisterBits = 10;

    private PooledPayloadWriter? _output;
    private ulong _low;
    private int _lowBits;
    private uint _range;

    public long BinCountsInNalUnits { get; set; }

    public bool IsActive => _output is not null;

    public void Initialize(PooledPayloadWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _low = 0;
        _lowBits = RegisterBits - 1;
        _range = 510;
    }

    // The context variable that follows a context variable and a bin, at ( context << 1 ) | binVal: the state transitions
    // of UpdateContextFromTables, without branches
    private static readonly byte[] NextStates = CreateNextStates();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UpdateContext(ref byte context, int binVal) => context = NextStates[(context << 1) | binVal];

    internal static void UpdateContextFromTables(ref byte context, int binVal)
    {
        var pStateIdx = context >> 1;
        var valMps = context & 1;
        if (binVal == valMps)
        {
            context = (byte)((HevcCabacTables.TransIdxMps[pStateIdx] << 1) | valMps);
            return;
        }

        if (pStateIdx is 0)
        {
            valMps = 1 - valMps;
        }

        context = (byte)((HevcCabacTables.TransIdxLps[pStateIdx] << 1) | valMps);
    }

    private static byte[] CreateNextStates()
    {
        var states = new byte[256];
        for (var context = 0; context < 128; context++)
        {
            for (var binVal = 0; binVal < 2; binVal++)
            {
                var state = (byte)context;
                UpdateContextFromTables(ref state, binVal);
                states[(context << 1) | binVal] = state;
            }
        }

        return states;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EncodeDecision(ref byte context, int binVal)
    {
        Debug.Assert(_output is not null && binVal is 0 or 1);
        var pStateIdx = context >> 1;
        var valMps = context & 1;
        var qRangeIdx = (int)(_range >> 6) & 3;
        var ivlLpsRange = (uint)HevcCabacTables.RangeTabLps[(pStateIdx << 2) + qRangeIdx];
        var range = _range - ivlLpsRange;
        BinCountsInNalUnits++;
        UpdateContext(ref context, binVal);

        // The bins of many syntax elements are hard to predict: the interval of the least probable symbol is selected with
        // a mask instead of a branch. All the bits of lps are set for it
        var lps = (uint)-(binVal ^ valMps);
        _low += range & lps;
        range ^= (range ^ ivlLpsRange) & lps;
        _range = range;
        PropagateCarry();

        // Clause 9.3.5.4: the range is at least 6, and at least 256 - 2 for the most probable symbol
        Renormalize(BitOperations.LeadingZeroCount(range) - 23);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EncodeBypass(int binVal)
    {
        Debug.Assert(_output is not null && binVal is 0 or 1);
        BinCountsInNalUnits++;
        _low <<= 1;
        _lowBits++;
        if (binVal is not 0)
        {
            _low += _range;
            PropagateCarry();
        }

        WriteCompleteBytes();
    }

    public void EncodeBypassBits(uint value, int count)
    {
        Debug.Assert(_output is not null && count is >= 0 and <= 32);
        Debug.Assert(count is 32 || (value >> count) is 0);
        BinCountsInNalUnits += count;

        // At most 17 bits of ivlLow are held: 49 bits after the bins, and the product has at most 41 bits
        _low = (_low << count) + ((ulong)value * _range);
        _lowBits += count;
        PropagateCarry();
        WriteCompleteBytes();
    }

    public void EncodeTerminate(int binVal)
    {
        Debug.Assert(_output is not null && binVal is 0 or 1);
        BinCountsInNalUnits++;
        _range -= 2;
        if (binVal is 0)
        {
            if (_range < 256)
            {
                Renormalize(1);
            }

            return;
        }

        _low += _range;
        PropagateCarry();
        Flush();
    }

    public static long GetCabacZeroWordCount(long binCountsInNalUnits, long numBytesInVclNalUnits, int rawMinCuBits, long picSizeInMinCbsY)
    {
        // k = Ceil( ( Ceil( 3 * ( 32 * BinCountsInNalUnits - RawMinCuBits * PicSizeInMinCbsY ) / 1024 ) - NumBytesInVclNalUnits ) / 3 )
        var bits = 3 * ((32 * binCountsInNalUnits) - (rawMinCuBits * picSizeInMinCbsY));
        var k = CeilDivide(CeilDivide(bits, 1024) - numBytesInVclNalUnits, 3);
        return Math.Max(k, 0);
    }

    private static long CeilDivide(long dividend, long divisor)
    {
        var quotient = Math.DivRem(dividend, divisor, out var remainder);
        return remainder > 0 ? quotient + 1 : quotient;
    }

    // Clause 9.3.5.4 "Renormalization process in the arithmetic encoding engine": the range is doubled until it is at
    // least 256, and ivlLow with it
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Renormalize(int shift)
    {
        _range <<= shift;
        _low <<= shift;
        _lowBits += shift;
        WriteCompleteBytes();
    }

    // An addition to ivlLow that overflows the bits that are held changes the bits that are written: PutBit( 1 ) followed
    // by the outstanding bits as zeros, in the specification
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PropagateCarry()
    {
        if ((_low >> _lowBits) is 0)
            return;

        var output = _output!;
        output.PropagateCarry(output.Length - 1);
        _low &= (1UL << _lowBits) - 1;
    }

    // The bits above the 10 low bits of ivlLow are bits of the codeword
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteCompleteBytes()
    {
        while (_lowBits >= RegisterBits + 8)
        {
            _lowBits -= 8;
            _output!.Write((byte)(_low >> _lowBits));
            _low &= (1UL << _lowBits) - 1;
        }
    }

    // Figure 9-15 "Flowchart of flushing at termination": the range becomes 2, which the renormalization doubles 7 times,
    // then the bits 9 and 8 of ivlLow are written, followed by a bit equal to 1
    private void Flush()
    {
        var output = _output!;
        var value = (((_low << 7) >> 8) << 1) | 1;
        var bits = _lowBits + 7 - 8 + 1;

        // The bits up to the next byte are zero
        var padding = (8 - (bits & 7)) & 7;
        value <<= padding;
        bits += padding;
        while (bits > 0)
        {
            bits -= 8;
            output.Write((byte)(value >> bits));
        }

        _output = null;
    }
}
