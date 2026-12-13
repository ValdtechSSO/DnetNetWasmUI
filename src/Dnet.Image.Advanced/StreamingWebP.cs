using static System.Buffers.Binary.BinaryPrimitives;
using static Dnet.Image.WebPEncoder;

namespace Dnet.Image.Advanced;

public static partial class ImageStreaming
{
    /// <summary>Transcode the static VP8L subset. Without scratch, use fixed literal codes
    /// for forward-only lossless output. An independent, seekable read/write scratch stream
    /// enables byte-identical adaptive compression and stores four bytes per pixel from its current position.</summary>
    public static void TransformWebP8(Stream input, Stream output, ImageBlock8? transform = null,
        int blockRows = 8, ImageDecodeLimits? limits = null, Stream? scratch = null)
    {
        CheckStreams(input, output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(blockRows);
        if (scratch != null && (!scratch.CanSeek || !scratch.CanWrite || !scratch.CanRead ||
            ReferenceEquals(input, scratch) || ReferenceEquals(output, scratch)))
            throw new ArgumentException("Expected independent, seekable read/write storage.", nameof(scratch));
        limits ??= new ImageDecodeLimits();
        var writer = new WebPWriter(output, scratch);
        new WebPDecoder(new byte[20]).ReadBands(new CodecReader(input, limits.MaxInputBytes), limits, blockRows,
            (buffer, width, first, height) =>
            {
                int count = Math.Min(buffer.Length / (width * 4), height - first);
                transform?.Invoke(buffer.AsSpan(0, width * count * 4), width, first, count);
                writer.Append(buffer, width, first, count, height);
            });
    }

    private sealed class WebPWriter(Stream output, Stream? scratch)
    {
        private readonly Huffman green = new(280), red = new(256), blue = new(256), alpha = new(256);
        private readonly BitStream bits = new();
        private readonly long start = scratch?.Position ?? 0;
        private uint[] literalCodes = [];
        private byte[] above = [];
        private uint previous;
        private int repeats = -1;
        private long extraBits;

        internal void Append(byte[] buffer, int width, int first, int rows, int height)
        {
            int length = width * rows * 4;
            if (first == 0)
            {
                if (scratch == null)
                {
                    bits.Write(47, 8);
                    bits.Write(width - 1, 14);
                    bits.Write(height - 1, 14);
                    bits.Write(1, 4);
                    bits.Write(0, 3);
                    foreach (var tree in new[] { green, red, blue, alpha })
                        tree.Frequency.AsSpan(0, 256).Fill(1);
                    WriteHeader(32L * width * height);
                    literalCodes = green.Packed();
                    for (int i = 0; i < 256; i++) literalCodes[i] >>= 8;
                }
                else
                {
                    Header(bits, width, height);
                    above = new byte[width * 4];
                }
            }

            if (scratch == null)
            {
                for (int i = 0; i < length; i += 32768)
                {
                    bits.WriteFixedRgba(buffer.AsSpan(i, Math.Min(32768, length - i)), literalCodes);
                    bits.Drain(output);
                }
            }
            else
            {
                for (int y = 0; y < rows; y++)
                for (int x = 0; x < above.Length; x += 4)
                {
                    int i = y * above.Length + x;
                    int j = first + y == 0 ? x - 4 : x;
                    int g = buffer[i + 1] - (j < 0 ? 0 : above[j + 1]);
                    uint residual = (uint)((byte)(buffer[i] - (j < 0 ? 0 : above[j]) - g) |
                        (byte)g << 8 | (byte)(buffer[i + 2] - (j < 0 ? 0 : above[j + 2]) - g) << 16 |
                        (buffer[i + 3] - (j < 0 ? 255 : above[j + 3])) << 24);
                    buffer.AsSpan(i, 4).CopyTo(above.AsSpan(x));
                    WriteUInt32LittleEndian(buffer.AsSpan(i), residual);
                    Push(residual, false);
                }
                scratch.Write(buffer, 0, length);
            }
            if (first + rows != height) return;

            if (scratch != null)
            {
                FlushRun(false);
                WriteHeader(extraBits);
                scratch.Position = start;
                for (int left = width * height * 4; left > 0;)
                {
                    int size = Math.Min(left, buffer.Length);
                    Fill(scratch, buffer, 0, size);
                    for (int i = 0; i < size; i += 4)
                        Push(ReadUInt32LittleEndian(buffer.AsSpan(i)), true);
                    left -= size;
                }
                FlushRun(true);
            }
            var tail = bits.Finish();
            if ((tail.Count & 1) != 0) tail.Add(0);
            bits.Drain(output);
        }

        private void Push(uint value, bool write)
        {
            if (repeats >= 0 && (value != previous || repeats == 4096)) FlushRun(write);
            previous = value;
            repeats++;
        }

        private void FlushRun(bool write)
        {
            int g = (byte)(previous >> 8), r = (byte)previous, b = (byte)(previous >> 16), a = (byte)(previous >> 24);
            int symbol = RunSymbol(Math.Max(1, repeats), out int extra);
            if (write)
            {
                green.Write(bits, g);
                red.Write(bits, r);
                blue.Write(bits, b);
                alpha.Write(bits, a);
                if (repeats != 0)
                {
                    green.Write(bits, symbol);
                    bits.Write((repeats - 1) & ((1 << extra) - 1), extra);
                }
                if (bits.CompleteBytes >= 32768) bits.Drain(output);
            }
            else
            {
                green.Frequency[g]++;
                red.Frequency[r]++;
                blue.Frequency[b]++;
                alpha.Frequency[a]++;
                if (repeats != 0)
                {
                    green.Frequency[symbol]++;
                    extraBits += extra;
                }
            }
            repeats = -1;
        }

        private void WriteHeader(long payload)
        {
            green.WriteTree(bits);
            red.WriteTree(bits);
            blue.WriteTree(bits);
            alpha.WriteTree(bits);
            SingleSymbol(bits, 1);
            if (scratch != null) payload += green.BitLength() + red.BitLength() + blue.BitLength() + alpha.BitLength();
            int length = checked((int)((payload + bits.CompleteBytes * 8 + bits.PendingBits + 15) / 16 * 2));
            Span<byte> header = stackalloc byte[20];
            "RIFF"u8.CopyTo(header);
            WriteInt32LittleEndian(header[4..], length + 12);
            "WEBPVP8L"u8.CopyTo(header[8..]);
            WriteInt32LittleEndian(header[16..], length);
            output.Write(header);
        }
    }
}
