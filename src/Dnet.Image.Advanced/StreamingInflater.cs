using System.Runtime.CompilerServices;

namespace Dnet.Image.Advanced;

public static partial class ImageStreaming
{
    // Bounded RFC 1950/1951 decoder. The history window is also the pending
    // output buffer; overwrite a window only after its last byte was read.
    private sealed class PngInflater
    {
        private readonly PngSource source;
        private readonly byte[] window = new byte[32768], line, prior;
        private readonly byte[] lengths = new byte[320];
        private readonly Huffman literals = new(), distances = new(), alphabet = new();
        private int compressedBits, available, position, produced, maxDistance;
        private uint bits, adler = 1;
        private int stored, pending, distance;
        private bool inBlock, final, fixedTables;

        internal PngInflater(PngSource source, int rowBytes)
        {
            this.source = source;
            int cmf = source.Byte(), flags = source.Byte();
            if ((cmf & 15) != 8 || cmf > 120 || (flags & 32) != 0 || (cmf * 256 + flags) % 31 != 0)
                throw BadPng();
            maxDistance = 256 << (cmf >> 4);
            line = new byte[rowBytes + 1];
            prior = new byte[rowBytes];
        }

        private void Ensure(int count)
        {
            while (compressedBits < count)
            {
                bits |= (uint)source.Byte() << compressedBits;
                compressedBits += 8;
            }
        }

        private int Read(int count)
        {
            Ensure(count);
            int result = (int)bits & ((1 << count) - 1);
            bits >>= count;
            compressedBits -= count;
            return result;
        }

        // Rebuild tables in place, including when a file contains thousands
        // of small dynamic blocks. Long codes use the canonical ranges.
        private sealed class Huffman
        {
            private const int Fast = 10;
            private readonly ushort[] lookup = new ushort[1 << Fast];
            private readonly int[] ends = new int[16], starts = new int[16], offsets = new int[16], symbols = new int[288];

