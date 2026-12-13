// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Image;

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

// VP8L subset emitted by the Photon 0.3.3 encoder.
internal sealed class WebPDecoder(byte[] file)
{
    private int pos = 20;
    private CodecReader? reader;
    private int Next()
    {
        if (reader == null) return file[pos++];
        pos++;
        return reader.Next();
    }

    private uint bits;
    private int end;
    private int available;
    private static InvalidDataException Invalid() => new("Invalid VP8L stream.");
    private static NotSupportedException Unsupported() => new("Unsupported WebP profile. Supply a custom decoder.");

    private int Read(int n)
    {
        while (available < n)
        {
            if (pos >= end) throw Invalid();
            bits |= (uint)Next() << available;
            available += 8;
        }
        var result = (int)bits & ((1 << n) - 1);
        bits >>= n;
        available -= n;
        return result;
    }

    private int Bit() => Read(1);

    private int Symbol(PrefixCodes tree)
    {
        if (tree.Constant >= 0) return tree.Constant;
        if (available < 16)
        {
            if (pos <= end - 2)
            {
                bits |= (uint)(Next() | Next() << 8) << available;
                available += 16;
            }
            else if (pos < end)
            {
                bits |= (uint)Next() << available;
                available += 8;
            }
        }
        int entry = tree.Lookup[(int)bits & ((1 << PrefixCodes.Lookahead) - 1)];
        if (entry == 0) entry = tree.LongCode(PrefixCodes.Reverse((int)bits));
        var length = entry & 31;
        available -= length;
        if (available < 0) throw Invalid();
        bits >>= length;
        return entry >> 5;
    }

