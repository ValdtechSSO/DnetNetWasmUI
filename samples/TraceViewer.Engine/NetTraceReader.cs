using System;
using System.Buffers.Binary;

namespace TraceViewer.Engine;

/// <summary>The file is not a trace this reader understands. <see cref="Exception.Message"/> is a short code the page translates.</summary>
public sealed class TraceFormatException(string code) : Exception(code);

/// <summary>
/// A streaming reader for the Nettrace format, version 4: the files <c>dotnet-trace collect</c> and EventPipe write. It takes the
/// file in chunks of any size, so a trace never has to be in memory at once: only the block being read is buffered. The format is
/// documented in dotnet/diagnostics (NetTraceFormat.md); nothing here uses reflection, so the reader compiles ahead of time.
/// </summary>
public sealed class NetTraceReader(TraceData data)
{
    private const byte NullReference = 1, BeginPrivateObject = 5, EndObject = 6;
    private const int FileHeaderLength = 32;   // "Nettrace", then the length-prefixed "!FastSerialization.1"
    private const int TraceObjectLength = 48;

    private byte[] buffer = new byte[1 << 16];
    private int start, end;       // the unread bytes are buffer[start..end)
    private long position;        // file offset of buffer[start]: blocks are padded to four bytes from the start of the file
    private bool headerRead;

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
        if (!headerRead)
        {
            if (span.Length < FileHeaderLength) return false;
            if (!span.Slice(0, 8).SequenceEqual("Nettrace"u8)) throw new TraceFormatException("not-nettrace");
            if (BinaryPrimitives.ReadInt32LittleEndian(span.Slice(8)) != 20 || !span.Slice(12, 20).SequenceEqual("!FastSerialization.1"u8))
                throw new TraceFormatException("unsupported-version");
            Advance(FileHeaderLength);
            headerRead = true;
            return true;
        }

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
                if ((flags & 0x10) != 0) p += 16;   // activity id
                if ((flags & 0x20) != 0) p += 16;   // related activity id
                if ((flags & 0x80) != 0) payloadSize = (int)ReadVarUInt32(block, ref p);
            }
            else
            {
                if (block.Length - p < 80) throw new TraceFormatException("corrupt");
                var eventSize = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p));
                metadataId = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p + 4)) & 0x7FFFFFFF;
                threadId = BinaryPrimitives.ReadInt64LittleEndian(block.Slice(p + 12));
                stackId = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p + 32));
                timestamp = BinaryPrimitives.ReadInt64LittleEndian(block.Slice(p + 36));
                payloadSize = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p + 76));
                next = (p + 4 + eventSize + 3) & ~3;
                p += 80;
            }

            if (payloadSize < 0 || p > block.Length - payloadSize) throw new TraceFormatException("corrupt");
            var payload = block.Slice(p, payloadSize);
            p = next < 0 ? p + payloadSize : next;
            if (metadata) data.OnMetadata(payload);
            else data.OnEvent(metadataId, threadId, stackId, timestamp, payload);
        }
    }

    private static uint ReadVarUInt32(ReadOnlySpan<byte> block, ref int p)
    {
        uint value = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            var b = block[p++];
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
            var b = block[p++];
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return value;
        }

        throw new TraceFormatException("corrupt");
    }
}
