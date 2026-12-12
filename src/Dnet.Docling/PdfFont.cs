using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Distinguish the same numeric code at different byte widths in a ToUnicode map.
internal sealed partial class PdfFont
{
    internal static readonly PdfFont Default = new();
    public string Name { get; } = "";
    internal IPdfOutlines? Outlines { get; init; }
    private readonly Dictionary<int, string> map = [];
    private readonly List<(int First, int Last, double Advance)> widths = [];
    private double fallback = .5;
    private int width;
    private readonly bool unicodeEncoding;
    private readonly byte[] prefixes = new byte[256];

    private PdfFont() { }

    internal static string FontName(Dict font)
    {
        string name = (font.Get("/BaseFont") as string)?.TrimStart('/') ?? "";
        if (name.Length > 7 && name[6] == '+') name = name[7..];
        return name.Length <= 256 ? name : name[..256];
    }

    public PdfFont(Dict font, string? cmap, Func<object?, object?> resolve)
    {
        Name = FontName(font);
        var encoding = resolve(font.Get("/Encoding")) as string;
        unicodeEncoding = encoding is "/UniJIS-UTF16-H" or "/UniJIS-UTF16-V" or "/UniGB-UTF16-H" or "/UniGB-UTF16-V"
            or "/UniCNS-UTF16-H" or "/UniCNS-UTF16-V" or "/UniKS-UTF16-H" or "/UniKS-UTF16-V"
            or "/UniJIS-UCS2-H" or "/UniJIS-UCS2-V" or "/UniGB-UCS2-H" or "/UniGB-UCS2-V"
            or "/UniCNS-UCS2-H" or "/UniCNS-UCS2-V" or "/UniKS-UCS2-H" or "/UniKS-UCS2-V";
        if (cmap == null && !unicodeEncoding && font.Get("/Subtype") is "/Type0")
            throw new NotSupportedException("Composite PDF font without ToUnicode.");
        ReadWidths(font, resolve);
        if (cmap == null)
        {
            foreach (var (code,name) in Differences(font,resolve))
                if (GlyphName(name) is { } mapped) map[code] = mapped;
            return;
        }
        var input = new PdfSyntax(cmap);
        string token;
        int budget = 65536, prefixBudget = 65536;
        while ((token = input.Next()) != "")
        {
            if (token == "begincodespacerange")
            {
                while ((token = input.Next()) != "endcodespacerange")
                {
                    string end = input.Next();
                    if (token.Length != end.Length || !token.StartsWith('(') || !end.StartsWith('(') || token.Length is not (2 or 3))
                        throw new NotSupportedException("Unsupported PDF code space.");
                    if ((prefixBudget -= end[1] - token[1] + 1) < 0 || end[1] < token[1]) throw new InvalidDataException("Invalid code space.");
                    for (int i = token[1]; i <= end[1]; i++) prefixes[i] = (byte)(token.Length - 1);
                }
                continue;
            }
            if (token is not ("beginbfchar" or "beginbfrange")) continue;
            bool range = token == "beginbfrange";
            while ((token = input.Next()) != (range ? "endbfrange" : "endbfchar"))
            {
                int first = Code(token);
                int last = range ? Code(input.Next()) : first;
                if (last < first || first >> 16 != last >> 16 || (budget -= last - first + 1) < 0) throw new InvalidDataException("Invalid PDF CMap range.");
                string target = input.Next();
                if (target == "[")
                {
                    for (int i = first; i <= last; i++) map[i] = Unicode(input.Next());
                    if (input.Next() != "]") throw new InvalidDataException("Invalid PDF CMap array.");
                }
                else
                {
                    string value = Unicode(target);
                    map[first] = value;
                    if (last > first && (value.Length != 1 || value[0] + last - first > 65535))
                        throw new NotSupportedException("Unsupported PDF Unicode range.");
                    for (int i = first + 1; i <= last; i++) map[i] = ((char)(value[0] + i - first)).ToString();
                }
            }
        }
        if (width == 0) throw new NotSupportedException("Missing PDF Unicode mappings.");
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
        void Add(int first, int last, object? item)
        {
            if (last < first || last > 65535 || widths.Count > 0 && first <= widths[^1].Last)
                throw new InvalidDataException("Invalid PDF font width range.");
            widths.Add((first, last, Advance(item, fallback)));
        }

        if (font.Get("/Subtype") is not "/Type0")
        {
            int first = CodeAt(font.Get("/FirstChar"));
            if (first < 0 || resolve(font.Get("/Widths")) is not List<object> array) return;
            if (resolve(font.Get("/FontDescriptor")) is Dict descriptor)
                fallback = Advance(descriptor.Get("/MissingWidth"), fallback);
            for (int i = 0; i < array.Count && first + i <= 255; i++)
                Add(first + i, first + i, array[i]);
            return;
        }
        if (!unicodeEncoding && resolve(font.Get("/Encoding")) is not ("/Identity-H" or "/Identity-V") ||
            resolve(font.Get("/DescendantFonts")) is not List<object> { Count: 1 } descendants ||
            resolve(descendants[0]) is not Dict cid) return;
        fallback = Advance(cid.Get("/DW"), 1);
        if (resolve(font.Get("/Encoding")) is string encoding && encoding.EndsWith("-V",StringComparison.Ordinal))
            ReadVertical(cid,resolve);
        // Unicode source codes are not CIDs. Use the default advance without a CID mapping.
        if (unicodeEncoding) return;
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
    }

