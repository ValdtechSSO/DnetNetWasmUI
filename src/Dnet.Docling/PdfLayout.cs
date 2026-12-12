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
        var grids = ReadGrids(runs, page);
        int first = blocks.Count;
        Partition(runs, 0, page.Width, 0);
        foreach (var grid in grids)
        {
            int at = blocks.FindIndex(first, b => b.Box!.Top > grid.Box!.Top);
            blocks.Insert(at == -1 ? blocks.Count : at, grid);
        }

        void Partition(List<PdfRun> region, double left, double right, int depth)
        {
            if (depth < 3 && ColumnBoundary(region, left, right - left, median) is double split)
            {
                Partition(region.FindAll(r => r.X < split), left, split, depth + 1);
                Partition(region.FindAll(r => r.X >= split), split, right, depth + 1);
            }
            else EmitLines(region, page, blocks, median);
        }
    }

    // Closed, ruled grids provide stronger evidence than aligned text. Match
    // coextensive rules only, and keep the text fallback for incomplete borders.
    private static List<DocumentBlock> ReadGrids(List<PdfRun> runs, DocumentPage page)
    {
        var tables = new List<DocumentBlock>();
        if (page.Shapes.Count < 6) return tables;
        var horizontal = page.Shapes.Where(s => !s.Filled && Math.Abs(s.Y1 - s.Y2) < .5 && Math.Abs(s.X2 - s.X1) > 24)
            .GroupBy(s => (Left: Math.Round(Math.Min(s.X1, s.X2)), Right: Math.Round(Math.Max(s.X1, s.X2))));
        var vertical = page.Shapes.Where(s => !s.Filled && Math.Abs(s.X1 - s.X2) < .5 && Math.Abs(s.Y2 - s.Y1) > 12)
            .GroupBy(s => (Top: Math.Round(Math.Min(s.Y1, s.Y2)), Bottom: Math.Round(Math.Max(s.Y1, s.Y2))))
            .Select(g => (g.Key, X: g.Select(s => Math.Round(s.X1)).Distinct().Order().ToArray()))
            .Where(g => g.X.Length is >= 3 and <= 129).ToLookup(g => (g.X[0], g.X[^1]));
        long work = 4000000;
        foreach (var lines in horizontal)
        {
            var ys = lines.Select(s => Math.Round(s.Y1)).Distinct().Order().ToArray();
            if (ys.Length < 3) continue;
            foreach (var (span, xs) in vertical[lines.Key])
            {
                if ((work -= runs.Count + ys.Length) < 0 || tables.Count == 128) return tables;
                int start = Array.BinarySearch(ys, span.Top), end = Array.BinarySearch(ys, span.Bottom);
                if (start < 0 || end - start < 2 || (end - start) * (long)(xs.Length - 1) > 250000) continue;
                var inside = runs.FindAll(r => r.X >= xs[0] && r.X < xs[^1] && page.Height - r.Y > span.Top && page.Height - r.Y < span.Bottom);
                if (inside.Count < 3) continue;
                var cells = new Dictionary<(int Row, int Col), List<string>>();
                foreach (var run in inside.OrderByDescending(r => r.Y).ThenBy(r => r.X))
                {
                    var key = (Band(ys, page.Height - run.Y), Band(xs, run.X));
                    if (!cells.TryGetValue(key, out var parts)) cells[key] = parts = [];
                    parts.Add(run.Text);
                }
                if (cells.Keys.Select(c => c.Row).Distinct().Count() < 2 || cells.Keys.Select(c => c.Col).Distinct().Count() < 2) continue;
                var rows = new List<IReadOnlyList<string>>();
                for (int r = start; r < end; r++)
                {
                    var row = new string[xs.Length - 1];
                    for (int c = 0; c < row.Length; c++) row[c] = cells.TryGetValue((r,c), out var parts) ? string.Join(" ", parts) : "";
                    rows.Add(row);
                }
                tables.Add(DocumentTable.FromWord(rows) with { PageNumber = page.Number, Box = new(xs[0], span.Top, xs[^1], span.Bottom),
                    Words = inside.SelectMany(r => r.Words).ToList().AsReadOnly() });
                runs.RemoveAll(r => r.X >= xs[0] && r.X < xs[^1] && page.Height - r.Y > span.Top && page.Height - r.Y < span.Bottom);
            }
        }
        return tables;

        static int Band(double[] edges, double value)
        {
            int i = Array.BinarySearch(edges, value);
            return i < 0 ? ~i - 1 : i;
        }
    }

    private static double? ColumnBoundary(List<PdfRun> runs, double origin, double width, double size)
    {
        if (runs.Count < 8 || width <= 0) return null;
        var starts = runs.Select(r => r.X).Order().ToArray();
        double gap = Math.Max(6 * size, width * .12), boundary = 0;
        for (int i = 4; i <= starts.Length - 4; i++)
        {
            if (starts[i] - origin < width * .27 || starts[i] - origin > width * .75 || starts[i] - starts[i - 1] <= gap) continue;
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
            // Keep sparse rows aligned with the nearest header column. Require
            // two complete rows before inferring an unruled grid.
            if (row.Count is >= 3 and <= 32 && row.Zip(row.Skip(1),(a,b) => b.X-a.X-a.Width).All(g => g > median))
            {
                var cells = new List<IReadOnlyList<string>> { row.Select(r => r.Text).ToArray() };
                int complete = 1;
                for (int j = i+1; j < lines.Count && lines[j].Count >= 2 && lines[j].Count <= row.Count &&
                    lines[j-1][0].Y-lines[j][0].Y < 3*median && cells.Count*row.Count < 250000; j++)
                {
                    var values = new string[row.Count];
                    Array.Fill(values,"");
                    int column = 0;
                    foreach (var run in lines[j])
                    {
                        while (column < row.Count && row[column].X < run.X-median) column++;
                        if (column == row.Count || Math.Abs(row[column].X-run.X) > median) { column = -1; break; }
                        values[column++] = run.Text;
                    }
                    if (column == -1) break;
                    if (lines[j].Count == row.Count) complete++;
                    cells.Add(values);
                }
                if (complete >= 2 && complete < cells.Count)
                {
                    var group = lines.GetRange(i,cells.Count).SelectMany(r => r).ToList();
                    blocks.Add(DocumentTable.FromWord(cells) with { PageNumber = page.Number, Box = Bounds(group),
                        Words = group.SelectMany(r => r.Words).ToList().AsReadOnly() });
                    i += cells.Count;
                    continue;
                }
            }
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
                    blocks.Add(DocumentTable.FromWord(cells) with { PageNumber = page.Number, Box = Bounds(group.SelectMany(r => r)),
                        Words = group.SelectMany(r => r).SelectMany(r => r.Words).ToList().AsReadOnly() });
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

        static DocumentBox Bounds(IEnumerable<PdfRun> group) => new(group.Min(r => r.Box.Left), group.Min(r => r.Box.Top),
            group.Max(r => r.Box.Right), group.Max(r => r.Box.Bottom));

        void Line(List<PdfRun> row)
        {
            var words = new List<DocumentWord>();
            foreach (var run in row) words.AddRange(run.Words);
            int level = row[0].Level > 0 ? row[0].Level : row[0].Size >= median * 1.65 ? 1 : row[0].Size >= median * 1.25 ? 2 : 0;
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
