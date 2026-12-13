using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

// Classic TIFF and EXIF both use offsets relative to the first byte of the TIFF header.
internal readonly ref struct TiffField
{
    internal readonly int Type;
    internal readonly int Count;
    internal readonly ReadOnlySpan<byte> Bytes;
    private readonly bool little;

    internal TiffField(int type, int count, ReadOnlySpan<byte> bytes, bool littleEndian)
    {
        Type = type;
        Count = count;
        Bytes = bytes;
        little = littleEndian;
    }

    internal uint Number(int index)
    {
        if ((uint)index >= Count) throw TiffDirectory.Invalid();
        return Type switch
        {
            1 => Bytes[index],
            3 => little ? ReadUInt16LittleEndian(Bytes[(2 * index)..]) : ReadUInt16BigEndian(Bytes[(2 * index)..]),
            4 => little ? ReadUInt32LittleEndian(Bytes[(4 * index)..]) : ReadUInt32BigEndian(Bytes[(4 * index)..]),
            _ => throw TiffDirectory.Invalid()
        };
    }

    internal int Index(int index)
    {
        uint value = Number(index);
        return value <= int.MaxValue ? (int)value : throw TiffDirectory.Invalid();
    }
}

internal readonly ref struct TiffDirectory
{
    private readonly ReadOnlySpan<byte> file;
    private readonly int start;
    internal readonly bool Little;
    internal readonly int Count;

    internal static InvalidDataException Invalid() => new("Malformed TIFF field or directory.");

    internal TiffDirectory(ReadOnlySpan<byte> data, int offset = 0)
    {
        if (data.Length < 8) throw Invalid();
        Little = data.StartsWith("II*\0"u8);
        if (!Little && !data.StartsWith("MM\0*"u8)) throw Invalid();
        file = data;
        start = offset == 0 ? Integer(4) : offset;
        if (start < 8 || start > data.Length - 6) throw Invalid();
        Count = Short(start);
        if (Count > (file.Length - start - 6) / 12) throw Invalid();
    }

    private int Short(int offset) => Little ? ReadUInt16LittleEndian(file[offset..]) : ReadUInt16BigEndian(file[offset..]);
    private int Integer(int offset) => Little ? ReadInt32LittleEndian(file[offset..]) : ReadInt32BigEndian(file[offset..]);
    internal int Offset => start;
    internal int Next => Integer(start + 2 + Count * 12);
    internal int Tag(int index) => Short(start + 2 + 12 * index);

    internal TiffField At(int index)
    {
        int entry = start + 2 + 12 * index;
        int type = Short(entry + 2), count = Integer(entry + 4);
        int size = type switch
        {
            1 or 2 or 6 or 7 => 1,
            3 or 8 => 2,
            4 or 9 or 11 => 4,
            5 or 10 or 12 => 8,
            _ => throw new NotSupportedException("Unsupported TIFF field type.")
        };
        if (count < 1 || count > file.Length / size) throw Invalid();
        int length = count * size;
        int pos = length <= 4 ? entry + 8 : Integer(entry + 8);
        if ((uint)pos > file.Length - length) throw Invalid();
        return new TiffField(type, count, file.Slice(pos, length), Little);
    }

    internal TiffField Field(int tag)
    {
        int match = -1;
        for (int i = 0; i < Count; i++)
        {
            if (Tag(i) != tag) continue;
            if (match >= 0) throw Invalid();
            match = i;
        }
        return match < 0 ? default : At(match);
    }

    internal int Value(int tag, int fallback = -1)
    {
        var field = Field(tag);
        if (field.Count == 0 && fallback >= 0) return fallback;
        if (field.Count != 1) throw Invalid();
        return field.Index(0);
    }
}

// Directory values are written after the directory. All offsets are absolute
// within this stream, including references to the EXIF, GPS and interoperability IFDs.
internal sealed class TiffEntries(bool little)
{
    private readonly record struct Entry(int Tag, int Type, int Count, byte[] Data);
    private readonly List<Entry> entries = [];
    internal int Count => entries.Count;

    private void Set16(Span<byte> bytes, int value)
    {
        if (little) WriteUInt16LittleEndian(bytes, checked((ushort)value));
        else WriteUInt16BigEndian(bytes, checked((ushort)value));
    }

    internal void Set32(Span<byte> bytes, int value)
    {
        if (little) WriteInt32LittleEndian(bytes, value);
        else WriteInt32BigEndian(bytes, value);
    }

    internal void Short(int tag, int value)
    {
        var bytes = new byte[2];
        Set16(bytes, value);
        Add(tag, 3, 1, bytes);
    }

    internal void Long(int tag, int value)
    {
        var bytes = new byte[4];
        Set32(bytes, value);
        Add(tag, 4, 1, bytes);
    }

    internal void Add(int tag, int type, int count, byte[] data) => entries.Add(new Entry(tag, type, count, data));

    internal int Write(MemoryStream output, int baseOffset = 0)
    {
        if ((output.Position & 1) != 0) output.WriteByte(0);
        int start = checked((int)output.Position);
        int end = checked(start + 6 + entries.Count * 12);
        output.SetLength(end);
        output.Position = end;
        Set16(output.GetBuffer().AsSpan(start), entries.Count);
        entries.Sort(static (a, b) => a.Tag.CompareTo(b.Tag));
        for (int i = 0; i < entries.Count; i++)
        {
            var item = entries[i];
            if (i > 0 && item.Tag == entries[i - 1].Tag) throw TiffDirectory.Invalid();
            var slot = output.GetBuffer().AsSpan(start + 2 + i * 12, 12);
            Set16(slot, item.Tag);
            Set16(slot[2..], item.Type);
            Set32(slot[4..], item.Count);
            if (item.Data.Length <= 4) item.Data.CopyTo(slot[8..]);
            else
            {
                Set32(slot[8..], checked(baseOffset + (int)output.Position));
                output.Write(item.Data);
                if ((item.Data.Length & 1) != 0) output.WriteByte(0);
            }
        }
        return start;
    }
}
