using System.Text;

namespace Dnet.Docling;

// Keep markup parsing specific to Markdown inputs. A formula, PDF word or
// spreadsheet cell containing the same punctuation remains literal data.
internal sealed class MarkdownInline
{
    private readonly Dictionary<string,(string Url,string Title)> references = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<DocumentBlock> definitions = new(ReferenceEqualityComparer.Instance);

    private readonly MarkdownInline? parent;
    private readonly bool trusted;
    internal bool Cmark { get; }
    internal bool FilterTags { get; }
    internal bool ExtendedAutolinks { get; }
    internal MarkdownInline(IReadOnlyList<DocumentBlock> blocks,MarkdownInline? parent = null,bool trusted = false,
        bool filterTags = true,bool extendedAutolinks = true,bool cmark = false)
    {
        Cmark = cmark;
        FilterTags = filterTags;
        ExtendedAutolinks = extendedAutolinks;
        this.trusted = trusted;
        this.parent = parent;
        foreach (var b in blocks)
        {
            if (b.Kind == BlockKind.Quote && b.Text.Contains("]:",StringComparison.Ordinal))
            {
                foreach (string line in b.Text.Split('\n'))
                {
                    string body = line.TrimStart();
                    if (body.StartsWith('>') && Definition(body[1..].TrimStart(),out string id,out var nested))
                        references.TryAdd(id,nested);
                }
            }
            if (b.Kind != BlockKind.Paragraph || b.Literal || !Definition(b.Text,out string key,out var link)) continue;
            references.TryAdd(key,link);
            definitions.Add(b);
        }
    }

    internal bool Definition(DocumentBlock block) => definitions.Contains(block);

