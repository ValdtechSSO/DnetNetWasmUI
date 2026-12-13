using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

internal static class GifDocument
{
    private static InvalidDataException Invalid() => new("Invalid GIF stream.");

    private ref struct Reader(ReadOnlySpan<byte> file)
    {
        private ReadOnlySpan<byte> remaining = file;

        internal ReadOnlySpan<byte> Take(int size)
        {
            if ((uint)size > remaining.Length) throw Invalid();
            var data = remaining[..size];
            remaining = remaining[size..];
            return data;
        }

        internal int Next() => Take(1)[0];

        internal ReadOnlySpan<byte> Table(int flags) =>
            (flags & 128) != 0 ? Take(6 << (flags & 7)) : [];

        internal byte[] Blocks(bool retain)
        {
            using var stream = new MemoryStream();
            int size;
            while ((size = Next()) != 0)
            {
                var bytes = Take(size);
                if (retain) stream.Write(bytes);
            }
            return stream.ToArray();
        }
    }

    internal static ImageDocument Decode(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        var reader = new Reader(file[6..]);
        var screen = reader.Take(7);
        int width = ReadUInt16LittleEndian(screen), height = ReadUInt16LittleEndian(screen[2..]);
        limits.Check(width, height);
        var global = reader.Table(screen[4]);
        var frames = new List<ImageFrame>();
        FrameCanvas? canvas = null;
        int plays = 1, delay = 0, transparent = -1, disposal = 0;
        while (true)
        {
            var marker = reader.Next();
            if (marker == 0x3b) break;
            if (marker == 0x21)
            {
                int label = reader.Next();
                if (label == 0xf9)
                {
                    if (reader.Next() != 4) throw Invalid();
                    var control = reader.Take(4);
                    disposal = (control[0] >> 2) & 7;
                    if (disposal > 3 || reader.Next() != 0) throw Invalid();
                    delay = ReadUInt16LittleEndian(control[1..]);
                    transparent = (control[0] & 1) != 0 ? control[3] : -1;
                }
                else if (label == 0xff)
                {
                    var app = reader.Take(reader.Next());
                    if (app.SequenceEqual("NETSCAPE2.0"u8) || app.SequenceEqual("ANIMEXTS1.0"u8))
                    {
                        if (reader.Next() != 3 || reader.Next() != 1) throw Invalid();
                        int repeats = ReadUInt16LittleEndian(reader.Take(2));
                        plays = repeats == 0 ? 0 : repeats + 1;
                    }
                    reader.Blocks(false);
                }
                else if (label == 1) throw new NotSupportedException("GIF plain text rendering is unsupported.");
                else reader.Blocks(false);
                continue;
            }
            if (marker != 0x2c) throw Invalid();
            limits.Check(width, height, frames.Count + 1);
            var info = reader.Take(9);
            int x = ReadUInt16LittleEndian(info), y = ReadUInt16LittleEndian(info[2..]);
            int w = ReadUInt16LittleEndian(info[4..]), h = ReadUInt16LittleEndian(info[6..]);
            canvas ??= new FrameCanvas(width, height);
            canvas.Check(x, y, w, h);
            var palette = reader.Table(info[8]);
            if (palette.IsEmpty) palette = global;
            if (palette.IsEmpty) throw Invalid();
            int minimum = reader.Next();
            var indices = Expand(reader.Blocks(true), minimum, w * h);
            var patch = new RgbaImage(w, h);
            bool interlaced = (info[8] & 64) != 0;
            int k = 0;
            for (int pass = 0; pass < (interlaced ? 4 : 1); pass++)
            {
                int start = pass == 0 ? 0 : 8 >> pass;
                int step = interlaced ? pass == 0 ? 8 : 16 >> pass : 1;
                for (int row = start; row < h; row += step)
                for (int col = 0; col < w; col++)
                {
                    int index = indices[k++];
                    if (index == transparent) continue;
                    if (index * 3 >= palette.Length) throw Invalid();
                    int p = (row * w + col) * 4;
                    palette.Slice(3 * index, 3).CopyTo(patch.Buffer.AsSpan(p));
                    patch.Buffer[p + 3] = 255;
                }
            }
            // Browser-style transparent canvas for the background disposal.
            var image = canvas.Draw(patch, x, y, true, disposal >= 2 ? disposal - 1 : 0);
            frames.Add(new ImageFrame(image, delay, 100));
            delay = disposal = 0;
            transparent = -1;
        }
        if (frames.Count == 0) throw Invalid();
        return new ImageDocument(frames.ToArray(), plays);
    }

