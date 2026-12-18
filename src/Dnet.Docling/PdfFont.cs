using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Distinguish the same numeric code at different byte widths in a ToUnicode map.
internal sealed partial class PdfFont
{
    internal static readonly PdfFont Default = new();
    internal static readonly PdfFont Unavailable = new();
    internal Action<string,int>? Report { get; init; }
    internal int ObjectId { get; init; }
    public string Name { get; } = "";
    internal IPdfOutlines? Outlines { get; init; }
    private readonly Dictionary<long, string> map = [];
    private readonly List<(int First, int Last, double Advance)> widths = [];
    private ushort[]? standard;
    private double fallback = .5;
    private int width;
    private readonly PdfCMap? encoding;
    private readonly bool missingUnicode;
    private readonly string?[]? cidText;
    private readonly List<PdfCMap.Space> spaces = [];

    private PdfFont() { }

    internal static string FontName(Dict font)
    {
        string name = (font.Get("/BaseFont") as string)?.TrimStart('/') ?? "";
        if (name.Length > 7 && name[6] == '+') name = name[7..];
        return name.Length <= 256 ? name : name[..256];
    }

    public PdfFont(Dict font,string? cmap,Func<object?,object?> resolve,PdfCMap? encoding,PdfCMap.Cache cache)
    {
        Name = FontName(font);
        this.encoding = encoding;
        if (font.Get("/Subtype") is "/Type0")
        {
            if (encoding != null && !encoding.Unicode)
            {
                string? collection = encoding.Collection;
                if (resolve(font.Get("/DescendantFonts")) is List<object> { Count: 1 } children &&
                    resolve(children[0]) is Dict child && resolve(child.Get("/CIDSystemInfo")) is Dict info &&
                    PdfReader.FieldText(resolve(info.Get("/Registry"))) == "Adobe")
                    collection ??= PdfReader.FieldText(resolve(info.Get("/Ordering")));
                cidText = cache.ToUnicode(collection);
            }
            // Tf can select a font temporarily inside q/Q without showing text.
            missingUnicode = cmap == null && encoding?.Unicode != true && cidText == null;
        }
        ReadWidths(font, resolve);
        if (cmap == null)
        {
            ushort[]? symbols = Name switch
            {
                "Symbol" => PdfMetrics.SymbolCodes, "ZapfDingbats" => PdfMetrics.ZapfDingbatsCodes, _ => null
            };
            if (symbols != null)
                for (int i = 0; i < symbols.Length; i++)
                    if (symbols[i] != 0) map[i] = ((char)symbols[i]).ToString();
            foreach (var (code,name) in Differences(font,resolve))
                if (GlyphName(name) is { } mapped) map[code] = mapped;
            return;
        }
        var input = new PdfSyntax(cmap);
        string token;
        int budget = 65536;
        while ((token = input.Next()) != "")
        {
            if (token == "begincodespacerange")
            {
                while ((token = input.Next()) != "endcodespacerange")
                {
                    if (spaces.Count >= 128) throw new InvalidDataException("Excessive PDF code spaces.");
                    spaces.Add(PdfCMap.CodeSpace(token,input.Next()));
                }
                continue;
            }
            if (token is not ("beginbfchar" or "beginbfrange")) continue;
            bool range = token == "beginbfrange";
            while ((token = input.Next()) != (range ? "endbfrange" : "endbfchar"))
            {
                long first = Code(token);
                long last = first;
                if (range)
                {
                    string end = input.Next();
                    // Some producers write <ae> <00ff> in an 8-bit ToUnicode map.
                    // Never collapse distinct code widths in a mixed-width map.
                    if (token.Length == 2 && end.Length == 3 && end[1] == '\0' &&
                        spaces is [var space] && space.Length == 1 && space.Matches(token[1]) && space.Matches(end[2]))
                        end = end.Remove(1,1);
                    last = Code(end);
                }
                if (last < first || first >> 32 != last >> 32 || last-first >= budget) throw new InvalidDataException("Invalid PDF CMap range.");
                budget -= (int)(last-first+1);
                string target = input.Next();
                if (target == "[")
                {
                    for (long i = first; i <= last; i++) map[i] = Unicode(input.Next());
                    if (input.Next() != "]") throw new InvalidDataException("Invalid PDF CMap array.");
                }
                else
                {
                    string value = Unicode(target);
                    map[first] = value;
                    if (last > first)
                    {
                        var chars = value.ToCharArray();
                        for (long i = first+1; i <= last; i++)
                        {
                            int index = chars.Length-1;
                            while (index >= 0 && chars[index] == char.MaxValue) chars[index--] = (char)0;
                            if (index < 0) throw new InvalidDataException("Unicode range overflow.");
                            chars[index]++;
                            map[i] = new string(chars);
                        }
                    }
                }
            }
        }
        if (width == 0) throw new NotSupportedException("Missing PDF Unicode mappings.");
        // Some simple fonts use a generic 16-bit code space and pad only
        // a few source keys (e.g. <0020>). Text still consumes one byte per
        // glyph. Prefer explicit byte mappings regardless of declaration order.
        if (width<0 && encoding==null && font.Get("/Subtype") is "/Type1" or "/TrueType" or "/Type3" or "/MMType1" &&
            spaces is [{ Length:2, First:0, Last:65535 }] &&
            map.Keys.All(key => (key>>32)<=2 && (uint)key<=255))
        {
            width=1;
            for (uint code=0;code<=255;code++)
                if (map.TryGetValue(PdfCMap.Key(2,code),out string? text))
                    map.TryAdd(PdfCMap.Key(1,code),text);
        }
    }

