// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly ref struct JpegXlMaTreeTable
{
    public const int BufferLength = (MaxPropertyTableLength * MaxWordCount) + MaxLeafCount;

    public const int SlotBufferLength = MaxPropertyCount;

    private const int MaxPropertyCount = 16;
    private const int MaxPropertyIndex = 256;
    private const int MaxLeafCount = 256;
    private const int MaxNodeCount = (2 * MaxLeafCount) - 1;
    private const int MaxPropertyTableLength = 4096;
    private const int MaxWordCount = MaxLeafCount / 64;

    private readonly ReadOnlySpan<ulong> _buffer;
    private readonly ReadOnlySpan<Slot> _slots;
    private readonly int _leafOffset;
    private readonly bool _isWide;

    private JpegXlMaTreeTable(ReadOnlySpan<ulong> buffer, ReadOnlySpan<Slot> slots, int leafOffset, bool isWide)
    {
        _buffer = buffer;
        _slots = slots;
        _leafOffset = leafOffset;
        _isWide = isWide;
    }

    public static bool TryCreate(ReadOnlySpan<JpegXlMaTreeNode> nodes, JpegXlEntropyDecoder? decoder, Span<ulong> buffer, Span<Slot> slotBuffer, bool anyProperty, out JpegXlMaTreeTable table)
    {
        table = default;
        if (!IsCandidate(nodes, anyProperty))
            return false;

        // The properties, the slot of each one, and the range of their split values
        Span<int> slotOfProperty = stackalloc int[MaxPropertyIndex];
        slotOfProperty.Fill(-1);
        Span<int> properties = stackalloc int[MaxPropertyCount];
        Span<int> smallest = stackalloc int[MaxPropertyCount];
        Span<int> largest = stackalloc int[MaxPropertyCount];
        var propertyCount = 0;
        foreach (ref readonly var node in nodes)
        {
            if (node.IsLeaf)
                continue;

            var slot = slotOfProperty[node.Property];
            if (slot < 0)
            {
                slot = propertyCount++;
                slotOfProperty[node.Property] = slot;
                properties[slot] = node.Property;
                smallest[slot] = node.ValueOrOffset;
                largest[slot] = node.ValueOrOffset;
            }

            smallest[slot] = Math.Min(smallest[slot], node.ValueOrOffset);
            largest[slot] = Math.Max(largest[slot], node.ValueOrOffset);
        }

        // The leaves of each subtree, numbered from left to right: the leaves under each node are counted from the last
        // node (the children follow their parent), then each node gives its first leaf to its children
        Debug.Assert(nodes.Length <= MaxNodeCount);
        Span<int> leafCounts = stackalloc int[nodes.Length];
        Span<int> firstLeaves = stackalloc int[nodes.Length];
        for (var i = nodes.Length - 1; i >= 0; i--)
        {
            ref readonly var node = ref nodes[i];
            leafCounts[i] = node.IsLeaf ? 1 : leafCounts[node.LeftOrContext] + leafCounts[node.RightOrPredictor];
        }

        var leafCount = leafCounts[0];
        if (leafCount > MaxLeafCount)
            return false;

        var wordCount = leafCount <= 128 ? 2 : 4;
        firstLeaves[0] = 0;
        for (var i = 0; i < nodes.Length; i++)
        {
            ref readonly var node = ref nodes[i];
            if (!node.IsLeaf)
            {
                firstLeaves[node.LeftOrContext] = firstLeaves[i];
                firstLeaves[node.RightOrPredictor] = firstLeaves[i] + leafCounts[node.LeftOrContext];
            }
        }

        // The tables of the properties, from the smallest split value to the largest one plus one, every leaf set
        long tableLength = 0;
        for (var slot = 0; slot < propertyCount; slot++)
        {
            tableLength += (long)largest[slot] - smallest[slot] + 2;
            if (tableLength > MaxPropertyTableLength)
                return false;
        }

        var tableOffset = 0;
        for (var slot = 0; slot < propertyCount; slot++)
        {
            var length = largest[slot] - smallest[slot] + 2;
            slotBuffer[slot] = new Slot(properties[slot], smallest[slot], length - 1, tableOffset);
            tableOffset += length * wordCount;
        }

        buffer[..tableOffset].Fill(ulong.MaxValue);

        // A decision is false for the values up to its split value, and rules out the leaves of its left child: the
        // decisions are first recorded at their split value, then the masks are combined from the largest value down
        foreach (ref readonly var node in nodes)
        {
            if (node.IsLeaf)
                continue;

            var slot = slotBuffer[slotOfProperty[node.Property]];
            var mask = buffer.Slice(slot.TableOffset + ((node.ValueOrOffset - slot.Low) * wordCount), wordCount);
            var first = firstLeaves[node.LeftOrContext];
            var last = first + leafCounts[node.LeftOrContext] - 1;
            for (var word = first >> 6; word <= last >> 6; word++)
            {
                // The bits of the leaves of the word, from the first one to the last one
                var low = Math.Max(first, word << 6) & 63;
                var high = Math.Min(last, (word << 6) + 63) & 63;
                mask[word] &= ~(((2UL << (high - low)) - 1) << low);
            }
        }

        for (var slot = 0; slot < propertyCount; slot++)
        {
            var info = slotBuffer[slot];
            var masks = buffer.Slice(info.TableOffset, (info.Last + 1) * wordCount);
            for (var position = masks.Length - (2 * wordCount); position >= 0; position -= wordCount)
            {
                for (var word = 0; word < wordCount; word++)
                {
                    masks[position + word] &= masks[position + wordCount + word];
                }
            }
        }

        // The leaves, with the cluster of their context in the high byte (a tree has fewer than 2^24 nodes, and a stream
        // fewer than 256 clusters)
        var leaves = buffer.Slice(tableOffset, wordCount * 64);
        leaves.Clear();
        for (var i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsLeaf)
            {
                leaves[firstLeaves[i]] = (uint)(i | ((decoder?.GetCluster(nodes[i].LeftOrContext) ?? 0) << 24));
            }
        }

        table = new JpegXlMaTreeTable(buffer[..(tableOffset + leaves.Length)], slotBuffer[..propertyCount], tableOffset, wordCount == 4);
        return true;
    }

    public static bool IsCandidate(ReadOnlySpan<JpegXlMaTreeNode> nodes, bool anyProperty) => IsCandidate(nodes, anyProperty, MaxPropertyCount);

    public static bool IsCandidate(ReadOnlySpan<JpegXlMaTreeNode> nodes, bool anyProperty, int maxPropertyCount)
    {
        if (nodes.Length > MaxNodeCount || nodes[0].IsLeaf)
            return false;

        Span<bool> used = stackalloc bool[MaxPropertyIndex];
        used.Clear();
        var count = 0;
        foreach (ref readonly var node in nodes)
        {
            if (node.IsLeaf)
                continue;

            var property = node.Property;
            if (anyProperty ? (uint)property >= MaxPropertyIndex : property is < 2 or > JpegXlMaTree.WeightedProperty or 8)
                return false;

            if (!used[property])
            {
                used[property] = true;
                count++;
            }
        }

        return count <= Math.Min(maxPropertyCount, MaxPropertyCount);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetCell(int x, int y, int maxError, long left, long top, long topLeft, long topRight, long leftLeft, long topTop)
    {
        var mask0 = ulong.MaxValue;
        var mask1 = ulong.MaxValue;
        var mask2 = ulong.MaxValue;
        var mask3 = ulong.MaxValue;
        var buffer = _buffer;
        foreach (ref readonly var slot in _slots)
        {
            // The properties are those of the general loop of the Modular decoder; the property of a slot does not change,
            // so the branch of the switch is predictable
            int value = slot.Property switch
            {
                2 => y,
                3 => x,
                4 => (int)Magnitude(top),
                5 => (int)Magnitude(left),
                6 => (int)top,
                7 => (int)left,
                9 => (int)(left + top - topLeft),
                10 => (int)(left - topLeft),
                11 => (int)(topLeft - top),
                12 => (int)(top - topRight),
                13 => (int)(top - topTop),
                14 => (int)(left - leftLeft),
                _ => maxError,
            };

            var position = GetPosition(value, in slot);
            if (_isWide)
            {
                var mask = slot.TableOffset + (position * 4);
                mask0 &= buffer[mask];
                mask1 &= buffer[mask + 1];
                mask2 &= buffer[mask + 2];
                mask3 &= buffer[mask + 3];
            }
            else
            {
                var mask = slot.TableOffset + (position * 2);
                mask0 &= buffer[mask];
                mask1 &= buffer[mask + 1];
            }
        }

        return GetFirstLeaf(mask0, mask1, mask2, mask3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetCell(ReadOnlySpan<int> properties)
    {
        var mask0 = ulong.MaxValue;
        var mask1 = ulong.MaxValue;
        var mask2 = ulong.MaxValue;
        var mask3 = ulong.MaxValue;
        var buffer = _buffer;
        foreach (ref readonly var slot in _slots)
        {
            var position = GetPosition(properties[slot.Property], in slot);
            if (_isWide)
            {
                var mask = slot.TableOffset + (position * 4);
                mask0 &= buffer[mask];
                mask1 &= buffer[mask + 1];
                mask2 &= buffer[mask + 2];
                mask3 &= buffer[mask + 3];
            }
            else
            {
                var mask = slot.TableOffset + (position * 2);
                mask0 &= buffer[mask];
                mask1 &= buffer[mask + 1];
            }
        }

        return GetFirstLeaf(mask0, mask1, mask2, mask3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetCellVector(ReadOnlySpan<int> properties)
    {
        var low = Vector128<ulong>.AllBitsSet;
        var high = Vector128<ulong>.AllBitsSet;
        foreach (ref readonly var slot in _slots)
        {
            Combine(properties[slot.Property], in slot, ref low, ref high);
        }

        return GetFirstLeaf(low, high);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetPosition(int value, in Slot slot)
    {
        var position = (long)value - slot.Low;
        position &= ~(position >> 63);
        var beyond = slot.Last - position;
        position += beyond & (beyond >> 63);
        return (int)position;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Combine(int value, in Slot slot, ref Vector128<ulong> low, ref Vector128<ulong> high)
    {
        var position = GetPosition(value, in slot);
        ref var start = ref MemoryMarshal.GetReference(_buffer);
        if (_isWide)
        {
            var offset = (nuint)(slot.TableOffset + (position * 4));
            unsafe
            {
                // The position is within the table of the property, whose masks are in the buffer
                low &= Vector128.LoadUnsafe(ref start, offset);
                high &= Vector128.LoadUnsafe(ref start, offset + 2);
            }
        }
        else
        {
            var offset = (nuint)(slot.TableOffset + (position * 2));
            unsafe
            {
                // The position is within the table of the property, whose masks are in the buffer
                low &= Vector128.LoadUnsafe(ref start, offset);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetFirstLeaf(Vector128<ulong> low, Vector128<ulong> high) => GetFirstLeaf(low.GetElement(0), low.GetElement(1), high.GetElement(0), high.GetElement(1));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetFirstLeaf(ulong mask0, ulong mask1, ulong mask2, ulong mask3)
    {
        // The first leaf left: the zeros of the first word that is not zero, plus 64 for each zero word before it
        var zeros = BitOperations.TrailingZeroCount(mask0);
        var count = zeros;
        var isZero = -(zeros >> 6);
        zeros = BitOperations.TrailingZeroCount(mask1);
        count += zeros & isZero;
        if (_isWide)
        {
            isZero &= -(zeros >> 6);
            zeros = BitOperations.TrailingZeroCount(mask2);
            count += zeros & isZero;
            isZero &= -(zeros >> 6);
            count += BitOperations.TrailingZeroCount(mask3) & isZero;
        }

        return (int)_buffer[_leafOffset + count];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Magnitude(long value) => (value ^ (value >> 63)) - (value >> 63);

    [StructLayout(LayoutKind.Auto)]
    internal readonly record struct Slot(int Property, int Low, int Last, int TableOffset);
}
