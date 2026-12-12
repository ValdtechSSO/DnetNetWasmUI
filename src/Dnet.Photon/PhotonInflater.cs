using System.Buffers.Binary;

namespace Dnet.Photon;

// Photon 0.3.3 and PngEncoder emit a single final fdeflate block with a known
// literal/length tree and a one-bit distance tree containing only distance 1.
internal sealed class PhotonInflater(byte[] file, int start, int length)
{
    internal const int Padding = 258; // longest DEFLATE match crossing a batch boundary
    private const int LookupBits = 15;
    private static readonly uint[] Table = BuildTable();
    private int position = start + PngEncoder.Header.Length;
    private uint shift = PngEncoder.HeaderTailBits;
    private int pending;
    private byte last;
    private uint adler = 1;

    internal static bool Supports(ReadOnlySpan<byte> data) =>
        data.Length >= PngEncoder.Header.Length + 6 && data.StartsWith(PngEncoder.Header)
        && (data[PngEncoder.Header.Length] & ((1 << PngEncoder.HeaderTailBits) - 1)) == PngEncoder.HeaderTail;

    private static uint[] BuildTable()
    {
        var table = new uint[1 << LookupBits];
        for (var symbol = 0; symbol < PngEncoder.Lengths.Length; symbol++)
        {
            int bits = PngEncoder.Lengths[symbol];
            for (var index = PngEncoder.Codes[symbol]; index < table.Length; index += 1 << bits)
                table[index] = (uint)((symbol << 8) | bits);
        }
        // Low nibble = bits consumed, next nibble = literal count (zero for
        // a control symbol), upper 24 bits = up to three consecutive literals.
        var entries = new uint[table.Length];
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = table[i];
            if (entry >> 8 < 256)
            {
                entry += 16;
                for (var count = 1; count < 3; count++)
                {
                    var bits = (int)entry & 15;
                    var next = table[i >> bits];
                    if (next >> 8 >= 256 || bits + (next & 15) > LookupBits) break;
                    entry += ((next & 0xff00) << (count * 8)) + 16 + (next & 15);
                }
            }
            entries[i] = entry;
        }
        return entries;
    }

    private static InvalidDataException Invalid() => new("Invalid Photon PNG compressed data.");

    internal void Read(byte[] buffer, int count)
    {
        ReadOnlySpan<byte> input = file;
        Span<byte> output = buffer;
        var end = start + length - 4;
        var table = Table;
        // The cursor is relative to the batch. A 64 MP, one-row RGBA image
        // can use more than Int32.MaxValue bits, but at most 12 bits per byte.
        var cursor = shift;
        var written = pending;
        if (pending > 0) buffer.AsSpan(buffer.Length - Padding, pending).CopyTo(buffer);
        while (written < count)
        {
            // Adler-32 supplies four bytes of safe lookahead. Finish checks
            // that the final symbol ends before the checksum.
            var offset = position + (int)(cursor >> 3);
            if (offset >= end) throw Invalid();
            var word = BinaryPrimitives.ReadUInt32LittleEndian(input[offset..]) >> ((int)cursor & 7);
            var entry = table[word & ((1 << LookupBits) - 1)];
            var bits = (int)entry & 15;
            var literals = ((int)entry >> 4) & 15;
            if (literals != 0)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(output[written..], entry >> 8);
                written += literals;
            }
            else
            {
                var symbol = (int)(entry >> 8);
                if (symbol <= 256 || (written == 0 && offset == start + PngEncoder.Header.Length)) throw Invalid();
                var extra = symbol == 285 ? 0 : Math.Max(0, (symbol - 261) >> 2);
                var run = symbol == 285 ? 258 : extra == 0 ? symbol - 254 :
                    3 + ((4 + ((symbol - 265) & 3)) << extra) + ((int)(word >> bits) & ((1 << extra) - 1));
                bits += extra;
                if (((word >> bits) & 1) != 0) throw Invalid();
                bits++;
                output.Slice(written, run).Fill(written == 0 ? last : buffer[written - 1]);
                written += run;
            }
            cursor += (uint)bits;
        }
        position += (int)(cursor >> 3);
        shift = cursor & 7;
        last = buffer[count - 1];
        adler = PngEncoder.Adler32(buffer.AsSpan(0, count), adler);
        pending = written - count;
    }

    internal void Finish()
    {
        var remaining = start + length - 4 - position;
        var bits = PngEncoder.Lengths[256];
        if (pending != 0 || remaining != (shift + bits + 7) / 8 ||
            ((BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(position)) >> (int)shift) & ((1u << bits) - 1)) != PngEncoder.Codes[256] ||
            adler != BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(start + length - 4))) throw Invalid();
    }
}