    // Producers can list CID metrics in glyph usage order. Binary search
    // requires disjoint, ordered ranges. Only sort when a boundary went back.
    private static void SortMetrics<T>(List<(int First,int Last,T Value)> metrics)
    {
        metrics.Sort(static (a,b) => a.First.CompareTo(b.First));
        for (int i=1;i<metrics.Count;i++)
            if (metrics[i].First<=metrics[i-1].Last)
                throw new InvalidDataException("Overlapping PDF font metrics.");
    }

    // Keep uniform CID ranges compressed even if they cover the whole code space.
    private void ReadWidths(Dict font, Func<object?, object?> resolve)
    {
        int CodeAt(object? value) => int.TryParse(resolve(value) as string, out int n) && n is >= 0 and <= 65535 ? n : -1;
        double unit = font.Get("/Subtype") is "/Type3" ? Math.Abs(FontMatrix(font,resolve).A) : .001;
        double Advance(object? value, double missing)
        {
            if (resolve(value) is not string token) return missing;
            double units = PdfText.Number(token);
            return units is >= 0 and <= 100000 ? units * unit : missing;
        }
        bool unordered = false;
        void Add(int first, int last, object? item)
        {
            if (last < first || last > 65535 || widths.Count >= 65536)
                throw new InvalidDataException("Invalid PDF font width range.");
            if (widths.Count > 0 && first <= widths[^1].Last) unordered = true;
            widths.Add((first, last, Advance(item, fallback)));
        }

        if (font.Get("/Subtype") is not "/Type0")
        {
            int first = CodeAt(font.Get("/FirstChar"));
            if (first < 0 || resolve(font.Get("/Widths")) is not List<object> array)
            {
                if (font.Get("/Subtype") is "/Type3") return;
                var face = PdfMetrics.Face(Name);
                if (face.Family == "courier") fallback = .6;
                standard = face.Family switch
                {
                    "helvetica" => face.Bold ? PdfMetrics.HelveticaBold : PdfMetrics.Helvetica,
                    "times" => face.Bold ? face.Italic ? PdfMetrics.TimesBoldItalic : PdfMetrics.TimesBold
                        : face.Italic ? PdfMetrics.TimesItalic : PdfMetrics.TimesRoman,
                    "symbol" => PdfMetrics.Symbol, "zapfdingbats" => PdfMetrics.ZapfDingbats,
                    _ => null
                };
                return;
            }
            if (resolve(font.Get("/FontDescriptor")) is Dict descriptor)
                fallback = Advance(descriptor.Get("/MissingWidth"), fallback);
            for (int i = 0; i < array.Count && first + i <= 255; i++)
                Add(first + i, first + i, array[i]);
            return;
        }
        if (encoding == null ||
            resolve(font.Get("/DescendantFonts")) is not List<object> { Count: 1 } descendants ||
            resolve(descendants[0]) is not Dict cid) return;
        fallback = Advance(cid.Get("/DW"), 1);
        if (encoding.Vertical) ReadVertical(cid,resolve);
        if (resolve(cid.Get("/W")) is not List<object> entries) return;
        for (int i = 0; i < entries.Count;)
        {
            int first = CodeAt(entries[i++]);
            if (first < 0 || i >= entries.Count) throw new InvalidDataException("Invalid PDF CID widths.");
            if (resolve(entries[i++]) is List<object> array)
            {
                for (int j = 0; j < array.Count; j++) Add(first + j, first + j, array[j]);
            }
            else
            {
                int last = CodeAt(entries[i - 1]);
                if (i >= entries.Count) throw new InvalidDataException("Missing PDF CID width.");
                Add(first, last, entries[i++]);
            }
        }
        if (unordered) SortMetrics(widths);
    }

