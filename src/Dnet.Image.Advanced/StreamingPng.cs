using System.Runtime.CompilerServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.Advanced;

public static partial class ImageStreaming
{
    // One forward-only cursor serves all consecutive IDAT chunks. A chunk
    // boundary may occur between any two bytes, including the zlib trailer.
    private sealed class PngSource
    {
        private const uint Idat = 0x49444154, Iend = 0x49454E44;
        private readonly Stream input, output;
        private readonly byte[] buffer = new byte[16384];
        private readonly byte[] header = new byte[8];
        private int budget, metadata, position, available, remaining;
        private uint type, crc;

        internal PngSource(Stream input, Stream output, ImageDecodeLimits limits, int stride, out int width, out int height)
        {
            this.input = input;
            this.output = output;
            budget = limits.MaxInputBytes;
            metadata = limits.MaxMetadataBytes;
            if (metadata < 0) throw BadPng();
            Read(buffer, 33);
            var first = buffer.AsSpan(0, 33);
            if (!first.StartsWith(PngDocument.Signature) || ReadInt32BigEndian(first[8..]) != 13 ||
                !first.Slice(12, 4).SequenceEqual("IHDR"u8) || PngEncoder.Crc(first.Slice(12, 17)) != ReadUInt32BigEndian(first[29..]))
                throw BadPng();
            width = ReadInt32BigEndian(first[16..]);
            height = ReadInt32BigEndian(first[20..]);
            limits.Check(width, height);
            if (width > 32768 || height > 32768) throw BadPng();
            if (first[26] != 0 || first[27] != 0 || first[28] > 1) throw BadPng();
            if (first[24] != stride * 2 || first[25] != 6 || first[28] != 0)
                throw new NotSupportedException("Expected a non-interlaced RGBA PNG of the requested depth.");
            output.Write(buffer, 0, 33);

            Next();
            bool palette = false;
            while (type != Idat)
            {
                if (type == 0x504C5445) // optional suggested palette
                {
                    if (palette || remaining is < 3 or > 768 || remaining % 3 != 0) throw BadPng();
                    palette = true;
                    Transfer(false);
                }
                else Ancillary();
                Next();
            }
        }

        private void Read(byte[] data, int count)
        {
            if (count > budget) throw new InvalidDataException("PNG exceeds the input limit.");
            Fill(input, data, 0, count);
            budget -= count;
        }

        private void Next()
        {
            Read(header, 8);
            remaining = ReadInt32BigEndian(header);
            if (remaining < 0 || remaining > budget - 4) throw BadPng();
            var name = header.AsSpan(4, 4);
            foreach (byte value in name)
                if ((value | 32) is < 'a' or > 'z') throw BadPng();
            if ((name[2] & 32) != 0) throw BadPng();
            type = ReadUInt32BigEndian(name);
            crc = PngEncoder.Crc(name);
        }

        private int Payload()
        {
            int length = Math.Min(remaining, buffer.Length);
            Read(buffer, length);
            remaining -= length;
            crc = PngEncoder.Crc(buffer.AsSpan(0, length), crc);
            return length;
        }

        private void Verify()
        {
            Read(header, 4);
            if (crc != ReadUInt32BigEndian(header)) throw BadPng();
        }

        private void Transfer(bool copy)
        {
            if (copy) output.Write(header, 0, 8);
            while (remaining > 0)
            {
                int n = Payload();
                if (copy) output.Write(buffer, 0, n);
            }
            Verify();
            if (copy) output.Write(header, 0, 4);
        }

        private void Ancillary()
        {
            if (type is 0x6163544C or 0x6663544C or 0x66644154)
                throw new NotSupportedException("Use a document decoder for animated PNG.");
            if ((type & 0x20000000) == 0 || type == 0x74524E53) throw BadPng(); // critical or tRNS
            if (remaining > metadata) throw new InvalidDataException("PNG exceeds the metadata limit.");
            metadata -= remaining;
            // Keep chunks safe to copy, plus colour, EXIF and resolution
            // declarations relevant to this dimension-preserving operation.
            var name = header.AsSpan(4, 4);
            bool retain = (name[3] & 32) != 0 || name.SequenceEqual("iCCP"u8) || name.SequenceEqual("sRGB"u8)
                || name.SequenceEqual("cICP"u8) || name.SequenceEqual("gAMA"u8) || name.SequenceEqual("cHRM"u8)
                || name.SequenceEqual("eXIf"u8) || name.SequenceEqual("pHYs"u8);
            Transfer(retain);
        }

