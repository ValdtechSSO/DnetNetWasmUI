using System.Text;

namespace Dnet.Docling;

internal static class MarkdownReader
{
    public static DoclingDocument Read(string text)
    {
        var blocks = new List<DocumentBlock>();
        var pending = new StringBuilder();
        var whitespace = new StringBuilder();
        var images = new List<DocumentImage>();
        char fence = '\0';
        int width = 0;
        bool indented = false;
        int blanks = 0, contentColumn = 0;
        bool blankBefore = false, quote = false, lazy = false;
        void Add(DocumentBlock block)
        {
            block.BlankBefore |= blankBefore;
            blocks.Add(block);
            blankBefore = false;
        }
        using var lines = new StringReader(text);
        while (lines.ReadLine() is { } line)
        {
            if (width == 0 && line.Contains('\t')) line = ExpandIndent(line);
            string trimmed = line.TrimStart(' ','\t');
            int indent = line.Length-trimmed.Length;
            int run = 0;
            while (run < trimmed.Length && trimmed[run] == trimmed[0]) run++;
            if (width > 0)
            {
                pending.Append('\n').Append(line);
                if (indent <= 3 && run >= width && trimmed[0] == fence && trimmed[run..].Trim().Length == 0)
                {
                    Flush();
                    width = 0;
                }
                continue;
            }
            if (trimmed.Length == 0)
            {
                if (indented) { whitespace.Append('\n').Append(line); blanks++; }
                else if (contentColumn != 0) blanks++;
                else { Flush(); blankBefore = true; }
                continue;
            }
            bool item = IsItem(trimmed);
            bool heading = trimmed[0] == '#' && run <= 6 && (run == trimmed.Length || trimmed[run] is ' ' or '\t');
            bool fenced = run >= 3 && trimmed[0] is '\u0060' or '~' &&
                (trimmed[0] != '\u0060' || !trimmed.AsSpan(run).Contains('\u0060'));
            bool interrupt = indent < 4 && (item || heading || fenced || trimmed[0] == '>' || Rule(trimmed));
            if (contentColumn != 0 || quote)
            {
                bool marked = quote && indent <= 3 && trimmed[0] == '>';
                bool child = !quote && indent >= contentColumn && (blanks == 0 || lazy || pending.Length > contentColumn);
                if (marked || child || lazy && blanks == 0 && !interrupt)
                {
                    pending.Append('\n',blanks+1).Append(line);
                    blanks = 0;
                    if (marked) lazy = CanContinue(trimmed[1..]);
                    else if (child) lazy = CanContinue(line[contentColumn..]);
                    continue;
                }
                Flush();
            }
            if ((pending.Length == 0 || indented) && (line.StartsWith("    ",StringComparison.Ordinal) || line.StartsWith('\t')))
            {
                if (pending.Length != 0) pending.Append(whitespace).Append('\n');
                whitespace.Clear();
                indented = true;
                blanks = 0;
                pending.Append(line);
                continue;
            }
            if (indented) Flush();
            if (indent <= 3 && MarkdownTags.Block(trimmed,pending.Length != 0) is string terminator)
            {
                Flush();
                pending.Append(line);
                bool separated = false;
                while (terminator.Length == 0 || !line.Contains(terminator,StringComparison.OrdinalIgnoreCase))
                {
                    if (lines.ReadLine() is not { } next) break;
                    if (terminator.Length == 0 && string.IsNullOrWhiteSpace(next)) { separated = true; break; }
                    pending.Append('\n').Append(next);
                    line = next;
                }
                // A dangling raw tag should not hide a later table in the
                // extraction model. Recover the table at a paragraph boundary.
                string raw = pending.ToString();
                int split = raw.LastIndexOf("\n\n",StringComparison.Ordinal);
                if (split > 0 && terminator.Length != 0 && !line.Contains(terminator,StringComparison.OrdinalIgnoreCase)
                    && DocumentTable.FromMarkdown(raw[(split+2)..]) is { } recovered)
                {
                    Add(new DocumentBlock(BlockKind.Paragraph,raw[..split]) { RawHtml = true });
                    blankBefore = true;
                    Add(recovered);
                }
                else Add(new DocumentBlock(BlockKind.Paragraph,raw) { RawHtml = true });
                pending.Clear();
                blankBefore = separated;
                continue;
            }
            if (pending.Length == 0 && !blankBefore && trimmed[0] is '"' or '\'' or '(' &&
                blocks.LastOrDefault() is { Kind: BlockKind.Paragraph } last &&
                MarkdownInline.Definition(last.Text,out _,out var previous) && previous.Title.Length == 0 &&
                MarkdownInline.Definition(last.Text+"\n"+trimmed,out _,out _))
            {
                blocks[^1] = last with { Text = last.Text+"\n"+trimmed };
                continue;
            }
            if (pending.Length is > 0 and < 8192 && pending[0] == '[' && trimmed.Contains("]:",StringComparison.Ordinal) &&
                MarkdownInline.Definition(pending+"\n"+trimmed,out _,out _))
            {
                Add(new(BlockKind.Paragraph,pending+"\n"+trimmed));
                pending.Clear();
                continue;
            }
            if (MarkdownInline.Definition(trimmed,out _,out _) && pending.Length == 0)
            {
                Add(new(BlockKind.Paragraph,trimmed));
                continue;
            }
            trimmed = trimmed.TrimEnd(' ','\t');
            if (pending.Length != 0 && indent <= 3 && run == trimmed.Length && trimmed[0] is '=' or '-')
            {
                Add(new(BlockKind.Heading, pending.ToString().Trim(), trimmed[0] == '=' ? 1 : 2));
                pending.Clear();
                continue;
            }
            if (indent <= 3 && Rule(trimmed))
            {
                Flush();
                Add(new(BlockKind.Paragraph,trimmed));
                continue;
            }
            if (trimmed == "$$")
            {
                Flush();
                pending.Append(line);
                while (lines.ReadLine() is { } formula)
                {
                    pending.Append('\n').Append(formula);
                    if (formula.Trim() == "$$") break;
                }
                Add(new(BlockKind.Formula,pending.ToString()));
                pending.Clear();
                continue;
            }
            if (indent <= 3 && trimmed.StartsWith('>'))
            {
                Flush();
                quote = true;
                lazy = CanContinue(trimmed[1..]);
                pending.Append(line);
                continue;
            }
            if (trimmed.StartsWith("[^", StringComparison.Ordinal) && trimmed.Contains("]:", StringComparison.Ordinal)
                || trimmed.StartsWith("$$", StringComparison.Ordinal))
            {
                Flush();
                Add(new(trimmed[0] switch { '$' => BlockKind.Formula, _ => BlockKind.Footnote }, line));
                continue;
            }
            if (trimmed.StartsWith("![", StringComparison.Ordinal) && trimmed.EndsWith(')') && trimmed.IndexOf("](", StringComparison.Ordinal) is int sep && sep >= 2)
            {
                Flush();
                string alt = trimmed[2..sep], url = trimmed[(sep + 2)..^1];
                int? index = null;
                if (url.StartsWith("data:image/", StringComparison.Ordinal) && url.IndexOf(";base64,", StringComparison.Ordinal) is int start && start >= 0)
                {
                    string data = url[(start+8)..];
                    var bytes = new byte[data.Length/4*3];
                    if (Convert.TryFromBase64String(data,bytes,out int written) &&
                        Media.Create("image-" + images.Count,written == bytes.Length ? bytes : bytes[..written]) is { } image)
                    {
                        index = images.Count;
                        images.Add(image);
                    }
                }
                Add(new DocumentBlock(BlockKind.Picture, line) { AlternativeText = alt, ImageIndex = index });
                continue;
            }
            if (indent <= 3 && fenced)
            {
                Flush();
                fence = trimmed[0];
                width = run;
                pending.Append(line);
            }
            else if (indent <= 3 && heading)
            {
                Flush();
                string title = trimmed[run..].Trim();
                string withoutHashes = title.TrimEnd('#');
                if (withoutHashes.Length == 0 || char.IsWhiteSpace(withoutHashes[^1])) title = withoutHashes.TrimEnd();
                Add(new DocumentBlock(BlockKind.Heading, title, run));
            }
            else if (indent <= 3 && item && (pending.Length == 0 || InterruptsParagraph(trimmed)))
            {
                Flush();
                var marker = Marker(line);
                contentColumn = marker.Column;
                lazy = CanContinue(line[Math.Min(contentColumn,line.Length)..]);
                pending.Append(line.TrimEnd());
            }
            else
            {
                if (pending.Length != 0) pending.Append('\n');
                pending.Append(line);
            }
        }
        Flush();
        return new DoclingDocument(blocks, images: images) { MarkdownInput = true };

        void Flush()
        {
            if (pending.Length == 0) return;
            string value = pending.ToString();
            if (quote || contentColumn != 0)
                Add(new DocumentBlock(quote ? BlockKind.Quote : BlockKind.ListItem,value));
            else
            {
                if (!indented && width == 0) value = value.Trim();
                Add(indented || width != 0 ? new DocumentBlock(BlockKind.Code, value)
                    : DocumentTable.FromMarkdown(value) ?? new DocumentBlock(BlockKind.Paragraph, value));
            }
            pending.Clear();
            whitespace.Clear();
            contentColumn = 0;
            quote = false;
            blankBefore = blanks > 0;
            indented = false;
            blanks = 0;
        }
    }

