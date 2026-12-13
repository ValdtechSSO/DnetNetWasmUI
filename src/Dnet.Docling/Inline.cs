using System.Text;

namespace Dnet.Docling;

internal static class Inline
{
    internal static string Encode(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;")
        .Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");

    internal static string Render(string value, bool html)
    {
        if (value.AsSpan().IndexOfAny("*_[`~") < 0 && (!html || !value.Contains("://") && !value.Contains("www."))) return html ? Encode(value).Replace("\n", "<br>") : value;
        var output = new StringBuilder();
        int start = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (html && (i == 0 || char.IsWhiteSpace(value[i-1]) || value[i-1] is '(' or '<' or '*') &&
                value[i] is 'h' or 'H' or 'w' or 'W')
            {
                var rest = value.AsSpan(i);
                bool www = rest.StartsWith("www.",StringComparison.OrdinalIgnoreCase);
                if (www || rest.StartsWith("https://",StringComparison.OrdinalIgnoreCase) || rest.StartsWith("http://",StringComparison.OrdinalIgnoreCase))
                {
                    int stop = i, depth = 0;
                    while (stop < value.Length && !char.IsWhiteSpace(value[stop]) && value[stop] is not ('<' or '>' or '"'))
                    {
                        if (value[stop] == '(') depth++;
                        if (value[stop] == ')' && --depth < 0) break;
                        stop++;
                    }
                    while (stop > i && value[stop-1] is '.' or ',' or ':' or ';' or '!' or '?' or '*' or '~') stop--;
                    string link = Encode(value[i..stop]);
                    bool bracket = i > start && value[i-1] == '<' && stop < value.Length && value[stop] == '>';
                    Append(value[start..(bracket ? i-1 : i)]);
                    output.Append("<a href=\"").Append(www ? "http://" : "").Append(link).Append("\">").Append(link).Append("</a>");
                    start = stop+(bracket ? 1 : 0);
                    i = start-1;
                    continue;
                }
            }
            if (value[i] is not ('*' or '_' or '[' or '`' or '~')) continue;
            if (value[i] == '_' && i > 0 && char.IsLetterOrDigit(value[i-1])) continue;
            int width = i + 1 < value.Length && value[i + 1] == value[i] && value[i] is '*' or '_' or '~' ? 2 : 1;
            if (value[i] == '~' && width != 2) continue;
            string marker = value.Substring(i, width);
            int end = value.IndexOf(marker == "[" ? "](" : marker, i + width, Math.Min(4096, value.Length - i - width), StringComparison.Ordinal);
            if (end <= i + width || char.IsWhiteSpace(value[i + width])) continue;
            if (value[i] == '_' && end+width < value.Length && char.IsLetterOrDigit(value[end+width])) continue;
            string tag = marker switch { "**" or "__" => "strong", "`" => "code", "~~" => "del", "[" => "a", _ => "em" };
            string attribute = "";
            int after = end + width;
            if (marker == "[")
            {
                int close = value.IndexOf(')', end + 2, Math.Min(4096, value.Length - end - 2));
                if (close < 0) continue;
                string href = value[(end + 2)..close];
                if (href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || href.StartsWith('#')) attribute = " href=\"" + Encode(href) + "\"";
                else tag = "span";
                after = close + 1;
            }
            Append(value[start..i]);
            if (html) output.Append('<').Append(tag).Append(attribute).Append('>');
            Append(value[(i + width)..end]);
            if (html) output.Append("</").Append(tag).Append('>');
            start = after;
            i = after - 1;
        }
        Append(value[start..]);
        return output.ToString();
        void Append(string text) => output.Append(html ? Encode(text).Replace("\n", "<br>") : text);
    }
}