        private void Refill()
        {
            while (remaining == 0)
            {
                Verify();
                Next();
                if (type != Idat) throw BadPng();
            }
            available = Payload();
            position = 0;
        }

        internal int Byte()
        {
            if (position == available) Refill();
            return buffer[position++];
        }

        internal void ReadStored(Span<byte> destination)
        {
            while (!destination.IsEmpty)
            {
                if (position == available) Refill();
                int take = Math.Min(available - position, destination.Length);
                buffer.AsSpan(position, take).CopyTo(destination);
                position += take;
                destination = destination[take..];
            }
        }

        internal void Finish()
        {
            // The final IDAT can be followed by empty IDAT chunks, but a
            // second compressed stream or unused payload is always invalid.
            do
            {
                if (remaining != 0 || position != available) throw BadPng();
                Verify();
                Next();
            }
            while (type == Idat);
            while (type != Iend)
            {
                Ancillary();
                Next();
            }
            if (remaining != 0) throw BadPng();
            Read(buffer, 4);
            if (ReadUInt32BigEndian(buffer) != crc) throw BadPng();
            output.Write(header, 0, 8);
            output.Write(buffer, 0, 4);
        }
    }

    // Reuse the core PNG codebook, checksum and chunk writer. Emit bytes as
    // soon as they are complete, keeping only the unfinished bits between
    // blocks. The writer never seeks back to amend a length or checksum.
    private sealed class PngWriter
    {
        private const int Capacity = 32768;
        private readonly Stream output;
        private readonly byte[] chunk = new byte[Capacity + 12];
        private readonly byte[] line, prior;
        private int length, bitCount;
        private uint bits, adler = 1;
        private bool started, stored;

        internal PngWriter(Stream output, int rowBytes)
        {
            this.output = output;
            line = new byte[rowBytes + 1];
            prior = new byte[rowBytes];
        }

        private void Start(ReadOnlySpan<byte> data, int stride)
        {
            started = true;
            // Choose the zlib mode before writing the first IDAT. Highly
            // variable photos can expand under the fdeflate codebook.
            int cost = 0, sampled = 0;
            var previous = ReadOnlySpan<byte>.Empty;
            while (!data.IsEmpty && sampled < 4096)
            {
                var row = data[..prior.Length];
                int sub = 0, up = 0;
                for (int p = stride; p < row.Length; p += stride * 8)
                    for (int c = p; c < p + stride; c++)
                    {
                        sub += PngEncoder.Lengths[(byte)(row[c] - row[c - stride])];
                        if (!previous.IsEmpty) up += PngEncoder.Lengths[(byte)(row[c] - previous[c])];
                        sampled++;
                    }
                cost += previous.IsEmpty ? sub : Math.Min(sub, up);
                previous = row;
                data = data[prior.Length..];
            }
            if (cost > 8 * sampled)
            {
                stored = true;
                Byte(0x78);
                Byte(1);
                return;
            }
            PngEncoder.Header.CopyTo(chunk.AsSpan(8));
            length = PngEncoder.Header.Length;
            bits = PngEncoder.HeaderTail;
            bitCount = PngEncoder.HeaderTailBits;
        }

        private void FlushChunk()
        {
            if (length == 0) return;
            PngEncoder.Chunk(chunk, 0, "IDAT"u8, length);
            output.Write(chunk, 0, length + 12);
            length = 0;
        }

