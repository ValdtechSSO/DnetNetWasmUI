using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Dnet.Image.Worker;

// Preserve the core encoder's single IDAT and exact fdeflate vs stored decision.
// Drain completed bytes to private Blob parts. Nothing goes to the caller
// until the trial is accepted. A stored replay uses the same export canvas.
internal sealed class PngBands(int width, int height, BitStream bits) : FileParts
{
    private readonly int stride = checked(width * 4 + 1);
    private readonly int raw = checked((width * 4 + 1) * height);
    private readonly PngEncoder.Scanlines filters = new(width * 4 + 1);
    private readonly byte[] previous = new byte[width * 4 + 1];
    private readonly byte[] envelope = new byte[61];
    private byte[]? block;
    private long threshold;
    private int remaining, position, blockEnd, payload;
    private bool stored, overflow, replayCompressed, probe;
    private PngBands? spare, candidate;
    private uint adler, crc;

    internal void Start(bool replay)
    {
        stored = replay && !replayCompressed;
        probe = !replay && width >= 128 && height >= 8;
        replayCompressed = false;
        candidate = null;
        overflow = false;
        adler = 1;
        remaining = raw;
        threshold = (raw - 1L) / 65535 * 65540 + raw % 65535 + 11;
        payload = 0;
        crc = PngEncoder.Crc("IDAT"u8);
        if (stored)
        {
            block ??= new byte[65540];
            Write([120, 1]);
            position = blockEnd = 0;
            return;
        }
        bits.Reset(0, 128 * 1024);
        foreach (var b in PngEncoder.Header) bits.Write(b, 8);
        bits.Write(PngEncoder.HeaderTail, PngEncoder.HeaderTailBits);
    }

    internal void Append(ReadOnlySpan<byte> pixels)
    {
        candidate?.Append(pixels);
        if (overflow) return;
        ReadOnlySpan<byte> prior = remaining == raw ? default : previous.AsSpan(1);
        while (!pixels.IsEmpty)
        {
            var current = pixels[..(stride - 1)];
            if (stored)
            {
                current.CopyTo(previous.AsSpan(1));
                Store(previous);
            }
            else
            {
                var row = filters.Filter(current, prior);
                PngEncoder.Compress(bits, row);
                // When the first row expands, emit stored blocks while
                // counting the exact trial length. Only one payload is live.
                // A compressible suffix can still change the final decision.
                if (probe && remaining == raw && bits.CompleteBytes > stride + stride / 32)
                {
                    candidate = spare ??= new PngBands(width, height, bits);
                    candidate.Start(true);
                    candidate.Append(pixels);
                }
                if (candidate == null) adler = PngEncoder.Adler32(row, adler);
                if (payload + bits.CompleteBytes + 4L > threshold)
                {
                    overflow = true;
                    return;
                }
                if (bits.CompleteBytes >= 64 * 1024) bits.Drain(this);
                prior = current;
                remaining -= stride;
            }
            pixels = pixels[(stride - 1)..];
        }
        if (!stored) prior.CopyTo(previous.AsSpan(1));
    }

    private void Store(ReadOnlySpan<byte> row)
    {
        var file = block.AsSpan();
        adler = PngEncoder.Adler32(row, adler);
        while (!row.IsEmpty)
        {
            if (position == blockEnd)
            {
                int n = Math.Min(65535, remaining);
                file[0] = (byte)(n == remaining ? 1 : 0);
                BinaryPrimitives.WriteUInt16LittleEndian(file[1..], (ushort)n);
                BinaryPrimitives.WriteUInt16LittleEndian(file[3..], (ushort)~n);
                position = 5;
                blockEnd = 5 + n;
            }
            int count = Math.Min(row.Length, blockEnd - position);
            row[..count].CopyTo(file[position..]);
            position += count;
            remaining -= count;
            row = row[count..];
            if (position == blockEnd) Write(file[..position]);
        }
    }

    // The host inserts all the collected parts between byte 40 and byte 41.
    internal ReadOnlySpan<byte> Finish()
    {
        if (overflow) return candidate == null ? default : candidate.Finish();
        if (remaining != 0) throw new InvalidOperationException("Incomplete PNG rows.");
        if (!stored)
        {
            bits.Write(PngEncoder.Codes[256], PngEncoder.Lengths[256]);
            var tail = CollectionsMarshal.AsSpan(bits.Finish());
            if (payload + tail.Length + 4L > threshold)
                return candidate == null ? default : candidate.Finish();
            if (candidate != null)
            {
                replayCompressed = true;
                return default;
            }
            Write(tail);
        }
        var result = envelope.AsSpan();
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        signature.CopyTo(result);
        BinaryPrimitives.WriteInt32BigEndian(result[16..], width);
        BinaryPrimitives.WriteInt32BigEndian(result[20..], height);
        result[24] = 8;
        result[25] = 6;
        PngEncoder.Chunk(result, 8, "IHDR"u8, 13);
        BinaryPrimitives.WriteInt32BigEndian(result[33..], payload + 4);
        "IDAT"u8.CopyTo(result[37..]);
        BinaryPrimitives.WriteUInt32BigEndian(result[41..], adler);
        BinaryPrimitives.WriteUInt32BigEndian(result[45..], PngEncoder.Crc(result.Slice(41, 4), crc));
        PngEncoder.Chunk(result, 49, "IEND"u8, 0);
        return result;
    }

    public override void Write(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return;
        payload = checked(payload + bytes.Length);
        if (candidate != null) return;
        crc = PngEncoder.Crc(bytes, crc);
        base.Write(bytes);
    }
}
