// Adapted from image 0.24.9 codecs/webp/encoder.rs (LICENSE-image-MIT).
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image;

internal static class WebPEncoder
{
    internal static byte[] Encode(RgbaImage image) => Encode(image, new uint[image.Width * image.Height]);

    // A worker can reuse its private prediction buffer across exports.
    internal static byte[] Encode(RgbaImage image, uint[] pixels)
    {
        if (pixels.Length != image.Width * image.Height) throw new ArgumentException("Wrong prediction buffer size.", nameof(pixels));
        Predict(image, pixels);
        return EncodePredicted(image, pixels, [], out _);
    }

    // Only the editor worker gives up ownership of the entire frame. Walk
    // backwards so each predictor still sees the unmodified preceding pixel.
    internal static ReadOnlySpan<byte> EncodeDisposable(RgbaImage image, ref byte[] scratch)
    {
        image.ValidateDimensions(16384);
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        Predict(image, pixels);
        scratch = EncodePredicted(image, pixels, scratch, out int size);
        return scratch.AsSpan(0, size);
    }

    private static byte[] EncodePredicted(RgbaImage image, ReadOnlySpan<uint> pixels, byte[] scratch, out int size)
    {
        var bits = new BitStream();
        Header(bits, image.Width, image.Height);
        var green = new Huffman(280);
        var red = new Huffman(256);
        var blue = new Huffman(256);
        var alpha = new Huffman(256);
        long extraBits = 0;
        int zeroAlpha = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            uint v = pixels[i];
            red.Frequency[(byte)v]++;
            green.Frequency[(byte)(v >> 8)]++;
            blue.Frequency[(byte)(v >> 16)]++;
            if ((v >> 24) == 0) zeroAlpha++;
            else alpha.Frequency[v >> 24]++;
            if (i + 1 == pixels.Length || pixels[i + 1] != v) continue;
            int repeat = Run(pixels, i);
            i += repeat;
            green.Frequency[RunSymbol(repeat, out int extra)]++;
            extraBits += extra;
        }
        alpha.Frequency[0] = zeroAlpha;
        green.WriteTree(bits);
        red.WriteTree(bits);
        blue.WriteTree(bits);
        alpha.WriteTree(bits);
        SingleSymbol(bits, 1); // distance of one pixel

