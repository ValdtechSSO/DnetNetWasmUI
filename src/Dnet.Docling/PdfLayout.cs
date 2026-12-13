using System.Globalization;

namespace Dnet.Docling;

internal static class PdfLayout
{
    internal static void Emit(List<PdfRun> runs, DocumentPage page, List<DocumentBlock> blocks, int first,
        List<(PdfTag Tag,DocumentBlock Block)> pictures)
    {
        long gridBudget = 4000000;
        if (pictures.Count == 0 && !runs.Any(r => r.Tag != null))
        {
            Geometry(runs,page,blocks,ref gridBudget);
            return;
        }

        // MCIDs are identifiers, not sequence numbers. /K traversal ranks
        // text and images together. The original DocumentPaint orders remain
        // attached to the words and placements for independent rasterization.
        var items = new List<(PdfTag Tag,PdfRun? Run,DocumentBlock? Picture)>();
        foreach (var run in runs)
            if (run.Tag != null) items.Add((run.Tag,run,null));
        foreach (var picture in pictures) items.Add((picture.Tag,null,picture.Block));
        var ordered = items.OrderBy(i => i.Tag.Order)
            .ThenBy(i => i.Picture?.Paint?.Order ?? i.Run?.Words.FirstOrDefault()?.Paint?.Order).ToArray();
        var logical = new List<DocumentBlock>();
        var group = new List<PdfRun>();
        for (int i = 0; i < ordered.Length;)
        {
            var item = ordered[i];
            if (item.Picture != null)
            {
                logical.Add(item.Picture);
                i++;
                continue;
            }

            var owner = item.Tag.Owner;
            var table = Table(owner);
            group.Clear();
            do
            {
                group.Add(ordered[i++].Run!);
            }
            while (i < ordered.Length && ordered[i].Run != null &&
                (table != null ? Table(ordered[i].Tag.Owner) == table :
                 ordered[i].Tag.Owner == owner && (owner.Role is not ("Document" or "Part" or "Sect" or "Div") ||
                    ordered[i].Tag == item.Tag)));

            if (table != null && TaggedTable(group,table,page.Number) is { } grid) logical.Add(grid);
            else if (table != null)
            {
                int start = logical.Count;
                Geometry(group,page,logical,ref gridBudget);
                for (int j = start; j < logical.Count; j++) logical[j] = logical[j] with { Structure = table };
            }
            else logical.Add(SemanticBlock(group,owner,page.Number));
        }

        runs.RemoveAll(r => r.Tag != null);
        Geometry(runs,page,blocks,ref gridBudget);
        if (blocks.Count == first)
        {
            blocks.AddRange(logical);
            return;
        }

        // Partial tagging: reserve geometric slots for unclaimed material.
        // Reorder only the tagged slots so an untagged column retains its
        // internal layout order, and neither stream loses content.
        var fallback = blocks.GetRange(first,blocks.Count-first);
        blocks.RemoveRange(first,fallback.Count);
        int next = 0, other = 0;
        foreach (var slot in logical.Concat(fallback).OrderBy(b => b.Box?.Top ?? double.MaxValue).ThenBy(b => b.Box?.Left))
            blocks.Add(slot.Structure != null ? logical[next++] : fallback[other++]);

        static DocumentStructureNode? Table(DocumentStructureNode node)
        {
            if (node.Role is not ("TD" or "TH" or "Table")) return null;
            for (var n = node; n != null; n = n.Parent)
                if (n.Role == "Table") return n;
            return null;
        }
    }

