using System.Globalization;
using System.Text;

namespace Dnet.Docling;

internal static class DocumentTable
{
    // Match the reference's pipe-table formatting for ordinary text and decimal
    // columns. Bound the rectangular expansion of ragged rows and long headers.
    public static DocumentBlock FromWord(List<IReadOnlyList<string>> rows, List<(int Row,int Column,int Height,int Width)>? spans = null)
    {
        int columns = 0;
        foreach (var row in rows) columns = Math.Max(columns, row.Count);
        if ((long)columns * rows.Count > 250_000) throw new InvalidDataException("Word table too large.");
        var widths = new int[columns];
        var numeric = new bool[columns];
        for (int c = 0; c < columns; c++)
        {
            var header = Escape(rows[0], c);
            widths[c] = header.Length + 2;
            numeric[c] = rows.Count > 1;
            for (int r = 1; r < rows.Count; r++)
            {
                string value = Escape(rows[r], c);
                widths[c] = Math.Max(widths[c], value.Length);
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) numeric[c] = false;
            }
        }

        long lineLength = 2;
        foreach (int width in widths) lineLength += width + 3;
        if (lineLength * (rows.Count + 1) > 8 * 1024 * 1024)
            throw new InvalidDataException("Expanded Word table exceeds 8 Mi characters.");

        var output = new StringBuilder((int)(lineLength * (rows.Count + 1)));
        for (int r = 0; r < rows.Count; r++)
        {
            if (r != 0) output.Append('\n');
            output.Append('|');
            for (int c = 0; c < columns; c++)
            {
                string value = Escape(rows[r], c);
                int padding = widths[c] - value.Length;
                output.Append(' ');
                if (numeric[c]) output.Append(' ', padding);
                output.Append(value);
                if (!numeric[c]) output.Append(' ', padding);
                output.Append(" |");
            }
            if (r == 0)
            {
                output.Append("\n|");
                foreach (int width in widths) output.Append('-', width + 2).Append('|');
            }
        }
        return new DocumentBlock(BlockKind.Table, output.ToString())
        {
            Rows = spans is { Count: > 0 } ? new SpannedRows(rows,columns,spans) : rows.AsReadOnly()
        };
    }

    internal sealed class SpannedRows : System.Collections.ObjectModel.ReadOnlyCollection<IReadOnlyList<string>>
    {
        internal readonly Dictionary<(int,int),(int Row,int Column,int Height,int Width)> Map = [];

        internal SpannedRows(List<IReadOnlyList<string>> rows,int columns,
            List<(int Row,int Column,int Height,int Width)> spans) : base(rows)
        {
            foreach (var span in spans)
            {
                var (r,c,h,w) = span;
                if (r < 0 || c < 0 || h <= 0 || w <= 0 || h > rows.Count-r || w > columns-c)
                    throw new InvalidDataException("Invalid cell span.");
                for (int y = r; y < r+h; y++)
                    for (int x = c; x < c+w; x++)
                        if (!Map.TryAdd((y,x),span)) throw new InvalidDataException("Overlapping merged cells.");
            }
        }
    }

    private static string Escape(IReadOnlyList<string> row, int column) => column >= row.Count ? "" :
        row[column].Replace("\\", "\\\\").Replace("|", "\\|").Replace("\n", "<br>");

    // Outer pipes are optional. Preserve the author's original Markdown.
    public static DocumentBlock? FromMarkdown(string text)
    {
        if (!text.Contains('|') || !text.Contains('\n')) return null;
        using var reader = new StringReader(text);
        var rows = new List<IReadOnlyList<string>>();
        int lineNumber = 0;
        while (reader.ReadLine() is { } source)
        {
            string line = source.Trim();
            if (line.Length == 0 || lineNumber < 2 && !line.Contains('|')) return null;
            if (line[^1] != '|' || line.EndsWith("\\|", StringComparison.Ordinal)) line += "|";
            var row = new List<string>();
            var cell = new StringBuilder();
            for (int i = line[0] == '|' ? 1 : 0; i < line.Length; i++)
            {
                if (line[i] == '\\' && i + 1 < line.Length && line[i + 1] is '|' or '\\') cell.Append(line[++i]);
                else if (line[i] == '|')
                {
                    row.Add(cell.ToString().Trim());
                    cell.Clear();
                    if ((long)row.Count * (lineNumber + 1) > 250_000) return null;
                }
                else cell.Append(line[i]);
            }
            if (cell.Length != 0 || row.Count == 0 || lineNumber == 1 && row.Count != rows[0].Count) return null;
            if (lineNumber > 1)
            {
                int columns = rows[0].Count;
                if ((long)columns*lineNumber > 250000) return null;
                if (row.Count > columns) row.RemoveRange(columns,row.Count-columns);
                while (row.Count < columns) row.Add("");
            }
            if (lineNumber++ == 1)
            {
                foreach (string marker in row)
                {
                    string rule = marker.Trim(':');
                    if (rule.Length < 1 || rule.Trim('-').Length != 0 || marker.Length-rule.Length > 2) return null;
                }
            }
            else rows.Add(row.AsReadOnly());
        }
        return lineNumber >= 2 ? new DocumentBlock(BlockKind.Table, text) { Rows = rows.AsReadOnly() } : null;
    }
}

