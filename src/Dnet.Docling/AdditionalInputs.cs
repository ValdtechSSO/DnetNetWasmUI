using System.Globalization;
using System.Text;

namespace Dnet.Docling;

internal static class AdditionalInputs
{
    internal static DoclingDocument Rtf(byte[] bytes)
    {
        string input = Encoding.Latin1.GetString(bytes);
        if (!input.StartsWith(@"{\rtf", StringComparison.Ordinal)) throw new InvalidDataException("RTF header required.");
        var state = new Stack<(bool Ignore, int Fallback)>();
        bool ignore = false;
        int skip = 0, fallback = 1;
        var text = new StringBuilder();
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '{')
            {
                if (state.Count >= 128) throw new InvalidDataException("RTF nesting limit.");
                state.Push((ignore, fallback));
                continue;
            }
            if (c == '}')
            {
                if (state.Count == 0) throw new InvalidDataException("Unbalanced RTF group.");
                (ignore, fallback) = state.Pop();
                continue;
            }
            if (c is '\r' or '\n') continue;
            if (c != '\\') { Write(c); continue; }
            if (++i >= input.Length) break;
            c = input[i];
            if (c == '*') { ignore = true; continue; }
            if (c == '\'')
            {
                if (i + 2 >= input.Length || !byte.TryParse(input.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte n))
                    throw new InvalidDataException("Invalid RTF escape.");
                const string ansi = "€�‚ƒ„…†‡ˆ‰Š‹Œ�Ž��‘’“”•–—˜™š›œ�žŸ";
                Write(n is >= 128 and < 160 ? ansi[n - 128] : (char)n);
                i += 2;
                continue;
            }
            if (!char.IsAsciiLetter(c)) { Write(c == '~' ? ' ' : c); continue; }
            int start = i;
            while (i < input.Length && char.IsAsciiLetter(input[i])) i++;
            string keyword = input[start..i];
            start = i;
            if (i < input.Length && input[i] == '-') i++;
            while (i < input.Length && char.IsAsciiDigit(input[i])) i++;
            int.TryParse(input[start..i], out int count);
            if (i == input.Length || input[i] != ' ') i--;
            if (keyword is "fonttbl" or "colortbl" or "stylesheet" or "info" or "pict" or "object" or "fldinst" or "generator") ignore = true;
            if (keyword == "bin")
            {
                if (count < 0 || count > input.Length - i - 1) throw new InvalidDataException("Invalid binary data.");
                i += count;
            }
            if (ignore) continue;
            switch (keyword)
            {
                case "par": text.Append("\n\n"); break;
                case "line": text.Append('\n'); break;
                case "tab": text.Append('\t'); break;
                case "uc": fallback = Math.Clamp(count, 0, 32); break;
                case "u": text.Append((char)count); skip = fallback; break;
                case "emdash": text.Append('—'); break;
                case "endash": text.Append('–'); break;
            }
        }
        if (state.Count != 0) throw new InvalidDataException("Incomplete RTF group.");
        return TextInputs.Plain(text.ToString());

        void Write(char ch)
        {
            if (skip > 0) skip--;
            else if (!ignore) text.Append(ch);
        }
    }

    internal static DoclingDocument Scientific(string source, bool latex)
    {
        var md = new StringBuilder();
        if (!latex)
        {
            bool code = false;
            using var lines = new StringReader(source);
            while (lines.ReadLine() is { } line)
            {
                int depth = 0;
                while (depth < line.Length && line[depth] == '=') depth++;
                if (line == "----") { md.Append("~~~"); code = !code; }
                else if (code) md.Append(line);
                else if (depth is > 0 and <= 6 && depth < line.Length && line[depth] == ' ') md.Append('#', depth).Append(line[depth..]);
                else if (line.StartsWith(". ", StringComparison.Ordinal)) md.Append("1. ").Append(line[2..]);
                else if (!line.StartsWith("//", StringComparison.Ordinal)) md.Append(line);
                md.Append('\n');
            }
            return MarkdownReader.Read(md.ToString());
        }

        for (int i = 0; i < source.Length;)
        {
            if (source[i] == '%')
            {
                int end = source.IndexOf('\n', i);
                i = end < 0 ? source.Length : end;
                continue;
            }
            if (source[i] != '\\' || i + 1 == source.Length) { md.Append(source[i++]); continue; }
            int start = ++i;
            if (!char.IsAsciiLetter(source[i])) { md.Append(source[i] == '\\' ? '\n' : source[i]); i++; continue; }
            while (i < source.Length && char.IsAsciiLetter(source[i])) i++;
            string key = source[start..i];
            if (i < source.Length && source[i] == '*') i++;
            if (key == "item") { md.Append("\n- "); continue; }
            if (i == source.Length || source[i] != '{') { md.Append('\\').Append(key); continue; }
            start = ++i;
            int level = 1;
            while (i < source.Length && level != 0)
            {
                if (source[i] == '{') level++;
                if (source[i] == '}') level--;
                i++;
            }
            if (level != 0) throw new InvalidDataException("Incomplete LaTeX argument.");
            string arg = source[start..(i - 1)];
            switch (key)
            {
                case "title": case "chapter": md.Append("# ").Append(arg).Append("\n\n"); break;
                case "section": md.Append("\n\n## ").Append(arg).Append("\n\n"); break;
                case "subsection": md.Append("\n\n### ").Append(arg).Append("\n\n"); break;
                case "subsubsection": md.Append("\n\n#### ").Append(arg).Append("\n\n"); break;
                case "textbf": md.Append("**").Append(arg).Append("**"); break;
                case "emph": case "textit": md.Append('*').Append(arg).Append('*'); break;
                case "begin":
                case "end":
                    if (arg is "equation" or "align") md.Append("$$");
                    else md.Append('\n');
                    break;
                case "documentclass": case "usepackage": break;
                default: md.Append('\\').Append(key).Append('{').Append(arg).Append('}'); break;
            }
        }
        return MarkdownReader.Read(md.ToString());
    }

    internal static DoclingDocument Mail(byte[] bytes)
    {
        var meta = new Dictionary<string, string>();
        string? text = null, html = null;
        int count = 0;
        Visit(Encoding.Latin1.GetString(bytes).Replace("\r\n", "\n"), 0);
        if (text == null && html != null)
        {
            var body = TextInputs.Html(html);
            return new(body.Blocks.ToList(), images: body.Images.ToList(), metadata: meta);
        }
        return TextInputs.Plain(text ?? "", meta);

        void Visit(string input, int depth)
        {
            if (depth > 12 || ++count > 500) throw new InvalidDataException("MIME nesting limit.");
            int end = input.IndexOf("\n\n", StringComparison.Ordinal);
            if (end < 0 || end > 128 * 1024) throw new InvalidDataException("Invalid email headers.");
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in input[..end].Replace("\n ", " ").Replace("\n\t", " ").Split('\n'))
            {
                int colon = line.IndexOf(':');
                if (colon > 0) headers[line[..colon]] = line[(colon + 1)..].Trim();
            }
            if (depth == 0)
                foreach (string key in new[] { "subject", "from", "to", "date", "message-id" })
                    if (headers.TryGetValue(key, out var header)) meta[key] = header;
            if (headers.GetValueOrDefault("Content-Disposition", "").StartsWith("attachment", StringComparison.OrdinalIgnoreCase)) return;
            string type = headers.GetValueOrDefault("Content-Type", "text/plain"), body = input[(end + 2)..];
            if (type.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
            {
                string boundary = Parameter(type, "boundary");
                if (boundary.Length is 0 or > 200) throw new InvalidDataException("Invalid MIME boundary.");
                int start = -1;
                using var lines = new StringReader(body);
                int pos = 0;
                while (lines.ReadLine() is { } line)
                {
                    if (line == "--" + boundary || line == "--" + boundary + "--")
                    {
                        if (start >= 0) Visit(body[start..pos].TrimEnd('\n'), depth + 1);
                        if (line.EndsWith("--", StringComparison.Ordinal)) break;
                        start = pos + line.Length + 1;
                    }
                    pos += line.Length + 1;
                }
                return;
            }
            if (!type.StartsWith("text/", StringComparison.OrdinalIgnoreCase)) return;
            byte[] data = headers.GetValueOrDefault("Content-Transfer-Encoding", "").ToLowerInvariant() switch
            {
                "base64" => Convert.FromBase64String(body),
                "quoted-printable" => QuotedPrintable(body.Replace("=\n", "")),
                _ => Encoding.Latin1.GetBytes(body)
            };
            string decoded = Parameter(type, "charset").ToLowerInvariant() is "iso-8859-1" or "latin1"
                ? Encoding.Latin1.GetString(data) : TextInputs.Decode(data);
            if (type.StartsWith("text/plain", StringComparison.OrdinalIgnoreCase)) text ??= decoded;
            if (type.StartsWith("text/html", StringComparison.OrdinalIgnoreCase)) html ??= decoded;
        }

        static string Parameter(string type, string key)
        {
            foreach (string part in type.Split(';'))
                if (part.Trim().StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return part[(part.IndexOf('=') + 1)..].Trim().Trim('"');
            return "";
        }

        static byte[] QuotedPrintable(string body)
        {
            using var result = new MemoryStream();
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] == '=' && i + 2 < body.Length && byte.TryParse(body.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte value))
                { result.WriteByte(value); i += 2; }
                else result.WriteByte((byte)body[i]);
            }
            return result.ToArray();
        }
    }
}
