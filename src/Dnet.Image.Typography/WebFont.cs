using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Dnet.Image.Typography;

// Only reconstruct data consumed by the internal sfnt reader. This is not a font exporter.
internal static partial class WebFont
{
    private const int Limit = 64 * 1024 * 1024;
    private static InvalidDataException Bad() => new("Invalid or excessive web font.");
    private static int Short(ReadOnlySpan<byte> b, int p) => p < 0 || p > b.Length-2
        ? throw Bad() : BinaryPrimitives.ReadUInt16BigEndian(b[p..]);
    private static int Int(ReadOnlySpan<byte> b, int p)
    {
        if (p < 0 || p > b.Length-4) throw Bad();
        int n = BinaryPrimitives.ReadInt32BigEndian(b[p..]);
        return n >= 0 ? n : throw Bad();
    }

    private static void Put(Span<byte> b, int p, int n) => BinaryPrimitives.WriteInt32BigEndian(b[p..], n);
    private static void Word(Span<byte> b, int p, int n) => BinaryPrimitives.WriteUInt16BigEndian(b[p..], (ushort)n);

    private sealed class Reader(byte[] data, int start, int length)
    {
        private int pos = start;
        private readonly int end = start+length;
        internal ReadOnlySpan<byte> Take(int size)
        {
            if (size < 0 || size > end-pos) throw Bad();
            pos += size;
            return data.AsSpan(pos-size,size);
        }
        internal int U8() => Take(1)[0];
        internal int U16() => Short(Take(2),0);
        internal int Compact() => U8() switch { 253 => U16(), 254 => U8()+506, 255 => U8()+253, var n => n };
        internal int Base128()
        {
            int value = 0;
            for (int i = 0; i < 5; i++)
            {
                int next = U8();
                if (i == 0 && next == 128 || value > Limit >> 7) throw Bad();
                value = value * 128 + (next & 127);
                if (next < 128) return value <= Limit ? value : throw Bad();
            }
            throw Bad();
        }
        internal void Finish() { if (pos != end) throw Bad(); }
    }

    private static readonly string[] Tags =
    [
        "cmap","head","hhea","hmtx","maxp","name","OS/2","post","cvt ","fpgm","glyf","loca","prep",
        "CFF ","VORG","EBDT","EBLC","gasp","hdmx","kern","LTSH","PCLT","VDMX","vhea","vmtx","BASE",
        "GDEF","GPOS","GSUB","EBSC","JSTF","MATH","CBDT","CBLC","COLR","CPAL","SVG ","sbix","acnt",
        "avar","bdat","bloc","bsln","cvar","fdsc","feat","fmtx","fvar","gvar","hsty","just","lcar",
        "mort","morx","opbd","prop","trak","Zapf","Silf","Glat","Gloc","Feat","Sill"
    ];

    internal static byte[] Unpack(ReadOnlySpan<byte> bytes)
    {
        bool v2 = bytes.StartsWith("wOF2"u8);
        if (!v2 && !bytes.StartsWith("wOFF"u8)) return bytes.ToArray();
        int count = Short(bytes,12);
        if (count is < 1 or > 4096 || Int(bytes,8) != bytes.Length || bytes.Length < (v2 ? 48 : 44+20*count) ||
            Int(bytes,16) > Limit || Short(bytes,14) != 0) throw Bad();
        if (Int(bytes,4) is not (0x10000 or 0x74727565)) throw new NotSupportedException("Expected TrueType web font.");
        var tables = new Dictionary<string,byte[]>();
        int size = 12+16*count;
        if (v2) Decode2(bytes.ToArray(),count,tables,ref size);
        else
        {
            int previous = 44+20*count;
            var input = bytes.ToArray();
            var records = new List<(int Offset,int Packed,int Length,string Tag)>();
            for (int p = 44; p < 44+20*count; p+=20)
            {
                int offset = Int(bytes,p+4), packed = Int(bytes,p+8), length = Int(bytes,p+12);
                if (packed > length || offset%4 != 0 || offset > bytes.Length-packed || length > Limit-size) throw Bad();
                size += (length+3)&~3;
                records.Add((offset,packed,length,Encoding.ASCII.GetString(bytes.Slice(p,4))));
            }
            records.Sort((a,b) => a.Offset.CompareTo(b.Offset));
            foreach (var (offset,packed,length,tag) in records)
            {
                if (offset < previous) throw Bad();
                previous = offset+packed;
                byte[] data = new byte[length];
                if (!tables.TryAdd(tag,data)) throw Bad();
                if (length == packed) bytes.Slice(offset,length).CopyTo(data);
                else
                {
                    using var z = new ZLibStream(new MemoryStream(input,offset,packed),CompressionMode.Decompress);
                    int n = 0;
                    while (n < length)
                    {
                        int read = z.Read(data.AsSpan(n));
                        if (read == 0) throw Bad();
                        n += read;
                    }
                    if (z.ReadByte() != -1) throw Bad();
                }
            }
        }
        if (size != Int(bytes,16)) throw Bad();
        size = 12+16*count;
        foreach (var data in tables.Values)
        {
            size += (data.Length+3)&~3;
            if (size > Limit) throw Bad();
        }
        var result = new byte[size];
        Put(result,0,65536);
        Word(result,4,count);
        int row = 12, cursor = 12+16*count;
        foreach (var (key,data) in tables)
        {
            Encoding.ASCII.GetBytes(key,result.AsSpan(row,4));
            Put(result,row+8,cursor);
            Put(result,row+12,data.Length);
            data.CopyTo(result,cursor);
            cursor += (data.Length+3)&~3;
            row += 16;
        }
        return result;
    }

