using System.Text;

namespace Dnet.Docling;

// Latin-1 keeps a one-to-one mapping between characters and PDF byte offsets.
// Literal and hexadecimal strings both become tokens prefixed with '('.
internal sealed class PdfSyntax(string source)
{
    internal sealed class Dict : Dictionary<string, object>
    {
        public object? Get(string name) => TryGetValue(name, out var value) ? value : null;
        public int Offset, Length;
    }

    internal readonly record struct Reference(int Id);
    public int Position;
    private int values;

    private static bool Space(char c) => c is '\0' or '\t' or '\n' or '\f' or '\r' or ' ';
    private static bool Delimiter(char c) => c is '(' or ')' or '[' or ']' or '<' or '>' or '/' or '%';

    public string Next()
    {
        while (Position < source.Length)
        {
            char c = source[Position];
            if (Space(c)) Position++;
            else if (c == '%')
            {
                while (Position < source.Length && source[Position] is not ('\r' or '\n')) Position++;
            }
            else break;
        }
        if (Position == source.Length) return "";
        int start = Position;
        char first = source[Position++];
        if (first == '(') return Literal();
        if (first is '<' or '>' && Position < source.Length && source[Position] == first) Position++;
        else if (first == '<') return Hex();
        else if (first == '/' || !Delimiter(first))
            while (Position < source.Length && !Space(source[Position]) && !Delimiter(source[Position])) Position++;
        return source[start..Position];
    }

    private string Literal()
    {
        var result = new StringBuilder("(");
        int nesting = 1;
        while (Position < source.Length)
        {
            char c = source[Position++];
            if (c == '(') nesting++;
            if (c == ')' && --nesting == 0) return result.ToString();
            if (c == '\\' && Position < source.Length)
            {
                c = source[Position++];
                if (c is '\r' or '\n')
                {
                    if (c == '\r' && Position < source.Length && source[Position] == '\n') Position++;
                    continue;
                }
                if (c is >= '0' and <= '7')
                {
                    int n = c - '0';
                    for (int i = 0; i < 2 && Position < source.Length && source[Position] is >= '0' and <= '7'; i++)
                        n = n * 8 + source[Position++] - '0';
                    c = (char)(n & 255);
                }
                else c = c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', _ => c };
            }
            result.Append(c);
        }
        throw new InvalidDataException("Unterminated PDF string.");
    }

    private string Hex()
    {
        var result = new StringBuilder("(");
        int high = -1;
        while (Position < source.Length)
        {
            char c = source[Position++];
            if (Space(c)) continue;
            if (c == '>')
            {
                if (high >= 0) result.Append((char)(high * 16));
                return result.ToString();
            }
            int value = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => throw new InvalidDataException("Invalid PDF hexadecimal digit.")
            };
            if (high < 0) high = value;
            else { result.Append((char)(high * 16 + value)); high = -1; }
        }
        throw new InvalidDataException("Unterminated PDF hex string.");
    }

    public object Value(string token, int depth = 0)
    {
        if (depth > 48 || ++values > 500_000) throw new InvalidDataException("PDF structure too complex.");
        if (token == "<<")
        {
            var dict = new Dict();
            string key;
            while ((key = Next()) != ">>")
            {
                if (!key.StartsWith('/')) throw new InvalidDataException("Invalid PDF dictionary.");
                dict[key] = Value(Next(), depth + 1);
            }
            return dict;
        }
        if (token == "[")
        {
            var array = new List<object>();
            string item;
            while ((item = Next()) != "]") array.Add(Value(item, depth + 1));
            return array;
        }
        if (token is "" or ">>" or "]") throw new InvalidDataException("Missing PDF value.");
        if (int.TryParse(token, out int id))
        {
            int saved = Position;
            if (int.TryParse(Next(), out _) && Next() == "R") return new Reference(id);
            Position = saved;
        }
        return token;
    }

    public void SkipStream(Dict dict)
    {
        while (Position < source.Length && source[Position] == ' ') Position++;
        if (Position < source.Length && source[Position] == '\r') Position++;
        if (Position < source.Length && source[Position] == '\n') Position++;
        dict.Offset = Position;
        if (int.TryParse(dict.Get("/Length") as string, out int length))
        {
            if (length < 0 || length > source.Length - Position) throw new InvalidDataException("Invalid stream size.");
            Position += length;
        }
        else
        {
            int end = source.IndexOf("endstream", Position, StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException("Missing endstream.");
            Position = end;
        }
        dict.Length = Position - dict.Offset;
        if (Next() != "endstream") throw new InvalidDataException("Invalid PDF stream boundary.");
    }
}
