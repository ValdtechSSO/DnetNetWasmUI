using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;

namespace DoclingLab;

public static partial class Exports
{
    [JSImport("read", "doclingIO")]
    private static extern void ReadWindow(int offset,[JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

    [JSImport("append", "doclingIO")]
    private static extern void AppendOutput([JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> bytes);

    // The ZIP reader seeks to the directory, then to individual entries.
    // Cache adjacent reads to avoid a worker round trip per small field.
    private sealed class PackageStream(int length) : Stream
    {
        private readonly byte[] window = new byte[Math.Min(length,64*1024)];
        private int start, end;
        private long position;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position
        {
            get => position;
            set => position = value >= 0 ? value : throw new IOException("Negative archive offset.");
        }

        public override long Seek(long offset,SeekOrigin origin) => Position = checked(offset+(origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => position,
            SeekOrigin.End => length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        }));

        public override int Read(byte[] buffer,int offset,int count) => Read(buffer.AsSpan(offset,count));

        public override int Read(Span<byte> destination)
        {
            if (destination.IsEmpty || position >= length) return 0;
            int at = (int)position;
            if (at < start || at >= end)
            {
                start = at;
                end = Math.Min(length,start+window.Length);
                ReadWindow(start,window.AsSpan(0,end-start));
            }
            int count = Math.Min(destination.Length,end-at);
            window.AsSpan(at-start,count).CopyTo(destination);
            position += count;
            return count;
        }

        public override void Flush() { }
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private sealed class BlobStream : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override void Write(byte[] buffer,int offset,int count) => Write(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> bytes)
        {
            while (!bytes.IsEmpty)
            {
                int count = Math.Min(64*1024,bytes.Length);
                AppendOutput(bytes[..count]);
                bytes = bytes[count..];
            }
        }
        public override int Read(byte[] buffer,int offset,int count) => throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    [JSExport("convertPackage")]
    public static string ConvertPackage(int size,string name)
    {
        if (size < 0 || size > 64*1024*1024) return "large";
        using var input = new PackageStream(size);
        return ConvertCore([],name,null,input);
    }

    [JSExport("writeJson")]
    public static void WriteJson(bool extended)
    {
        using var output = new BlobStream();
        document.WriteJson(output,extended);
    }
}
