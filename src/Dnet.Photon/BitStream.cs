namespace Dnet.Photon;

// Both VP8L and DEFLATE pack canonical Huffman codes least-significant bit first.
internal sealed class BitStream
{
    private readonly List<byte> bytes = [];
    private uint pending;
    private int count;

    internal void Write(int value, int length)
    {
        pending |= (uint)value << count;
        count += length;
        while (count >= 8)
        {
            bytes.Add((byte)pending);
            pending >>= 8;
            count -= 8;
        }
    }

    internal List<byte> Finish()
    {
        if (count > 0) bytes.Add((byte)pending);
        return bytes;
    }

    internal static int[] Codes(byte[] lengths, int limit)
    {
        var codes = new int[lengths.Length];
        var code = 0;
        for (var length = 1; length <= limit; length++)
        {
            for (var i = 0; i < lengths.Length; i++)
            {
                if (lengths[i] != length) continue;
                var reversed = 0;
                for (var bit = 0; bit < length; bit++) reversed = (reversed << 1) | ((code >> bit) & 1);
                codes[i] = reversed;
                code++;
            }
            code <<= 1;
        }
        return codes;
    }
}
