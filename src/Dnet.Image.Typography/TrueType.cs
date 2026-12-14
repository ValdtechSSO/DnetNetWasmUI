namespace Dnet.Image.Typography;

// All offsets are relative to bounded slices, including offsets in cmap and composite glyphs.
internal sealed partial class TrueType
{
    private static InvalidDataException Invalid() => new("Invalid or truncated TrueType data.");

    private readonly struct Table(byte[] data, int start, int length)
    {
        internal readonly int Length = length;

        private int Index(int offset, int size)
        {
            if (offset < 0 || size < 0 || offset > Length - size) throw Invalid();
            return start + offset;
        }

        internal Table Slice(int offset, int size) => new(data, Index(offset, size), size);
        internal int U8(int offset) => data[Index(offset, 1)];
        internal int U16(int offset)
        {
            int p = Index(offset, 2);
            return data[p] * 256 + data[p + 1];
        }
        internal int S16(int offset) => (short)U16(offset);
        internal int U32(int offset)
        {
            int high = U16(offset);
            if (high > 32767) throw Invalid();
            return high * 65536 + U16(offset + 2);
        }
    }

    private readonly Table cmap, loca, glyf, metrics, kern;
    private readonly int glyphCount, metricCount;
    private readonly bool longOffsets;
    internal readonly int Ascender, Descender;
    internal readonly bool CanSubset;

    internal TrueType(ReadOnlySpan<byte> bytes, IReadOnlyDictionary<string,float>? variations = null, int palette = 0)
    {
        if (bytes.Length > 64 * 1024 * 1024) throw new ArgumentException("Font exceeds 64 MiB.", nameof(bytes));
        var data = WebFont.Unpack(bytes);
        var file = new Table(data, 0, data.Length);
        int version = file.U32(0);
        if (version != 0x10000 && version != 0x74727565)
            throw new NotSupportedException("Expected a standalone font with TrueType outlines.");
        int count = file.U16(4);
        var directory = file.Slice(12, count * 16);
        Table Find(int tag, bool optional = false)
        {
            for (int p = 0; p < directory.Length; p += 16)
                if (directory.U32(p) == tag)
                    return file.Slice(directory.U32(p + 8), directory.U32(p + 12));
            if (optional) return default;
            throw Invalid();
        }

        var os2 = Find(0x4F532F32, true);
        // Restricted embedding, no subsetting or bitmap-only embedding.
        CanSubset = os2.Length == 0 || (os2.U16(8) & 0x0302) == 0;
        var head = Find(0x68656164);
        var hhea = Find(0x68686561);
        if (head.U32(12) != 0x5F0F3CF5 || head.U16(18) is < 16 or > 16384) throw Invalid();
        Ascender = hhea.S16(4);
        Descender = hhea.S16(6);
        if (Ascender <= 0 || Descender > 0) throw Invalid();
        glyphCount = Find(0x6D617870).U16(4); // maxp
        metricCount = hhea.U16(34);
        if (metricCount == 0 || metricCount > glyphCount) throw Invalid();
        metrics = Find(0x686D7478).Slice(0, 4 * metricCount + 2 * (glyphCount - metricCount));
        glyf = Find(0x676C7966);
        longOffsets = head.S16(50) switch { 0 => false, 1 => true, _ => throw Invalid() };
        loca = Find(0x6C6F6361).Slice(0, (glyphCount + 1) * (longOffsets ? 4 : 2));
        int last = 0;
        for (int id = 0; id <= glyphCount; id++)
        {
            int offset = Offset(id);
            if (offset < last || offset > glyf.Length) throw Invalid();
            last = offset;
        }
        var maps = Find(0x636D6170);
        cmap = CharacterMap(maps);
        ReadColour(Find(0x434F4C52, true), Find(0x4350414C, true), maps, palette);
        ReadAxes(Find(0x66766172, true), Find(0x61766172, true), Find(0x67766172, true), variations);
        gsub = Find(0x47535542, true);
        gpos = Find(0x47504F53, true);
        kern = KerningTable(Find(0x6B65726E, true));
    }

