using System;
using System.IO;

namespace Dnet.Image.Worker;

// Stream complete payload bytes into independently owned Blob parts.
internal class FileParts : Stream
{
    public override void Write(ReadOnlySpan<byte> bytes)
    {
        if (!bytes.IsEmpty) Exports.Part(bytes);
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
