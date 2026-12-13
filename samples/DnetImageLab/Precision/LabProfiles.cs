using System;
using static System.Buffers.Binary.BinaryPrimitives;
using Dnet.Image.ColorManagement;

namespace ImagePrecision;

// Self-contained test profiles. The CMYK table models ideal subtractive ink
// in linear sRGB and is useful for interpolation checks, never for printing.
internal static class LabProfiles
{
    internal static byte[] Profile(int space, params (int Id, byte[] Data)[] tags)
    {
        int length = 132 + tags.Length * 12;
        foreach (var tag in tags) length += (tag.Data.Length + 3) & ~3;
        var bytes = new byte[length];
        IccProfile.Srgb.Bytes[..128].CopyTo(bytes);
        bytes.AsSpan(84, 16).Clear();
        WriteInt32BigEndian(bytes, length);
        WriteInt32BigEndian(bytes.AsSpan(12), space == 0x434D594B ? 0x70727472 : 0x6D6E7472);
        WriteInt32BigEndian(bytes.AsSpan(16), space);
        WriteInt32BigEndian(bytes.AsSpan(128), tags.Length);
        int start = 132 + tags.Length * 12;
        for (int i = 0; i < tags.Length; i++)
        {
            var entry = bytes.AsSpan(132 + i * 12);
            WriteInt32BigEndian(entry, tags[i].Id);
            WriteInt32BigEndian(entry[4..], start);
            WriteInt32BigEndian(entry[8..], tags[i].Data.Length);
            tags[i].Data.CopyTo(bytes.AsSpan(start));
            start += (tags[i].Data.Length + 3) & ~3;
        }
        return bytes;
    }

    internal static byte[] White(double y = 1)
    {
        var xyz = new byte[20];
        "XYZ "u8.CopyTo(xyz);
        WriteInt32BigEndian(xyz.AsSpan(8), (int)(.9642 * y * 65536 + .5));
        WriteInt32BigEndian(xyz.AsSpan(12), (int)(y * 65536 + .5));
        WriteInt32BigEndian(xyz.AsSpan(16), (int)(.8249 * y * 65536 + .5));
        return xyz;
    }

    internal static byte[] Gray(double black = 0)
    {
        var curve = new byte[12];
        "curv"u8.CopyTo(curve);
        return Profile(0x47524159, (0x77747074, White()), (0x6B545243, curve), (0x626B7074, White(black)));
    }

    internal static byte[] InkTable()
    {
        var table = new byte[52 + 4 * 4 + 16 * 3 * 2 + 3 * 4];
        "mft2"u8.CopyTo(table);
        table[8] = 4;
        table[9] = 3;
        table[10] = 2;
        table[13] = table[29] = table[45] = 1;
        table[49] = table[51] = 2;
        int offset = 52;
        void Write(int value)
        {
            WriteUInt16BigEndian(table.AsSpan(offset), (ushort)value);
            offset += 2;
        }
        for (int i = 0; i < 4; i++) { Write(0); Write(65535); }
        for (int i = 0; i < 16; i++)
        {
            int r = (i & 9) == 0 ? 1 : 0, g = (i & 5) == 0 ? 1 : 0, b = (i & 3) == 0 ? 1 : 0;
            Write((28576 * r + 25239 * g + 9375 * b + 1) / 2);
            Write((14581 * r + 46983 * g + 3972 * b + 1) / 2);
            Write((912 * r + 6361 * g + 46788 * b + 1) / 2);
        }
        for (int i = 0; i < 3; i++) { Write(0); Write(65535); }
        return table;
    }

    internal static byte[] Cmyk() => Profile(0x434D594B, (0x77747074, White()), (0x41324230, InkTable()));
}
