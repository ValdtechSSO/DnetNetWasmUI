namespace Dnet.Image.Typography;

internal sealed partial class TrueType
{
    private Table bases, layers, colours, selectors;
    private int paletteStart, entries;
    internal int PaletteCount { get; private set; }

    private void ReadColour(Table colr, Table cpal, Table maps, int palette)
    {
        for (int i = 0; i < maps.U16(2); i++)
        {
            int p = 4+8*i;
            if (maps.U16(p) != 0 || maps.U16(p+2) != 5) continue;
            int pos = maps.U32(p+4);
            if (maps.U16(pos) == 14) selectors = maps.Slice(pos,maps.U32(pos+2));
        }
        if (cpal.Length > 0) PaletteCount = cpal.U16(4);
        if (palette < 0 || palette >= Math.Max(1,PaletteCount)) throw new ArgumentOutOfRangeException(nameof(palette));
        if (colr.Length == 0 || colr.U16(0) > 1) return;
        if (colr.U16(0) == 1)
        {
            if (colr.U32(14) != 0) colourBases = Tail(colr,colr.U32(14));
            if (colr.U32(18) != 0) colourLayers = Tail(colr,colr.U32(18));
        }
        if (colr.U16(2) == 0 && colourBases.Length == 0) return;
        if (PaletteCount == 0) throw Invalid();
        entries = cpal.U16(2);
        paletteStart = cpal.U16(12+palette*2);
        colours = cpal.Slice(cpal.U32(8),cpal.U16(6)*4);
        if (paletteStart+entries > colours.Length/4) throw Invalid();
        bases = colr.Slice(colr.U32(4),colr.U16(2)*6);
        layers = colr.Slice(colr.U32(8),colr.U16(12)*4);
    }

    private static int U24(Table t, int p) => t.U16(p)*256+t.U8(p+2);

    internal int Variant(int scalar, int selector)
    {
        if (selectors.Length == 0) return 0;
        int n = selectors.U32(6);
        if (n > 256) throw Invalid();
        for (int i = 0; i < n; i++)
        {
            int p = 10+11*i;
            if (U24(selectors,p) != selector) continue;
            int offset = selectors.U32(p+7);
            if (offset == 0) return 0;
            var map = Tail(selectors,offset);
            int lo = 0, hi = map.U32(0);
            if (hi > (map.Length-4)/5) throw Invalid();
            while (lo < hi)
            {
                int mid = (lo+hi)/2, key = U24(map,4+5*mid);
                if (key == scalar)
                {
                    int id = map.U16(7+5*mid);
                    return id < glyphCount ? id : throw Invalid();
                }
                if (key < scalar) lo = mid+1;
                else hi = mid;
            }
        }
        return 0;
    }

    internal (int First, int Count) ColourRange(int glyph)
    {
        int lo = 0, hi = bases.Length/6;
        while (lo < hi)
        {
            int m = (lo+hi)/2, id = bases.U16(m*6);
            if (id == glyph)
            {
                int start = bases.U16(m*6+2), length = bases.U16(m*6+4);
                if (length > 256 || start+length > layers.Length/4) throw Invalid();
                return (start,length);
            }
            if (id < glyph) lo = m+1;
            else hi = m;
        }
        return default;
    }

    internal (int Glyph, Rgba? Colour) ColourLayer(int index)
    {
        int id = layers.U16(index*4), entry = layers.U16(index*4+2);
        if (id >= glyphCount) throw Invalid();
        return (id, Palette(entry));
    }

    private Rgba? Palette(int entry)
    {
        if (entry == 65535) return null;
        if (entry >= entries) throw Invalid();
        int p = (paletteStart+entry)*4;
        return new Rgba((byte)colours.U8(p+2),(byte)colours.U8(p+1),(byte)colours.U8(p),(byte)colours.U8(p+3));
    }
}
