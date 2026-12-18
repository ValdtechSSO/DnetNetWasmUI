using System.Text;

namespace Dnet.Docling;

// Absolute PDF offsets are relative to the input's initial position. Only the
// tokenizer borrows the window. Retained image and font data own their bytes.
internal sealed class PdfInput
{
    internal byte[]? Buffer { get; }
    internal int Length { get; }
    private readonly Stream? stream;
    private readonly long origin;
    private readonly CancellationToken cancellation;
    private readonly byte[] window;
    private int start, end;
    // Bound physical reads for callers indexing oversized, potentially non-skippable PDFs.
    internal long ReadBudget { get; set; } = long.MaxValue;

    internal PdfInput(byte[] data)
    {
        Buffer = window = data;
        Length = end = data.Length;
    }

    // A decoded object stream can occupy a prefix of its owned buffer.
    internal static PdfInput Packed(ReadOnlyMemory<byte> data)
    {
        if (System.Runtime.InteropServices.MemoryMarshal.TryGetArray(data,out var bytes) && bytes.Offset==0 && bytes.Array!=null)
            return new PdfInput(bytes.Array,bytes.Count);
        return new PdfInput(data.ToArray());
    }

    private PdfInput(byte[] data,int count)
    {
        Buffer=window=data;
        Length=end=count;
    }

    internal PdfInput(Stream input,long offset,int length,CancellationToken token)
    {
        stream = input;
        origin = offset;
        Length = length;
        cancellation = token;
        window = new byte[32768];
    }

    internal byte this[int index]
    {
        get
        {
            if (index < start || index >= end)
            {
                if ((uint)index >= Length) throw new InvalidDataException("Invalid PDF offset.");
                start = index / window.Length * window.Length;
                end = Math.Min(Length,start+window.Length);
                Read(start,window.AsSpan(0,end-start));
            }
            return window[index-start];
        }
    }

    private void Read(int offset,Span<byte> destination)
    {
        cancellation.ThrowIfCancellationRequested();
        if (destination.Length>ReadBudget) throw new InvalidDataException("PDF read budget exceeded.");
        ReadBudget-=destination.Length;
        stream!.Position = origin+offset;
        while (!destination.IsEmpty)
        {
            cancellation.ThrowIfCancellationRequested();
            int size = stream.Read(destination[..Math.Min(destination.Length,32768)]);
            if (size == 0) throw new InvalidDataException("Truncated PDF input.");
            destination = destination[size..];
        }
    }

    internal ReadOnlyMemory<byte> AsMemory(int offset,int length)
    {
        if (Buffer != null) return Buffer.AsMemory(offset,length);
        if (offset < 0 || length < 0 || length > Length-offset) throw new InvalidDataException("Invalid PDF range.");
        cancellation.ThrowIfCancellationRequested();
        if (length>ReadBudget) throw new InvalidDataException("PDF read budget exceeded.");
        var copy = new byte[length];
        Read(offset,copy);
        return copy;
    }

    internal ReadOnlySpan<byte> AsSpan(int offset,int length) =>
        offset >= start && length <= end-offset ? window.AsSpan(offset-start,length) : AsMemory(offset,length).Span;

    internal void AppendRange(System.Security.Cryptography.IncrementalHash hash,int offset,int length)
    {
        if (offset < 0 || length < 0 || length > Length-offset) throw new InvalidDataException("Invalid PDF range.");
        while (length > 0)
        {
            _ = this[offset]; // Fill the tokenizer window if needed.
            int count = Math.Min(length,end-offset);
            hash.AppendData(window,offset-start,count);
            offset += count;
            length -= count;
        }
    }

    internal string Text(int offset,int length) => length > 1024*1024
        ? throw new InvalidDataException("PDF token too long.") : Encoding.Latin1.GetString(AsSpan(offset,length));

    internal bool WhiteSpace(int offset)
    {
        while (offset < Length) if (!char.IsWhiteSpace((char)this[offset++])) return false;
        return true;
    }

    internal int Find(ReadOnlySpan<byte> token,int offset)
    {
        if (Buffer != null)
        {
            int delta = Buffer.AsSpan(offset).IndexOf(token);
            return delta < 0 ? -1 : offset+delta;
        }
        for (int i = offset; i <= Length-token.Length; i++)
            if (this[i] == token[0] && AsSpan(i,token.Length).SequenceEqual(token)) return i;
        return -1;
    }

    internal int PreviousIndex(int eof)
    {
        int begin = Math.Max(0,eof-4096);
        int delta = AsSpan(begin,eof-begin).LastIndexOf("startxref"u8);
        return delta < 0 ? -1 : begin+delta;
    }

    internal Stream Open(int offset,int length) => Buffer == null ? new Slice(this,offset,length)
        : new MemoryStream(Buffer,offset,length,false);

    private sealed class Slice(PdfInput input,int offset,int size) : Stream
    {
        private int consumed;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => size;
        public override long Position { get => consumed; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer,int start,int count) => Read(buffer.AsSpan(start,count));
        public override int Read(Span<byte> buffer)
        {
            int count = Math.Min(size-consumed,buffer.Length);
            input.Read(offset+consumed,buffer[..count]);
            consumed += count;
            return count;
        }
        public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer,int start,int count) => throw new NotSupportedException();
    }
}
