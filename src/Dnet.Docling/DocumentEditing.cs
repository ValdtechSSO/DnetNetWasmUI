namespace Dnet.Docling;

public sealed partial class DoclingDocument
{
    /// <summary>Returns a copy with corrected text. Set headingLevel to zero for a paragraph or 1–6 for a heading.
    /// The original page and block bounds survive. Changed text loses stale word coordinates.</summary>
    public DoclingDocument WithText(int index, string text, int? headingLevel = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (headingLevel is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(headingLevel));
        var b = Blocks[index];
        if (b.Kind is BlockKind.Picture or BlockKind.Table) throw new InvalidOperationException("Expected a text block.");
        var kind = headingLevel switch { null => b.Kind, 0 => BlockKind.Paragraph, _ => BlockKind.Heading };
        return Replace(index, b with { Text = text, Kind = kind, HeadingLevel = headingLevel ?? b.HeadingLevel,
            Paint = b.Paint ?? b.Words.FirstOrDefault()?.Paint,
            Words = text == b.Text ? b.Words : [], Provenance = text == b.Text ? b.Provenance : [] });
    }

    /// <summary>Replaces all rows of a table, including its header, and rebuilds its Markdown representation.</summary>
    public DoclingDocument WithTable(int index, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var b = Blocks[index];
        if (b.Kind != BlockKind.Table) throw new InvalidOperationException("Expected a table.");
        if (rows.Count == 0) throw new ArgumentException("Expected a header row.", nameof(rows));
        var copy = new List<IReadOnlyList<string>>();
        int remaining = 250000;
        foreach (var row in rows)
        {
            if (row.Count < 1 || (remaining -= row.Count) < 0 || row.Any(c => c == null))
                throw new ArgumentException("Invalid cell count or null cell.", nameof(rows));
            copy.Add(Array.AsReadOnly(row.ToArray()));
        }
        // Retain a merge on cell edits until a previously covered position
        // receives its own value. Structural edits have no position mapping.
        var spans = new List<(int,int,int,int)>();
        if (b.Rows is DocumentTable.SpannedRows merged && copy.Count == merged.Count &&
            copy.Select(r => r.Count).SequenceEqual(merged.Select(r => r.Count)))
        {
            foreach (var (r,c,h,w) in merged.Map.Values.Distinct())
            {
                bool keep = true;
                for (int y = r; y < r+h && keep; y++)
                    for (int x = c; x < c+w; x++)
                        if ((x != c || y != r) && x < copy[y].Count && copy[y][x].Length != 0 &&
                            copy[y][x] != merged[y][x]) { keep = false; break; }
                if (keep) spans.Add((r,c,h,w));
            }
        }
        var updated = DocumentTable.FromWord(copy,spans);
        return Replace(index, b with { Rows = updated.Rows, Text = updated.Text, Words = [], Provenance = [],
            Paint = b.Paint ?? b.Words.FirstOrDefault()?.Paint });
    }

    /// <summary>Moves one block to a zero-based final position in a copy and recalculates heading parents.</summary>
    public DoclingDocument MoveBlock(int index, int destination)
    {
        if ((uint)destination >= Blocks.Count) throw new ArgumentOutOfRangeException(nameof(destination));
        return Replace(index, Blocks[index], destination);
    }

    private DoclingDocument Replace(int index, DocumentBlock value, int? destination = null)
    {
        // The constructor assigns ParentIndex. Share resources but never mutate an earlier revision.
        var blocks = Blocks.Select(b => b with { ParentIndex = null }).ToList();
        if (destination is int target && target != index)
        {
            // Continuations are valid only while their original neighbours stay together.
            value = value with { WordSeparator = null };
            ClearGap(index+1);
            ClearGap(target < index ? target : target+1);
        }
        void ClearGap(int i)
        {
            if (i < blocks.Count) blocks[i] = blocks[i] with { WordSeparator = null };
        }
        blocks.RemoveAt(index);
        blocks.Insert(destination ?? index, value with { ParentIndex = null });
        return new(blocks, Pages.ToList(), Images.ToList(), new(Metadata), Bookmarks.ToList()) { Name = Name, MarkdownInput = MarkdownInput, FontAxes = FontAxes, Structure = Structure };
    }
}
