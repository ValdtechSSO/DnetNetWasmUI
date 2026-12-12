using System.Text;

namespace Dnet.Docling;

internal static class MarkdownReader
{
    public static DoclingDocument Read(string text)
    {
        var blocks = new List<DocumentBlock>();
        var pending = new StringBuilder();
        var images = new List<DocumentImage>();
        char fence = '\0';
        int width = 0;
        using var lines = new StringReader(text);
        while (lines.ReadLine() is { } line)
        {
            string trimmed = line.TrimStart();
            int run = 0;
            while (run < trimmed.Length && trimmed[run] == trimmed[0]) run++;
            if (width > 0)
            {
                pending.Append('\n').Append(line);
                if (run >= width && trimmed[0] == fence && trimmed[run..].Trim().Length == 0)
                {
                    Flush();
                    width = 0;
                }
                continue;
            }
            if (trimmed.Length == 0) { Flush(); continue; }
            if (pending.Length != 0 && run == trimmed.Length && trimmed[0] is '=' or '-')
            {
                blocks.Add(new(BlockKind.Heading, pending.ToString(), trimmed[0] == '=' ? 1 : 2));
                pending.Clear();
                continue;
            }
            if (trimmed.TrimEnd() == "$$")
            {
                Flush();
                pending.Append(line);
                while (lines.ReadLine() is { } formula)
                {
                    pending.Append('\n').Append(formula);
                    if (formula.Trim() == "$$") break;
                }
                blocks.Add(new(BlockKind.Formula,pending.ToString()));
                pending.Clear();
                continue;
            }
            if (trimmed.StartsWith('>') || trimmed.StartsWith("[^", StringComparison.Ordinal) && trimmed.Contains("]:", StringComparison.Ordinal)
                || trimmed.StartsWith("$$", StringComparison.Ordinal))
            {
                Flush();
                blocks.Add(new(trimmed[0] switch { '>' => BlockKind.Quote, '$' => BlockKind.Formula, _ => BlockKind.Footnote }, line));
                continue;
            }
            if (trimmed.StartsWith("![", StringComparison.Ordinal) && trimmed.EndsWith(')') && trimmed.IndexOf("](", StringComparison.Ordinal) is int sep && sep >= 2)
            {
                Flush();
                string alt = trimmed[2..sep], url = trimmed[(sep + 2)..^1];
                int? index = null;
                if (url.StartsWith("data:image/", StringComparison.Ordinal) && url.IndexOf(";base64,", StringComparison.Ordinal) is int start && start >= 0)
                {
                    if (Media.Create("image-" + images.Count, Convert.FromBase64String(url[(start + 8)..])) is { } image)
                    {
                        index = images.Count;
                        images.Add(image);
                    }
                }
                blocks.Add(new DocumentBlock(BlockKind.Picture, line) { AlternativeText = alt, ImageIndex = index });
                continue;
            }
            if (run >= 3 && trimmed[0] is '`' or '~')
            {
                Flush();
                fence = trimmed[0];
                width = run;
                pending.Append(line);
            }
            else if (trimmed[0] == '#' && run <= 6 && run < trimmed.Length && char.IsWhiteSpace(trimmed[run]))
            {
                Flush();
                string title = trimmed[run..].Trim();
                string withoutHashes = title.TrimEnd('#');
                if (withoutHashes.Length == 0 || char.IsWhiteSpace(withoutHashes[^1])) title = withoutHashes.TrimEnd();
                blocks.Add(new DocumentBlock(BlockKind.Heading, title, run));
            }
            else if (IsItem(trimmed))
            {
                Flush();
                blocks.Add(new DocumentBlock(BlockKind.ListItem, line));
            }
            else
            {
                if (pending.Length != 0) pending.Append('\n');
                pending.Append(line);
            }
        }
        Flush();
        return new DoclingDocument(blocks, images: images);

        void Flush()
        {
            if (pending.Length == 0) return;
            string value = pending.ToString();
            blocks.Add(width != 0 ? new DocumentBlock(BlockKind.Code, value)
                : DocumentTable.FromMarkdown(value) ?? new DocumentBlock(BlockKind.Paragraph, value));
            pending.Clear();
        }
    }

    private static bool IsItem(string line)
    {
        int i = 0;
        while (i < line.Length && line[i] is >= '0' and <= '9') i++;
        return i + 1 < line.Length && char.IsWhiteSpace(line[i + 1]) &&
            (i == 0 ? line[i] is '*' or '-' or '+' : line[i] is '.' or ')');
    }
}
