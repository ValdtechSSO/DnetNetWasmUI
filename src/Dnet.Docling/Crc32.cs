namespace Dnet.Docling;

// ZIP entries and PNG chunks use the same reflected CRC-32 polynomial.
internal static class Crc32
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (int i = 0; i < table.Length; i++)
        {
            uint crc = (uint)i;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xedb88320u;
            table[i] = crc;
        }
        return table;
    }

    internal static uint Update(uint crc, ReadOnlySpan<byte> part)
    {
        foreach (byte value in part) crc = CrcTable[(byte)(crc ^ value)] ^ (crc >> 8);
        return crc;
    }
}
