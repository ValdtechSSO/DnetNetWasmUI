using System.Buffers.Binary;
using System.Text;
using Dnet.Image;
using Dnet.Image.Typography;

namespace Dnet.NetWasm;

// Add tiny, deterministic OpenType tables to the repository font in memory.
// U+1F600 uses Roboto A as a synthetic glyph. The palettes differ and the base contour moves.
internal static class GraphicsFontFixture
{
    internal static byte[] Create(byte[] source, bool gradient = false, bool cycle = false)
    {
        static int U16(byte[] data, int p) => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(p));
        static int U32(byte[] data, int p) => BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(p));
        static void Set16(byte[] data, int p, int value) => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(p), (ushort)value);
        static void Set32(byte[] data, int p, int value) => BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(p), value);
        var font = FontFace.Load(source);
        int id = Paragraph.Layout("A",100,new TextStyle(30,new Rgba(0,0,0,255)){ Font=font }).GetGlyph(0).GlyphId;
        var tables = new Dictionary<string,byte[]>();
        for (int i = 0; i < U16(source,4); i++)
        {
            int p = 12+i*16;
            tables[Encoding.ASCII.GetString(source,p,4)] = source.AsSpan(U32(source,p+8),U32(source,p+12)).ToArray();
        }
        int count = U16(tables["maxp"],4);
        var fvar = tables["fvar"] = new byte[36];
        Set16(fvar,0,1); Set16(fvar,4,16); Set16(fvar,6,2); Set16(fvar,8,1); Set16(fvar,10,20);
        Set32(fvar,16,0x77676874);
        Set16(fvar,20,100); Set16(fvar,24,400); Set16(fvar,28,900);
        byte[] tuple = [0,1, 0,10, 0,6, 0xA0,0, 0x40,0, 1,0,0, 0,120, 0x80];
        int offset = 20 + 2*(count+1);
        var gvar = tables["gvar"] = new byte[offset+tuple.Length];
        Set16(gvar,0,1); Set16(gvar,4,1); Set16(gvar,12,count); Set32(gvar,16,offset);
        for (int i = id+1; i <= count; i++) Set16(gvar,20+2*i,tuple.Length/2);
        tuple.CopyTo(gvar,offset);
        var colr = tables["COLR"] = new byte[24];
        Set16(colr,2,1); Set32(colr,4,14); Set32(colr,8,20); Set16(colr,12,1);
        Set16(colr,14,id); Set16(colr,18,1); Set16(colr,20,id);
        tables["CPAL"] = [0,0, 0,1, 0,2, 0,2, 0,0,0,16, 0,0,0,1, 0,0,255,255, 0,255,0,255];
        if (gradient)
        {
            // BaseGlyphList -> PaintTranslate -> PaintGlyph -> PaintLinearGradient.
            colr = tables["COLR"] = new byte[89];
            Set16(colr,0,1); Set32(colr,14,34); Set32(colr,34,1);
            Set16(colr,38,id); Set32(colr,40,10);
            colr[44] = 14; colr[47] = cycle ? (byte)0 : (byte)8; Set16(colr,48,100);
            colr[52] = 10; colr[55] = 6; Set16(colr,56,id);
            colr[58] = 4; colr[61] = 16; Set16(colr,66,1200); Set16(colr,72,1000);
            Set16(colr,75,2); Set16(colr,81,16384); Set16(colr,83,16384);
            Set16(colr,85,65535);
            Set16(colr,87,16384);
        }
        var cmap = tables["cmap"] = new byte[40];
        Set16(cmap,2,1); Set16(cmap,4,3); Set16(cmap,6,10); Set32(cmap,8,12);
        Set16(cmap,12,12); Set32(cmap,16,28); Set32(cmap,24,1);
        Set32(cmap,28,0x1F600); Set32(cmap,32,0x1F600); Set32(cmap,36,id);
        int cursor = 12+tables.Count*16, record = 12;
        var result = new byte[cursor + tables.Values.Sum(t => (t.Length+3)&~3)];
        Set16(result,0,1); Set16(result,4,tables.Count);
        foreach (var (tag, data) in tables)
        {
            Encoding.ASCII.GetBytes(tag).CopyTo(result,record);
            Set32(result,record+8,cursor); Set32(result,record+12,data.Length);
            data.CopyTo(result,cursor);
            cursor += (data.Length+3)&~3;
            record += 16;
        }
        return result;
    }
}