    private double GlyphWidth(int code)
    {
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

    private int Code(string token)
    {
        if (!token.StartsWith('(') || token.Length is not (2 or 3))
            throw new NotSupportedException("Expected one- or two-byte PDF character codes.");
        int size = token.Length - 1;
        width = width == 0 || width == size ? size : -1;
        return size == 1 ? token[1] : 65536 + token[1] * 256 + token[2];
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
        if (width == 0 && unicodeEncoding)
        {
            if ((token.Length&1) == 0) throw new InvalidDataException("Incomplete UTF-16 code.");
            string unicode = BigEndian(token,1);
            for (int i = 0; i < unicode.Length;)
            {
                int n = char.IsSurrogatePair(unicode,i) ? 2 : 1;
                if (n == 1 && char.IsSurrogate(unicode[i])) throw new InvalidDataException("Invalid UTF-16 code.");
                append(unicode.AsSpan(i,n),fallback,false,char.ConvertToUtf32(unicode,i));
                i += n;
            }
            return;
        }
        if (width == 0 && token.StartsWith("(\u00fe\u00ff", StringComparison.Ordinal))
        {
            string value = BigEndian(token, 3);
            for (int i = 0; i < value.Length; i++) append(value.AsSpan(i, 1), GlyphWidth(value[i]), value[i] == ' ', value[i]);
            return;
        }
        const string winAnsi = "€\uFFFD‚ƒ„…†‡ˆ‰Š‹Œ\uFFFDŽ\uFFFD\uFFFD‘’“”•–—˜™š›œ\uFFFDžŸ";
        for (int i = 1; i < token.Length; i++)
        {
            char c = token[i];
            if (width == 0)
                append(map.TryGetValue(c,out var named) ? named.AsSpan() :
                    c is >= '\x80' and < '\xa0' ? winAnsi.AsSpan(c - 128, 1) : token.AsSpan(i, 1), GlyphWidth(c), c == ' ', c);
            else
            {
                // Some producers declare a generic 16-bit code space even for
                // simple fonts with exclusively one-byte mappings.
                int size = width > 0 ? width : prefixes[c];
                if (size < 1 || size == 2 && i + 1 == token.Length) throw new InvalidDataException("Incomplete PDF text code.");
                int code = size == 1 ? c : c * 256 + token[++i];
                append(map.TryGetValue(size == 1 ? code : 65536 + code, out var glyph) ? glyph : "\uFFFD", GlyphWidth(code), size == 1 && code == 32, code);
            }
        }
    }
}