public sealed partial record DocumentBlock
{
    /// <summary>Zero-based source Word table ordinal and number of repeated header rows in this physical fragment.</summary>
    public (int Table,int RepeatedHeaders)? WordTable { get; internal init; }

    /// <summary>For nested Word tables, zero-based enclosing table ordinal, row and column in source order.</summary>
    public (int Table,int Row,int Column)? ContainingCell { get; internal init; }
}

public sealed partial class DoclingDocument
{
    /// <summary>Returns tables in reading order, joining adjacent fragments of a Word or tagged PDF table.
    /// The original page blocks and their paint order are unchanged.</summary>
    public IEnumerable<DocumentBlock> LogicalTables()
    {
        for (int i = 0; i < Blocks.Count; i++)
        {
            var first = Blocks[i];
            if (first.Kind != BlockKind.Table) continue;
            int start = i;
            if (first.Structure?.Role == "Table" && first.PageNumber != null)
                while (i+1 < Blocks.Count && Blocks[i+1].Kind == BlockKind.Table &&
                    Blocks[i+1].Structure == first.Structure && Blocks[i+1].PageNumber == Blocks[i].PageNumber+1) i++;
            else if (first.WordTable is { } word)
                while (i+1 < Blocks.Count && Blocks[i+1].Kind == BlockKind.Table &&
                    Blocks[i+1].WordTable?.Table == word.Table) i++;
            if (start == i) { yield return first; continue; }

            var rows = new List<IReadOnlyList<string>>();
            var spans = new List<(int,int,int,int)>();
            var sources = new List<DocumentProvenance>();
            for (int index = start; index <= i; index++)
            {
                var part = Blocks[index];
                int skip = index == start ? 0 : part.WordTable?.RepeatedHeaders ?? 0;
                int offset = rows.Count-skip;
                if (part.Rows is DocumentTable.SpannedRows grid)
                    foreach (var span in grid.Map.Values.Distinct())
                        if (span.Row >= skip) spans.Add((offset+span.Row,span.Column,span.Height,span.Width));
                rows.AddRange(part.Rows.Skip(skip));
                if (part.Box is { } box && part.PageNumber is int page) sources.Add(new(page,box,0,part.Text.Length));
            }
            yield return DocumentTable.FromWord(rows,spans) with
                {
                    Structure = first.Structure, PageNumber = first.PageNumber, Provenance = sources.AsReadOnly(),
                    Source = first.Source, WordTable = first.WordTable, ContainingCell = first.ContainingCell
                };
        }
    }
}
