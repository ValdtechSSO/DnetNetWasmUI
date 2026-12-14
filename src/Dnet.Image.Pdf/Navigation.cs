using System.Buffers.Binary;
using System.Text;

namespace Dnet.Image.Pdf;

public sealed partial class PdfDocument
{
    private sealed record Bookmark(string Title, int Page, int Level);
    private readonly List<Bookmark> bookmarks = [];
    private byte[]? profile;

    /// <summary>Append a Unicode outline destination. Start at level zero and increase by at most one per item.</summary>
    public void AddBookmark(string title, int pageIndex, int level = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if ((uint)pageIndex >= pages.Count) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        if (level is < 0 or > 32 || level > (bookmarks.Count == 0 ? 0 : bookmarks[^1].Level + 1))
            throw new ArgumentOutOfRangeException(nameof(level));
        bookmarks.Add(new(title, pageIndex, level));
    }

    /// <summary>Add an internal link between existing pages. The link rectangle uses top-left page coordinates in points.</summary>
    public void AddPageLink(int pageIndex, double x, double y, double width, double height, int destinationPage)
    {
        if ((uint)destinationPage >= pages.Count) throw new ArgumentOutOfRangeException(nameof(destinationPage));
        LinkArea(pageIndex, x, y, width, height).Links.Add(new(x, y, width, height, null, destinationPage));
    }

    /// <summary>Assign an RGB ICC v2 or v4 profile to all RGB samples without converting them. Empty input clears it.</summary>
    public void SetRgbProfile(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) { profile = null; return; }
        if (bytes.Length is < 144 or > 16777216 || BinaryPrimitives.ReadUInt32BigEndian(bytes) != bytes.Length ||
            bytes[8] is not (2 or 4) || !bytes.Slice(36,4).SequenceEqual("acsp"u8) ||
            !bytes.Slice(16,4).SequenceEqual("RGB "u8) ||
            !(bytes.Slice(20,4).SequenceEqual("XYZ "u8) || bytes.Slice(20,4).SequenceEqual("Lab "u8)))
            throw new InvalidDataException("Expected a bounded RGB ICC profile.");
        uint count = BinaryPrimitives.ReadUInt32BigEndian(bytes[128..]);
        if (count < 1 || count > (bytes.Length - 132) / 12) throw new InvalidDataException("Invalid ICC directory.");
        for (int i = 0; i < count; i++)
        {
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(bytes[(136 + 12*i)..]);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes[(140 + 12*i)..]);
            if (offset % 4 != 0 || offset < 132 + count*12 || length < 8 || (long)offset + length > bytes.Length)
                throw new InvalidDataException("Invalid ICC tag extent.");
        }
        profile = bytes.ToArray();
    }

    private sealed partial class Writer
    {
        private string rgbSpace = "/DeviceRGB";
        private int nextPage;

        private int Reserve()
        {
            offsets.Add(0);
            return offsets.Count - 1;
        }

        private void StartObject(int id)
        {
            offsets[id] = position;
            Text($"{id} 0 obj\n");
        }

        private void Catalog(PdfDocument doc)
        {
            if (doc.profile != null)
                rgbSpace = $"[/ICCBased {Data("/N 3 /Alternate /DeviceRGB ", doc.profile)} 0 R]";
            string navigation = "";
            if (doc.bookmarks.Count != 0)
            {
                int root = Reserve(), cursor = 0;
                string children = Outline(doc.bookmarks, root, 0, ref cursor);
                StartObject(root);
                Text($"<< /Type /Outlines {children} >>\nendobj\n");
                navigation = $" /Outlines {root} 0 R /PageMode /UseOutlines";
            }
            StartObject(1);
            Text($"<< /Type /Catalog /Pages 2 0 R{navigation} >>\nendobj\n");
        }

        // The input is preorder. Reserve the next sibling before writing the current
        // item so both links and descendant counts work on a non-seekable stream.
        private string Outline(List<Bookmark> entries, int parent, int level, ref int cursor)
        {
            int start = cursor, first = Reserve(), current = first, previous = 0;
            while (true)
            {
                var item = entries[cursor++];
                string children = cursor < entries.Count && entries[cursor].Level > level
                    ? Outline(entries, current, level + 1, ref cursor) : "";
                int next = cursor < entries.Count && entries[cursor].Level == level ? Reserve() : 0;
                StartObject(current);
                Text($"<< /Title <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(item.Title))}> /Parent {parent} 0 R ");
                if (previous != 0) Text($"/Prev {previous} 0 R ");
                if (next != 0) Text($"/Next {next} 0 R ");
                Text($"/Dest [{pageIds[item.Page]} 0 R /Fit] {children}>>\nendobj\n");
                if (next == 0) return $"/First {first} 0 R /Last {current} 0 R /Count {cursor - start} ";
                previous = current;
                current = next;
            }
        }
    }
}