    internal double GlyphWidth(int code)
    {
        if (standard != null && (uint)code < 256 && standard[code] != 0) return standard[code] * .001;
        int low = 0, high = widths.Count - 1;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            var range = widths[mid];
            if (code < range.First) high = mid - 1;
            else if (code > range.Last) low = mid + 1;
            else return range.Advance;
        }
        return fallback;
    }

    private long Code(string token)
    {
        long key = PdfCMap.Code(token);
        int size = token.Length-1;
        width = width == 0 || width == size ? size : -1;
        return key;
    }

    private static string Unicode(string token)
    {
        if (!token.StartsWith('(') || token.Length is < 3 or > 65 || token.Length % 2 == 0)
            throw new InvalidDataException("Invalid PDF Unicode mapping.");
        return BigEndian(token, 1);
    }

    private static string BigEndian(string token, int offset)
    {
        var chars = new char[(token.Length - offset) / 2];
        for (int i = 0; i < chars.Length; i++)
            chars[i] = (char)(token[offset + 2 * i] * 256 + token[offset + 2 * i + 1]);
        return new string(chars);
    }

    public void Decode(string token, Action<ReadOnlySpan<char>, double, bool, int> append)
    {
        if (ReferenceEquals(this,Unavailable)) return;
        if (missingUnicode && token.Length>1)
        {
            if (Report==null) throw new NotSupportedException("Composite PDF font without Unicode mappings.");
            Report("text.unmapped",ObjectId);
            return;
        }
        if (encoding != null || width != 0)
        {
            // Fixed-width ToUnicode entries override generic code spaces on
            // simple fonts. Composite fonts always use their Encoding CMap.
            var codes = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(spaces);
            for (int i = 1; i < token.Length;)
            {
                long key;
                int scalar = -1,cid;
                try
                {
                    key = encoding != null ? encoding.Next(token,ref i) : PdfCMap.ReadCode(token,ref i,width,codes);
                    cid = encoding != null ? encoding.Lookup(key,out scalar) : (int)(key&65535);
                }
                catch (InvalidDataException) when (Report!=null)
                {
                    Report("text.incomplete",ObjectId);
                    return;
                }
                if (!map.TryGetValue(key,out var text))
                    text = scalar >= 0 ? char.ConvertFromUtf32(scalar) : cidText?[cid] ?? "\uFFFD";
                append(text,GlyphWidth(cid),key == PdfCMap.Key(1,32),cid);
            }
            return;
        }
        if (token.StartsWith("(\u00fe\u00ff", StringComparison.Ordinal))
        {
            string value = BigEndian(token, 3);
            for (int i = 0; i < value.Length; i++) append(value.AsSpan(i, 1), GlyphWidth(value[i]), value[i] == ' ', value[i]);
            return;
        }
        const string winAnsi = "€\uFFFD‚ƒ„…†‡ˆ‰Š‹Œ\uFFFDŽ\uFFFD\uFFFD‘’“”•–—˜™š›œ\uFFFDžŸ";
        for (int i = 1; i < token.Length; i++)
        {
            char c = token[i];
            append(map.TryGetValue(c,out var named) ? named.AsSpan() :
                    c is >= '\x80' and < '\xa0' ? winAnsi.AsSpan(c - 128, 1) : token.AsSpan(i, 1), GlyphWidth(c), c == ' ', c);
        }
    }
}
