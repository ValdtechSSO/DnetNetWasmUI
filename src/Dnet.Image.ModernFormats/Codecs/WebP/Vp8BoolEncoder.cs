// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Numerics;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Vp8BoolEncoder : IDisposable
{
    private readonly PooledPayloadWriter _output;
    private uint _range = 255;
    private uint _bottom;
    private int _bitCount = 24;

    public Vp8BoolEncoder(AllocationScope scope)
    {
        _output = new PooledPayloadWriter(scope);
    }

    public ReadOnlyMemory<byte> WrittenMemory => _output.WrittenMemory;

    public int Length => _output.Length;

    public void WriteBool(int probability, bool value)
    {
        var split = 1 + (((_range - 1) * (uint)probability) >> 8);
        if (value)
        {
            _bottom += split;
            _range -= split;
        }
        else
        {
            _range = split;
        }

        if (_range < 128)
        {
            Normalize();
        }
    }

    private void Normalize()
    {
        var shift = BitOperations.LeadingZeroCount(_range) - 24;
        _range <<= shift;
        while (shift > 0)
        {
            var run = Math.Min(shift, _bitCount);
            var carries = BitOperations.PopCount(_bottom >> (32 - run));
            for (var i = 0; i < carries; i++)
            {
                _output.PropagateCarry(_output.Length - 1);
            }

            _bottom <<= run;
            _bitCount -= run;
            shift -= run;
            if (_bitCount == 0)
            {
                _output.Write((byte)(_bottom >> 24));
                _bottom &= (1u << 24) - 1;
                _bitCount = 8;
            }
        }
    }

    public void WriteBit(bool value) => WriteBool(128, value);

    public void WriteLiteral(int value, int bits)
    {
        while (bits-- > 0)
        {
            WriteBit(((value >> bits) & 1) != 0);
        }
    }

    public void WriteOptionalSigned(int value, int bits)
    {
        WriteBit(value != 0);
        if (value != 0)
        {
            WriteLiteral(Math.Abs(value), bits);
            WriteBit(value < 0);
        }
    }

    public void WriteTree(ReadOnlySpan<sbyte> tree, ReadOnlySpan<byte> probabilities, int value) => WriteTreePath(tree, probabilities, GetTreePath(tree, value));

    public void WriteTreePath(ReadOnlySpan<sbyte> tree, ReadOnlySpan<byte> probabilities, int path)
    {
        var bits = path >> 8;
        var node = 0;
        for (var i = (path & 0xFF) - 1; i >= 0; i--)
        {
            var bit = (bits >> i) & 1;
            WriteBool(probabilities[node >> 1], bit != 0);
            node = tree[node + bit];
        }
    }

    public static int GetTreePath(ReadOnlySpan<sbyte> tree, int value)
    {
        Span<int> path = stackalloc int[16];
        var length = FindPath(tree, 0, -value, path, 0);
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value is not a leaf of the tree.");

        var bits = 0;
        for (var i = 0; i < length; i++)
        {
            bits = (bits << 1) | path[i];
        }

        return (bits << 8) | length;
    }

    public void Flush()
    {
        var count = _bitCount;
        var value = _bottom;
        if ((value & (1u << (32 - count))) != 0)
        {
            _output.PropagateCarry(_output.Length - 1);
        }

        value <<= count & 7;
        count >>= 3;
        while (--count >= 0)
        {
            value <<= 8;
        }

        for (var i = 0; i < 4; i++)
        {
            _output.Write((byte)(value >> 24));
            value <<= 8;
        }
    }

    public void Dispose() => _output.Dispose();

    private static int FindPath(ReadOnlySpan<sbyte> tree, int node, int leaf, Span<int> path, int depth)
    {
        for (var bit = 0; bit < 2; bit++)
        {
            var next = tree[node + bit];
            path[depth] = bit;
            if (next <= 0)
            {
                if (next == leaf)
                    return depth + 1;
            }
            else
            {
                var length = FindPath(tree, next, leaf, path, depth + 1);
                if (length >= 0)
                    return length;
            }
        }

        return -1;
    }
}
