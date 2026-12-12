using System.Text;

namespace Dnet.Docling;

internal static class WordReader
{
    internal static void Read(Package file)
    {
        const string main = "word/document.xml";
        var styles = new Dictionary<string, Part>();
        foreach (var style in file.Optional("word/styles.xml").All("style"))
            styles[style.Attr("styleId")] = style;
        var numbering = file.Optional("word/numbering.xml");
        var formats = new Dictionary<string, Part>();
        var overrides = new Dictionary<string, Part>();
        var ids = new Dictionary<string, string>();
        foreach (var num in numbering.All("abstractNum"))
            foreach (var level in num.All("lvl"))
                formats[num.Attr("abstractNumId") + "/" + level.Attr("ilvl")] = level;
        foreach (var num in numbering.All("num"))
        {
            string id = num.Attr("numId");
            ids[id] = num.Child("abstractNumId")?.Attr("val") ?? "";
            foreach (var setting in num.All("lvlOverride")) overrides[id + "/" + setting.Attr("ilvl")] = setting;
        }
        var counts = new Dictionary<string, int>();
        var body = file.Xml(main).All("body").FirstOrDefault() ?? throw new InvalidDataException("Missing Word body.");
        var rel = file.Relations(main);
        var sections = body.All("sectPr").ToArray();
        int section = 0;
        int? page = body.All("br").Any(b => b.Attr("type") == "page") || body.All("pageBreakBefore").Any(Enabled) ||
            body.All("lastRenderedPageBreak").Any() || sections.Length > 0 ? 1 : null;
        foreach (string path in rel.Values.Where(p => p.StartsWith("word/header", StringComparison.Ordinal))) Extras(path, BlockKind.Header);
        Walk(body);
        RecordPages();
        Extras("word/footnotes.xml", BlockKind.Footnote);
        Extras("word/endnotes.xml", BlockKind.Footnote);
        foreach (string path in rel.Values.Where(p => p.StartsWith("word/footer", StringComparison.Ordinal))) Extras(path, BlockKind.Footer);

        void RecordPages()
        {
            if (page == null || section >= sections.Length || sections[section].Child("pgSz") is not { } size ||
                !int.TryParse(size.Attr("w"),out int width) || !int.TryParse(size.Attr("h"),out int height) ||
                width <= 0 || height <= 0) return;
            if (page > 10000) throw new InvalidDataException("Too many Word pages.");
            while (file.Pages.Count < page)
                file.Pages.Add(new(file.Pages.Count+1,width/20d,height/20d));
        }

        void Extras(string path, BlockKind kind)
        {
            foreach (var p in file.Optional(path).All("p"))
                if (!string.IsNullOrWhiteSpace(p.Text())) file.Blocks.Add(new(kind, p.Text()) { Source = path });
        }

        void Walk(Part container)
        {
            foreach (var p in container.Children)
            {
                if (p.Name == "tbl") { ReadTable(p); continue; }
                if (p.Name != "p") { Walk(p); continue; }
                var props = p.Child("pPr");
                string style = props?.Child("pStyle")?.Attr("val") ?? "";
                if (Enabled(props?.Child("pageBreakBefore")) && page != null && file.Blocks.Count > 0) page++;
                string name = style.Replace(" ", "").ToLowerInvariant();
                for (int n = 0; n < 32 && styles.TryGetValue(style, out var definition); n++)
                {
                    if (definition.Child("name") is { } display) name = display.Attr("val").Replace(" ", "").ToLowerInvariant();
                    if (name is "caption" or "title" || name.StartsWith("heading", StringComparison.Ordinal)) break;
                    if (int.TryParse(definition.Child("pPr")?.Child("outlineLvl")?.Attr("val"), out int inherited) && inherited is >= 0 and < 6)
                    { name = "heading" + (inherited + 1); break; }
                    if (definition.Child("basedOn") is not { } basis) break;
                    style = basis.Attr("val");
                    name = style.Replace(" ", "").ToLowerInvariant();
                }
                int heading = name == "title" ? 1 : name.Length == 8 && name.StartsWith("heading", StringComparison.Ordinal)
                    && name[7] is >= '1' and <= '9' ? Math.Min(6, name[7] - '0') : 0;
                if (int.TryParse(props?.Child("outlineLvl")?.Attr("val"), out int outline) && outline is >= 0 and < 6) heading = outline + 1;
                string value = InlineText(p).Trim(' ', '\n', '\t');
                var kind = heading > 0 ? BlockKind.Heading : name == "caption" ? BlockKind.Caption : BlockKind.Paragraph;
                if (props?.Child("numPr") is { } numberingProps && heading == 0 && numberingProps.Child("numId")?.Attr("val") != "0")
                {
                    string id = numberingProps.Child("numId")?.Attr("val") ?? "";
                    int depth = int.TryParse(numberingProps.Child("ilvl")?.Attr("val"), out int d) ? Math.Clamp(d, 0, 8) : 0;
                    string key = id + "/" + depth;
                    Part? Level(int n) => overrides.GetValueOrDefault(id + "/" + n)?.Child("lvl")
                        ?? formats.GetValueOrDefault(ids.GetValueOrDefault(id) + "/" + n);
                    int Start(int n) => int.TryParse(overrides.GetValueOrDefault(id + "/" + n)?.Child("startOverride")?.Attr("val")
                        ?? Level(n)?.Child("start")?.Attr("val"), out int initial) && initial is >= 0 and <= 1000000 ? initial : 1;
                    counts[key] = counts.TryGetValue(key, out int previous) ? previous + 1 : Start(depth);
                    for (int j = depth + 1; j <= 8; j++) counts.Remove(id + "/" + j);
                    string? format = Level(depth)?.Child("numFmt")?.Attr("val");
                    string marker = format is null or "bullet" ? "-" : format == "none" ? ""
                        : Level(depth)?.Child("lvlText")?.Attr("val") ?? "%" + (depth + 1) + ".";
                    if (marker.Length > 256) throw new InvalidDataException("Word number template too long.");
                    for (int n = 0; n <= depth; n++)
                        marker = marker.Replace("%" + (n + 1), Label(counts.GetValueOrDefault(id + "/" + n, Start(n)), Level(n)?.Child("numFmt")?.Attr("val")));
                    value = new string(' ', depth * 2) + marker + (marker.Length == 0 ? "" : " ") + value;
                    kind = BlockKind.ListItem;
                }
                int part = 0;
                foreach (string fragment in value.Split('\f'))
                {
                    if (part++ != 0) page = (page ?? 1) + 1;
                    if (!string.IsNullOrWhiteSpace(fragment))
                        file.Blocks.Add(new(kind, kind == BlockKind.ListItem ? fragment.TrimEnd() : fragment.Trim(), heading, page) { Source = main });
                }
                var placed = new HashSet<Part>();
                foreach (var anchor in p.All("anchor"))
                {
                    var h = anchor.Child("positionH");
                    var v = anchor.Child("positionV");
                    var extent = anchor.Child("extent");
                    foreach (var image in anchor.All("blip"))
                    {
                        if (!placed.Add(image)) continue;
                        int before = file.Blocks.Count;
                        file.Image(rel.GetValueOrDefault(image.Attr("embed")),anchor.Child("docPr")?.Attr("descr") ?? "",page);
                        if (before == file.Blocks.Count || h?.Attr("relativeFrom") != "page" || v?.Attr("relativeFrom") != "page" ||
                            !long.TryParse(h.Child("posOffset")?.Text(),out long x) || !long.TryParse(v.Child("posOffset")?.Text(),out long y) ||
                            !long.TryParse(extent?.Attr("cx"),out long width) || !long.TryParse(extent?.Attr("cy"),out long height) ||
                            width <= 0 || height <= 0) continue;
                        file.Blocks[^1] = file.Blocks[^1] with { Source = main,
                            Box = new(x/12700d,y/12700d,x/12700d+width/12700d,y/12700d+height/12700d) };
                    }
                }
                foreach (var image in p.All("blip"))
                    if (!placed.Contains(image)) file.Image(rel.GetValueOrDefault(image.Attr("embed")), p.All("docPr").FirstOrDefault()?.Attr("descr") ?? "", page);
                if (props?.Child("sectPr") is { } sectionEnd)
                {
                    RecordPages();
                    section++;
                    if (sectionEnd.Child("type")?.Attr("val") is not ("continuous" or "nextColumn")) page++;
                }
            }
        }

        string InlineText(Part p)
        {
            var value = new StringBuilder();
            foreach (var item in p.Children)
            {
                switch (item.Name)
                {
                    case "hyperlink":
                        string label = InlineText(item);
                        if (rel.TryGetValue(item.Attr("id"), out var href))
                            value.Append('[').Append(label).Append("](").Append(href).Append(')');
                        else value.Append(label);
                        break;
                    case "r":
                        var props = item.Child("rPr");
                        bool bold = Enabled(props?.Child("b")), italic = Enabled(props?.Child("i"));
                        string mark = (bold ? "**" : "") + (italic ? "*" : "");
                        foreach (var field in item.Children)
                        {
                            if (field.Name == "t") value.Append(mark).Append(field.Text()).Append(mark);
                            if (field.Name == "tab") value.Append('\t');
                            if (field.Name is "br" or "cr") value.Append(field.Attr("type") == "page" ? '\f' : '\n');
                            if (field.Name == "lastRenderedPageBreak" && (value.Length == 0 || value[^1] != '\f')) value.Append('\f');
                            if (field.Name is "footnoteReference" or "endnoteReference") value.Append("[^").Append(field.Attr("id")).Append(']');
                        }
                        break;
                    case "oMath": case "oMathPara": value.Append('$').Append(item.Text()).Append('$'); break;
                    case "ins": case "sdt": case "sdtContent": case "smartTag": value.Append(InlineText(item)); break;
                }
            }
            return value.ToString();
        }

        void ReadTable(Part table)
        {
            var rows = new List<IReadOnlyList<string>>();
            var nested = new List<Part>();
            var merges = new List<(int Row,int Column,int Height,int Width)>();
            var vertical = new Dictionary<int,int>();
            int count = 0;
            foreach (var tr in table.Children.Where(n => n.Name == "tr"))
            {
                var cells = new List<string>();
                foreach (var tc in tr.Children.Where(n => n.Name == "tc"))
                {
                    var props = tc.Child("tcPr");
                    int span = int.TryParse(props?.Child("gridSpan")?.Attr("val"), out int s) ? Math.Max(1, s) : 1;
                    if (span > 250000 - count) throw new InvalidDataException("Word cell limit.");
                    count += span;
                    string value = string.Join("\n", tc.Children.Where(n => n.Name == "p").Select(n => InlineText(n).Trim()));
                    if (props?.Child("vMerge") is { } merge && merge.Attr("val") != "restart" && rows.Count > 0 && rows[^1].Count > cells.Count)
                        value = rows[^1][cells.Count];
                    if (props?.Child("vMerge") is { } vm && vm.Attr("val") != "restart" &&
                        vertical.TryGetValue(cells.Count,out int above) && merges[above].Width == span &&
                        merges[above].Row+merges[above].Height == rows.Count)
                    {
                        var prev = merges[above];
                        merges[above] = (prev.Row,prev.Column,prev.Height+1,prev.Width);
                    }
                    else if (span > 1 || props?.Child("vMerge")?.Attr("val") == "restart")
                    {
                        if (props?.Child("vMerge") != null) vertical[cells.Count] = merges.Count;
                        merges.Add((rows.Count,cells.Count,1,span));
                    }
                    cells.Add(value);
                    for (int j = 1; j < span; j++) cells.Add("");
                    nested.AddRange(tc.Children.Where(n => n.Name == "tbl"));
                }
                if (cells.Count > 0) rows.Add(cells.AsReadOnly());
            }
            if (rows.Count > 0) file.Blocks.Add(DocumentTable.FromWord(rows,merges) with { Source = main, PageNumber = page });
            foreach (var child in nested) ReadTable(child);
        }

        static bool Enabled(Part? part) => part != null && part.Attr("val") is not ("0" or "false" or "off");
    }

    private static string Label(int number, string? format)
    {
        string text = "";
        if (format is "upperLetter" or "lowerLetter" && number > 0)
        {
            while (number > 0) { number--; text = (char)('A' + number % 26) + text; number /= 26; }
        }
        else if (format is "upperRoman" or "lowerRoman" && number is > 0 and <= 3999)
        {
            foreach (var (amount, symbol) in new (int, string)[] { (1000,"M"),(900,"CM"),(500,"D"),(400,"CD"),
                (100,"C"),(90,"XC"),(50,"L"),(40,"XL"),(10,"X"),(9,"IX"),(5,"V"),(4,"IV"),(1,"I") })
                while (number >= amount) { text += symbol; number -= amount; }
        }
        else return number.ToString(format == "decimalZero" ? "D2" : "D", System.Globalization.CultureInfo.InvariantCulture);
        return format is "lowerLetter" or "lowerRoman" ? text.ToLowerInvariant() : text;
    }
}