            internal void Build(ReadOnlySpan<byte> sizes, bool allowEmpty = false, bool complete = false)
            {
                Array.Clear(lookup);
                Array.Clear(ends);
                foreach (byte size in sizes) ends[size]++;
                int code = 0, index = 0;
                for (int n = 1; n <= 15; n++)
                {
                    starts[n] = code;
                    offsets[n] = index - code;
                    index += ends[n];
                    code += ends[n];
                    if (code > 1 << n) throw BadPng();
                    ends[n] = code;
                    code <<= 1;
                }
                if (index == 0 && allowEmpty) return;
                if (code != 65536 && (complete || index != 1 || ends[1] != 1)) throw BadPng();

                Span<int> next = stackalloc int[16];
                starts.CopyTo(next);
                for (int i = 0; i < sizes.Length; i++)
                {
                    int n = sizes[i];
                    if (n == 0) continue;
                    int value = next[n]++;
                    symbols[value + offsets[n]] = i;
                    if (n > Fast) continue;
                    int prefix = PrefixCodes.Reverse(value) >> (16 - n);
                    for (int j = prefix; j < lookup.Length; j += 1 << n)
                        lookup[j] = (ushort)((i << 4) + n);
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal int Decode(PngInflater decoder)
            {
                // Lookahead is safe even on the last code. Consume any
                // buffered checksum bytes via Read when verifying Adler-32.
                decoder.Ensure(Fast);
                int entry = lookup[decoder.bits & ((1 << Fast) - 1)];
                if (entry == 0) entry = LongCode(decoder);
                decoder.bits >>= entry & 15;
                decoder.compressedBits -= entry & 15;
                return entry >> 4;
            }

            private int LongCode(PngInflater decoder)
            {
                decoder.Ensure(15);
                int prefix = PrefixCodes.Reverse((int)decoder.bits & 65535);
                for (int n = Fast + 1; n <= 15; n++)
                {
                    int code = prefix >> (16 - n);
                    if (code >= starts[n] && code < ends[n])
                        return (symbols[code + offsets[n]] << 4) + n;
                }
                throw BadPng();
            }
        }

        private void Dynamic()
        {
            int literalCount = Read(5) + 257, distanceCount = Read(5) + 1, codeCount = Read(4) + 4;
            if (literalCount > 286) throw BadPng();
            ReadOnlySpan<byte> order = [16,17,18,0,8,7,9,6,10,5,11,4,12,3,13,2,14,1,15];
            var alphabetSizes = lengths.AsSpan(0, 19);
            alphabetSizes.Clear();
            for (int i = 0; i < codeCount; i++) alphabetSizes[order[i]] = (byte)Read(3);
            alphabet.Build(alphabetSizes, complete: true);

            int total = literalCount + distanceCount;
            for (int i = 0; i < total;)
            {
                int symbol = alphabet.Decode(this);
                if (symbol < 16)
                {
                    lengths[i++] = (byte)symbol;
                    continue;
                }
                if (symbol == 16 && i == 0) throw BadPng();
                int count = symbol == 16 ? Read(2) + 3 : symbol == 17 ? Read(3) + 3 : Read(7) + 11;
                if (count > total - i) throw BadPng();
                lengths.AsSpan(i, count).Fill(symbol == 16 ? lengths[i - 1] : (byte)0);
                i += count;
            }
            if (lengths[256] == 0) throw BadPng();
            literals.Build(lengths.AsSpan(0, literalCount));
            distances.Build(lengths.AsSpan(literalCount, distanceCount), allowEmpty: true);
            fixedTables = false;
        }

        private void StartBlock()
        {
            final = Read(1) != 0;
            switch (Read(2))
            {
                case 0:
                    Read(compressedBits & 7);
                    stored = Read(16);
                    if (Read(16) != (stored ^ 65535)) throw BadPng();
                    return;
                case 1:
                    if (!fixedTables)
                    {
                        lengths.AsSpan(0, 144).Fill(8);
                        lengths.AsSpan(144, 112).Fill(9);
                        lengths.AsSpan(256, 24).Fill(7);
                        lengths.AsSpan(280, 8).Fill(8);
                        literals.Build(lengths.AsSpan(0, 288));
                        lengths.AsSpan(0, 32).Fill(5);
                        distances.Build(lengths.AsSpan(0, 32));
                        fixedTables = true;
                    }
                    break;
                case 2:
                    Dynamic();
                    break;
                default: throw BadPng();
            }
            inBlock = true;
        }

        private void Refill()
        {
            available = position = 0;
            int count = 0;
            while (count < window.Length)
            {
                if (pending > 0)
                {
                    int n = Math.Min(pending, window.Length - count);
                    pending -= n;
                    if (distance == 1) window.AsSpan(count, n).Fill(window[(count - 1) & 32767]);
                    else
                    {
                        // Matches can overlap, including across the end of the window.
                        for (int i = count; i < count + n; i++) window[i] = window[(i - distance) & 32767];
                    }
                    count += n;
                    continue;
                }
                if (stored > 0)
                {
                    int n = Math.Min(stored, window.Length - count);
                    stored -= n;
                    source.ReadStored(window.AsSpan(count, n));
                    count += n;
                    continue;
                }
                if (!inBlock)
                {
                    if (final) break;
                    StartBlock();
                    continue;
                }
                int symbol;
                while ((symbol = literals.Decode(this)) < 256)
                {
                    window[count++] = (byte)symbol;
                    if (count == window.Length) break;
                }
                if (count == window.Length) break;
                if (symbol == 256)
                {
                    inBlock = false;
                    continue;
                }
                if (symbol > 285) throw BadPng();
                int extra = (symbol - 261) >> 2;
                pending = symbol == 285 ? 258 : extra <= 0 ? symbol - 254 :
                    3 + ((4 + ((symbol - 265) & 3)) << extra) + Read(extra);
                int d = distances.Decode(this);
                if (d >= 30) throw BadPng();
                extra = (d >> 1) - 1;
                distance = d < 4 ? d + 1 : 1 + ((2 + (d & 1)) << extra) + Read(extra);
                if (distance > maxDistance || distance > produced + count) throw BadPng();
            }
            produced += count;
            available = count;
        }

        internal void ReadBlock(Span<byte> data, int stride)
        {
            ReadOnlySpan<byte> previous = prior;
            while (!data.IsEmpty)
            {
                int offset = 0;
                while (offset != line.Length)
                {
                    if (position == available) Refill();
                    if (available == 0) throw BadPng();
                    int take = Math.Min(line.Length - offset, available - position);
                    window.AsSpan(position, take).CopyTo(line.AsSpan(offset));
                    offset += take;
                    position += take;
                }
                adler = PngEncoder.Adler32(line, adler);
                var row = data[..prior.Length];
                line.AsSpan(1).CopyTo(row);
                PngDecoder.Unfilter(line[0], row, previous, stride);
                previous = row;
                data = data[prior.Length..];
            }
            // The caller can change every sample after this method returns.
            // Predict the next input row from the original, unedited bytes.
            previous.CopyTo(prior);
        }

        internal void Finish()
        {
            if (position != available) throw BadPng();
            Refill();
            if (available != 0) throw BadPng();
            Read(compressedBits & 7);
            uint checksum = ((uint)Read(16) << 16) | (uint)Read(16);
            checksum = ((checksum & 0x00ff00ffu) << 8) | ((checksum >> 8) & 0x00ff00ffu);
            if (compressedBits != 0 || checksum != adler) throw BadPng();
        }
    }
}