    private static DocumentBlock? TaggedTable(List<PdfRun> group,DocumentStructureNode table,int page)
    {
        if (group.Any(r => r.Tag!.Owner.Parent?.Role != "TR")) return null;
        var source = group.GroupBy(r => r.Tag!.Owner.Parent!).ToList();
        var rows = new List<IReadOnlyList<string>>();
        var spans = new List<(int,int,int,int)>();
        var occupied = new HashSet<(int,int)>();
        foreach (var row in source)
        {
            int y = rows.Count;
            var cells = new List<string>();
            foreach (var cell in row.GroupBy(r => r.Tag!.Owner))
            {
                while (occupied.Contains((y,cells.Count))) cells.Add("");
                int x = cells.Count, h = cell.Key.RowSpan, w = cell.Key.ColumnSpan;
                if (h > source.Count-y || w > 250000/source.Count-x) return null;
                if (h > 1 || w > 1) spans.Add((y,x,h,w));
                for (int j = y; j < y+h; j++)
                for (int i = x; i < x+w; i++)
                    if (!occupied.Add((j,i))) return null;
                cells.Add(SemanticBlock(cell.ToList(),cell.Key,page).Text);
                while (cells.Count < x+w) cells.Add("");
            }
            rows.Add(cells.AsReadOnly());
        }
        var content = SemanticBlock(group,table,page);
        return DocumentTable.FromWord(rows,spans) with
            { PageNumber = page, Structure = table, Words = content.Words, Box = content.Box };
    }

    private static DocumentBlock SemanticBlock(List<PdfRun> runs, DocumentStructureNode owner, int page)
    {
        var first = runs[0];
        int level = owner.Role switch
        {
            ['H', >= '1' and <= '6'] => owner.Role[1]-'0',
            "H" => SectionLevel(owner),
            "Title" => 1,
            _ => first.Level
        };
        BlockKind kind = owner.Role switch
        {
            "Caption" => BlockKind.Caption, "Code" => BlockKind.Code, "Formula" => BlockKind.Formula,
            "Note" => BlockKind.Footnote, "LI" => BlockKind.ListItem, "BlockQuote" => BlockKind.Quote,
            "P" => BlockKind.Paragraph,
            _ => level > 0 ? BlockKind.Heading : first.Role ?? BlockKind.Paragraph
        };
        var words = runs.SelectMany(r => r.Words).ToList();
        DocumentBox? box = words.Count == 0 ? null : new(words.Min(w => w.Box.Left),words.Min(w => w.Box.Top),
            words.Max(w => w.Box.Right),words.Max(w => w.Box.Bottom));
        var text = new System.Text.StringBuilder();
        PdfRun? previous = null;
        foreach (var run in runs)
        {
            if (run.Text.Length == 0) continue;
            if (previous != null)
            {
                bool newLine = !run.Positioned || !previous.Positioned || Math.Abs(run.Y-previous.Y) > run.Size*.32;
                double gap = run.X-previous.Box.Right;
                if (newLine && kind == BlockKind.Code) text.Append('\n');
                else if (newLine || gap < -.1*run.Size || gap > .1*run.Size || previous.TrailingSpace || run.LeadingSpace)
                    text.Append(' ');
            }
            text.Append(run.Text);
            previous = run;
        }
        return new(kind,text.ToString(),kind == BlockKind.Heading ? level : 0,page)
            { Structure = owner, Box = box, Words = words.AsReadOnly() };

        static int SectionLevel(DocumentStructureNode node)
        {
            int depth = 0;
            for (var n = node.Parent; n != null; n = n.Parent)
                if (n.Role == "Sect") depth++;
            return Math.Clamp(depth,1,6);
        }
    }

    private static void Geometry(List<PdfRun> runs, DocumentPage page, List<DocumentBlock> blocks, ref long gridBudget)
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
        var grids = ReadGrids(runs, page,ref gridBudget);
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