    private static string Label(string s) => string.Join(" ",s.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)).Replace("ß","ss").Replace("ẞ","ss");

    internal static bool Definition(string text,out string key,out (string Url,string Title) link)
    {
        key = "";
        link = default;
        if (!text.StartsWith('[') || text.Length > 8192) return false;
        int split = text.IndexOf("]:",StringComparison.Ordinal);
        if (split is < 2 or > 1000 || text[1] == '^') return false;
        for (int i = 1; i < split; i++)
            if (text[i] == '\\') i++;
            else if (text[i] is '[' or ']') return false;
        key = Label(text[1..split]);
        return key.Length > 0 && Destination(text[(split+2)..],out link) && (link.Url.Length > 0 || text.AsSpan(split+2).TrimStart().StartsWith("<>"));
    }

    private static bool Destination(string raw,out (string Url,string Title) result)
    {
        result = default;
        raw = raw.Trim();
        bool angled = raw.StartsWith('<');
        int end = angled ? 1 : 0;
        int level = 0;
        for (; end < raw.Length; end++)
        {
            char c = raw[end];
            if (c == '\\' && end+1 < raw.Length) { end++; continue; }
            if (angled)
            {
                if (c is '\n' or '<') return false;
                if (c == '>') break;
            }
            else
            {
                if (c is ' ' or '\t' or '\n' or '\r') break;
                if (c == '(') level++;
                if (c == ')' && --level < 0) return false;
            }
        }
        if (level != 0 || angled && end == raw.Length) return false;
        string url = Unescape(raw[(angled ? 1 : 0)..end]);
        if (angled && ++end < raw.Length && !char.IsWhiteSpace(raw[end])) return false;
        string tail = raw[end..].Trim();
        if (tail.Length > 0)
        {
            if (tail.Length < 2 || tail[0] is not ('"' or '\'' or '(') ||
                tail[^1] != (tail[0] == '(' ? ')' : tail[0])) return false;
            for (int i = 1; i < tail.Length-1; i++)
                if (tail[i] == '\\') i++;
                else if (tail[i] == tail[^1]) return false;
            tail = Unescape(tail[1..^1]);
        }
        result = (url,tail);
        return true;
    }

    internal static string Unescape(string text)
    {
        if (!text.Contains('\\')) return HtmlEntities.Decode(text);
        var value = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i+1 < text.Length && Punctuation(text[i+1])) i++;
            value.Append(text[i]);
        }
        return HtmlEntities.Decode(value.ToString());
    }

    private static bool Punctuation(char c) => c is >= '!' and <= '~' && !char.IsAsciiLetterOrDigit(c);
    private static bool Safe(string url)
    {
        if (url.Any(char.IsControl) || url.StartsWith("//",StringComparison.Ordinal)) return false;
        int colon = url.IndexOf(':');
        if (colon < 0) return true;
        int boundary = url.AsSpan().IndexOfAny('/','?','#');
        return boundary >= 0 && boundary < colon || url[..colon].ToLowerInvariant() is "https" or "http" or "mailto" or "xmpp";
    }

    private static string Url(string url)
    {
        const string hex = "0123456789ABCDEF";
        var value = new StringBuilder();
        foreach (byte b in Encoding.UTF8.GetBytes(url))
        {
            char c = (char)b;
            if (char.IsAsciiLetterOrDigit(c) || "-._~:/?#@!$&'()*+,;=%".Contains(c)) value.Append(c);
            else value.Append('%').Append(hex[b>>4]).Append(hex[b&15]);
        }
        return Inline.Encode(value.ToString());
    }

    private static string Title(string title) => title.Length == 0 ? "" : " title=\""+Inline.Encode(title)+"\"";

    private string Anchor(string href,string title,string label)
    {
        if (!Safe(href) && !trusted) return "<span>"+label+"</span>";
        return "<a href=\""+Url(href)+"\""+Title(title)+">"+label+"</a>";
    }

    private sealed class Delimiter(char symbol,int length,bool dual,int offset)
    {
        internal readonly char Symbol = symbol;
        internal readonly int Length = length, Offset = offset;
        internal int Remaining = length;
        internal readonly bool Dual = dual;
        internal readonly List<string> Prefix = [], Suffix = [];
    }

    // Record matching runs as insertion points instead of recursively
    // searching substrings. Code spans and link destinations are opaque.
    internal string Render(string text,bool html,int depth = 0)
    {
        // A bare address keeps its original display text. A full stop in
        // ordinary prose should not allocate delimiter lists during chunking.
        if (depth > 8 || text.AsSpan().IndexOfAny("*_~[\u0060\\&<\n") < 0 &&
            (!html || text.AsSpan().IndexOfAny('@',':') < 0 && !text.Contains("www.",StringComparison.OrdinalIgnoreCase)))
            return html ? Inline.Encode(text) : text;
        var buffer = new StringBuilder();
        var markers = new List<Delimiter>();
        var openers = new List<Delimiter>();
        int budget = Math.Min(4000000,text.Length*8+4096);
        void Literal(string s) => buffer.Append(html ? Inline.Encode(s) : s);
        int start = 0;
        void Flush(int end)
        {
            if (end > start) Literal(text[start..end]);
        }
        for (int i = 0; i < text.Length;)
        {
            if (buffer.Length > 32*1024*1024 || markers.Count >= 250000)
                throw new InvalidDataException("Markdown inline limit.");
            char c = text[i];
            if (c == '\\' && i+1 < text.Length && (Punctuation(text[i+1]) || text[i+1] == '\n'))
            {
                Flush(i);
                if (text[i+1] == '\n')
                {
                    buffer.Append(html ? "<br>\n" : "\n");
                    while (i+2 < text.Length && text[i+2] == ' ') i++;
                }
                else Literal(text[(i+1)..(i+2)]);
                start = i += 2;
                continue;
            }
            if (c == '\n')
            {
                int end = i;
                while (end > start && text[end-1] == ' ') end--;
                Flush(end);
                if (html && i-end >= 2) buffer.Append("<br>");
                buffer.Append('\n');
                i++;
                while (i < text.Length && text[i] == ' ') i++;
                start = i;
                continue;
            }
            if (c == '&')
            {
                int end = text.IndexOf(';',i,Math.Min(40,text.Length-i));
                if (end > i && text.AsSpan(i+1,end-i-1).IndexOfAny('&',' ','\n') < 0)
                {
                    Flush(i);
                    var entity = text.AsSpan(i+1,end-i-1);
                    if (Cmark && entity.StartsWith("#") && int.TryParse(entity[1..],System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,out int scalar) && !Rune.IsValid(scalar)) Literal("\uFFFD");
                    else Literal(HtmlEntities.Decode(text[i..(end+1)]));
                    start = i = end+1;
                    continue;
                }
            }
            if (c == '\u0060')
            {
                int length = Run(text,i), end = i+length;
                while (end < text.Length && budget > 0)
                {
                    int next = text.IndexOf(c,end,Math.Min(text.Length-end,budget));
                    if (next < 0) { budget -= text.Length-end; break; }
                    int closing = Run(text,next);
                    budget -= next-end+closing;
                    if (closing != length) { end = next+closing; continue; }
                    Flush(i);
                    string code = text[(i+length)..next].Replace('\n',' ');
                    if (code.StartsWith(' ') && code.EndsWith(' ') && code.Trim().Length != 0) code = code[1..^1];
                    if (html) buffer.Append("<code>");
                    Literal(code);
                    if (html) buffer.Append("</code>");
                    start = i = next+closing;
                    length = 0;
                    break;
                }
                i += length;
                continue;
            }
            if (trusted && c == '<' && MarkdownTags.End(text,i,Cmark) is int tagEnd && tagEnd > i)
            {
                Flush(i);
                if (html) buffer.Append(FilterTags ? MarkdownTags.Filter(text[i..tagEnd]) : text[i..tagEnd]);
                start = i = tagEnd;
                continue;
            }
            if (c == '[' && (depth == 0 || !html || i > start && text[i-1] == '!') && budget > 0 && Link(text,i,ref budget,out int after,out var target,out string label))
            {
                bool image = i > start && text[i-1] == '!';
                Flush(image ? i-1 : i);
                string body = Render(label,html && !image,depth+1);
                if (html && image)
                {
                    if (trusted) buffer.Append("<img src=\"").Append(Url(target.Url)).Append("\" alt=\"")
                        .Append(Inline.Encode(body)).Append('"').Append(Title(target.Title)).Append('>');
                    else buffer.Append(Inline.Encode(body));
                }
                else buffer.Append(html ? Anchor(target.Url,target.Title,body) : body);
                start = i = after;
                continue;
            }
            if (depth == 0 && (ExtendedAutolinks || c == '<') && (i == 0 || char.IsWhiteSpace(text[i-1]) || text[i-1] is '(' or '*' or '_' or '~' or '>' || c == '<' || Cmark && text[i-1] == '<') &&
                Auto(text,i,out string url,out string display,out int stop,Cmark))
            {
                Flush(i);
                if (Cmark && url.StartsWith("xmpp:",StringComparison.OrdinalIgnoreCase) &&
                    display.IndexOf('/') is int slash && slash >= 0 && display.AsSpan(slash+1).Contains('@'))
                {
                    Literal(display[..(slash+1)]);
                    url = display = display[(slash+1)..];
                }
                buffer.Append(html ? Anchor(url,"",Inline.Encode(display)) : display);
                start = i = stop;
                continue;
            }
            if (c is not ('*' or '_' or '~')) { i++; continue; }
            int size = Run(text,i);
            if (c == '~' && size > 2) { i += size; continue; }
            char before = i == 0 ? ' ' : text[i-1], nextChar = i+size == text.Length ? ' ' : text[i+size];
            bool leftPunct = Punctuation(before) || char.IsPunctuation(before);
            bool rightPunct = Punctuation(nextChar) || char.IsPunctuation(nextChar);
            bool left = !char.IsWhiteSpace(nextChar) && (!rightPunct || char.IsWhiteSpace(before) || leftPunct);
            bool right = !char.IsWhiteSpace(before) && (!leftPunct || char.IsWhiteSpace(nextChar) || rightPunct);
            bool open = left && (c != '_' || !right || leftPunct);
            bool close = right && (c != '_' || !left || rightPunct);
            Flush(i);
            var marker = new Delimiter(c,size,open && close,buffer.Length);
            markers.Add(marker);
            if (close)
            {
                for (int j = openers.Count-1; j >= 0 && marker.Remaining > 0 && --budget >= 0;)
                {
                    var previous = openers[j];
                    if (previous.Symbol != c || (c == '~' ? previous.Length != size :
                        (marker.Dual || previous.Dual) && (size+previous.Length)%3 == 0 && size%3 != 0))
                    { j--; continue; }
                    int used = previous.Remaining >= 2 && marker.Remaining >= 2 ? 2 : 1;
                    if (html)
                    {
                        string tag = c == '~' ? "del" : used == 2 ? "strong" : "em";
                        previous.Suffix.Add("<"+tag+">");
                        marker.Prefix.Add("</"+tag+">");
                    }
                    previous.Remaining -= used;
                    marker.Remaining -= used;
                    if (previous.Remaining == 0) j--;
                    openers.RemoveRange(j+1,openers.Count-j-1);
                }
            }
            if (open && marker.Remaining > 0) openers.Add(marker);
            start = i += size;
        }
        Flush(text.Length);
        if (markers.Count == 0) return buffer.ToString();
        string content = buffer.ToString();
        buffer.Clear();
        int at = 0;
        // The cmark renderer elides a strong element only when its
        // immediate parent is also strong. Keep the original delimiter tree.
        Stack<string>? nesting = Cmark ? new() : null;
        foreach (var marker in markers)
        {
            buffer.Append(content,at,marker.Offset-at);
            foreach (string tag in marker.Prefix)
            {
                nesting?.Pop();
                if (tag != "</strong>" || nesting == null || !nesting.TryPeek(out var outer) || outer != "<strong>") buffer.Append(tag);
            }
            buffer.Append(marker.Symbol,marker.Remaining);
            for (int j = marker.Suffix.Count-1; j >= 0; j--)
            {
                string tag = marker.Suffix[j];
                if (tag != "<strong>" || nesting == null || !nesting.TryPeek(out var outer) || outer != tag) buffer.Append(tag);
                nesting?.Push(tag);
            }
            at = marker.Offset;
        }
        return buffer.Append(content,at,content.Length-at).ToString();
    }

    private static int Run(string text,int start)
    {
        int i = start+1;
        while (i < text.Length && text[i] == text[start]) i++;
        return i-start;
    }

    private bool Link(string text,int start,ref int budget,out int after,out (string Url,string Title) target,out string label)
    {
        after = 0;
        target = default;
        label = "";
        int end = Matching(text,start,'[',']',ref budget);
        if (end < 0) return false;
        label = text[(start+1)..end];
        // An inner link takes precedence over an enclosing link. An image is
        // permitted in a link label, and its own label becomes plain alt text.
        if (start == 0 || text[start-1] != '!')
        {
            for (int i = 0; i < label.Length; i++)
            {
                if (label[i] == '\\') { i++; continue; }
                if (label[i] != '[' || i > 0 && label[i-1] == '!') continue;
                int inner = Matching(label,i,'[',']',ref budget);
                if (inner > i && inner+1 < label.Length && label[inner+1] is '(' or '[') return false;
            }
        }
        after = end+1;
        if (after < text.Length && text[after] == '(')
        {
            int close = Matching(text,after,'(',')',ref budget);
            if (close >= 0 && Destination(text[(after+1)..close],out target))
            {
                after = close+1;
                return true;
            }
        }
        if (references.Count == 0 && parent == null) return false;
        string key = label;
        if (after < text.Length && text[after] == '[')
        {
            int close = Matching(text,after,'[',']',ref budget);
            if (close < 0) return false;
            if (close != after+1) key = text[(after+1)..close];
            after = close+1;
        }
        if (key.Length > 999) return false;
        key = Label(key);
        for (var scope = this; scope != null; scope = scope.parent)
            if (scope.references.TryGetValue(key,out target)) return true;
        return false;
    }

    private static int Matching(string text,int start,char open,char close,ref int budget)
    {
        int depth = 1;
        for (int i = start+1; i < text.Length && i-start < 8192 && --budget >= 0; i++)
        {
            if (text[i] == '\\') i++;
            else if (open == '[' && text[i] == '\u0060')
            {
                int size = Run(text,i);
                int closing = text.IndexOf(new string('\u0060',size),i+size,Math.Min(text.Length-i-size,8192),StringComparison.Ordinal);
                if (closing >= 0) i = closing+size-1;
                else i += size-1;
            }
            else if (open == '(' && text[i] == '<' && text.AsSpan(start+1,i-start-1).Trim().IsEmpty)
            {
                int closing = text.IndexOf('>',i,Math.Min(text.Length-i,8192));
                if (closing < 0) return -1;
                i = closing;
            }
            else if (open == '[' && text[i] == '<')
            {
                if (Auto(text,i,out _,out _,out _)) return -1;
                int end = MarkdownTags.End(text,i);
                if (end > i) i = end-1;
            }
            else if (text[i] == open) depth++;
            else if (text[i] == close && --depth == 0) return i;
        }
        return -1;
    }

    // GFM extended URL autolinks forbid underscores in the last two host
    // labels. Dots in a path or query must not move this boundary.
    private static bool AllowsBareHost(ReadOnlySpan<char> address)
    {
        int end = address.IndexOfAny('/','?','#');
        var authority = end < 0 ? address : address[..end];
        var host = authority[(authority.LastIndexOf('@')+1)..];
        int port = host.IndexOf(':');
        if (port >= 0) host = host[..port];
        int last = host.TrimEnd('.').LastIndexOf('.');
        int start = last < 0 ? 0 : host[..last].LastIndexOf('.')+1;
        return !host[start..].Contains('_');
    }

    private static bool Auto(string text,int start,out string url,out string label,out int stop,bool cmark = false)
    {
        url = label = "";
        stop = start;
        bool angled = text[start] == '<';
        int first = angled ? start+1 : start;
        var rest = text.AsSpan(first);
        bool www = !angled && rest.StartsWith("www.",StringComparison.OrdinalIgnoreCase);
        int prefix = www ? 4 : rest.StartsWith("https://",StringComparison.OrdinalIgnoreCase) ? 8 :
            rest.StartsWith("http://",StringComparison.OrdinalIgnoreCase) ? 7 : 0;
        int i = first+prefix;
        int limit = Math.Min(text.Length,first+8192);
        if (angled && prefix == 0 && rest.Length >= 3 && char.IsAsciiLetter(rest[0]))
        {
            int scheme = 1;
            while (scheme < Math.Min(rest.Length,32) && (char.IsAsciiLetterOrDigit(rest[scheme]) || rest[scheme] is '+' or '-' or '.')) scheme++;
            if (scheme > 1 && scheme < rest.Length && rest[scheme] == ':')
            {
                i = first+scheme+1;
                while (i < limit && !char.IsWhiteSpace(text[i]) && text[i] is not ('<' or '>')) i++;
                if (i == limit || text[i] != '>') return false;
                label = url = text[first..i];
                stop = i+1;
                return true;
            }
        }
        if (prefix != 0)
        {
            int balance = 0;
            while (i < limit && !char.IsWhiteSpace(text[i]) && text[i] is not ('<' or '>' or '"'))
            {
                if (text[i] == '(') balance++;
                if (text[i] == ')') balance--;
                i++;
            }
            if (!angled)
            {
                while (i > first+prefix)
                {
                    if (text[i-1] == ')' && balance < 0) { i--; balance++; continue; }
                    if (text[i-1] == ';')
                    {
                        int j = i-2;
                        while (j > first && char.IsAsciiLetterOrDigit(text[j])) j--;
                        if (text[j] == '&') { i = j; continue; }
                    }
                    if (text[i-1] is not ('.' or ',' or ':' or ';' or '!' or '?' or '*' or '~' or '_')) break;
                    i--;
                }
            }
            if (i <= first+prefix) return false;
            if (!angled && !AllowsBareHost(text.AsSpan(first+prefix,i-first-prefix))) return false;
            label = text[first..i];
            url = www ? "http://"+label : label;
        }
        else
        {
            bool mail = rest.StartsWith("mailto:",StringComparison.OrdinalIgnoreCase);
            bool xmpp = rest.StartsWith("xmpp:",StringComparison.OrdinalIgnoreCase);
            i += mail ? 7 : xmpp ? 5 : 0;
            int local = i;
            while (i < limit)
            {
                if (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '.' or '+' or '_' or '-') i++;
                else if (cmark && !angled && i+1 < limit && text[i] == '\\' && text[i+1] == '+') i += 2;
                else break;
            }
            if (i == local || i >= limit || text[i++] != '@') return false;
            int domain = i;
            bool dot = false;
            while (i < limit && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '.' or '_' or '-'))
            {
                if (text[i] == '.' && i > domain && i+1 < limit && char.IsAsciiLetterOrDigit(text[i+1])) dot = true;
                i++;
            }
            while (i > domain && text[i-1] == '.') i--;
            if (i == domain || !angled && !dot || !char.IsAsciiLetterOrDigit(text[domain]) ||
                !char.IsAsciiLetterOrDigit(text[i-1]) || i < limit && text[i] == '@') return false;
            if (xmpp && i < limit && text[i] == '/')
            {
                i++;
                while (i < limit && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '@' or '_' or '-' or '.' || cmark && text[i] == '/')) i++;
            }
            label = text[first..i];
            if (cmark && !angled) label = label.Replace("\\+","+");
            url = mail || xmpp ? label : "mailto:"+label;
        }
        if (angled && (i >= text.Length || text[i++] != '>')) return false;
        stop = i;
        return true;
    }
}