        private void WriteStored(ReadOnlySpan<byte> data)
        {
            // Each IDAT carries a stored DEFLATE block, with the two zlib
            // header bytes at the start of the first chunk only.
            int header = length, rowRemaining = 0;
            length += 5;
            while (!data.IsEmpty)
            {
                if (rowRemaining == 0)
                {
                    chunk[8 + length++] = 0;
                    rowRemaining = prior.Length;
                }
                int n = Math.Min(rowRemaining, Capacity - length);
                data[..n].CopyTo(chunk.AsSpan(8 + length));
                data = data[n..];
                rowRemaining -= n;
                length += n;
                if (length < Capacity && !data.IsEmpty) continue;

                int size = length - header - 5;
                var block = chunk.AsSpan(8 + header);
                block[0] = 0;
                WriteUInt16LittleEndian(block[1..], (ushort)size);
                WriteUInt16LittleEndian(block[3..], (ushort)~size);
                adler = PngEncoder.Adler32(block.Slice(5, size), adler);
                FlushChunk();
                header = 0;
                if (!data.IsEmpty) length = 5;
            }
        }

        private void Byte(byte value)
        {
            chunk[8 + length++] = value;
            if (length == Capacity) FlushChunk();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Bits(int value, int count)
        {
            bits |= (uint)value << bitCount;
            bitCount += count;
            while (bitCount >= 8)
            {
                Byte((byte)bits);
                bitCount -= 8;
                bits >>= 8;
            }
        }

        private void Symbol(int index) => Bits(PngEncoder.Codes[index], PngEncoder.Lengths[index]);

        private void Compress()
        {
            // This codebook has just one distance (one byte). Consecutive
            // identical residuals, regardless of value, can use a match.
            for (int i = 0; i < line.Length;)
            {
                byte value = line[i++];
                Symbol(value);
                if (i + 2 >= line.Length || line[i] != value || line[i + 1] != value || line[i + 2] != value)
                    continue;
                int start = i;
                int end = Math.Min(start + 258, line.Length);
                i += 3;
                while (i < end && line[i] == value) i++;
                int run = i - start;
                if (run == 258)
                {
                    Symbol(285);
                    Bits(0, 1);
                    continue;
                }
                int offset = run - 3;
                int extra = 0;
                while ((offset >> extra) >= 8) extra++;
                Symbol(257 + 4 * extra + (offset >> extra));
                Bits(offset & ((1 << extra) - 1), extra + 1); // final zero is the distance code
            }
        }

        internal void WriteBlock(ReadOnlySpan<byte> data, int stride)
        {
            if (!started) Start(data, stride);
            if (stored)
            {
                WriteStored(data);
                return;
            }
            while (!data.IsEmpty)
            {
                var row = data[..prior.Length];
                data = data[prior.Length..];
                // Estimate Sub and Up coding cost on a sparse sample. Use
                // the chosen predictor on all bytes, including hidden RGB.
                int score = 0;
                for (int p = stride; p < row.Length; p += stride * 8)
                    for (int c = p; c < p + stride; c++)
                        score += PngEncoder.Lengths[(byte)(row[c] - row[c - stride])]
                            - PngEncoder.Lengths[(byte)(row[c] - prior[c])];
                if (score <= 0)
                {
                    line[0] = 1;
                    row[..stride].CopyTo(line.AsSpan(1));
                    for (int p = stride; p < row.Length; p++) line[p + 1] = (byte)(row[p] - row[p - stride]);
                }
                else
                {
                    line[0] = 2;
                    for (int p = 0; p < row.Length; p++) line[p + 1] = (byte)(row[p] - prior[p]);
                }
                row.CopyTo(prior);
                adler = PngEncoder.Adler32(line, adler);
                Compress();
            }
            FlushChunk();
        }

        internal void Finish()
        {
            if (stored)
            {
                // Empty, final stored block.
                Byte(1);
                Byte(0);
                Byte(0);
                Byte(255);
                Byte(255);
            }
            else
            {
                Symbol(256);
                if (bitCount > 0) Byte((byte)bits);
            }
            Byte((byte)(adler >> 24));
            Byte((byte)(adler >> 16));
            Byte((byte)(adler >> 8));
            Byte((byte)adler);
            FlushChunk();
        }
    }
}
