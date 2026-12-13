using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Dnet.Docling;

// CFF1 and OpenType CFF2. All offsets are relative to the CFF table,
// except INDEX offsets (one-based) and Subrs (relative to its Private DICT).
internal sealed partial class PdfCff : IPdfOutlines
{
    private readonly PdfTrueType.Budget budget;
    private readonly ReadOnlyMemory<byte> data;
    private readonly PdfTrueType.SimpleMap unicode;
    private readonly Index chars, globals;
    private readonly (Index Subrs, int Variation)[] locals;
    private readonly ushort[]? selectors;
    private readonly bool cff2;
    private readonly double[][]? regions;
    private readonly Dictionary<int, int> charset = [], encoding = [];
    private readonly Dictionary<int, DocumentGlyph.Point[]> cache = [];
    private readonly bool cid;
    private readonly PdfMatrix matrix;

    private static InvalidDataException Invalid() => new("Unsupported or damaged CFF outline.");
    private static int Byte(ReadOnlySpan<byte> data, ref int at) => data.Slice(at++,1)[0];
    private static int Word(ReadOnlySpan<byte> data, ref int at)
    {
        int n = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(at, 2));
        at += 2;
        return n;
    }

    private readonly struct Index
    {
        public readonly int Count;
        private readonly int width, first;
        private readonly ReadOnlyMemory<byte> offsets, bytes;

        public Index(ReadOnlyMemory<byte> data, ref int offset, bool wide = false)
        {
            Count = wide ? Long(data.Span, ref offset) : Word(data.Span, ref offset);
            if (Count is < 0 or > 65535) throw Invalid();
            if (Count == 0) return;
            width = Byte(data.Span, ref offset);
            if (width is < 1 or > 4) throw Invalid();
            offsets = data.Slice(offset, (Count+1)*width);
            offset += offsets.Length;
            first = At(0);
            if (first != 1 || At(Count) < first) throw Invalid();
            bytes = data.Slice(offset, At(Count)-first);
            offset += bytes.Length;
        }

        private int At(int i)
        {
            int value = 0;
            foreach (byte b in offsets.Span.Slice(i*width, width)) value = (value << 8) | b;
            return value;
        }

        public ReadOnlyMemory<byte> this[int i]
        {
            get
            {
                if ((uint)i >= Count) throw Invalid();
                int a = At(i), b = At(i+1);
                if (a < first || b < a) throw Invalid();
                return bytes.Slice(a-first,b-a);
            }
        }
    }

    private sealed class Dict
    {
        public int Charset, Encoding, CharStrings, PrivateSize, PrivateOffset, Subrs, FdArray, FdSelect, Store, Variation;
        public PdfMatrix Matrix = new(.001,0,0,.001,0,0);
    }

    internal IReadOnlyList<DocumentFontAxis> Axes { get; private set; } = [];

    public PdfCff(ReadOnlyMemory<byte> program, bool cid, PdfTrueType.Budget budget, string fontName,
        IReadOnlyDictionary<(string Font,string Tag),double>? variations)
    {
        this.cid = cid;
        this.budget = budget;
        bool openType = program.Span.StartsWith("OTTO"u8);
        data = openType ? PdfTrueType.SfntTable(program, "CFF "u8, optional:true) : program;
        if (openType && data.IsEmpty) data = PdfTrueType.SfntTable(program, "CFF2"u8);
        if (openType && !cid) unicode = PdfTrueType.ReadSimpleMap(PdfTrueType.SfntTable(program, "cmap"u8),
            PdfTrueType.SfntTable(program,"GSUB"u8,true));
        if (data.Length < 4 || data.Span[0] is not (1 or 2) || data.Span[2] < 4) throw Invalid();
        cff2 = data.Span[0] == 2;
        int at = data.Span[2];
        Dict top;
        if (cff2)
        {
            if (at < 5 || data.Span[1] != 0) throw Invalid();
            int length = BinaryPrimitives.ReadUInt16BigEndian(data.Span.Slice(3,2));
            top = ReadDict(data.Span.Slice(at,length));
            at += length;
            if (top.FdArray == 0) throw Invalid();
            regions = top.Store == 0 ? [] : ReadRegions(top.Store, openType ? program : default, fontName, variations);
        }
        else
        {
            var names = new Index(data, ref at);
            if (!cid && names.Count == 1)
            {
                var name = names[0].Span;
                ushort[]? glyphs = name.SequenceEqual("ChromSymbolOTF"u8) ? PdfMetrics.SymbolGlyphs :
                    name.SequenceEqual("ChromDingbatsOTF"u8) ? PdfMetrics.ZapfDingbatsGlyphs : null;
                if (glyphs != null)
                    for (int i = 0; i < glyphs.Length; i++)
                        if (glyphs[i] != 0) encoding[i] = glyphs[i];
            }
            var directory = new Index(data, ref at);
            if (directory.Count != 1) throw Invalid();
            top = ReadDict(directory[0].Span);
            _ = new Index(data, ref at);
        }
        matrix = top.Matrix;
        globals = new Index(data, ref at, cff2);
        chars = new Index(data, ref top.CharStrings, cff2);
        if (chars.Count < 2 || (budget.CffWork -= chars.Count) < 0) throw Invalid();
        if (unicode.IsEmpty && !cff2)
        {
            ReadCharset(top.Charset);
            if (!cid && top.Encoding > 1) ReadEncoding(top.Encoding);
        }
        if (top.FdArray == 0) locals = [Local(top)];
        else
        {
            var fonts = new Index(data, ref top.FdArray, cff2);
            if (fonts.Count is 0 or > 4096 || (budget.CffWork -= fonts.Count) < 0) throw Invalid();
            locals = new (Index, int)[fonts.Count];
            for (int i = 0; i < fonts.Count; i++) locals[i] = Local(ReadDict(fonts[i].Span));
            if (top.FdSelect != 0) selectors = Selectors(top.FdSelect);
            else if (fonts.Count != 1) throw Invalid();
        }
    }

    private (Index, int) Local(Dict dict)
    {
        if (dict.PrivateSize == 0) return default;
        var local = ReadDict(data.Span.Slice(dict.PrivateOffset, dict.PrivateSize));
        if (local.Subrs == 0) return (default,local.Variation);
        int offset = dict.PrivateOffset + local.Subrs;
        return (new Index(data, ref offset, cff2), local.Variation);
    }

    private ushort[] Selectors(int at)
    {
        var result = new ushort[chars.Count];
        var b = data.Span;
        int format = Byte(b, ref at);
        if (format == 0)
        {
            for (int i = 0; i < result.Length; i++) result[i] = (byte)Byte(b,ref at);
        }
        else if (format == 3 || format == 4 && cff2)
        {
            int count = format == 4 ? Long(b, ref at) : Word(b, ref at);
            int first = format == 4 ? Long(b, ref at) : Word(b, ref at);
            if (first != 0 || count <= 0 || count > result.Length) throw Invalid();
            for (int i = 0; i < count; i++)
            {
                ushort fd = (ushort)(format == 4 ? Word(b, ref at) : Byte(b, ref at));
                int end = format == 4 ? Long(b, ref at) : Word(b, ref at);
                if (end <= first) throw Invalid();
                result.AsSpan(first, end-first).Fill(fd);
                first = end;
            }
            if (first != result.Length) throw Invalid();
        }
        else throw Invalid();
        foreach (ushort value in result) if (value >= locals.Length) throw Invalid();
        return result;
    }

    private void ReadCharset(int at)
    {
        if (at == 0)
        {
            for (int i = 1; i < chars.Count && (cid || i <= 228); i++) charset[i] = i;
            return;
        }
        if (at < 3) throw Invalid();
        var b = data.Span;
        int format = Byte(b, ref at);
        if (format > 2) throw Invalid();
        for (int i = 1; i < chars.Count;)
        {
            int first = Word(b, ref at);
            int left = format == 0 ? 0 : format == 1 ? Byte(b, ref at) : Word(b, ref at);
            if (left >= chars.Count-i || first+left > 65535) throw Invalid();
            for (int j = 0; j <= left; j++) charset[first+j] = i++;
        }
    }

    private void ReadEncoding(int at)
    {
        var b = data.Span;
        int format = Byte(b, ref at), n = Byte(b, ref at), id = 1;
        if ((format & 127) > 1) throw Invalid();
        for (int i = 0; i < n; i++)
        {
            int first = Byte(b, ref at), last = first + ((format & 1) == 1 ? Byte(b, ref at) : 0);
            if (last > 255 || id+last-first >= chars.Count) throw Invalid();
            for (int j = first; j <= last; j++) encoding[j] = id++;
        }
        if ((format & 128) == 0) return;
        int extra = Byte(b, ref at);
        for (int i = 0; i < extra; i++)
        {
            int code = Byte(b, ref at), sid = Word(b, ref at);
            if (charset.TryGetValue(sid, out int glyph)) encoding[code] = glyph;
        }
    }

    private int Lookup(int code, ReadOnlySpan<char> text)
    {
        if (cid) return cff2 ? code : charset.GetValueOrDefault(code);
        if (!unicode.IsEmpty) return unicode.Lookup(code,text);
        // Standard string IDs 1–228 in the ISOAdobe charset.
        const string extra = "¡¢£⁄¥ƒ§¤'“«‹›ﬁﬂ–†‡·¶•‚„”»…‰¿`´ˆ˜¯˘˙¨˚¸˝˛ˇ—ÆªŁØŒºæıłøœß" +
            "¹¬µ™Ð½±Þ¼÷¦°þ¾²®−ð×³©ÁÂÄÀÅÃÇÉÊËÈÍÎÏÌÑÓÔÖÒÕŠÚÛÜÙÝŸŽáâäàåãçéêëèíîïìñóôöòõšúûüùýÿž";
        if (text.Length == 1)
        {
            int index = extra.IndexOf(text[0]);
            int sid = text[0] switch
            {
                '’' => 8, '‘' => 65, '\'' => 104, '`' => 124,
                >= ' ' and <= '~' => text[0]-31,
                _ => index >= 0 ? index+96 : -1
            };
            if (charset.TryGetValue(sid, out int glyph)) return glyph;
        }
        return encoding.GetValueOrDefault(code);
    }

    public DocumentGlyph? Place(int code, ReadOnlySpan<char> text, PdfMatrix origin, double height, double size, double scale, int rgb)
    {
        if (!budget.Place()) return null;
        int id = 0;
        try
        {
            id = Lookup(code, text);
            if (id <= 0 || id >= chars.Count) return null;
            if (!cache.TryGetValue(id, out var points))
            {
                if (budget.CffWork <= 0 || budget.Points <= 0) return null;
                var (subrs, variation) = locals[selectors?[id] ?? 0];
                var decoder = new CharString(globals, subrs, budget, regions, variation);
                cache[id] = points = decoder.Read(chars[id]);
            }
            if (points.Length == 0) return null;
            double sx = size*scale;
            var t = new PdfMatrix(origin.A*sx,-origin.B*sx,origin.C*size,-origin.D*size,origin.E,height-origin.F);
            return new DocumentGlyph(points,t.Apply(matrix),rgb);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or InvalidDataException)
        {
            if (id > 0 && id < chars.Count) cache[id] = [];
            return null;
        }
    }

    private Dict ReadDict(ReadOnlySpan<byte> input)
    {
        if ((budget.CffWork -= input.Length) < 0) throw Invalid();
        var result = new Dict();
        Span<double> args = stackalloc double[cff2 ? 513 : 48];
        int n = 0, pos = 0;
        while (pos < input.Length)
        {
            int op = Byte(input, ref pos);
            if (op >= 28)
            {
                if (n == args.Length) throw Invalid();
                args[n++] = op == 30 ? Real(input,ref pos) : Number(op,input,ref pos);
                continue;
            }
            if (op == 12) op = 1200 + Byte(input, ref pos);
            if (cff2 && op == 23)
            {
                n = Blend(args, n, regions, result.Variation);
                continue;
            }
            if (n > 0)
            {
                int value = (int)args[n-1];
                switch (op)
                {
                    case 15: result.Charset = value; break;
                    case 16: result.Encoding = value; break;
                    case 17: result.CharStrings = value; break;
                    case 18 when n == 2: result.PrivateSize = (int)args[0]; result.PrivateOffset = value; break;
                    case 19: result.Subrs = value; break;
                    case 22 when cff2: result.Variation = value; break;
                    case 24 when cff2: result.Store = value; break;
                    case 1206 when value != 2: throw Invalid();
                    case 1207 when n == 6:
                        result.Matrix = new(args[0],args[1],args[2],args[3],args[4],args[5]); break;
                    case 1236: result.FdArray = value; break;
                    case 1237: result.FdSelect = value; break;
                }
            }
            n = 0;
        }
        return result;
    }

    private static double Real(ReadOnlySpan<byte> b, ref int pos)
    {
        var value = new StringBuilder();
        while (value.Length < 40)
        {
            int pair = Byte(b,ref pos);
            for (int shift = 4; shift >= 0; shift -= 4)
            {
                int digit = (pair >> shift) & 15;
                if (digit == 15)
                {
                    if (double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double result)
                        && double.IsFinite(result) && Math.Abs(result) < 1e9) return result;
                    throw Invalid();
                }
                if (digit == 12) value.Append("E-");
                else if (digit == 13) throw Invalid();
                else value.Append("0123456789.E  -"[digit]);
            }
        }
        throw Invalid();
    }

    private static double Number(int op, ReadOnlySpan<byte> b, ref int pos)
    {
        if (op == 28) return (short)Word(b, ref pos);
        if (op is 29 or 255)
        {
            int value = BinaryPrimitives.ReadInt32BigEndian(b.Slice(pos,4));
            pos += 4;
            return op == 255 ? value / 65536d : value;
        }
        if (op is >= 32 and <= 246) return op-139;
        if (op is >= 247 and <= 250) return 108+(op-247)*256+Byte(b,ref pos);
        if (op is >= 251 and <= 254) return -108-(op-251)*256-Byte(b,ref pos);
        throw Invalid();
    }
}
