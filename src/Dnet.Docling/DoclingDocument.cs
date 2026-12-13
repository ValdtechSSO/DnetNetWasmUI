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
    Table,
    /// <summary>A quoted passage.</summary>
    Quote,
    /// <summary>A figure or image reference.</summary>
    Picture,
    /// <summary>A figure or table caption.</summary>
    Caption,
    /// <summary>A displayed formula in source notation.</summary>
    Formula,
    /// <summary>A note associated with the body.</summary>
    Footnote,
    /// <summary>Repeated top margin text.</summary>
    Header,
    /// <summary>Repeated bottom margin text.</summary>
    Footer
}

/// <summary>One block in reading order. Heading levels and PDF page numbers start at one.</summary>
public sealed partial record DocumentBlock(BlockKind Kind, string Text, int HeadingLevel = 0, int? PageNumber = null)
{
    // Distinguish an Office section from a document title without
    // changing the structural hierarchy used for retrieval.
    internal bool WordSection { get; init; }
    // Whitespace before a continuation. Null starts a new paragraph.
    internal string? WordSeparator { get; init; }
    internal bool SheetHeading { get; init; }

    internal string SeparatorAfter(BlockKind? previous) =>
        previous == BlockKind.Paragraph && Kind == previous ? WordSeparator ?? "\n\n" : "\n\n";

    /// <summary>Table cells in source order, including the header row. Empty for other block kinds.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; internal init; } = [];
}

/// <summary>One text window with the enclosing section titles and optional PDF page number.</summary>
public sealed record DocumentChunk(string Text, IReadOnlyList<string> Headings, int? PageNumber);

/// <summary>Ordered document blocks shared by all input formats.</summary>
public sealed partial class DoclingDocument
{
    internal DoclingDocument(List<DocumentBlock> blocks, List<DocumentPage>? pages = null,
        List<DocumentImage>? images = null, Dictionary<string, string>? metadata = null,
        List<DocumentBookmark>? bookmarks = null)
    {
        if (blocks.Count > 250_000) throw new InvalidDataException("Too many blocks.");
        Blocks = blocks.AsReadOnly();
        Pages = pages?.AsReadOnly() ?? (IReadOnlyList<DocumentPage>)[];
        Bookmarks = bookmarks?.AsReadOnly() ?? (IReadOnlyList<DocumentBookmark>)[];
        Images = images?.AsReadOnly() ?? (IReadOnlyList<DocumentImage>)[];
        Metadata = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(metadata ?? []);
        int?[] headings = new int?[6];
        for (int i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (block.Kind == BlockKind.Heading)
            {
                int level = block.HeadingLevel - 1;
                Array.Clear(headings, level, 6 - level);
                block.ParentIndex = LastHeading(headings);
                headings[level] = i;
            }
            else block.ParentIndex = LastHeading(headings);
        }
    }

    private static int? LastHeading(int?[] path)
    {
        for (int i = path.Length - 1; i >= 0; i--) if (path[i] != null) return path[i];
        return null;
    }

    internal bool MarkdownInput { get; init; }

    /// <summary>Extracted content in source order.</summary>
    public IReadOnlyList<DocumentBlock> Blocks { get; }

    /// <summary>Writes Markdown with ATX headings, blank lines between blocks and LF line endings.</summary>
    public string ToMarkdown() => ToMarkdown(false);

    /// <summary>Optionally writes extracted pictures as data URLs.</summary>
    public string ToMarkdown(bool embedImages) => Markdown(embedImages,false);

    /// <summary>Uses Python Docling's Office heading conventions. Word sections start at level two,
    /// document titles stay at level one and Excel sheet labels are omitted. Other content follows ToMarkdown.</summary>
    public string ToDoclingMarkdown(bool embedImages = false) => Markdown(embedImages,true);

    private string Markdown(bool embedImages,bool officeHeadings)
    {
        if (embedImages)
        {
            // Data URLs can be large. Encode them only once.
            var result = new StringBuilder();
            foreach (var piece in MarkdownParts(true,officeHeadings)) result.Append(piece);
            return result.ToString();
        }
        int length = 0;
        foreach (var piece in MarkdownParts(false,officeHeadings)) length = checked(length+piece.Length);
        return string.Create(length,(Document:this,officeHeadings),static (target,state) =>
        {
            foreach (var piece in state.Document.MarkdownParts(false,state.officeHeadings))
            {
                piece.AsSpan().CopyTo(target);
                target = target[piece.Length..];
            }
        });
    }

    private static readonly string[] HeadingMarkers = ["","# ","## ","### ","#### ","##### ","###### "];

