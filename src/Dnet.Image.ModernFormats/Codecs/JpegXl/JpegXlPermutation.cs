// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Numerics;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class JpegXlPermutation
{
    public const int ContextCount = 8;

    public static int[] Read(JpegXlBitReader reader, int size, int skip, AllocationScope scope)
    {
        using var code = JpegXlEntropyCode.Read(reader, ContextCount, scope);
        using var decoder = new JpegXlEntropyDecoder(code, scope);
        decoder.Begin(reader);
        var permutation = new int[size];
        Read(reader, decoder, permutation, skip, scope);
        decoder.EnsureFinalState();
        return permutation;
    }

    public static void Read(JpegXlBitReader reader, JpegXlEntropyDecoder decoder, Span<int> permutation, int skip, AllocationScope scope)
    {
        var size = permutation.Length;
        var end = (long)decoder.Read(reader, GetContext((uint)size)) + skip;
        if (end > size)
            throw JpegXlFormat.Invalid("a permutation is longer than what it permutes.");

        // The Lehmer code, then the element of each rank among the unused ones: a Fenwick tree counts them
        using var work = Av1PooledArray<int>.Rent(scope, (3L * size) + 1, clear: true);
        var lehmer = work.Span[..size];
        uint last = 0;
        for (var i = skip; i < end; i++)
        {
            last = decoder.Read(reader, GetContext(last));
            if (last >= size - i)
                throw JpegXlFormat.Invalid("a permutation names an element that is already used.");

            lehmer[i] = (int)last;
            if ((i & 0xFF) == 0xFF && reader.IsOverrun)
                throw JpegXlFormat.Invalid("a permutation is truncated.");
        }

        var tree = work.Span[size..((2 * size) + 1)];
        var used = work.Span[((2 * size) + 1)..];
        for (var i = 1; i <= size; i++)
        {
            tree[i] = i & -i;
        }

        var highestBit = size == 0 ? 0 : 1 << BitOperations.Log2((uint)size);
        for (var i = 0; i < end; i++)
        {
            // Find the element that has lehmer[i] unused elements before it
            var rank = lehmer[i];
            var position = 0;
            for (var step = highestBit; step > 0; step >>= 1)
            {
                var next = position + step;
                if (next <= size && tree[next] <= rank)
                {
                    position = next;
                    rank -= tree[next];
                }
            }

            permutation[i] = position;
            used[position] = 1;
            for (var j = position + 1; j <= size; j += j & -j)
            {
                tree[j]--;
            }
        }

        // The codes after the end are zeros: the unused elements follow in increasing order
        var unused = 0;
        for (var i = (int)end; i < size; i++)
        {
            while (used[unused] != 0)
            {
                unused++;
            }

            permutation[i] = unused++;
        }
    }

    private static int GetContext(uint value) => value == 0 ? 0 : Math.Min(BitOperations.Log2(value) + 1, ContextCount - 1);
}
