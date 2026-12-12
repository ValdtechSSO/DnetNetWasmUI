// Adapted from Rust core slice/sort at 3f43b1a636738f41c48df073c5bcb97a97bf8459 (MIT).
// Photon's VP8L length limiter sorts (index, frequency) pairs by frequency alone.
// Equal weights can straddle code lengths. Their order affects the compressed bytes.
namespace Dnet.Photon;

internal static class WebPSymbolOrder
{
    internal static int[] Sort(int[] frequency)
    {
        var order = new int[frequency.Length];
        var sorted = true;
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
            if (i > 0 && frequency[i] < frequency[i - 1]) sorted = false;
        }
        // Only the 256 and 280 entry alphabets reach partitioning. Both have a depth limit of 16.
        if (!sorted) SortRange(order, frequency, -1, 16);
        return order;
    }

    private static void SortRange(Span<int> order, int[] frequency, int ancestor, int depth)
    {
        if (order.Length <= 32)
        {
            SmallSort(order, frequency);
            return;
        }
        if (depth == 0)
        {
            HeapSort(order, frequency);
            return;
        }

        var pivot = Pivot(order, frequency);
        (order[0], order[pivot]) = (order[pivot], order[0]);
        var value = frequency[order[0]];
        var equalPartition = ancestor == value;
        // Cyclic partition visits the first non-pivot element last.
        var saved = order[1];
        var left = 1;
        for (var i = 2; i <= order.Length; i++)
        {
            var next = i == order.Length ? saved : order[i];
            order[i - 1] = order[left];
            order[left] = next;
            var weight = frequency[next];
            if (weight < value || (equalPartition && weight == value)) left++;
        }
        (order[0], order[left - 1]) = (order[left - 1], order[0]);
        if (!equalPartition) SortRange(order[..(left - 1)], frequency, ancestor, depth - 1);
        SortRange(order[left..], frequency, equalPartition ? -1 : value, depth - 1);
    }

    private static int Pivot(Span<int> order, int[] frequency)
    {
        var step = order.Length / 8;
        int a = 0, b = 4 * step, c = 7 * step;
        if (order.Length >= 64)
        {
            a += Pivot(order.Slice(a, step), frequency);
            b += Pivot(order.Slice(b, step), frequency);
            c += Pivot(order.Slice(c, step), frequency);
        }
        var ab = frequency[order[a]] < frequency[order[b]];
        var ac = frequency[order[a]] < frequency[order[c]];
        if (ab != ac) return a;
        return (frequency[order[b]] < frequency[order[c]]) != ab ? c : b;
    }

    private static void HeapSort(Span<int> order, int[] frequency)
    {
        for (var i = order.Length + order.Length / 2 - 1; i >= 0; i--)
        {
            var node = Math.Max(0, i - order.Length);
            if (i < order.Length) (order[0], order[i]) = (order[i], order[0]);
            var length = Math.Min(i, order.Length);
            while (2 * node + 1 < length)
            {
                var child = 2 * node + 1;
                if (child + 1 < length && frequency[order[child]] < frequency[order[child + 1]]) child++;
                if (frequency[order[node]] >= frequency[order[child]]) break;
                (order[node], order[child]) = (order[child], order[node]);
                node = child;
            }
        }
    }

    private static void SmallSort(Span<int> order, int[] frequency)
    {
        // Stable insertion after the sorting networks also merges the two halves.
        if (order.Length >= 18)
        {
            var middle = order.Length / 2;
            Network(order[..middle], frequency);
            Network(order[middle..], frequency);
        }
        else Network(order, frequency);
        for (var i = 1; i < order.Length; i++)
        {
            var value = order[i];
            var j = i;
            while (j > 0 && frequency[value] < frequency[order[j - 1]])
            {
                order[j] = order[j - 1];
                j--;
            }
            order[j] = value;
        }
    }

    private static void Network(Span<int> order, int[] frequency)
    {
        if (order.Length < 9) return;
        ReadOnlySpan<byte> pairs = order.Length < 13 ? Nine : Thirteen;
        for (var i = 0; i < pairs.Length; i += 2)
        {
            var a = pairs[i];
            var b = pairs[i + 1];
            if (frequency[order[b]] < frequency[order[a]]) (order[a], order[b]) = (order[b], order[a]);
        }
    }

    private static ReadOnlySpan<byte> Nine =>
    [
        0, 3,  1, 7,  2, 5,  4, 8,  0, 7,  2, 4,  3, 8,  5, 6,
        0, 2,  1, 3,  4, 5,  7, 8,  1, 4,  3, 6,  5, 7,  0, 1,
        2, 4,  3, 5,  6, 8,  2, 3,  4, 5,  6, 7,  1, 2,  3, 4,
        5, 6,
    ];

    private static ReadOnlySpan<byte> Thirteen =>
    [
        0, 12,  1, 10,  2, 9,  3, 7,  5, 11,  6, 8,  1, 6,  2, 3,
        4, 11,  7, 9,  8, 10,  0, 4,  1, 2,  3, 6,  7, 8,  9, 10,
        11, 12,  4, 6,  5, 9,  8, 11,  10, 12,  0, 5,  3, 8,  4, 7,
        6, 11,  9, 10,  0, 1,  2, 5,  6, 9,  7, 8,  10, 11,  1, 3,
        2, 4,  5, 6,  9, 10,  1, 2,  3, 4,  5, 7,  6, 8,  2, 3,
        4, 5,  6, 7,  8, 9,  3, 4,  5, 6,
    ];
}