    // Batch writers consume the very same separators and heading rules as ToMarkdown.
    internal IEnumerable<string> MarkdownParts(bool embedImages = false,bool officeHeadings = false)
    {
        long remaining = 32 * 1024 * 1024;
        void Reserve(long length)
        {
            if ((remaining -= length) < 0) throw new InvalidOperationException("Markdown output limit.");
        }

        BlockKind? previous = null;
        foreach (var block in Blocks)
        {
            if (officeHeadings && block.SheetHeading && block.Kind == BlockKind.Heading) continue;
            if (previous != null)
            {
                string separator = previous == BlockKind.ListItem && block.Kind == previous && !block.BlankBefore
                    ? "\n" : block.SeparatorAfter(previous);
                Reserve(separator.Length);
                yield return separator;
            }
            if (block.Kind == BlockKind.Heading)
            {
                int level = officeHeadings && block.WordSection ? Math.Min(6,block.HeadingLevel+1) : block.HeadingLevel;
                Reserve(HeadingMarkers[level].Length);
                yield return HeadingMarkers[level];
            }
            if (embedImages && block.ImageIndex is int index)
            {
                var image = Images[index];
                long encoded = 4 * ((image.Bytes.Length + 2L) / 3);
                Reserve(5L + block.AlternativeText.Length + "data:;base64,".Length + image.MediaType.Length + encoded);
                yield return "![";
                yield return block.AlternativeText;
                yield return "](";
                yield return image.ToDataUrl();
                yield return ")";
            }
            else
            {
                Reserve(block.Text.Length);
                yield return block.Text;
            }
            previous = block.Kind;
        }
    }

    /// <summary>Splits each section or PDF page into windows of whitespace-delimited words. Titles are metadata outside the budget.</summary>
    public IReadOnlyList<DocumentChunk> Chunk(int maxWords = 256, int overlapWords = 0)
    {
        if (maxWords < 1) throw new ArgumentOutOfRangeException(nameof(maxWords));
        if (overlapWords < 0 || overlapWords >= maxWords) throw new ArgumentOutOfRangeException(nameof(overlapWords));

        var chunks = new List<DocumentChunk>();
        var window = new StringBuilder();
        IReadOnlyList<string>? headings = null;
        int wordCount = 0, lastEnd = 0;
        var titles = new string?[6];
        int? page = null;
        long outputLength = 0;
        var markdown = MarkdownInput ? new MarkdownInline(Blocks) : null;
        foreach (var block in Blocks)
        {
            if (markdown?.Definition(block) == true) continue;
            if (page != block.PageNumber || block.Kind == BlockKind.Heading) Flush();
            page = block.PageNumber;
            if (block.Kind == BlockKind.Heading)
            {
                titles[block.HeadingLevel - 1] = block.Text;
                Array.Clear(titles, block.HeadingLevel, titles.Length - block.HeadingLevel);
                continue;
            }
            if (wordCount > 0) window.Append("\n\n");
            if (block.Kind == BlockKind.Table)
            {
                for (int i = 0; i < block.Rows.Count; i++)
                {
                    if (i > 0) window.Append('\n');
                    var row = block.Rows[i];
                    for (int j = 0; j < row.Count; j++)
                    {
                        if (j > 0) window.Append('\t');
                        Append(row[j]);
                    }
                }
            }
            else Append(block.Kind == BlockKind.Picture ? block.AlternativeText : block.Text);
        }
        Flush();
        return chunks;

        // Only the active window and its exact internal whitespace are retained.
        // Wait for the next word before emitting a full window so the final
        // overlap does not become an extra chunk at the end of a section.
        void Append(string value)
        {
            int at = 0, start = 0;
            while (at < value.Length)
            {
                while (at < value.Length && char.IsWhiteSpace(value[at])) at++;
                if (at == value.Length) break;
                if (wordCount == maxWords)
                {
                    window.Append(value,start,at-start);
                    var text = Emit();
                    if (overlapWords == 0) window.Clear();
                    else
                    {
                        int cut = 0;
                        for (int i = 0; i < maxWords-overlapWords; i++)
                        {
                            while (!char.IsWhiteSpace(text[cut])) cut++;
                            while (char.IsWhiteSpace(text[cut])) cut++;
                        }
                        window.Remove(0,cut);
                    }
                    wordCount = overlapWords;
                    start = at;
                }
                if (wordCount == 0)
                {
                    window.Clear();
                    start = at;
                }
                while (at < value.Length && !char.IsWhiteSpace(value[at])) at++;
                wordCount++;
                lastEnd = window.Length+at-start;
            }
            if (wordCount > 0) window.Append(value,start,value.Length-start);
        }

        string Emit()
        {
            outputLength += lastEnd;
            if (outputLength > 32 * 1024 * 1024 || chunks.Count >= 100_000)
                throw new InvalidOperationException("Too much chunk output. Reduce overlap or increase the window.");
            headings ??= Array.AsReadOnly(titles.OfType<string>().ToArray());
            string text = window.ToString(0,lastEnd);
            chunks.Add(new DocumentChunk(text,headings,page));
            return text;
        }

        void Flush()
        {
            if (wordCount != 0) Emit();
            headings = null;
            wordCount = 0;
            window.Clear();
        }
    }
}