    private static string ExpandIndent(string line)
    {
        int i = 0;
        var result = new StringBuilder();
        while (i < line.Length)
        {
            char c = line[i];
            if (c == '\t') result.Append(' ',4-result.Length%4);
            else if (c == ' ' || c is '>' or '-' or '*' or '+' or '.' or ')' || char.IsAsciiDigit(c)) result.Append(c);
            else break;
            i++;
        }
        return result.Append(line,i,line.Length-i).ToString();
    }

    private static bool CanContinue(string body)
    {
        string text = body.TrimStart();
        return text.Length != 0 && body.Length-text.Length < 4 && !Rule(text) &&
            !text.StartsWith("~~~",StringComparison.Ordinal) && !text.StartsWith("\u0060\u0060\u0060",StringComparison.Ordinal) &&
            !(text.StartsWith('#') && text.TrimStart('#').StartsWith(' '));
    }

    private static bool InterruptsParagraph(string line) =>
        line.IndexOfAny([' ','\t']) >= 0 && (!char.IsAsciiDigit(line[0]) || line[0] == '1' && !char.IsAsciiDigit(line[1]));

    internal static (int Column,char Symbol,int Start) Marker(string line)
    {
        int start = 0;
        while (start < line.Length && line[start] is ' ' or '\t') start++;
        int end = start;
        while (end < line.Length && char.IsAsciiDigit(line[end])) end++;
        if (end == line.Length || end-start > 9) return (0,'\0',0);
        int number = end == start ? 1 : int.Parse(line.AsSpan(start,end-start),System.Globalization.CultureInfo.InvariantCulture);
        int at = end+1;
        while (at < line.Length && line[at] is ' ' or '\t') at++;
        if (at < line.Length && line[at] == '\n') at = end+2;
        return (at == line.Length || at-end > 5 ? end+2 : at,line[end],number);
    }

