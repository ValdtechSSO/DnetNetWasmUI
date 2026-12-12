using System.Text;

namespace Dnet.Docling;

internal static class MarkdownReader
{
    public static DoclingDocument Read(string text)
    {
        var blocks = new List<DocumentBlock>();
        var pending = new StringBuilder();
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
                blocks.Add(new DocumentBlock(BlockKind.Heading, trimmed[run..].Trim(), run));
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
        return new DoclingDocument(blocks);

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