    internal RgbaImage Decode()
    {
        if (file.Length < 25 || !file.AsSpan(8, 8).SequenceEqual("WEBPVP8L"u8)) throw Unsupported();
        var length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(16));
        if ((uint)length > file.Length - 20) throw Invalid();
        end = length + 20;
        Header(out int width, out int height, out bool subtractGreen, out bool predict,
            out var green, out var red, out var blue, out var alpha, out var distance);
        var image = new RgbaImage(width, height);
        var p = image.Buffer;
        var literals = green.Constant < 0 && red.Constant < 0 && blue.Constant < 0 && alpha.Constant < 0;
        for (var i = 0; i < p.Length;)
        {
            if (literals)
            {
                i = ReadLiterals(p, i, green.Lookup, red.Lookup, blue.Lookup, alpha.Lookup, subtractGreen);
                if (i == p.Length) break;
            }
            var code = Symbol(green);
            if (code < 256)
            {
                // Adding green commutes with the supported predictor (modulo 256).
                // Do it on literals so that back-references also copy restored colours.
                var offset = subtractGreen ? code : 0;
                p[i++] = (byte)(Symbol(red) + offset);
                p[i++] = (byte)code;
                p[i++] = (byte)(Symbol(blue) + offset);
                p[i++] = (byte)Symbol(alpha);
                continue;
            }
            var run = Length(code - 256) * 4;
            var back = Length(Symbol(distance));
            var delta = back switch { 1 => width, 2 => 1, > 120 => back - 120, _ => throw Unsupported() } * 4;
            if (delta > i || run > p.Length - i) throw Invalid();
            if (delta == 4)
            {
                var pixels = MemoryMarshal.Cast<byte, uint>(p.AsSpan(i - 4, run + 4));
                pixels[1..].Fill(pixels[0]);
                i += run;
            }
            else
            {
                for (var stop = i + run; i < stop; i++) p[i] = p[i - delta];
            }
        }
        if (predict)
        {
            p[3] += 255;
            var words = MemoryMarshal.Cast<byte, uint>(p.AsSpan());
            for (var i = 1; i < width; i++) words[i] = AddPixel(words[i], words[i - 1]);
            int index = width;
            if (PackedSimd.IsSupported && width >= 4)
            {
                // Prediction reads the already restored preceding row. Four
                // consecutive pixels never depend on each other for width >= 4.
                var rows = MemoryMarshal.Cast<byte, Vector128<byte>>(p.AsSpan());
                var target = MemoryMarshal.Cast<byte, Vector128<byte>>(p.AsSpan(width * 4));
                for (int i = 0; i < target.Length; i++) target[i] += rows[i];
                index += target.Length * 4;
            }
            for (int i = index; i < words.Length; i++) words[i] = AddPixel(words[i], words[i - width]);
        }
        return image;
    }

    private void Header(out int width, out int height, out bool subtractGreen, out bool predict,
        out PrefixCodes green, out PrefixCodes red, out PrefixCodes blue, out PrefixCodes alpha, out PrefixCodes distance)
    {
        if (Read(8) != 47) throw Invalid();
        width = Read(14) + 1;
        height = Read(14) + 1;
        Read(1);
        if (Read(3) != 0 || (long)width * height > 64 * 1024 * 1024) throw Unsupported();
        subtractGreen = false;
        predict = false;
        while (Bit() != 0)
        {
            switch (Read(2))
            {
                case 2 when !subtractGreen && !predict:
                    subtractGreen = true;
                    break;
                case 0 when !predict:
                    predict = true;
                    Read(3);
                    if (Bit() != 0 || Symbol(Tree(280)) != 2) throw Unsupported();
                    for (var i = 0; i < 4; i++)
                        if (Symbol(Tree(i == 3 ? 40 : 256)) != 0) throw Unsupported();
                    break;
                default: throw Unsupported();
            }
        }
        if (Bit() != 0 || Bit() != 0) throw Unsupported();
        green = Tree(280);
        red = Tree(256);
        blue = Tree(256);
        alpha = Tree(256);
        distance = Tree(40);
    }

    internal void ReadBands(CodecReader input, ImageDecodeLimits limits, int rows, Action<byte[], int, int, int> emit)
    {
        reader = input;
        input.Fill(file, 0, 20);
        if (!file.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !file.AsSpan(8, 8).SequenceEqual("WEBPVP8L"u8))
            throw Unsupported();
        int length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(16));
        if (length < 5 || length > (long)limits.MaxInputBytes - 20 - (length & 1)) throw Invalid();
        end = length + 20;
        if (BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4)) != end - 8 + (length & 1)) throw Invalid();
        Header(out int width, out int height, out bool subtractGreen, out bool predict,
            out var green, out var red, out var blue, out var alpha, out var distance);
        limits.Check(width, height);
        rows = Math.Min(Math.Min(rows, height), 4194304 / width);
        var block = new byte[width * rows * 4];
        var history = new uint[width];
        var above = new uint[width];
        bool fast = green.Constant < 0 && red.Constant < 0 && blue.Constant < 0 && alpha.Constant < 0;
        int run = 0, delta = 0, index = 0;
        for (int first = 0; first < height; first += rows)
        {
            int count = Math.Min(rows, height - first);
            for (int i = 0; i < count * width; i++, index++)
            {
                int x = index % width;
                uint value;
                if (run != 0 || !fast || pos > end - 8 || input.Buffered.Length < 8 ||
                    !TryLiteral(input, green.Lookup, red.Lookup, blue.Lookup, alpha.Lookup, subtractGreen, out value))
                {
                    int code = run == 0 ? Symbol(green) : -1;
                    if ((uint)code < 256)
                    {
                        int offset = subtractGreen ? code : 0;
                        value = (uint)((byte)(Symbol(red) + offset) | code << 8 |
                            (byte)(Symbol(blue) + offset) << 16 | Symbol(alpha) << 24);
                    }
                    else
                    {
                        if (run == 0)
                        {
                            run = Length(code - 256);
                            int back = Length(Symbol(distance));
                            delta = back switch { 1 => width, 2 => 1, > 120 => back - 120, _ => throw Unsupported() };
                            if (delta > index || run > width * height - index) throw Invalid();
                            if (delta > width) throw Unsupported();
                        }
                        value = history[x >= delta ? x - delta : x + width - delta];
                        run--;
                    }
                }
                history[x] = value;
                if (predict)
                {
                    uint predictor = index >= width ? above[x] : x == 0 ? 0xff000000u : above[x - 1];
                    above[x] = value = AddPixel(value, predictor);
                }
                BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(i * 4), value);
            }
            emit(block, width, first, height);
        }
        while (pos < end + (length & 1)) Next();
    }

    private bool TryLiteral(CodecReader input, ushort[] green, ushort[] red, ushort[] blue, ushort[] alpha,
        bool subtractGreen, out uint value)
    {
        const int mask = (1 << PrefixCodes.Lookahead) - 1;
        ulong window = bits | (BinaryPrimitives.ReadUInt64LittleEndian(input.Buffered) << available);
        int g = green[(int)window & mask];
        value = 0;
        if (g == 0 || g >= (256 << 5)) return false;
        int n = g & 31;
        int r = red[(int)(window >> n) & mask];
        n += r & 31;
        int b = blue[(int)(window >> n) & mask];
        n += b & 31;
        int a = alpha[(int)(window >> n) & mask];
        if (r == 0 || b == 0 || a == 0) return false;
        n += a & 31;
        int take = Math.Max(0, (n - available + 7) >> 3);
        input.Advance(take);
        pos += take;
        available += take * 8 - n;
        bits = (uint)(window >> n) & ((1u << available) - 1);
        int offset = subtractGreen ? g >> 5 : 0;
        value = (uint)((byte)((r >> 5) + offset) | (g >> 5) << 8 |
            (byte)((b >> 5) + offset) << 16 | (a >> 5) << 24);
        return true;
    }

    // Decode four short codes from one unaligned window. Stop before a run, long code
    // or partial window so the checked symbol reader can resume at the same bit.
    private int ReadLiterals(byte[] pixels, int i, ushort[] green, ushort[] red, ushort[] blue,
        ushort[] alpha, bool subtractGreen)
    {
        const int mask = (1 << PrefixCodes.Lookahead) - 1;
        var index = pos - ((available + 7) >> 3);
        var skip = (-available) & 7;
        while (i < pixels.Length && index <= end - 8)
        {
            var window = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(index)) >> skip;
            var g = green[(int)window & mask];
            if (g == 0 || g >= (256 << 5)) break;
            window >>= g & 31;
            var r = red[(int)window & mask];
            window >>= r & 31;
            var b = blue[(int)window & mask];
            window >>= b & 31;
            var a = alpha[(int)window & mask];
            if (r == 0 || b == 0 || a == 0) break;
            var offset = subtractGreen ? g >> 5 : 0;
            pixels[i++] = (byte)((r >> 5) + offset);
            pixels[i++] = (byte)(g >> 5);
            pixels[i++] = (byte)((b >> 5) + offset);
            pixels[i++] = (byte)(a >> 5);
            skip += (g & 31) + (r & 31) + (b & 31) + (a & 31);
            index += skip >> 3;
            skip &= 7;
        }
        pos = index;
        bits = 0;
        available = 0;
        if (skip != 0)
        {
            bits = (uint)file[pos++] >> skip;
            available = 8 - skip;
        }
        return i;
    }

    // Separate alternate bytes to discard carries between RGBA channels.
    private static uint AddPixel(uint a, uint b)
    {
        const uint mask = 0x00ff00ff;
        return (((a & mask) + (b & mask)) & mask) | (((a & ~mask) + (b & ~mask)) & ~mask);
    }

    private int Length(int code)
    {
        if (code < 4) return code + 1;
        var extra = (code >> 1) - 1;
        return ((2 + (code & 1)) << extra) + Read(extra) + 1;
    }

    private PrefixCodes Tree(int size)
    {
        var lengths = new byte[size];
        if (Bit() == 1)
        {
            var second = Bit();
            var first = Read(Bit() == 0 ? 1 : 8);
            if (first >= size) throw Invalid();
            lengths[first] = 1;
            if (second != 0)
            {
                var index = Read(8);
                if (index >= size || index == first) throw Invalid();
                lengths[index] = 1;
            }
            return new PrefixCodes(lengths);
        }
        ReadOnlySpan<byte> order = [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
        var meta = new byte[19];
        var count = Read(4) + 4;
        for (var i = 0; i < count; i++) meta[order[i]] = (byte)Read(3);
        var tree = new PrefixCodes(meta);
        var limit = Bit() == 0 ? size : 2 + Read(2 + 2 * Read(3));
        if (limit > size) throw Invalid();
        byte previous = 8;
        for (var i = 0; i < size && limit-- > 0;)
        {
            var n = Symbol(tree);
            if (n < 16)
            {
                if (n != 0) previous = (byte)n;
                lengths[i++] = (byte)n;
            }
            else
            {
                var repeat = n switch { 16 => 3 + Read(2), 17 => 3 + Read(3), _ => 11 + Read(7) };
                if (repeat > size - i) throw Invalid();
                if (n == 16) Array.Fill(lengths, previous, i, repeat);
                i += repeat;
            }
        }
        return new PrefixCodes(lengths);
    }
}