    private static byte[] Expand(byte[] data, int minimum, int length)
    {
        if (minimum is < 2 or > 8) throw Invalid();
        int clear = 1 << minimum, stop = clear + 1;
        int next = stop + 1, bits = minimum + 1, previous = -1, first = 0;
        int p = 0, reservoir = 0, available = 0, written = 0;
        var prefix = new ushort[4096];
        var suffix = new byte[4096];
        var stack = new byte[4097];
        var output = new byte[length];
        while (true)
        {
            while (available < bits)
            {
                if (p == data.Length) throw Invalid();
                reservoir |= data[p++] << available;
                available += 8;
            }
            int code = reservoir & ((1 << bits) - 1);
            reservoir >>= bits;
            available -= bits;
            if (code == clear)
            {
                next = stop + 1;
                bits = minimum + 1;
                previous = -1;
                continue;
            }
            if (code == stop) break;
            if (code > next || (previous < 0 && code >= clear)) throw Invalid();
            int token = code, top = 0;
            if (token == next)
            {
                stack[top++] = (byte)first;
                token = previous;
            }
            while (token >= clear)
            {
                stack[top++] = suffix[token];
                token = prefix[token];
            }
            first = token;
            stack[top++] = (byte)first;
            if (top > length - written) throw Invalid();
            while (top > 0) output[written++] = stack[--top];
            if (previous >= 0 && next < 4096)
            {
                prefix[next] = (ushort)previous;
                suffix[next++] = (byte)first;
                if (next == 1 << bits && bits < 12) bits++;
            }
            previous = code;
        }
        if (written != length) throw Invalid();
        return output;
    }

    internal static byte[] Encode(ImageDocument doc)
    {
        doc[0].Image.ValidateDimensions(65535);
        if (doc.PlayCount > 65536) throw new NotSupportedException("GIF loop count exceeds 65535 repeats.");
        using var output = new MemoryStream();
        output.Write("GIF89a"u8);
        var size = new byte[4];
        WriteUInt16LittleEndian(size, (ushort)doc.Width);
        WriteUInt16LittleEndian(size.AsSpan(2), (ushort)doc.Height);
        output.Write(size);
        output.Write([0x70,0,0]); // Each image has its own palette.
        if (doc.PlayCount != 1)
        {
            int repeats = Math.Max(0, doc.PlayCount - 1);
            output.Write([0x21,0xff,11]);
            output.Write("NETSCAPE2.0"u8);
            output.Write([3,1,(byte)repeats,(byte)(repeats >> 8),0]);
        }
        for (int i = 0; i < doc.FrameCount; i++)
        {
            var frame = doc[i];
            int delay = frame.Ticks(100, 65535);
            var pixels = frame.Image.Pixels;
            var colours = new Dictionary<uint, byte>();
            var palette = new byte[768];
            var indices = new byte[pixels.Length / 4];
            int transparent = -1;
            for (int p = 0; p < pixels.Length; p += 4)
            {
                if (pixels[p + 3] is not (0 or 255)) throw new NotSupportedException("GIF requires binary alpha.");
                uint key = pixels[p + 3] == 0 ? 0 : ReadUInt32LittleEndian(pixels[p..]);
                if (!colours.TryGetValue(key, out byte index))
                {
                    if (colours.Count == 256) throw new NotSupportedException("Reduce the frame to at most 256 colours for GIF.");
                    index = (byte)colours.Count;
                    colours.Add(key, index);
                    if (key == 0) transparent = index;
                    else pixels.Slice(p, 3).CopyTo(palette.AsSpan(index * 3));
                }
                indices[p / 4] = index;
            }
            int depth = 1;
            while (1 << depth < colours.Count) depth++;
            output.Write([0x21,0xf9,4,(byte)(transparent >= 0 ? 9 : 8),(byte)delay,(byte)(delay >> 8),(byte)Math.Max(0,transparent),0]);
            output.Write([0x2c,0,0,0,0]);
            output.Write(size);
            output.WriteByte((byte)(0x80 | (depth - 1)));
            output.Write(palette.AsSpan(0, 3 << depth));
            int minimum = Math.Max(2, depth);
            output.WriteByte((byte)minimum);
            var data = Compress(indices, minimum);
            for (int start = 0; start < data.Length; start += 255)
            {
                int n = Math.Min(255, data.Length - start);
                output.WriteByte((byte)n);
                output.Write(data, start, n);
            }
            output.WriteByte(0);
        }
        output.WriteByte(0x3b);
        return output.ToArray();
    }

    private static byte[] Compress(byte[] indices, int minimum)
    {
        int clear = 1 << minimum, bits = minimum + 1, next = clear + 2;
        var writer = new BitStream();
        var codes = new Dictionary<int, int>();
        writer.Write(clear, bits);
        int current = indices[0];
        for (var i = 1; i < indices.Length; i++)
        {
            int key = current << 8 | indices[i];
            if (codes.TryGetValue(key, out int longer))
            {
                current = longer;
                continue;
            }
            writer.Write(current, bits);
            // The decoder creates each entry one emitted code later.
            if (next == 1 << bits && bits < 12) bits++;
            if (next < 4096) codes.Add(key, next++);
            else
            {
                writer.Write(clear, bits);
                bits = minimum + 1;
                next = clear + 2;
                codes.Clear();
            }
            current = indices[i];
        }
        writer.Write(current, bits);
        if (next == 1 << bits && bits < 12) bits++;
        writer.Write(clear + 1, bits);
        return writer.Finish().ToArray();
    }
}
