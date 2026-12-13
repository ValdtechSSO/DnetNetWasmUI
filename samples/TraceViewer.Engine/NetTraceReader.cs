using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace TraceViewer.Engine;

/// <summary>The file is not a trace this reader understands. <see cref="Exception.Message"/> is a short code the page translates.</summary>
public sealed class TraceFormatException(string code) : Exception(code);

/// <summary>
/// A streaming reader for Nettrace versions 4 and 6. It takes chunks of any size and buffers incomplete blocks. The format is
/// documented in microsoft/perfview (NetTraceFormat.md and NetTraceFormat_v5.md). The reader compiles ahead of time.
/// </summary>
public sealed class NetTraceReader(TraceData data)
{
    private const byte NullReference = 1, BeginPrivateObject = 5, EndObject = 6;
    private const int FileHeaderLength = 32;   // "Nettrace", then the length-prefixed "!FastSerialization.1"
    private const int TraceObjectLength = 48;
    private const int V6HeaderLength = 20;
    private enum BlockKind : byte { End, Trace, Event, Metadata, SequencePoint, Stack, Thread, RemoveThread, LabelList }

    private byte[] buffer = new byte[1 << 16];
    private int start, end;       // the unread bytes are buffer[start..end)
    private long position;        // file offset of buffer[start], used for the alignment of v4 blocks
    private bool v6;
    private readonly Dictionary<long, (long Id, ulong ProcessId)> threads = new();
    private readonly Dictionary<int, int> metadataSlots = new();

    /// <summary>True once the end-of-stream tag was read. A file cut short never sets it.</summary>
    public bool Completed { get; private set; }

    public long BytesRead => position;

    public void Feed(ReadOnlySpan<byte> chunk)
    {
        if (Completed || chunk.IsEmpty) return;
        Append(chunk);
        while (TryReadNext()) { }
    }

    private void Append(ReadOnlySpan<byte> chunk)
    {
        if (buffer.Length - end < chunk.Length)
        {
            var pending = end - start;
            if (buffer.Length < pending + chunk.Length)
            {
                var grown = new byte[Math.Max(buffer.Length * 2, pending + chunk.Length)];
                buffer.AsSpan(start, pending).CopyTo(grown);
                buffer = grown;
            }
            else
            {
                buffer.AsSpan(start, pending).CopyTo(buffer);
            }

            start = 0;
            end = pending;
        }

        chunk.CopyTo(buffer.AsSpan(end));
        end += chunk.Length;
    }

    private void Advance(int count)
    {
        start += count;
        position += count;
    }

    /// <summary>Reads one object if all of it has arrived. False means: wait for more bytes (or the stream ended).</summary>
    private bool TryReadNext()
    {
        var span = buffer.AsSpan(start, end - start);
        if (position == 0)
        {
            if (span.Length < 12) return false;
            if (!span.Slice(0, 8).SequenceEqual("Nettrace"u8)) throw new TraceFormatException("not-nettrace");
            var marker = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(8));
            if (marker == 0)
            {
                if (span.Length < V6HeaderLength) return false;
                // Minor versions may add blocks or extend rows without changing the existing fields.
                if (BinaryPrimitives.ReadInt32LittleEndian(span.Slice(12)) != 6) throw new TraceFormatException("unsupported-version");
                v6 = true;
                Advance(V6HeaderLength);
            }
            else
            {
                if (span.Length < FileHeaderLength) return false;
                if (marker != 20 || !span.Slice(12, 20).SequenceEqual("!FastSerialization.1"u8))
                    throw new TraceFormatException("unsupported-version");
                Advance(FileHeaderLength);
            }
            return true;
        }

        if (v6) return TryReadV6Block(span);
        if (span.Length < 1) return false;
        if (span[0] == NullReference)
        {
            Advance(1);
            Completed = true;
            return false;
        }

