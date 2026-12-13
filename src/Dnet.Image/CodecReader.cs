namespace Dnet.Image;

// A two-byte lookahead is enough for JPEG markers and VP8L prefix codes.
internal sealed class CodecReader(Stream source, int limit)
{
    private readonly byte[] buffer = new byte[16384];
    private int index, end, received;

    internal int Peek(int offset = 0)
    {
        if (index + offset >= end)
        {
            if (index < end) buffer[0] = buffer[index];
            end -= index;
            index = 0;
            while (end <= offset)
            {
                if (received >= limit) throw new InvalidDataException("Encoded input limit exceeded.");
                int count = Math.Min(buffer.Length - end, limit - received);
                int n = source.Read(buffer, end, count);
                if (n <= 0 || n > count) throw new InvalidDataException("Truncated encoded image.");
                end += n;
                received += n;
            }
        }
        return buffer[index + offset];
    }

    internal int Next()
    {
        int b = index < end ? buffer[index] : Peek();
        index++;
        return b;
    }

    internal ReadOnlySpan<byte> Buffered => buffer.AsSpan(index, end - index);
    internal void Advance(int count) => index += count;

    internal int Marker() => Next() * 256 + Next();

    internal void Fill(byte[] target, int start, int count)
    {
        while (count > 0)
        {
            if (index == end) Peek();
            int n = Math.Min(count, end - index);
            buffer.AsSpan(index, n).CopyTo(target.AsSpan(start));
            start += n;
            index += n;
            count -= n;
        }
    }
}
