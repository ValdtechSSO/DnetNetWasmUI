using System.IO.Compression;

namespace Dnet.Image;

internal static class RasterCompression
{
    private static InvalidDataException Invalid() => new("Malformed compressed image data.");

    internal static void Inflate(ReadOnlySpan<byte> data, Span<byte> output)
    {
        if (data.Length < 6) throw Invalid();
        using var source = new MemoryStream(data.ToArray());
        using var zlib = new ZLibStream(source, CompressionMode.Decompress);
        int p = 0;
        while (p < output.Length)
        {
            int read = zlib.Read(output[p..]);
            if (read == 0) throw Invalid();
            p += read;
        }
        if (zlib.ReadByte() != -1 || PngEncoder.Adler32(output) != System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data[^4..]))
            throw Invalid();
    }

    internal static void PackBits(ReadOnlySpan<byte> input, Span<byte> output)
    {
        int p = 0, q = 0;
        while (p < input.Length)
        {
            int control = input[p++];
            if (control == 128) continue;
            int n = control < 128 ? control + 1 : 257 - control;
            if (n > output.Length - q || p == input.Length) throw Invalid();
            if (control < 128)
            {
                if (n > input.Length - p) throw Invalid();
                input.Slice(p, n).CopyTo(output[q..]);
                p += n;
            }
            else output.Slice(q, n).Fill(input[p++]);
            q += n;
        }
        if (q != output.Length) throw Invalid();
    }

    // TIFF uses most-significant-bit first codes and switches widths one
    // entry earlier than GIF. Reuse the tables for every strip of a page.
    internal sealed class TiffLzw
    {
        private readonly ushort[] prefix = new ushort[4096];
        private readonly byte[] suffix = new byte[4096];
        private readonly byte[] stack = new byte[4097];

        internal void Decode(ReadOnlySpan<byte> bytes, Span<byte> destination)
        {
            int next = 258, bits = 9, previous = -1, first = 0;
            int p = 0, available = 0, written = 0;
            uint buffer = 0;
            while (true)
            {
                while (available < bits)
                {
                    if (p == bytes.Length) throw Invalid();
                    buffer = (buffer << 8) | bytes[p++];
                    available += 8;
                }
                available -= bits;
                int code = (int)(buffer >> available) & ((1 << bits) - 1);
                if (code == 256)
                {
                    next = 258;
                    bits = 9;
                    previous = -1;
                    continue;
                }
                if (code == 257) break;
                if (code > next || (previous < 0 && code >= 256)) throw Invalid();
                int token = code, top = 0;
                if (token == next)
                {
                    stack[top++] = (byte)first;
                    token = previous;
                }
                while (token >= 256)
                {
                    stack[top++] = suffix[token];
                    token = prefix[token];
                }
                first = token;
                stack[top++] = (byte)first;
                if (top > destination.Length - written) throw Invalid();
                while (top > 0) destination[written++] = stack[--top];
                if (previous >= 0 && next < 4096)
                {
                    prefix[next] = (ushort)previous;
                    suffix[next++] = (byte)first;
                    if (bits < 12 && next == (1 << bits) - 1) bits++;
                }
                previous = code;
            }
            if (written != destination.Length) throw Invalid();
        }
    }
}