    private static void Decode2(byte[] file, int count, Dictionary<string,byte[]> tables, ref int size)
    {
        var reader = new Reader(file,48,file.Length-48);
        var records = new List<(string Tag,int Length)>();
        int total = 0, locaLength = -1;
        bool glyphs = false, metrics = false;
        for (int i = 0; i < count; i++)
        {
            int flags = reader.U8(), version = flags>>6, index = flags&63;
            string tag = index == 63 ? Encoding.ASCII.GetString(reader.Take(4)) : Tags[index];
            if (!tables.TryAdd(tag,[])) throw Bad();
            int original = reader.Base128();
            size += (original+3)&~3;
            if (size > Limit) throw Bad();
            bool transformed = tag is "glyf" or "loca" ? version != 3 : version != 0;
            int length = transformed ? reader.Base128() : original;
            if (tag == "loca")
            {
                if (!tables.ContainsKey("glyf") || transformed != glyphs || transformed && length != 0) throw Bad();
                locaLength = original;
            }
            if (transformed)
            {
                if (tag == "glyf" && version == 0) glyphs = true;
                else if (tag == "hmtx" && version == 1) metrics = true;
                else if (tag != "loca" || version != 0) throw Bad();
            }
            records.Add((tag,length));
            total += length;
            if (total > Limit) throw Bad();
        }
        var packed = reader.Take(Int(file,20));
        var raw = new byte[total];
        using var decoder = new BrotliDecoder();
        if (decoder.Decompress(packed,raw,out int used,out int written) != System.Buffers.OperationStatus.Done ||
            used != packed.Length || written != total) throw Bad();
        int cursor = 0;
        foreach (var (tag,length) in records)
        {
            tables[tag] = raw.AsSpan(cursor,length).ToArray();
            cursor += length;
        }
        byte[] Get(string key) => tables.TryGetValue(key,out var t) ? t : throw Bad();
        int n = Short(Get("maxp"),4);
        var head = Get("head");
        if (Short(head,50) > 1 || locaLength != (n+1)*(2+2*Short(head,50))) throw Bad();
        if (glyphs) RestoreGlyphs(tables,n,head);
        if (metrics)
        {
            int advances = Short(Get("hhea"),34);
            if (advances == 0 || advances > n) throw Bad();
            var src = Get("hmtx");
            var input = new Reader(src,0,src.Length);
            int flags = input.U8();
            if (flags is < 1 or > 3) throw Bad();
            var output = new byte[2*(advances+n)];
            var loca = Get("loca");
            var glyf = Get("glyf");
            int Offset(int i) => Short(head,50) == 1 ? Int(loca,i*4) : 2*Short(loca,i*2);
            for (int i = 0; i < advances; i++) Word(output,4*i,input.U16());
            for (int i = 0; i < n; i++)
            {
                int bearing = (flags & (i < advances ? 1 : 2)) == 0 ? input.U16()
                    : Offset(i) == Offset(i+1) ? 0 : Short(glyf,Offset(i)+2);
                Word(output,i < advances ? 4*i+2 : 2*(advances+i),bearing);
            }
            input.Finish();
            tables["hmtx"] = output;
        }
    }
}
