using System.Buffers.Binary;
using System.Text;

namespace Dnet.Docling;

// Outlook stores MAPI properties in OLE compound streams. Only visit siblings
// of the root storage. Attached messages have their own property streams.
internal static class MessageReader
{
    internal static DoclingDocument Read(byte[] data)
    {
        if (data.Length < 512 || !data.AsSpan(0, 8).SequenceEqual((ReadOnlySpan<byte>)[208, 207, 17, 224, 161, 177, 26, 225]) ||
            Short(data, 28) != 65534 || Short(data, 30) is not (9 or 12) || Short(data, 32) != 6 || Int(data, 56) != 4096)
            throw new InvalidDataException("Invalid compound file header.");
        int size = 1 << Short(data, 30), sectors = data.Length / size - 1;
        int fatCount = Int(data, 44);
        if (fatCount < 1 || fatCount > (sectors + size / 4 - 1) / (size / 4)) throw new InvalidDataException("Invalid FAT size.");
        var fat = new byte[fatCount * size];
        int used = 0, difat = Int(data, 68);
        AddFat(data.AsSpan(76, 436));
        while (used < fatCount)
        {
            var next = Sector(difat);
            AddFat(next[..^4]);
            difat = Int(next, size - 4);
        }
        byte[] miniFat = [], mini = [];
        var dir = Chain(Int(data, 48), -1, false);
        if (dir.Length < 128 || dir[66] != 5) throw new InvalidDataException("Missing root storage.");
        if (Int(data, 64) > 0)
        {
            miniFat = Chain(Int(data, 60), -1, false);
            mini = Chain(Int(dir, 116), Length(0), false);
        }
        var stack = new Stack<int>();
        var seen = new HashSet<int>();
        var properties = new Dictionary<string, string>();
        int budget = data.Length;
        stack.Push(Int(dir, 76));
        while (stack.TryPop(out int entry))
        {
            if (entry == -1) continue;
            if (entry <= 0 || entry >= dir.Length / 128 || !seen.Add(entry)) throw new InvalidDataException("Invalid storage tree.");
            int offset = 128 * entry;
            stack.Push(Int(dir, offset + 68));
            stack.Push(Int(dir, offset + 72));
            if (dir[offset + 66] != 2 || Short(dir, offset + 64) != 42) continue;
            string name = Encoding.Unicode.GetString(dir, offset, 40);
            if (!name.StartsWith("__substg1.0_", StringComparison.OrdinalIgnoreCase)) continue;
            string? key = name[12..16] switch
            {
                "1000" => "body",
                "1013" => "html",
                "0037" => "subject",
                "0C1A" => "from",
                "0E04" => "to",
                "1035" => "message-id",
                _ => null
            };
            string type = name[16..];
            if (key == null || type is not ("001F" or "001E" or "0102")) continue;
            int length = Length(offset);
            if ((budget -= length) < 0) throw new InvalidDataException("Message size limit.");
            var value = Chain(Int(dir, offset + 116), length, length < 4096);
            properties[key] = (type switch
            {
                "001F" => Encoding.Unicode.GetString(value),
                "001E" => Encoding.Latin1.GetString(value),
                _ => TextInputs.Decode(value)
            }).TrimEnd('\0').Replace("\r\n", "\n");
        }
        properties.Remove("body", out string? text);
        properties.Remove("html", out string? html);
        if (!string.IsNullOrWhiteSpace(text)) return TextInputs.Plain(text, properties);
        if (!string.IsNullOrWhiteSpace(html))
        {
            var body = TextInputs.Html(html);
            return new(body.Blocks.ToList(), images: body.Images.ToList(), metadata: properties);
        }
        throw new NotSupportedException("No plain or HTML message body.");

        int Length(int offset)
        {
            int length = Int(dir, offset + 120);
            if (length < 0 || length > data.Length) throw new InvalidDataException("Invalid property length.");
            return length;
        }

        ReadOnlySpan<byte> Sector(int id)
        {
            if (id < 0 || id >= sectors) throw new InvalidDataException("Invalid sector.");
            return data.AsSpan((id + 1) * size, size);
        }

        void AddFat(ReadOnlySpan<byte> ids)
        {
            for (int i = 0; i < ids.Length && used < fatCount; i += 4)
                Sector(Int(ids, i)).CopyTo(fat.AsSpan(size * used++, size));
        }

        byte[] Chain(int id, int length, bool small)
        {
            if (length == 0) return [];
            var map = small ? miniFat : fat;
            int unit = small ? 64 : size;
            var chain = new HashSet<int>();
            using var output = new MemoryStream();
            while (id != -2)
            {
                if (id < 0 || id >= map.Length / 4 || !chain.Add(id) || small && id >= mini.Length / 64)
                    throw new InvalidDataException("Invalid sector chain.");
                var part = small ? mini.AsSpan(id * 64, 64) : Sector(id);
                int take = length < 0 ? unit : Math.Min(unit, length - (int)output.Length);
                if (take <= 0) throw new InvalidDataException("Long property chain.");
                output.Write(part[..take]);
                id = Int(map, id * 4);
            }
            if (length >= 0 && output.Length != length) throw new InvalidDataException("Short property chain.");
            return output.ToArray();
        }
    }

    private static int Int(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
    private static int Short(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
}
