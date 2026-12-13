// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Numerics;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1SymbolEncoder
{
    // The bits of low that are held: at least the 16 bits that an addition changes, flushed by bytes above that
    private const int FlushThreshold = 24;

    private PooledPayloadWriter? _output;
    private int _start;
    private ulong _low;
    private int _lowBits;
    private uint _range;
    private bool _disableCdfUpdate;

    public void Initialize(PooledPayloadWriter output, bool disableCdfUpdate)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _start = output.Length;
        _disableCdfUpdate = disableCdfUpdate;
        _low = 0;
        _lowBits = 15;
        _range = 1 << 15;
    }

    public void WriteSymbol(Span<ushort> cdf, int symbol)
    {
        var n = cdf.Length - 1;
        Debug.Assert((uint)symbol < (uint)n);
        var range = _range;
        var prev = symbol is 0 ? range : GetLowerBound(range, cdf[symbol - 1], n - symbol);
        var cur = GetLowerBound(range, cdf[symbol], n - symbol - 1);
        Encode(cur, prev);
        if (!_disableCdfUpdate)
            Av1Cdf.Update(cdf, symbol);
    }

    public void WriteBool(int value)
    {
        // read_symbol with the distribution { 1 << 14, 1 << 15, 0 }, which is not adapted
        var range = _range;
        var split = GetLowerBound(range, 1 << 14, 1);
        if (value is not 0)
        {
            Encode(0, split);
        }
        else
        {
            Encode(split, range);
        }
    }

    public void WriteLiteral(int value, int count)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            WriteBool((value >> i) & 1);
        }
    }

    public void WriteNonSymmetric(int value, int valueCount)
    {
        Debug.Assert((uint)value < (uint)valueCount);
        var w = BitOperations.Log2((uint)valueCount) + 1;
        var m = (1 << w) - valueCount;
        if (value < m)
        {
            WriteLiteral(value, w - 1);
            return;
        }

        var coded = value + m;
        WriteLiteral(coded >> 1, w - 1);
        WriteLiteral(coded & 1, 1);
    }

    public int Finish()
    {
        var output = _output ?? throw new InvalidOperationException("The symbol encoder is not initialized.");

        // The smallest number of the interval whose 15 low bits are 011111111111111: inverted, a one bit then zero bits
        var end = (_low & ~0x7FFFUL) | 0x3FFF;
        if (end < _low)
            end += 0x8000;

        if ((end >> _lowBits) is not 0)
        {
            output.PropagateCarry(output.Length - 1);
            end &= (1UL << _lowBits) - 1;
        }

        // The 14 low bits are zero bits of the stream, like the bits that follow the end of the data: they are not written
        var bits = _lowBits - 14;
        var value = end >> 14;
        var padding = (8 - (bits & 7)) & 7;
        value = (value << padding) | ((1UL << padding) - 1);
        bits += padding;
        while (bits > 0)
        {
            bits -= 8;
            output.Write((byte)(value >> bits));
        }

        var data = output.WrittenSpan[_start..];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)~data[i];
        }

        _output = null;
        return data.Length;
    }

    // The lower bound of the interval of a symbol, from the cumulative value that ends it and the number of symbols after it
    private static uint GetLowerBound(uint range, int cumulative, int followingSymbols)
    {
        var f = (uint)((1 << 15) - cumulative);
        return (((range >> 8) * (f >> Av1Constants.EcProbShift)) >> (7 - Av1Constants.EcProbShift)) + (uint)(Av1Constants.EcMinProb * followingSymbols);
    }

    // The value of the decoder is in [cur, prev): SymbolValue -= cur and SymbolRange = prev - cur, then both are scaled
    // until the range has 16 bits again
    private void Encode(uint cur, uint prev)
    {
        var output = _output!;
        _low += cur;
        if ((_low >> _lowBits) is not 0)
        {
            output.PropagateCarry(output.Length - 1);
            _low &= (1UL << _lowBits) - 1;
        }

        var range = prev - cur;
        var bits = 15 - BitOperations.Log2(range);
        _range = range << bits;
        _low <<= bits;
        _lowBits += bits;
        while (_lowBits >= FlushThreshold)
        {
            _lowBits -= 8;
            output.Write((byte)(_low >> _lowBits));
            _low &= (1UL << _lowBits) - 1;
        }
    }
}