    internal static bool Rule(string line)
    {
        if (line.Length < 3 || line[0] is not ('*' or '-' or '_')) return false;
        int count = 0;
        foreach (char c in line)
            if (c == line[0]) count++;
            else if (!char.IsWhiteSpace(c)) return false;
        return count >= 3;
    }

    internal static (string Body,string Language) Code(string value)
    {
        var lines = value.Split('\n');
        string opening = lines[0].TrimStart();
        int indent = lines[0].Length-opening.Length;
        if (indent >= 4 || lines[0].StartsWith('\t'))
            return (string.Join("\n",lines.Select(l => l.StartsWith('\t') ? l[1..] : l[Math.Min(4,l.Length)..])),"");
        if (opening.Length == 0) return (value,"");
        int size = 0;
        while (size < opening.Length && opening[size] == opening[0]) size++;
        string info = opening[size..].Trim();
        int space = info.AsSpan().IndexOfAny(' ','\t');
        string language = space < 0 ? info : info[..space];
        int end = lines.Length;
        if (end > 1)
        {
            string closing = lines[^1].Trim();
            if (lines[^1].Length-lines[^1].TrimStart().Length <= 3 && closing.Length >= size && closing.Trim(opening[0]).Length == 0) end--;
        }
        for (int i = 1; i < end && indent != 0; i++)
            lines[i] = lines[i][Math.Min(indent,lines[i].Length-lines[i].TrimStart(' ').Length)..];
        return (string.Join("\n",lines,1,end-1),MarkdownInline.Unescape(language));
    }

    internal static bool IsItem(string line)
    {
        int i = 0;
        while (i < line.Length && line[i] is >= '0' and <= '9') i++;
        return i < line.Length && i <= 9 && (i+1 == line.Length || line[i + 1] is ' ' or '\t') &&
            (i == 0 ? line[i] is '*' or '-' or '+' : line[i] is '.' or ')');
    }
}