        // An object: its type (tag, tag, null, version, minimum reader version, name) and then its payload.
        if (span[0] != BeginPrivateObject) throw new TraceFormatException("corrupt");
        if (span.Length < 15) return false;
        var nameLength = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(11));
        if (span[1] != BeginPrivateObject || span[2] != NullReference || nameLength is < 1 or > 64) throw new TraceFormatException("corrupt");
        var headerLength = 15 + nameLength + 1;
        if (span.Length < headerLength + 4) return false;
        if (span[headerLength - 1] != EndObject) throw new TraceFormatException("corrupt");
        var name = span.Slice(15, nameLength);

        if (name.SequenceEqual("Trace"u8))
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(span.Slice(3)) != 4) throw new TraceFormatException("unsupported-version");
            if (span.Length < headerLength + TraceObjectLength + 1) return false;
            data.ReadTraceObject(span.Slice(headerLength, TraceObjectLength));
            Advance(headerLength + TraceObjectLength + 1);
            return true;
        }

        // Every other object is a block: its size, padding up to a multiple of four bytes in the file, the bytes, an end tag.
        var size = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(headerLength));
        if (size < 0) throw new TraceFormatException("corrupt");
        var padding = (int)((4 - ((position + headerLength + 4) & 3)) & 3);
        var total = (long)headerLength + 4 + padding + size + 1;
        if (total > int.MaxValue) throw new TraceFormatException("corrupt");
        if (span.Length < total) return false;

        var block = span.Slice(headerLength + 4 + padding, size);
        if (name.SequenceEqual("EventBlock"u8)) ReadEvents(block, metadata: false);
        else if (name.SequenceEqual("MetadataBlock"u8)) ReadEvents(block, metadata: true);
        else if (name.SequenceEqual("StackBlock"u8)) data.ReadStacks(block);
        else if (name.SequenceEqual("SPBlock"u8)) data.SequencePoint();
        if (span[(int)total - 1] != EndObject) throw new TraceFormatException("corrupt");
        Advance((int)total);
        return true;
    }

    private bool TryReadV6Block(ReadOnlySpan<byte> span)
    {
        if (span.Length < 4) return false;
        var kind = (BlockKind)span[3];
        var size = BinaryPrimitives.ReadInt32LittleEndian(span) & 0xFFFFFF;
        if ((position == V6HeaderLength) != (kind == BlockKind.Trace)) throw new TraceFormatException("corrupt");
        if (span.Length < 4 + size) return false;
        var block = span.Slice(4, size);
        switch (kind)
        {
            case BlockKind.End:
                Completed = true;
                break;
            case BlockKind.Trace:
                ReadV6Trace(block);
                break;
            case BlockKind.Event:
                ReadEvents(block, metadata: false);
                break;
            case BlockKind.Metadata:
                ReadV6Metadata(block);
                break;
            case BlockKind.SequencePoint:
                ReadSequencePoint(block);
                break;
            case BlockKind.Stack:
                data.ReadStacks(block);
                break;
            case BlockKind.Thread:
                ReadThreads(block);
                break;
            case BlockKind.RemoveThread:
                var p = 0;
                while (p < size)
                {
                    threads.Remove((long)ReadVarUInt64(block, ref p));
                    ReadVarUInt32(block, ref p); // final sequence number
                }
                break;
            case BlockKind.LabelList:
            default:
                // The views don't use correlation labels. Future minor versions can add skippable blocks.
                break;
        }
        Advance(4 + size);
        return !Completed;
    }

    private void ReadV6Trace(ReadOnlySpan<byte> block)
    {
        if (block.Length < 40 || BinaryPrimitives.ReadInt32LittleEndian(block.Slice(32)) is not (4 or 8))
            throw new TraceFormatException("corrupt");
        data.ReadClock(block);
        var count = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(36));
        if (count < 0) throw new TraceFormatException("corrupt");
        var p = 40;
        for (var i = 0; i < count; i++)
        {
            var key = ReadUtf8(block, ref p);
            data.SetTraceProperty(key, ReadUtf8(block, ref p));
        }
    }

    private void ReadV6Metadata(ReadOnlySpan<byte> block)
    {
        var p = 0;
        ReadRow(block, ref p); // optional header, also length-prefixed
        while (p < block.Length)
        {
            var row = ReadRow(block, ref p);
            var at = 0;
            var id = (int)ReadVarUInt32(row, ref at);
            var provider = ReadUtf8(row, ref at);
            var eventId = (int)ReadVarUInt32(row, ref at);
            var name = ReadUtf8(row, ref at);
            // Field descriptions and optional properties are outside the subset used by the viewer.
            // Keep historical counts separate when a sequence point allows the same ID to be defined again.
            var slot = data.MetaLength;
            metadataSlots[id] = slot;
            data.SetMetadata(slot, provider, eventId, name);
        }
    }

    private void ReadThreads(ReadOnlySpan<byte> block)
    {
        var p = 0;
        while (p < block.Length)
        {
            var row = ReadRow(block, ref p);
            var at = 0;
            var index = (long)ReadVarUInt64(row, ref at);
            var id = index; // logical threads need not have an OS thread ID
            ulong process = 0;
            while (at < row.Length)
            {
                switch (row[at++])
                {
                    case 1: ReadUtf8(row, ref at); break; // name
                    case 2: process = ReadVarUInt64(row, ref at); break;
                    case 3: id = (long)ReadVarUInt64(row, ref at); break;
                    case 4: ReadUtf8(row, ref at); ReadUtf8(row, ref at); break;
                    default: at = row.Length; break; // unknown extension, skip the rest of this row
                }
            }
            threads[index] = (id, process);
        }
    }

    private void ReadSequencePoint(ReadOnlySpan<byte> block)
    {
        if (block.Length < 16) throw new TraceFormatException("corrupt");
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(8));
        var count = BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(12));
        var p = 16;
        for (var i = 0u; i < count; i++)
        {
            ReadVarUInt64(block, ref p);
            ReadVarUInt32(block, ref p);
        }
        data.SequencePoint();
        if ((flags & 1) != 0) threads.Clear();
        if ((flags & 2) != 0) metadataSlots.Clear();
    }

    private static ReadOnlySpan<byte> ReadRow(ReadOnlySpan<byte> block, ref int p)
    {
        if (block.Length - p < 2) throw new TraceFormatException("corrupt");
        var size = BinaryPrimitives.ReadUInt16LittleEndian(block.Slice(p));
        p += 2;
        if (size > block.Length - p) throw new TraceFormatException("corrupt");
        p += size;
        return block.Slice(p - size, size);
    }

    private static string ReadUtf8(ReadOnlySpan<byte> row, ref int p)
    {
        var length = (int)ReadVarUInt32(row, ref p);
        if (length < 0 || length > row.Length - p) throw new TraceFormatException("corrupt");
        p += length;
        return Encoding.UTF8.GetString(row.Slice(p - length, length));
    }

    /// <summary>
    /// An event block or a metadata block: a header, then events. With compressed headers (what the runtime writes) each event
    /// states only the fields that changed since the previous one in the block.
    /// </summary>
    private void ReadEvents(ReadOnlySpan<byte> block, bool metadata)
    {
        if (block.Length < 20) throw new TraceFormatException("corrupt");
        int headerSize = BinaryPrimitives.ReadInt16LittleEndian(block);
        var compressed = (BinaryPrimitives.ReadInt16LittleEndian(block.Slice(2)) & 1) != 0;
        if (headerSize < 20 || headerSize > block.Length) throw new TraceFormatException("corrupt");

        var p = headerSize;
        int metadataId = 0, stackId = 0, payloadSize = 0;
        long threadId = 0, timestamp = 0;
        while (p < block.Length)
        {
            var next = -1;
            if (compressed)
            {
                var flags = block[p++];
                if ((flags & 0x01) != 0) metadataId = (int)ReadVarUInt32(block, ref p);
                if ((flags & 0x02) != 0)
                {
                    ReadVarUInt32(block, ref p);   // sequence number
                    ReadVarUInt64(block, ref p);   // capture thread
                    ReadVarUInt32(block, ref p);   // processor
                }

                if ((flags & 0x04) != 0) threadId = (long)ReadVarUInt64(block, ref p);
                if ((flags & 0x08) != 0) stackId = (int)ReadVarUInt32(block, ref p);
                timestamp += (long)ReadVarUInt64(block, ref p);
                if (v6)
                {
                    if ((flags & 0x10) != 0) ReadVarUInt32(block, ref p); // label list
                }
                else
                {
                    if ((flags & 0x10) != 0) p += 16;   // activity id
                    if ((flags & 0x20) != 0) p += 16;   // related activity id
                }
                if ((flags & 0x80) != 0) payloadSize = (int)ReadVarUInt32(block, ref p);
            }
            else
            {
                var fixedSize = v6 ? 52 : 80;
                if (block.Length - p < fixedSize) throw new TraceFormatException("corrupt");
                var eventSize = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p));
                metadataId = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p + 4)) & 0x7FFFFFFF;
                threadId = BinaryPrimitives.ReadInt64LittleEndian(block.Slice(p + 12));
                stackId = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p + 32));
                timestamp = BinaryPrimitives.ReadInt64LittleEndian(block.Slice(p + 36));
                payloadSize = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p + fixedSize - 4));
                if (eventSize < fixedSize - 4 || eventSize > block.Length - p - 4 || payloadSize > eventSize - (fixedSize - 4))
                    throw new TraceFormatException("corrupt");
                next = p + 4 + eventSize;
                if (!v6) next = (next + 3) & ~3;
                p += fixedSize;
            }

            if (payloadSize < 0 || p > block.Length - payloadSize) throw new TraceFormatException("corrupt");
            var payload = block.Slice(p, payloadSize);
            p = next < 0 ? p + payloadSize : next;
            if (metadata) data.OnMetadata(payload);
            else if (v6)
            {
                if (!metadataSlots.TryGetValue(metadataId, out var slot)) throw new TraceFormatException("corrupt");
                if (!threads.TryGetValue(threadId, out var thread)) throw new TraceFormatException("corrupt");
                data.OnEvent(slot, thread.Id, stackId, timestamp, payload, thread.ProcessId);
            }
            else data.OnEvent(metadataId, threadId, stackId, timestamp, payload);
        }
    }

    private static uint ReadVarUInt32(ReadOnlySpan<byte> block, ref int p)
    {
        uint value = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            if ((uint)p >= (uint)block.Length) throw new TraceFormatException("corrupt");
            var b = block[p++];
            if (shift == 28 && b > 15) throw new TraceFormatException("corrupt");
            value |= (uint)(b & 0x7F) << shift;
            if (b < 0x80) return value;
        }

        throw new TraceFormatException("corrupt");
    }

    private static ulong ReadVarUInt64(ReadOnlySpan<byte> block, ref int p)
    {
        ulong value = 0;
        for (var shift = 0; shift < 70; shift += 7)
        {
            if ((uint)p >= (uint)block.Length) throw new TraceFormatException("corrupt");
            var b = block[p++];
            if (shift == 63 && b > 1) throw new TraceFormatException("corrupt");
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return value;
        }

        throw new TraceFormatException("corrupt");
    }
}
