using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

internal static class QoiCodec
{
    private static ReadOnlySpan<byte> End => [0,0,0,0,0,0,0,1];
    private static int Hash(uint v) => (int)((v * 3 + (v >> 8) * 5 + (v >> 16) * 7 + (v >> 24) * 11) & 63);
    private static InvalidDataException Invalid() => new("Invalid QOI stream.");

    internal static RgbaImage Decode(ReadOnlySpan<byte> data, ImageDecodeLimits limits)
    {
        if (data.Length < 23 || !data.EndsWith(End) || data[12] is not (3 or 4) || data[13] > 1) throw Invalid();
        int w = ReadInt32BigEndian(data[4..]), h = ReadInt32BigEndian(data[8..]);
        limits.Check(w, h);
        var image = new RgbaImage(w, h);
        var slots = new uint[64];
        uint rgba = 0xff000000;
        int pos = 14, end = data.Length - 8;
        for (int i = 0; i < image.Buffer.Length;)
        {
            if (pos >= end) throw Invalid();
            int op = data[pos++], count = 1;
            if (op == 255 || op == 254)
            {
                if (end - pos < op - 251) throw Invalid();
                uint rgb = ReadUInt32LittleEndian(data[pos..]);
                rgba = op == 255 ? rgb : (rgb & 0x00ffffff) | (rgba & 0xff000000);
                pos += op - 251;
            }
            else if (op < 64) rgba = slots[op];
            else if (op >= 192) count += op & 63;
            else
            {
                int dr, dg, db;
                if (op < 128)
                {
                    dr = ((op >> 4) & 3) - 2;
                    dg = ((op >> 2) & 3) - 2;
                    db = (op & 3) - 2;
                }
                else
                {
                    if (pos == end) throw Invalid();
                    int diff = data[pos++];
                    dg = (op & 63) - 32;
                    dr = dg + (diff >> 4) - 8;
                    db = dg + (diff & 15) - 8;
                }
                rgba = (rgba & 0xff000000) | (byte)(rgba + dr) | ((uint)(byte)((rgba >> 8) + dg) << 8)
                    | ((uint)(byte)((rgba >> 16) + db) << 16);
            }
            if (count * 4 > image.Buffer.Length - i) throw Invalid();
            slots[Hash(rgba)] = rgba;
            while (count-- > 0)
            {
                WriteUInt32LittleEndian(image.Buffer.AsSpan(i), rgba);
                i += 4;
            }
        }
        if (pos != end) throw Invalid();
        return image;
    }

    internal static byte[] Encode(RgbaImage image)
    {
        using var output = new MemoryStream();
        output.Write("qoif"u8);
        var header = new byte[10];
        WriteInt32BigEndian(header, image.Width);
        WriteInt32BigEndian(header.AsSpan(4), image.Height);
        header[8] = 4;
        output.Write(header);
        var slots = new uint[64];
        uint previous = 0xff000000;
        var pixels = image.Pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            uint pixel = ReadUInt32LittleEndian(pixels[i..]);
            int slot = Hash(pixel);
            if (previous == pixel)
            {
                int count = 1;
                while (count < 62 && i + 4 < pixels.Length && ReadUInt32LittleEndian(pixels[(i + 4)..]) == pixel)
                {
                    count++;
                    i += 4;
                }
                output.WriteByte((byte)(191 + count));
            }
            else if (slots[slot] == pixel) output.WriteByte((byte)slot);
            else if ((previous >> 24) != (pixel >> 24))
            {
                output.WriteByte(255);
                output.Write(pixels.Slice(i, 4));
            }
            else
            {
                int dr = (sbyte)(pixel - previous), dg = (sbyte)((pixel >> 8) - (previous >> 8));
                int db = (sbyte)((pixel >> 16) - (previous >> 16));
                if (dr is >= -2 and <= 1 && dg is >= -2 and <= 1 && db is >= -2 and <= 1)
                    output.WriteByte((byte)(64 + ((dr + 2) << 4) + ((dg + 2) << 2) + db + 2));
                else if (dg is >= -32 and <= 31 && dr - dg is >= -8 and <= 7 && db - dg is >= -8 and <= 7)
                    output.Write([(byte)(160 + dg), (byte)(((dr - dg + 8) << 4) + db - dg + 8)]);
                else
                {
                    output.WriteByte(254);
                    output.Write(pixels.Slice(i, 3));
                }
            }
            slots[slot] = previous = pixel;
        }
        output.Write(End);
        return output.ToArray();
    }
}
