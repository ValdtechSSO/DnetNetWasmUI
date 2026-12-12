using System.Text;

namespace Dnet.Docling;

/// <summary>Structural roles recognized by the readers.</summary>
public enum BlockKind
{
    /// <summary>Body text.</summary>
    Paragraph,
    /// <summary>A section title.</summary>
    Heading,
    /// <summary>A list item including its marker.</summary>
    ListItem,
    /// <summary>A fenced code block including its delimiters.</summary>
    Code,
    /// <summary>A table whose first row supplies the column headings.</summary>
    Table
}

/// <summary>One block in reading order. Heading levels and PDF page numbers start at one.</summary>
public sealed record DocumentBlock(BlockKind Kind, string Text, int HeadingLevel = 0, int? PageNumber = null)
{
    /// <summary>Table cells in source order, including the header row. Empty for other block kinds.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; internal init; } = [];
}

/// <summary>One text window with the enclosing section titles and optional PDF page number.</summary>
public sealed record DocumentChunk(string Text, IReadOnlyList<string> Headings, int? PageNumber);

/// <summary>Ordered document blocks shared by all input formats.</summary>
public sealed class DoclingDocument
{
    internal DoclingDocument(List<DocumentBlock> blocks) => Blocks = blocks.AsReadOnly();

    /// <summary>Extracted content in source order.</summary>
    public IReadOnlyList<DocumentBlock> Blocks { get; }

    /// <summary>Writes Markdown with ATX headings, blank lines between blocks and LF line endings.</summary>
    public string ToMarkdown()
    {
        var result = new StringBuilder();
        BlockKind? previous = null;
        foreach (var block in Blocks)
        {
            if (previous != null)
                result.Append(previous == BlockKind.ListItem && block.Kind == previous ? "\n" : "\n\n");
            if (block.Kind == BlockKind.Heading) result.Append('#', block.HeadingLevel).Append(' ');
            result.Append(block.Text);
            previous = block.Kind;
        }
        return result.ToString();
    }

    /// <summary>Splits each section or PDF page into windows of whitespace-delimited words. Titles are metadata outside the budget.</summary>
    public IReadOnlyList<DocumentChunk> Chunk(int maxWords = 256, int overlapWords = 0)
    {
        if (maxWords < 1) throw new ArgumentOutOfRangeException(nameof(maxWords));
        if (overlapWords < 0 || overlapWords >= maxWords) throw new ArgumentOutOfRangeException(nameof(overlapWords));

        var chunks = new List<DocumentChunk>();
        var section = new StringBuilder();
        var titles = new string?[6];
        int? page = null;
        long outputLength = 0;
        foreach (var block in Blocks)
        {
            if (page != block.PageNumber || block.Kind == BlockKind.Heading) Flush();
            page = block.PageNumber;
            if (block.Kind == BlockKind.Heading)
            {
                titles[block.HeadingLevel - 1] = block.Text;
                Array.Clear(titles, block.HeadingLevel, titles.Length - block.HeadingLevel);
                continue;
            }
            if (section.Length > 0) section.Append("\n\n");
            if (block.Kind == BlockKind.Table)
            {
                for (int i = 0; i < block.Rows.Count; i++)
                {
                    if (i > 0) section.Append('\n');
                    section.AppendJoin('\t', block.Rows[i]);
                }
            }
            else section.Append(block.Text);
        }
        Flush();
        return chunks;

        void Flush()
        {
            if (section.Length == 0) return;
            var path = new List<string>();
            foreach (var title in titles)
                if (title != null) path.Add(title);
            var headings = path.AsReadOnly();
            string text = section.ToString();
            section.Clear();
            int start = 0;
            while (start < text.Length)
            {
                while (start < text.Length && char.IsWhiteSpace(text[start])) start++;
                if (start == text.Length) break;
                int end = start, next = start, startOverlap = start;
                for (int count = 0; count < maxWords && next < text.Length; count++)
                {
                    if (count == maxWords - overlapWords) startOverlap = next;
                    end = next;
                    while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
                    next = end;
                    while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
                }
                outputLength += end - start;
                if (outputLength > 32 * 1024 * 1024 || chunks.Count >= 100_000)
                    throw new InvalidOperationException("Too much chunk output. Reduce overlap or increase the window.");
                chunks.Add(new DocumentChunk(text[start..end], headings, page));
                if (next == text.Length) break;
                start = overlapWords == 0 ? next : startOverlap;
            }
        }
    }
}
