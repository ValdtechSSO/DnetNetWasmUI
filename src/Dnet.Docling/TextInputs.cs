using System.Text;
using System.Net;

namespace Dnet.Docling;

internal static class TextInputs
{
    internal static string Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, false);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
        try { return reader.ReadToEnd().Replace("\r\n", "\n").Replace('\r', '\n'); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Invalid input encoding.", ex); }
    }

    internal static DoclingDocument Plain(string text, Dictionary<string, string>? meta = null)
    {
        var blocks = new List<DocumentBlock>();
        foreach (var paragraph in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
            if (!string.IsNullOrWhiteSpace(paragraph)) blocks.Add(new(BlockKind.Paragraph, paragraph.Trim('\n')) { Literal = true });
        return new(blocks, metadata: meta);
    }

    internal static DoclingDocument Delimited(byte[] bytes,char delimiter)
    {
        using var input = new MemoryStream(bytes,false);
        return ReadLines(input,delimiter);
    }

    internal static DoclingDocument ReadLines(Stream input,char? delimiter)
    {
        try
        {
            using var reader = new StreamReader(input,new UTF8Encoding(false,true),true,16384,true);
            if (delimiter is char separator) return Delimited(reader,separator,null);
            var blocks = new List<DocumentBlock>();
            var paragraph = new StringBuilder();
            string? first = null;
            void Finish()
            {
                if (first == null) return;
                string value = paragraph.Length == 0 ? first : paragraph.ToString();
                first = null;
                if (!string.IsNullOrWhiteSpace(value)) blocks.Add(new(BlockKind.Paragraph,value) { Literal = true });
                paragraph.Clear();
            }
            while (reader.ReadLine() is { } line)
            {
                if (line.Length == 0) { Finish(); continue; }
                if (first == null) { first = line; continue; }
                if (paragraph.Length == 0) paragraph.Append(first);
                paragraph.Append('\n').Append(line);
            }
            Finish();
            return new(blocks);
        }
        catch (DecoderFallbackException ex)
        {
            if (delimiter == null || !PrintableLatin1(input,(byte)delimiter.Value))
                throw new InvalidDataException("Invalid input encoding.",ex);
            input.Position = 0;
            using var legacy = new StreamReader(input,Encoding.Latin1,false,16384,true);
            return Delimited(legacy,delimiter.Value,new() { ["compatibility.latin1-input"] = "true" });
        }
    }

    private static bool PrintableLatin1(Stream input,byte separator)
    {
        input.Position = 0;
        var buffer = new byte[16384];
        bool found = false;
        int n;
        while ((n = input.Read(buffer.AsSpan())) > 0)
        {
            if (input.Position == n && buffer.AsSpan(0,n).StartsWith(Encoding.UTF8.Preamble)) return false;
            for (int i = 0; i < n; i++)
            {
                if (buffer[i] is < 32 and not (9 or 10 or 13) or >= 127 and < 160) return false;
                found |= buffer[i] == separator;
            }
        }
        return found;
    }

    private static DoclingDocument Delimited(TextReader reader,char delimiter,Dictionary<string,string>? metadata)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false, closed = false;
        int count = 0;
        while (reader.ReadLine() is { } line)
        {
            for (int i = 0; i <= line.Length; i++)
            {
                char ch = i == line.Length ? '\n' : line[i];
                if (quoted)
                {
                    if (ch != '"') cell.Append(ch);
                    else if (i+1 < line.Length && line[i+1] == '"') { cell.Append('"'); i++; }
                    else { quoted = false; closed = true; }
                }
                else if (ch == delimiter || ch == '\n')
                {
                    if (++count > 250000) throw new InvalidDataException("Too many cells.");
                    row.Add(cell.ToString()); cell.Clear(); closed = false;
                    if (ch == '\n') { rows.Add(row.AsReadOnly()); row = []; }
                }
                else if (closed) throw new InvalidDataException("Invalid delimiter after quote.");
                else if (ch == '"' && cell.Length == 0) quoted = true;
                else cell.Append(ch);
            }
        }
        if (quoted) throw new InvalidDataException("Unterminated quoted field.");
        return new(rows.Count == 0 ? [] : [DocumentTable.FromWord(rows)],metadata:metadata);
    }

    internal static DoclingDocument Html(string html)
    {
        var blocks = new List<DocumentBlock>();
        var images = new List<DocumentImage>();
        var metadata = new Dictionary<string, string>();
        AppendHtml(html, blocks, images, metadata);
        return new(blocks, images: images, metadata: metadata);
    }

    internal static void AppendHtml(string html, List<DocumentBlock> blocks, List<DocumentImage> images, Dictionary<string, string> meta,
        Package? package = null, string path = "")
    {
        string? link = null;
        var text = new StringBuilder();
        string tag = "p", omitted = "";
        List<IReadOnlyList<string>>? table = null;
        List<string>? row = null;
        bool cell = false;
        int rowspan = 1, colspan = 1, expanded = 0;
        var spans = new List<(int Row,int Column,int Height,int Width)>();
        var occupied = new Dictionary<int,int>();
        int position = 0;
        while (position < html.Length)
        {
            int open = html.IndexOf('<', position);
            if (open < 0) open = html.Length;
            if (omitted.Length == 0 && open > position)
            {
                string fragment = WebUtility.HtmlDecode(html[position..open]);
                foreach (char ch in fragment)
                {
                    if (tag == "pre" || !char.IsWhiteSpace(ch)) text.Append(ch);
                    else if (text.Length != 0 && !char.IsWhiteSpace(text[^1])) text.Append(' ');
                }
            }
            if (open == html.Length) break;
            if (html.AsSpan(open).StartsWith("<!--", StringComparison.Ordinal))
            {
                int end = html.IndexOf("-->", open + 4, StringComparison.Ordinal);
                if (end < 0) break;
                position = end + 3;
                continue;
            }
            int close = open + 1;
            char quote = '\0';
            for (; close < html.Length; close++)
            {
                char ch = html[close];
                if (quote != '\0') { if (ch == quote) quote = '\0'; }
                else if (ch is '"' or '\'') quote = ch;
                else if (ch == '>') break;
            }
            if (close == html.Length) break;
            string raw = html[(open + 1)..close].Trim();
            position = close + 1;
            bool ending = raw.StartsWith('/');
            int start = ending ? 1 : 0, stop = start;
            while (stop < raw.Length && !char.IsWhiteSpace(raw[stop]) && raw[stop] != '/') stop++;
            string name = raw[start..stop].ToLowerInvariant();
            if (omitted.Length != 0)
            {
                if (ending && name == omitted) omitted = "";
                continue;
            }
            if (!ending && name is "script" or "style" or "template" or "noscript")
            {
                omitted = name;
                int next = html.IndexOf("</" + name, position, StringComparison.OrdinalIgnoreCase);
                if (next < 0) break;
                position = next;
                continue;
            }
            if (name == "br") { text.Append('\n'); continue; }
            if (name == "table")
            {
                if (ending)
                {
                    FlushRow();
                    if (table?.Count > 0)
                    {
                        for (int i = 0; i < spans.Count; i++)
                        {
                            var s = spans[i];
                            spans[i] = (s.Row,s.Column,Math.Min(s.Height,table.Count-s.Row),s.Width);
                        }
                        blocks.Add(DocumentTable.FromWord(table,spans));
                    }
                    table = null;
                }
                else { Flush(); table = []; row = null; cell = false; spans.Clear(); occupied.Clear(); }
                continue;
            }
            if (table != null)
            {
                if (name == "tr") FlushRow();
                if (name is "td" or "th")
                {
                    FlushCell();
                    cell = !ending;
                    if (cell)
                    {
                        if (!int.TryParse(Attribute(raw,"rowspan"),out rowspan) || rowspan < 1) rowspan = 1;
                        if (!int.TryParse(Attribute(raw,"colspan"),out colspan) || colspan < 1) colspan = 1;
                        if (rowspan > 250000 || colspan > 250000) throw new InvalidDataException("HTML span limit.");
                    }
                }
                continue;
            }
            if (name is "img" && !ending)
            {
                Flush();
                string src = Attribute(raw, "src"), alt = Attribute(raw, "alt");
                if (src.StartsWith("data:image/", StringComparison.Ordinal) && src.IndexOf(";base64,", StringComparison.Ordinal) is int marker && marker > 0 &&
                    Media.Create("image-" + images.Count, Convert.FromBase64String(src[(marker + 8)..])) is { } image)
                {
                    blocks.Add(Media.Block(image, images.Count, alt));
                    images.Add(image);
                }
                else if (package != null && src.Length > 0 && !src.Contains(':'))
                    package.Image(Package.Relative(path, src), alt);
                else blocks.Add(new(BlockKind.Picture, "![" + alt + "](" + src + ")") { AlternativeText = alt });
                continue;
            }
            if (name == "a")
            {
                if (!ending && link == null)
                {
                    var target = Attribute(raw, "href");
                    if (target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith('#'))
                    {
                        link = target.Replace(")", "%29");
                        text.Append('[');
                    }
                }
                else if (ending && link != null) { text.Append("](").Append(link).Append(')'); link = null; }
                continue;
            }
            if (tag == "pre" && name != "pre") continue;
            if (name is "s" or "del" or "strike") { text.Append("~~"); continue; }
            if (name is "b" or "strong" or "i" or "em" or "code")
            {
                text.Append(name switch { "b" or "strong" => "**", "code" => "`", _ => "*" });
                continue;
            }
            if (name is "p" or "div" or "section" or "article" or "title" or "li" or "pre" or "blockquote" or "figcaption"
                or "h1" or "h2" or "h3" or "h4" or "h5" or "h6")
            {
                Flush();
                tag = ending ? "p" : name;
            }
        }
        Flush();

        void FlushCell()
        {
            if (cell)
            {
                row ??= [];
                int r = table!.Count;
                while (occupied.GetValueOrDefault(row.Count) > r) Add("");
                if (rowspan > 1 || colspan > 1) spans.Add((r,row.Count,rowspan,colspan));
                for (int i = 0; i < colspan; i++)
                {
                    if (rowspan > 1) occupied[row.Count] = r+rowspan;
                    Add(i == 0 ? text.ToString().Trim() : "");
                }
            }
            cell = false; text.Clear();
        }
        void Add(string value)
        {
            if (++expanded > 250000) throw new InvalidDataException("HTML table limit.");
            row!.Add(value);
        }
        void FlushRow()
        {
            FlushCell();
            if (row != null) while (occupied.GetValueOrDefault(row.Count) > table!.Count) Add("");
            if (row?.Count > 0) table!.Add(row.AsReadOnly());
            row = null;
        }
        void Flush()
        {
            string value = tag == "pre" ? text.ToString().Trim('\r','\n') : text.ToString().Trim();
            text.Clear();
            if (value.Length == 0) return;
            if (tag == "title") { meta["title"] = value; return; }
            blocks.Add(tag switch
            {
                "li" => new(BlockKind.ListItem, "- " + value),
                "blockquote" => new(BlockKind.Quote, "> " + value),
                "figcaption" => new(BlockKind.Caption, value),
                "pre" => new(BlockKind.Code, "```\n" + value + "\n```"),
                _ when tag.StartsWith('h') => new(BlockKind.Heading, value, tag[1] - '0'),
                _ => new(BlockKind.Paragraph, value)
            });
        }
    }

    internal static string Attribute(string tag, string key)
    {
        int i = 0;
        while (i < tag.Length && !char.IsWhiteSpace(tag[i])) i++;
        while (i < tag.Length)
        {
            while (i < tag.Length && char.IsWhiteSpace(tag[i])) i++;
            int start = i;
            while (i < tag.Length && !char.IsWhiteSpace(tag[i]) && tag[i] != '=') i++;
            bool match = tag.AsSpan(start,i-start).Equals(key,StringComparison.OrdinalIgnoreCase);
            while (i < tag.Length && char.IsWhiteSpace(tag[i])) i++;
            if (i == tag.Length || tag[i] != '=') continue;
            i++;
            while (i < tag.Length && char.IsWhiteSpace(tag[i])) i++;
            if (i == tag.Length) break;
            char quote = tag[i] is '"' or '\'' ? tag[i++] : '\0';
            start = i;
            while (i < tag.Length && (quote == '\0' ? !char.IsWhiteSpace(tag[i]) : tag[i] != quote)) i++;
            if (match) return WebUtility.HtmlDecode(tag[start..i]);
            if (i < tag.Length) i++;
        }
        return "";
    }
}
