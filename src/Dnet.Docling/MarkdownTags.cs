using System.Text;

namespace Dnet.Docling;

// Recognize the seven HTML block starts independently of the export policy.
// A null terminator means ordinary text. The empty string means a blank line.
internal static class MarkdownTags
{
    internal static string? Block(string text,bool interrupt)
    {
        if (!text.StartsWith('<')) return null;
        if (text.StartsWith("<!--",StringComparison.Ordinal)) return "-->";
        if (text.StartsWith("<?",StringComparison.Ordinal)) return "?>";
        if (text.StartsWith("<![CDATA[",StringComparison.Ordinal)) return "]]>";
        if (text.Length > 2 && text[1] == '!' && char.IsAsciiLetterUpper(text[2])) return ">";
        int start = text.Length > 1 && text[1] == '/' ? 2 : 1;
        int i = start;
        while (i < text.Length && char.IsAsciiLetter(text[i])) i++;
        if (i > start && i-start < 16 && (i == text.Length || char.IsWhiteSpace(text[i]) || text[i] is '>' or '/'))
        {
            string tag = text[start..i].ToLowerInvariant();
            if (start == 1 && tag is "script" or "style" or "pre" or "textarea") return "</"+tag+">";
            if (tag is "address" or "article" or "aside" or "base" or "basefont" or "blockquote" or "body" or
                "caption" or "center" or "col" or "colgroup" or "dd" or "details" or "dialog" or "dir" or
                "div" or "dl" or "dt" or "fieldset" or "figcaption" or "figure" or "footer" or "form" or
                "frame" or "frameset" or "head" or "header" or "hr" or "html" or "iframe" or "legend" or
                "li" or "link" or "main" or "menu" or "menuitem" or "nav" or "noframes" or "ol" or "optgroup" or
                "option" or "p" or "param" or "search" or "section" or "source" or "summary" or "table" or
                "tbody" or "td" or "tfoot" or "th" or "thead" or "title" or "tr" or "track" or "ul") return "";
        }
        int end = interrupt ? 0 : End(text,0);
        return end != 0 && text.AsSpan(end).Trim().IsEmpty ? "" : null;
    }

    internal static int End(string text,int start,bool cmark = false)
    {
        var s = text.AsSpan(start,Math.Min(8192,text.Length-start));
        if (s.Length < 3) return 0;
        if (s[1] is '!' or '?')
        {
            string stop = s[1] == '?' ? "?>" : s.StartsWith("<!--") ? "-->" :
                s.StartsWith("<![CDATA[") ? "]]>" : char.IsAsciiLetterUpper(s[2]) ? ">" : "";
            if (stop.Length == 0) return 0;
            if (cmark && stop == "-->")
            {
                if (s.StartsWith("<!-->")) return start+5;
                int close = s[4..].IndexOf(stop);
                return close < 0 || close > 0 && s[close+3] == '-' ? 0 : start+7+close;
            }
            int pos = s[2..].IndexOf(stop);
            if (pos < 0 || stop == "-->" && (pos < 2 || s[pos+1] == '-' || s[4..(pos+2)].Contains("--",StringComparison.Ordinal))) return 0;
            return start+2+pos+stop.Length;
        }
        bool closing = s[1] == '/';
        int i = closing ? 2 : 1;
        if (!char.IsAsciiLetter(s[i])) return 0;
        while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '-')) i++;
        while (i < s.Length)
        {
            int before = i;
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            if (i == s.Length) break;
            if (s[i] == '>') return start+i+1;
            if (closing) break;
            if (s[i..].StartsWith("/>")) return start+i+2;
            if (before == i || !(char.IsAsciiLetter(s[i]) || s[i] is '_' or ':')) break;
            while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] is '_' or ':' or '.' or '-')) i++;
            int name = i;
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            if (i == s.Length) break;
            if (s[i] != '=') { i = name; continue; }
            i++;
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            if (i == s.Length) break;
            if (s[i] is '"' or '\'')
            {
                char quote = s[i++];
                while (i < s.Length && s[i] != quote) i++;
                i++;
            }
            else
            {
                int value = i;
                while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('"' or '\'' or '<' or '>' or '=' or '\u0060')) i++;
                if (i == value) break;
            }
        }
        return 0;
    }

    // GFM tagfilter is a narrow compatibility rule, never an HTML sanitizer.
    internal static string Filter(string raw)
    {
        var result = new StringBuilder();
        int at = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '<') continue;
            int start = i+1;
            if (start < raw.Length && raw[start] == '/') start++;
            int end = start;
            while (end < raw.Length && char.IsAsciiLetter(raw[end])) end++;
            if (end-start is < 3 or > 9 || end < raw.Length && !char.IsWhiteSpace(raw[end]) && raw[end] is not ('>' or '/')) continue;
            if (raw[start..end].ToLowerInvariant() is "title" or "textarea" or "style" or "xmp" or "iframe" or
                "noembed" or "noframes" or "script" or "plaintext")
            {
                result.Append(raw,at,i-at).Append("&lt;");
                at = i+1;
            }
        }
        return at == 0 ? raw : result.Append(raw,at,raw.Length-at).ToString();
    }
}