        // Once the trees are known, the histograms give the exact payload
        // length. Reserve the RIFF file once, including its even-byte padding.
        long total = (long)bits.CompleteBytes * 8 + bits.PendingBits + extraBits
            + green.BitLength() + red.BitLength() + blue.BitLength() + alpha.BitLength();
        int length = checked((int)((total + 15) / 16 * 2));
        size = checked(length + 20);
        var file = scratch.Length >= size ? scratch : new byte[size];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), size - 8);
        "WEBPVP8L"u8.CopyTo(file.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(16), length);
        long cursor = (20 + bits.CompleteBytes) * 8L + bits.PendingBits;
        bits.Finish().CopyTo(file, 20);
        uint tail = (cursor & 7) == 0 ? 0u : file[cursor >> 3];

        var g = green.Packed();
        var r = red.Packed();
        var b = blue.Packed();
        var a = alpha.Packed();
        // Constant alpha has no code bits. In this case all three literal
        // codes plus the previous tail fit in a single unaligned 64-bit store.
        bool plainRgb = alpha.BitLength() == 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            uint v = pixels[i];
            uint cg = g[(byte)(v >> 8)], cr = r[(byte)v], cb = b[(byte)(v >> 16)];
            uint lo = (cg >> 8) | ((cr >> 8) << (byte)cg);
            int first = (byte)cg + (byte)cr;
            int shift = (int)cursor & 7;
            int position = (int)(cursor >> 3);
            int count = first + (byte)cb;
            ulong literal = lo | ((ulong)(cb >> 8) << first);
            if (!plainRgb)
            {
                uint ca = a[v >> 24];
                literal |= (ulong)(ca >> 8) << count;
                count += (byte)ca;
            }
            int used = count + shift;
            if (used < 64 && position <= file.Length - 8)
            {
                ulong word = tail | (literal << shift);
                BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(position), word);
                tail = (uint)(word >> (used & ~7));
            }
            else tail = Put(file, cursor, tail, literal, count);
            cursor += count;
            if (i + 1 == pixels.Length || pixels[i + 1] != v) continue;
            int repeat = Run(pixels, i);
            i += repeat;
            uint code = g[RunSymbol(repeat, out int extra)];
            uint offset = (uint)(repeat - 1) & ((1u << extra) - 1);
            int runLength = (byte)code + extra;
            tail = Put(file, cursor, tail, (code >> 8) | (offset << (byte)code), runLength);
            cursor += runLength;
        }
        if ((cursor & 7) != 0) file[cursor >> 3] = (byte)tail;
        if ((cursor + 7) / 8 < size) file[size - 1] = 0; // RIFF padding can contain an old input byte.
        return file;
    }

    // One literal contains at most four 15-bit codes. Keep fewer than eight
    // pending bits. A full 64-bit write may carry up to three further bits.
    internal static uint Put(byte[] file, long cursor, uint tail, ulong value, int count)
    {
        int position = (int)(cursor >> 3);
        int shift = (int)cursor & 7;
        ulong word = tail | (value << shift);
        int n = (shift + count) >> 3;
        if (position <= file.Length - 8)
            BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(position), word);
        else
            for (int j = 0; j < n; j++) file[position + j] = (byte)(word >> (8 * j));
        return (uint)(n == 8 ? value >> (64 - shift) : word >> (n * 8));
    }

    private static void Predict(RgbaImage image, Span<uint> pixels) =>
        Predict(image.Pixels, pixels, image.Width * 4, default);

    internal static void Predict(ReadOnlySpan<byte> src, Span<uint> pixels, int stride, ReadOnlySpan<byte> above)
    {
        var output = MemoryMarshal.AsBytes(pixels);
        // Green subtraction commutes with the spatial difference modulo 256.
        // The first row predicts from the left, all later rows from above.
        int end = stride;
        if (PackedSimd.IsSupported) end += (src.Length - stride) & ~15;
        for (int i = src.Length - 4; i >= end; i -= 4)
            Difference(src, output, i, i - stride);
        if (PackedSimd.IsSupported)
        {
            var current = MemoryMarshal.Cast<byte, Vector128<byte>>(src[stride..]);
            var prior = MemoryMarshal.Cast<byte, Vector128<byte>>(src);
            var dst = MemoryMarshal.Cast<byte, Vector128<byte>>(output[stride..]);
            var green = Vector128.Create((byte)1, 255, 1, 255, 5, 255, 5, 255, 9, 255, 9, 255, 13, 255, 13, 255);
            for (int i = current.Length - 1; i >= 0; i--)
            {
                var delta = current[i] - prior[i];
                dst[i] = delta - PackedSimd.Swizzle(delta, green);
            }
        }
        if (above.IsEmpty)
        {
            for (int i = stride - 4; i >= 0; i -= 4)
                Difference(src, output, i, i - 4);
        }
        else
        {
            for (int i = 0; i < stride; i += 4)
            {
                int g = src[i + 1] - above[i + 1];
                output[i] = (byte)(src[i] - above[i] - g);
                output[i + 1] = (byte)g;
                output[i + 2] = (byte)(src[i + 2] - above[i + 2] - g);
                output[i + 3] = (byte)(src[i + 3] - above[i + 3]);
            }
        }
        if (!BitConverter.IsLittleEndian) BinaryPrimitives.ReverseEndianness(pixels, pixels);

        static void Difference(ReadOnlySpan<byte> src, Span<byte> dst, int i, int j)
        {
            int g = src[i + 1] - (j < 0 ? 0 : src[j + 1]);
            dst[i] = (byte)(src[i] - (j < 0 ? 0 : src[j]) - g);
            dst[i + 1] = (byte)g;
            dst[i + 2] = (byte)(src[i + 2] - (j < 0 ? 0 : src[j + 2]) - g);
            dst[i + 3] = (byte)(src[i + 3] - (j < 0 ? 255 : src[j + 3]));
        }
    }

    // A compressed ALPH chunk is a headerless VP8L stream. Only its green
    // channel is significant. Filter vertically, using the left sample on row 0.
    internal static byte[] EncodeAlpha(RgbaImage frame)
    {
        int count = frame.Width * frame.Height;
        var pixels = frame.Pixels;
        var alpha = new byte[count + 1];
        var green = new Huffman(280);
        for (int i = 0; i < count; i++)
        {
            int p = i * 4 + 3;
            int predictor = i >= frame.Width ? pixels[p - frame.Width * 4] : i == 0 ? 0 : pixels[p - 4];
            byte delta = unchecked((byte)(pixels[p] - predictor));
            alpha[i + 1] = delta;
            green.Frequency[delta]++;
        }
        var bits = new BitStream();
        bits.Write(9, 8); // Compression method 1, vertical filter.
        bits.Write(0, 3); // No transforms, colour cache or entropy image.
        green.WriteTree(bits);
        SingleSymbol(bits, 0);
        SingleSymbol(bits, 0);
        SingleSymbol(bits, 255);
        SingleSymbol(bits, 1);
        for (int i = 1; i < alpha.Length; i++) green.Write(bits, alpha[i]);
        var compressed = bits.Finish();
        if (compressed.Count < alpha.Length) return compressed.ToArray();
        for (int i = 1; i < alpha.Length; i++) alpha[i] = pixels[4 * i - 1];
        return alpha;
    }

    private static int Run(ReadOnlySpan<uint> pixels, int index)
    {
        int start = index;
        uint value = pixels[index];
        int limit = Math.Min(start + 4096, pixels.Length - 1);
        do index++;
        while (index < limit && pixels[index + 1] == value);
        return index - start;
    }

    internal static void Header(BitStream bits, int width, int height)
    {
        bits.Write(0x2f, 8);
        bits.Write(width - 1, 14);
        bits.Write(height - 1, 14);
        bits.Write(1, 4); // RGBA, version zero
        bits.Write(5, 3); // subtract green
        bits.Write(57, 6); // predictor transform
        bits.Write(0, 1);
        SingleSymbol(bits, 2); // predict from above
        for (var i = 0; i < 4; i++) SingleSymbol(bits, 0);
        bits.Write(0, 3); // end of transforms, no colour cache or meta codes
    }

    internal static int RunSymbol(int repeat, out int extra)
    {
        extra = 0;
        var value = repeat - 1;
        while ((value >> extra) >= 4) extra++;
        return 256 + 2 * extra + (value >> extra);
    }

    internal static void SingleSymbol(BitStream bits, int symbol)
    {
        bits.Write(symbol <= 1 ? 1 : 5, 3);
        bits.Write(symbol, symbol <= 1 ? 1 : 8);
    }

    internal sealed class Huffman(int size)
    {
        internal readonly int[] Frequency = new int[size];
        private readonly byte[] lengths = new byte[size];
        private int[] codes = new int[size];

        internal void Reset()
        {
            Array.Clear(Frequency);
            Array.Clear(lengths);
            Array.Clear(codes);
        }

        internal void Write(BitStream bits, int symbol) => bits.Write(codes[symbol], lengths[symbol]);

        internal long BitLength()
        {
            long length = 0;
            for (int i = 0; i < size; i++) length += (long)Frequency[i] * lengths[i];
            return length;
        }

        // Load both the code and its bit count in one lookup.
        internal uint[] Packed()
        {
            var table = new uint[size];
            for (int i = 0; i < size; i++) table[i] = ((uint)codes[i] << 8) | lengths[i];
            return table;
        }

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
            // The alphabet contains at most 280 symbols. One bounded
            // workspace per tree avoids heap churn on repeated exports.
            Span<int> nodes = stackalloc int[size];
            Span<int> weights = stackalloc int[2 * size];
            Span<int> parent = stackalloc int[2 * size];
            weights.Clear();
            var count = 0;
            for (var i = 0; i < size; i++)
            {
                if (Frequency[i] == 0) continue;
                weights[i] = Frequency[i];
                nodes[count++] = i;
            }
            if (count <= 1) return count == 0 ? 0 : nodes[0];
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

            Span<byte> depth = stackalloc byte[next];
            depth[next - 1] = 0;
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

        private static void Sift(Span<int> heap, ReadOnlySpan<int> weights, int count, int pos, bool pop)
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
