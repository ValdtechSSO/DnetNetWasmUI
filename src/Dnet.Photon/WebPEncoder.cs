// Adapted from image 0.24.9 codecs/webp/encoder.rs (LICENSE-image-MIT).
using System.Buffers.Binary;

namespace Dnet.Photon;

internal static class WebPEncoder
{
    internal static byte[] Encode(PhotonImage image)
    {
        var bits = new BitStream();
        bits.Write(0x2f, 8);
        bits.Write(image.Width - 1, 14);
        bits.Write(image.Height - 1, 14);
        bits.Write(1, 4); // RGBA, version zero
        bits.Write(5, 3); // subtract green
        bits.Write(57, 6); // predictor transform
        bits.Write(0, 1);
        SingleSymbol(bits, 2); // predict from above
        for (var i = 0; i < 4; i++) SingleSymbol(bits, 0);
        bits.Write(0, 3); // end of transforms, no colour cache or meta codes

        var pixels = image.Pixels.ToArray();
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] -= pixels[i + 1];
            pixels[i + 2] -= pixels[i + 1];
        }
        var stride = image.Width * 4;
        for (var i = pixels.Length - 1; i >= stride; i--) pixels[i] -= pixels[i - stride];
        for (var i = stride - 1; i >= 4; i--) pixels[i] -= pixels[i - 4];
        pixels[3] -= 255;

        var green = new Huffman(280);
        var red = new Huffman(256);
        var blue = new Huffman(256);
        var alpha = new Huffman(256);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            red.Frequency[pixels[i]]++;
            green.Frequency[pixels[i + 1]]++;
            blue.Frequency[pixels[i + 2]]++;
            alpha.Frequency[pixels[i + 3]]++;
            var repeat = Run(pixels, ref i);
            if (repeat > 0) green.Frequency[RunSymbol(repeat, out _)]++;
        }
        green.WriteTree(bits);
        red.WriteTree(bits);
        blue.WriteTree(bits);
        alpha.WriteTree(bits);
        SingleSymbol(bits, 1); // distance of one pixel
        for (var i = 0; i < pixels.Length; i += 4)
        {
            green.Write(bits, pixels[i + 1]);
            red.Write(bits, pixels[i]);
            blue.Write(bits, pixels[i + 2]);
            alpha.Write(bits, pixels[i + 3]);
            var repeat = Run(pixels, ref i);
            if (repeat == 0) continue;
            green.Write(bits, RunSymbol(repeat, out var extra));
            bits.Write((repeat - 1) & ((1 << extra) - 1), extra);
        }

        var stream = bits.Finish();
        if ((stream.Count & 1) != 0) stream.Add(0);
        var file = new byte[checked(stream.Count + 20)];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), file.Length - 8);
        "WEBPVP8L"u8.CopyTo(file.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(16), stream.Count);
        stream.CopyTo(file, 20);
        return file;
    }

    private static int Run(byte[] pixels, ref int index)
    {
        var start = index;
        while (index < pixels.Length - 4 && index - start < 4096 * 4 &&
               pixels[index] == pixels[index + 4] && pixels[index + 1] == pixels[index + 5] &&
               pixels[index + 2] == pixels[index + 6] && pixels[index + 3] == pixels[index + 7])
            index += 4;
        return (index - start) / 4;
    }

    private static int RunSymbol(int repeat, out int extra)
    {
        extra = 0;
        var value = repeat - 1;
        while ((value >> extra) >= 4) extra++;
        return 256 + 2 * extra + (value >> extra);
    }

    private static void SingleSymbol(BitStream bits, int symbol)
    {
        bits.Write(symbol <= 1 ? 1 : 5, 3);
        bits.Write(symbol, symbol <= 1 ? 1 : 8);
    }

    private sealed class Huffman(int size)
    {
        internal readonly int[] Frequency = new int[size];
        private readonly byte[] lengths = new byte[size];
        private int[] codes = new int[size];

        internal void Write(BitStream bits, int symbol) => bits.Write(codes[symbol], lengths[symbol]);

        internal void WriteTree(BitStream bits)
        {
            var single = Build(15);
            if (single >= 0)
            {
                SingleSymbol(bits, single);
                return;
            }

            var meta = new Huffman(16);
            foreach (var length in lengths) meta.Frequency[length]++;
            var uniqueLength = meta.Build(7);
            bits.Write(30, 5); // normal tree, 19 code lengths
            ReadOnlySpan<byte> order = [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
            foreach (var index in order)
            {
                var length = index >= 16 ? 0 : meta.lengths[index];
                bits.Write(index == uniqueLength ? 1 : length, 3);
            }
            if (size == 256)
            {
                bits.Write(7, 4);
                bits.Write(254, 8);
            }
            else bits.Write(0, 1);
            if (uniqueLength < 0)
                foreach (var length in lengths) meta.Write(bits, length);
        }

        // Match Rust BinaryHeap's equal-frequency tie order, including pop's bottom-up repair.
        private int Build(int limit)
        {
            var nodes = new int[size];
            var weights = new int[2 * size];
            var parent = new int[2 * size];
            var count = 0;
            for (var i = 0; i < size; i++)
            {
                if (Frequency[i] == 0) continue;
                weights[i] = Frequency[i];
                nodes[count++] = i;
            }
            if (count <= 1) return nodes[0];
            for (var i = count / 2 - 1; i >= 0; i--)
                Sift(nodes, weights, count, i, false);
            var next = size;
            while (count > 1)
            {
                var first = nodes[0];
                nodes[0] = nodes[--count];
                Sift(nodes, weights, count, 0, true);
                var second = nodes[0];
                parent[first] = parent[second] = next;
                weights[next] = weights[first] + weights[second];
                nodes[0] = next++;
                Sift(nodes, weights, count, 0, false);
            }

            var depth = new byte[next];
            var longest = 0;
            for (var i = next - 2; i >= 0; i--)
            {
                if (weights[i] == 0) continue;
                depth[i] = (byte)(depth[parent[i]] + 1);
                if (i >= size) continue;
                lengths[i] = depth[i];
                longest = Math.Max(longest, depth[i]);
            }
            if (longest > limit) LimitLengths(limit);
            codes = BitStream.Codes(lengths, limit);
            return -1;
        }

        private static void Sift(int[] heap, int[] weights, int count, int pos, bool pop)
        {
            var value = heap[pos];
            while (2 * pos + 1 < count)
            {
                var child = 2 * pos + 1;
                if (child + 1 < count && weights[heap[child + 1]] <= weights[heap[child]]) child++;
                if (!pop && weights[value] <= weights[heap[child]]) break;
                heap[pos] = heap[child];
                pos = child;
            }
            if (pop)
            {
                while (pos > 0 && weights[value] < weights[heap[(pos - 1) / 2]])
                {
                    heap[pos] = heap[(pos - 1) / 2];
                    pos = (pos - 1) / 2;
                }
            }
            heap[pos] = value;
        }

        private void LimitLengths(int limit)
        {
            var counts = new int[limit + 1];
            var total = 0;
            foreach (var length in lengths)
            {
                if (length == 0) continue;
                var capped = Math.Min((int)length, limit);
                counts[capped]++;
                total += 1 << (limit - capped);
            }
            while (total > 1 << limit)
            {
                var shorter = limit - 1;
                while (counts[shorter] == 0) shorter--;
                counts[shorter]--;
                counts[shorter + 1] += 2;
                counts[limit]--;
                total--;
            }
            var order = WebPSymbolOrder.Sort(Frequency);
            var current = limit;
            foreach (var index in order)
            {
                if (Frequency[index] == 0) continue;
                while (counts[current] == 0) current--;
                lengths[index] = (byte)current;
                counts[current]--;
            }
        }
    }
}