    private int Offset(int id) => longOffsets ? loca.U32(id * 4) : loca.U16(id * 2) * 2;
    internal int Advance(int id)
    {
        int advance = metrics.U16(Math.Min(id, metricCount - 1) * 4);
        if (coordinates.Length == 0) return advance;
        if (widthDeltas[id] is not int delta)
        {
            delta = Read(id).WidthDelta;
            widthDeltas[id] = delta;
        }
        return Math.Clamp(advance + delta, 0, 65535);
    }

    private static Table CharacterMap(Table table)
    {
        int count = table.U16(2);
        Table bmp = default;
        for (int i = 0; i < count; i++)
        {
            int p = 4 + 8 * i;
            int platform = table.U16(p), encoding = table.U16(p + 2);
            if (platform != 0 && !(platform == 3 && encoding is 1 or 10)) continue;
            int offset = table.U32(p + 4);
            int format = table.U16(offset);
            if (format == 12)
            {
                var unicode = table.Slice(offset, table.U32(offset + 4));
                if (unicode.U32(12) > (unicode.Length - 16) / 12) throw Invalid();
                return unicode;
            }
            if (format == 4)
            {
                bmp = table.Slice(offset, table.U16(offset + 2));
                int twice = bmp.U16(6);
                if (twice == 0 || (twice & 1) != 0 || 16 + 4 * twice > bmp.Length) throw Invalid();
            }
        }
        if (bmp.Length == 0) throw new NotSupportedException("Expected a Unicode cmap in format 4 or 12.");
        return bmp;
    }

    internal int Lookup(int scalar)
    {
        bool full = cmap.U16(0) == 12;
        if (!full && scalar > 65535) return 0;
        int n = full ? cmap.U32(12) : cmap.U16(6) / 2;
        int low = 0, high = n;
        while (low < high)
        {
            int i = (low + high) / 2;
            int p = full ? 16 + i * 12 : 14 + i * 2;
            int first = full ? cmap.U32(p) : cmap.U16(p + 2 * n + 2);
            int last = full ? cmap.U32(p + 4) : cmap.U16(p);
            if (scalar < first) high = i;
            else if (scalar > last) low = i + 1;
            else
            {
                int id;
                if (full) id = cmap.U32(p + 8) + (scalar - first);
                else
                {
                    int delta = cmap.S16(p + 4 * n + 2);
                    int address = p + 6 * n + 2;
                    int range = cmap.U16(address);
                    int glyph = range == 0 ? scalar : cmap.U16(address + range + 2 * (scalar - first));
                    id = range != 0 && glyph == 0 ? 0 : (glyph + delta) & 65535;
                }
                if ((uint)id >= glyphCount) throw Invalid();
                return id;
            }
        }
        return 0;
    }

    private static Table KerningTable(Table table)
    {
        if (table.Length == 0 || table.U16(0) != 0) return default;
        int n = table.U16(2), pos = 4;
        for (int i = 0; i < n; i++)
        {
            var sub = table.Slice(pos, table.U16(pos + 2));
            if (sub.U16(4) == 1) return sub.Slice(14, sub.U16(6) * 6);
            pos += sub.Length;
        }
        return default;
    }

    internal int Kern(int left, int right, bool openType)
    {
        if (openType && gpos.Length != 0 && PairAdjustment(left, right) is int adjustment) return adjustment;
        int lo = 0, hi = kern.Length / 6;
        while (lo < hi)
        {
            int i = (lo + hi) / 2;
            int diff = kern.U16(i * 6) - left;
            if (diff == 0) diff = kern.U16(i * 6 + 2) - right;
            if (diff == 0) return kern.S16(i * 6 + 4);
            if (diff < 0) lo = i + 1;
            else hi = i;
        }
        return 0;
    }
}