    // Require a closed frame. A separator can stop at an intersecting rule,
    // creating a merged cell. Reject L-shaped or disconnected rectangles.
    private static List<DocumentBlock> ReadGrids(List<PdfRun> runs, DocumentPage page,ref long work)
    {
        var tables = new List<DocumentBlock>();
        if (page.Shapes.Count < 6 || (work -= page.Shapes.Count) < 0) return tables;
        var horizontal = page.Shapes.Where(s => !s.Filled && Math.Abs(s.Y1 - s.Y2) < .5 && Math.Abs(s.X2 - s.X1) > 24)
            .Select(s => (Left: Math.Round(Math.Min(s.X1,s.X2)), Right: Math.Round(Math.Max(s.X1,s.X2)), Y: Math.Round(s.Y1))).ToArray();
        var vertical = page.Shapes.Where(s => !s.Filled && Math.Abs(s.X1 - s.X2) < .5 && Math.Abs(s.Y2 - s.Y1) > 12)
            .Select(s => (Top: Math.Round(Math.Min(s.Y1,s.Y2)), Bottom: Math.Round(Math.Max(s.Y1,s.Y2)), X: Math.Round(s.X1))).ToArray();
        var frames = vertical.GroupBy(s => (s.Top,s.Bottom))
            .Select(g => (g.Key, X: g.Select(s => s.X).Distinct().Order().ToArray()))
            .Where(g => g.X.Length is >= 2 and <= 129).ToLookup(g => (g.X[0],g.X[^1]));
        foreach (var lines in horizontal.GroupBy(s => (s.Left,s.Right)))
        {
            var borders = lines.Select(s => s.Y).ToHashSet();
            var (left,right) = lines.Key;
            foreach (var (span,_) in frames[lines.Key])
            {
                var (top,bottom) = span;
                if (!borders.Contains(top) || !borders.Contains(bottom)) continue;
                if ((work -= runs.Count + horizontal.Length + vertical.Length) < 0 || tables.Count == 128) return tables;
                var inside = runs.FindAll(r => r.X >= left && r.X < right && page.Height-r.Y > top && page.Height-r.Y < bottom);
                if (inside.Count < 3) continue;

                var h = horizontal.Where(s => s.Left >= left && s.Right <= right && s.Y > top && s.Y < bottom).ToArray();
                var v = vertical.Where(s => s.Top >= top && s.Bottom <= bottom && s.X > left && s.X < right).ToArray();
                var ys = h.Select(s => s.Y).Append(top).Append(bottom).Distinct().Order().ToArray();
                var xs = v.Select(s => s.X).Append(left).Append(right).Distinct().Order().ToArray();
                int nr = ys.Length-1, nc = xs.Length-1;
                if (nr < 2 || nc is < 2 or > 128 || (long)nr*nc > 250000) continue;
                if ((work -= (long)nr*nc + (long)nr*v.Length + (long)nc*h.Length) < 0) return tables;
                var across = new bool[nr*nc];
                var down = new bool[nr*nc];
                bool valid = true;
                foreach (var rule in h)
                {
                    int first = Array.BinarySearch(xs,rule.Left), last = Array.BinarySearch(xs,rule.Right);
                    if (first < 0 || last < 0) { valid = false; break; }
                    int row = Array.BinarySearch(ys,rule.Y);
                    for (int c = first; c < last; c++) across[row*nc+c] = true;
                }
                foreach (var rule in v)
                {
                    int first = Array.BinarySearch(ys,rule.Top), last = Array.BinarySearch(ys,rule.Bottom);
                    if (first < 0 || last < 0) { valid = false; break; }
                    int col = Array.BinarySearch(xs,rule.X);
                    for (int r = first; r < last; r++) down[r*nc+col] = true;
                }
                if (!valid) continue;
                var owner = new int[nr*nc];
                var spans = new List<(int,int,int,int)>();
                for (int i = 0; i < owner.Length && valid; i++)
                {
                    if (owner[i] != 0) continue;
                    int r = i/nc, c = i%nc, x = c+1, y = r+1;
                    while (x < nc && !down[r*nc+x]) x++;
                    while (y < nr && !across[y*nc+c]) y++;
                    if (x > c+1 || y > r+1) spans.Add((r,c,y-r,x-c));
                    for (int j = r; j < y && valid; j++)
                        for (int k = c; k < x; k++)
                        {
                            int pos = j*nc+k;
                            if (owner[pos] != 0 || (k+1 < nc && down[pos+1] != (k+1 == x)) ||
                                (j+1 < nr && across[pos+nc] != (j+1 == y))) { valid = false; break; }
                            owner[pos] = i+1;
                        }
                }
                if (!valid) continue;
                var cells = new Dictionary<int,List<string>>();
                foreach (var run in inside.OrderByDescending(r => r.Y).ThenBy(r => r.X))
                {
                    int key = owner[Band(ys,page.Height-run.Y)*nc+Band(xs,run.X)]-1;
                    if (!cells.TryGetValue(key,out var parts)) cells[key] = parts = [];
                    parts.Add(run.Text);
                }
                if (cells.Keys.Select(i => i/nc).Distinct().Count() < 2 || cells.Keys.Select(i => i%nc).Distinct().Count() < 2) continue;
                var rows = new List<IReadOnlyList<string>>();
                for (int r = 0; r < nr; r++)
                {
                    var row = new string[nc];
                    for (int c = 0; c < nc; c++) row[c] = cells.TryGetValue(r*nc+c,out var parts) ? string.Join(" ",parts) : "";
                    rows.Add(row);
                }
                tables.Add(DocumentTable.FromWord(rows,spans) with { PageNumber = page.Number, Box = new(left,top,right,bottom),
                    Words = inside.SelectMany(r => r.Words).ToList().AsReadOnly() });
                runs.RemoveAll(r => r.X >= left && r.X < right && page.Height-r.Y > top && page.Height-r.Y < bottom);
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
            // Accept right-aligned numbers and missing values. A lone label
            // needs a subsequent aligned row so prose after a table stays outside.
            if (row.Count is >= 2 and <= 32 && row.Zip(row.Skip(1),(a,b) => b.X-a.X-a.Width).All(g => g > median))
            {
                var cells = new List<IReadOnlyList<string>> { row.Select(r => r.Text).ToArray() };
                int complete = 1, numeric = 0, lastFull = 0;
                for (int j = i+1; j < lines.Count && lines[j].Count >= (row.Count == 2 ? 1 : 2) && lines[j].Count <= row.Count &&
                    lines[j-1][0].Y-lines[j][0].Y < 3*median && cells.Count*row.Count < 250000; j++)
                {
                    var values = new string[row.Count];
                    Array.Fill(values,"");
                    int column = 0;
                    foreach (var run in lines[j])
                    {
                        bool number = double.TryParse(run.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out _);
                        bool Matches(PdfRun anchor) => Math.Abs(anchor.X-run.X) <= median ||
                            number && Math.Abs(anchor.Box.Right-run.Box.Right) <= median;
                        while (column < row.Count && !Matches(row[column])) column++;
                        if (column == row.Count) { column = -1; break; }
                        values[column++] = run.Text;
                    }
                    if (column == -1) break;
                    if (lines[j].Count == row.Count)
                    {
                        complete++;
                        lastFull = cells.Count;
                        if (double.TryParse(values[^1],NumberStyles.Number,CultureInfo.InvariantCulture,out _)) numeric++;
                    }
                    cells.Add(values);
                }
                if (row.Count == 2 && lastFull+1 < cells.Count) cells.RemoveRange(lastFull+1,cells.Count-lastFull-1);
                if (row.Count == 2 ? numeric >= 2 && numeric == complete-1 : complete >= 2 && cells.Count >= 3)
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
            int level = row[0].Role != null ? 0 : row[0].Level > 0 ? row[0].Level : row[0].Size >= median * 1.65 ? 1 : row[0].Size >= median * 1.25 ? 2 : 0;
            blocks.Add(new(row[0].Role ?? (level == 0 ? BlockKind.Paragraph : BlockKind.Heading),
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
            if (b.Structure != null || b.Box == null || b.PageNumber == null || b.Text.Length > 256 || b.Kind is BlockKind.Table or BlockKind.Picture) continue;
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
