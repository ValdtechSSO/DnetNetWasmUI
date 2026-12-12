using System.Text;

namespace Dnet.Docling;

// Source codes in the supported ToUnicode CMaps have a fixed width (one or two bytes).
internal sealed class PdfFont
{
    internal static readonly PdfFont Default = new();
    private readonly Dictionary<int, string> map = [];
    private int width;

    private PdfFont() { }

    public PdfFont(string cmap)
    {
        var input = new PdfSyntax(cmap);
        string token;
        int budget = 65536;
        while ((token = input.Next()) != "")
        {
            if (token is not ("beginbfchar" or "beginbfrange")) continue;
            bool range = token == "beginbfrange";
            while ((token = input.Next()) != (range ? "endbfrange" : "endbfchar"))
            {
                int first = Code(token);
                int last = range ? Code(input.Next()) : first;
                if (last < first || (budget -= last - first + 1) < 0) throw new InvalidDataException("Invalid PDF CMap range.");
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

    private int Code(string token)
    {
        if (!token.StartsWith('(') || token.Length is not (2 or 3) || width != 0 && width != token.Length - 1)
            throw new NotSupportedException("Expected fixed-width PDF character codes.");
        width = token.Length - 1;
        return width == 1 ? token[1] : token[1] * 256 + token[2];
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

    public void Decode(string token, StringBuilder output)
    {
        if (width == 0 && token.StartsWith("(\u00fe\u00ff", StringComparison.Ordinal))
        {
            output.Append(BigEndian(token, 3));
            return;
        }
        const string winAnsi = "€\uFFFD‚ƒ„…†‡ˆ‰Š‹Œ\uFFFDŽ\uFFFD\uFFFD‘’“”•–—˜™š›œ\uFFFDžŸ";
        for (int i = 1; i < token.Length; i++)
        {
            char c = token[i];
            if (width == 0) output.Append(c is >= '\x80' and < '\xa0' ? winAnsi[c - 128] : c);
            else
            {
                if (width == 2 && i + 1 == token.Length) throw new InvalidDataException("Incomplete PDF text code.");
                int code = width == 1 ? c : c * 256 + token[++i];
                output.Append(map.TryGetValue(code, out var glyph) ? glyph : "\uFFFD");
            }
        }
    }
}
