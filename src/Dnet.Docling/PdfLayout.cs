using System.Globalization;

namespace Dnet.Docling;

internal static class PdfLayout
{
    internal static void Emit(List<PdfRun> runs, DocumentPage page, List<DocumentBlock> blocks)
    {
        if (runs.Count == 0) return;
        if (runs.Any(r => !r.Positioned) || page.Height <= 0)
        {
            blocks.Add(new(BlockKind.Paragraph, string.Join("\n", runs.Select(r => r.Text)), PageNumber: page.Number));
            return;
        }
        var sizes = runs.Select(r => r.Size).Order().ToArray();
        double median = sizes[(sizes.Length - 1) / 2];
        runs.Sort((a, b) => b.Y.CompareTo(a.Y));
        // A sidebar and the main body usually have different line heights. Partition
        // them before grouping by baseline, or their occasional matches become one line.
        if (ColumnBoundary(runs, page.Width, median) is double split)
        {
            EmitLines(runs.FindAll(r => r.X < split), page, blocks, median);
            EmitLines(runs.FindAll(r => r.X >= split), page, blocks, median);
        }
        else EmitLines(runs, page, blocks, median);
    }

    private static double? ColumnBoundary(List<PdfRun> runs, double width, double size)
    {
        if (runs.Count < 8 || width <= 0) return null;
        var starts = runs.Select(r => r.X).Order().ToArray();
        double gap = Math.Max(6 * size, width * .12), boundary = 0;
        for (int i = 4; i <= starts.Length - 4; i++)
        {
            if (starts[i] < width * .27 || starts[i] > width * .75 || starts[i] - starts[i - 1] <= gap) continue;
            gap = starts[i] - starts[i - 1];
            boundary = starts[i];
        }
        if (boundary == 0) return null;

        var left = new List<double>();
        var right = new List<double>();
        int crossing = 0;
        foreach (var run in runs)
        {
            if (run.X >= boundary) right.Add(run.Y);
            else
            {
                left.Add(run.Y);
                // Advances are estimated, so tolerate occasional wide lines.
                if (run.X + run.Width > boundary - size) crossing++;
            }
        }
        if (crossing > left.Count / 10 ||
            Math.Min(left[0], right[0]) - Math.Max(left[^1], right[^1]) < size * 4) return null;

        // Synchronized rows belong to the existing table/column detector.
        int aligned = 0, j = 0;
        foreach (double y in left)
        {
            while (j < right.Count && right[j] > y + size * .32) j++;
            if (j < right.Count && Math.Abs(right[j] - y) <= size * .32) { aligned++; j++; }
        }
        return aligned * 4 >= Math.Min(left.Count, right.Count) * 3 ? null : boundary;
    }

    private static void EmitLines(List<PdfRun> runs, DocumentPage page, List<DocumentBlock> blocks, double median)
    {
        var lines = new List<List<PdfRun>>();
        foreach (var run in runs)
        {
            if (lines.Count == 0 || Math.Abs(lines[^1][0].Y - run.Y) > median * .32) lines.Add([]);
            lines[^1].Add(run);
        }
        foreach (var line in lines) line.Sort((a, b) => a.X.CompareTo(b.X));
        for (int i = 0; i < lines.Count;)
        {
            var row = lines[i];
            int end = i + 1;
            if (row.Count > 1 && row.Count <= 32 && row[1].X - row[0].X - row[0].Width > median * 2)
            {
                while (end < lines.Count && lines[end].Count == row.Count && lines[end - 1][0].Y - lines[end][0].Y < 3 * median &&
                    lines[end].Select((r, c) => Math.Abs(row[c].X - r.X)).All(delta => delta < median)) end++;
            }
            if (end - i >= 2)
            {
                var group = lines.GetRange(i, end - i);
                if (row.Count > 2 || group.Skip(1).Any(line => double.TryParse(line[^1].Text, NumberStyles.Number, CultureInfo.InvariantCulture, out _)))
                {
                    var cells = group.Select(line => (IReadOnlyList<string>)line.Select(r => r.Text).ToArray()).ToList();
                    blocks.Add(DocumentTable.FromWord(cells) with { PageNumber = page.Number, Box = Bounds(group.SelectMany(r => r)) });
                }
                else
                {
                    for (int column = 0; column < 2; column++)
                        foreach (var line in group) Line([line[column]]);
                }
                i = end;
            }
            else { Line(row); i++; }
        }

        DocumentBox Bounds(IEnumerable<PdfRun> group) => new(group.Min(r => r.X), page.Height - group.Max(r => r.Y + r.Size * .85),
            group.Max(r => r.X + r.Width), page.Height - group.Min(r => r.Y - r.Size * .15));

        void Line(List<PdfRun> row)
        {
            var words = new List<DocumentWord>();
            foreach (var run in row)
            {
                double step = run.Width / run.Text.Length;
                for (int start = 0; start < run.Text.Length;)
                {
                    if (char.IsWhiteSpace(run.Text[start])) { start++; continue; }
                    int end = start + 1;
                    while (end < run.Text.Length && !char.IsWhiteSpace(run.Text[end])) end++;
                    words.Add(new(run.Text[start..end], new(run.X + start * step, page.Height - run.Y - run.Size * .85,
                        run.X + end * step, page.Height - run.Y + run.Size * .15)));
                    start = end;
                }
            }
            int level = row[0].Size >= median * 1.65 ? 1 : row[0].Size >= median * 1.25 ? 2 : 0;
            blocks.Add(new(level == 0 ? BlockKind.Paragraph : BlockKind.Heading,
                string.Join(" ", row.Select(r => r.Text)), level, page.Number)
            { Box = Bounds(row), Words = words.AsReadOnly() });
        }
    }

    internal static void Margins(List<DocumentBlock> blocks, List<DocumentPage> pages)
    {
        if (pages.Count < 2) return;
        var seen = new Dictionary<string, int>();
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (b.Box == null || b.PageNumber == null || b.Text.Length > 256 || b.Kind is BlockKind.Table or BlockKind.Picture) continue;
            var page = pages[b.PageNumber.Value - 1];
            var role = b.Box.Top < page.Height * .07 ? BlockKind.Header : b.Box.Bottom > page.Height * .93 ? BlockKind.Footer : b.Kind;
            if (role is not (BlockKind.Header or BlockKind.Footer)) continue;
            string key = (role == BlockKind.Header ? "h" : "f") + b.Text;
            if (!seen.TryGetValue(key, out int first)) seen.Add(key, i);
            else if (blocks[first].PageNumber != b.PageNumber)
            {
                blocks[first] = blocks[first] with { Kind = role, HeadingLevel = 0 };
                blocks[i] = b with { Kind = role, HeadingLevel = 0 };
            }
        }
    }
}
