using System.Globalization;

namespace Dnet.Docling;

// Sheet coordinates are in points. Keep the logical grid (including hidden
// rows and columns) independent from the visible cells used by the renderer.
internal sealed class SheetPreview(Part styles)
{
    private readonly Part[] formats = styles.All("cellXfs").FirstOrDefault()?.All("xf").ToArray() ?? [];
    private readonly Part[] fills = styles.All("fills").FirstOrDefault()?.All("fill").ToArray() ?? [];
    private readonly Part[] fonts = styles.All("fonts").FirstOrDefault()?.All("font").ToArray() ?? [];
    private readonly Part[] differential = styles.All("dxfs").FirstOrDefault()?.All("dxf").ToArray() ?? [];
    private int remaining = 20000;

    internal sealed record ChartPlacement(Part Reference,int Page,DocumentBox Box,DocumentBox Visible,int Clip);

    private static DocumentBox? ChartBox(Part anchor,double[] horizontal,double[] vertical,double scale)
    {
        double? Point(Part? marker,string key,double[] axis)
        {
            if (!int.TryParse(marker?.Child(key)?.Text(),out int i) || i < 0 || i > 4096) return null;
            long.TryParse(marker?.Child(key+"Off")?.Text(),out long offset);
            double origin = i < axis.Length ? axis[i] : axis[^1]+(i-axis.Length+1)*(key == "col" ? 48 : 15)*scale;
            return origin+offset/12700d*scale;
        }
        var from = anchor.Child("from");
        var to = anchor.Child("to");
        if (Point(from,"col",horizontal) is not double left || Point(from,"row",vertical) is not double top) return null;
        double? right = Point(to,"col",horizontal), bottom = Point(to,"row",vertical);
        if (anchor.Child("ext") is { } ext && long.TryParse(ext.Attr("cx"),out long w) && long.TryParse(ext.Attr("cy"),out long h))
            (right,bottom) = (left+w/12700d*scale,top+h/12700d*scale);
        return left >= 0 && top >= 0 && right > left && bottom > top && right-left <= 8192 && bottom-top <= 8192
            ? new(left,top,right.Value,bottom.Value) : null;
    }

    private readonly record struct Highlight(int? Background,int? Ink,bool Stop);

    private Dictionary<int,Highlight> Conditional(OfficeLayout layout,Part xml,SheetFormula formula,int rows,int columns)
    {
        var result = new Dictionary<int,Highlight>();
        var rules = xml.All("conditionalFormatting").SelectMany(group => group.All("cfRule")
            .Select(rule => (Group:group,Rule:rule))).Take(256)
            .OrderBy(item => int.TryParse(item.Rule.Attr("priority"),out int n) ? n : int.MaxValue);
        var evaluator = new SheetFormula(formula);
        int budget = 100000;
        foreach (var (group,rule) in rules)
        {
            string type = rule.Attr("type");
            if (type is not ("expression" or "cellIs" or "colorScale"))
            {
                layout.Warn("sheet-rule");
                continue;
            }
            string areas = group.Attr("sqref");
            if (areas.Length > 4096) continue;
            var targets = new HashSet<int>();
            (int Row,int Column)? origin = null;
            foreach (string area in areas.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                if (SheetFormula.Region(area) is not { } region) continue;
                origin ??= (region.Row,region.Column);
                for (int r = region.Row; r < Math.Min(rows,region.Row+region.Height); r++)
                for (int c = region.Column; c < Math.Min(columns,region.Column+region.Width); c++)
                {
                    if (--budget < 0) { layout.Warn("sheet-limit"); return result; }
                    targets.Add(r*columns+c);
                }
            }
            if (origin == null) continue;
            var style = At(differential,rule.Attr("dxfId"));
            var pattern = style?.Child("fill")?.Child("patternFill");
            int? fill = Color(pattern?.Child("bgColor")) ?? Color(pattern?.Child("fgColor"));
            int? ink = Color(style?.Child("font")?.Child("color"));
            bool stop = rule.Attr("stopIfTrue") is "1" or "true";
            var bounds = rule.All("formula").Take(2).Select(f=>f.Text().Trim()).ToArray();
            double? Number(int i) => formula.Numeric(i%columns+1,i/columns+1);
            var scale = type == "colorScale" && rule.Child("colorScale") is { } colors
                ? Scale(colors,targets.Select(Number).OfType<double>().Order().ToArray()) : null;
            foreach (int i in targets)
            {
                var old = result.GetValueOrDefault(i);
                if (old.Stop) continue;
                double? Limit(int n) => n < bounds.Length ?
                    evaluator.Rule(bounds[n],i%columns-origin.Value.Column,i/columns-origin.Value.Row) : null;
                if (type == "colorScale")
                {
                    if (scale == null || Number(i) is not double v) continue;
                    fill = scale(v);
                }
                else if (Limit(0) is not double a) { layout.Warn("sheet-rule"); continue; }
                else if (type == "expression")
                {
                    if (a == 0) continue;
                }
                else
                {
                    if (Number(i) is not double value) continue;
                    bool match = rule.Attr("operator") switch
                    {
                        "greaterThan" => value > a, "greaterThanOrEqual" => value >= a,
                        "lessThan" => value < a, "lessThanOrEqual" => value <= a,
                        "equal" => value == a, "notEqual" => value != a,
                        "between" when Limit(1) is double b => value >= a && value <= b,
                        "notBetween" when Limit(1) is double b => value < a || value > b, _ => false
                    };
                    if (!match) continue;
                }
                result[i] = new(old.Background ?? fill,old.Ink ?? ink,stop);
            }
        }
        return result;
    }

    private static Func<double,int>? Scale(Part scale,double[] values)
    {
        var stops = scale.All("cfvo").Take(4).ToArray();
        var colors = scale.All("color").Take(4).Select(Color).ToArray();
        if (values.Length == 0 || stops.Length is not (2 or 3) || colors.Length != stops.Length ||
            colors.Any(c=>c == null)) return null;
        double[] limits = new double[stops.Length];
        for (int i = 0; i < limits.Length; i++)
        {
            string kind = stops[i].Attr("type");
            if (kind == "min") limits[i] = values[0];
            else if (kind == "max") limits[i] = values[^1];
            else
            {
                if (!double.TryParse(stops[i].Attr("val"),NumberStyles.Float,CultureInfo.InvariantCulture,out double v) ||
                    !double.IsFinite(v)) return null;
                double index = Math.Clamp(v/100,0,1)*(values.Length-1);
                int lo = (int)index;
                limits[i] = kind switch
                {
                    "num" => v,
                    "percent" when v is >= 0 and <= 100 => values[0]+(values[^1]-values[0])*(v/100),
                    "percentile" when v is >= 0 and <= 100 =>
                        values[lo]+(values[(int)Math.Ceiling(index)]-values[lo])*(index-lo),
                    _ => double.NaN
                };
            }
            if (!double.IsFinite(limits[i]) || i > 0 && (limits[i] < limits[i-1] || !double.IsFinite(limits[i]-limits[i-1]))) return null;
        }
        return value =>
        {
            int k = limits.Length == 3 && value > limits[1] ? 1 : 0;
            double range = limits[k+1]-limits[k];
            double t = value <= limits[k] ? 0 : value >= limits[k+1] ? 1 : (value-limits[k])/range;
            int a = colors[k]!.Value, b = colors[k+1]!.Value;
            int Channel(int shift) => (int)Math.Round(((a>>shift)&255)*(1-t)+((b>>shift)&255)*t);
            return Channel(16)<<16 | Channel(8)<<8 | Channel(0);
        };
    }

    private static double Size(string? text,double fallback) =>
        double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double n) && n is > 0 and <= 4096 ? n : fallback;

    private static Part? At(Part[] items,string? index) =>
        int.TryParse(index,out int i) && (uint)i < items.Length ? items[i] : null;

    private static int? Color(Part? node)
    {
        string? value = node?.Attr("rgb");
        return value?.Length is 6 or 8 && int.TryParse(value[^6..],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int rgb)
            ? rgb : null;
    }

    // A band covers a half-open range of source cells. Title rows or columns, when
    // present, are painted before the range without changing the table.
    private readonly record struct Band(int Start,int End,int Titles = 0)
    {
        internal int Count => Titles+End-Start;
        internal int Index(int position) => position < Titles ? position : Start+position-Titles;
        internal double Origin(double[] axis,int index) =>
            index < Titles ? axis[index] : axis[Titles]+(axis[index]-axis[Start]);
    }

    private static List<Band>? Paginate(double[] axis,double extent,Part? breaks,
        IEnumerable<(int Start,int Length)> merges,int titles,int startAt,int stop)
    {
        int count = axis.Length-1;
        var joined = new bool[count+1];
        foreach (var (start,length) in merges)
            for (int i = start+1; i < start+length; i++) joined[i] = true;
        if (titles >= stop || joined[titles] || startAt > 0 && startAt < titles) titles = 0;
        var manual = new bool[count+1];
        if (breaks != null)
            foreach (var item in breaks.Children)
                if (item.Name == "brk" && item.Attr("man") is "1" or "true" &&
                    int.TryParse(item.Attr("id"),out int id) && id > 0 && id < count)
                    manual[id] = true;
        var result = new List<Band>();
        int first = startAt;
        while (first < stop)
        {
            int repeat = first == 0 ? 0 : titles;
            double room = extent-(axis[repeat]-axis[0]);
            int end = first;
            while (end < stop)
            {
                int next = end+1;
                while (next < stop && joined[next]) next++;
                if (axis[next]-axis[first] > room+.0001) break;
                end = next;
                if (manual[end] && end > titles) break;
            }
            if (end <= first || end <= titles || result.Count == 128) return null;
            result.Add(new(first,end,repeat));
            first = end;
        }
        return result;
    }

    private readonly record struct Area(int Top,int Left,int Bottom,int Right);

    // Defined names may be unions. A comma or escaped apostrophe in a
    // quoted sheet name belongs to the qualifier, not the range list.
    private static IEnumerable<string> Ranges(string expression)
    {
        bool quoted = false;
        int start = expression.StartsWith('=') ? 1 : 0;
        for (int i = start; i < expression.Length; i++)
        {
            if (expression[i] == '\'') quoted = !quoted;
            if (quoted || expression[i] != ',') continue;
            yield return expression[start..i].Trim();
            start = i+1;
        }
        yield return quoted ? "" : expression[start..].Trim();
    }

    private static List<Area>? PrintAreas(string expression,string? sheet,int rows,int columns)
    {
        var areas = new List<Area>();
        foreach (var range in Ranges(expression))
        {
            int bang = range.LastIndexOf('!');
            if (bang >= 0)
            {
                string name = range[..bang];
                if (name.Length >= 2 && name[0] == '\'' && name[^1] == '\'')
                    name = name[1..^1].Replace("''","'",StringComparison.Ordinal);
                if (!name.Equals(sheet,StringComparison.OrdinalIgnoreCase)) return null;
            }
            string address = range[(bang+1)..];
            if (address.Split(':') is [var first,var last])
            {
                first = first.TrimStart('$');
                last = last.TrimStart('$');
                if (first.Length == 0 || last.Length == 0) return null;
                if (first.All(char.IsAsciiLetter) && last.All(char.IsAsciiLetter)) address = first+"1:"+last+"1048576";
                if (first.All(char.IsAsciiDigit) && last.All(char.IsAsciiDigit)) address = "A"+first+":XFD"+last;
            }
            if (SheetFormula.Region(address) is not { } region || areas.Count == 128) return null;
            if (region.Row >= rows || region.Column >= columns) continue;
            areas.Add(new(region.Row,region.Column,Math.Min(rows,region.Row+region.Height),
                Math.Min(columns,region.Column+region.Width)));
        }
        return areas.Count == 0 ? null : areas;
    }

    private static (int Rows,int Columns) PrintTitles(SheetFormula formula)
    {
        if (!formula.LocalNames.TryGetValue("_xlnm.Print_Titles",out string? expression)) return default;
        int rows = 0, columns = 0;
        foreach (string range in Ranges(expression))
        {
            string axis = range[(range.LastIndexOf('!')+1)..].Trim().Replace("$","",StringComparison.Ordinal);
            if (axis.StartsWith("1:",StringComparison.Ordinal) && int.TryParse(axis.AsSpan(2),out int n) && n > 0) rows = n;
            if (axis.StartsWith("A:",StringComparison.OrdinalIgnoreCase) && axis.Length is >= 3 and <= 5 &&
                axis[2..].All(char.IsAsciiLetter) && SheetFormula.Region(axis[2..]+"1") is { } last)
                columns = last.Column+1;
        }
        return (rows,columns);
    }

    internal DocumentBlock Layout(Package file,DocumentBlock table,Part xml,SheetFormula formula,string[][] grid,int columns,
        List<(int Row,int Column,int Height,int Width)> merges,IReadOnlyList<Part> anchors,
        List<ChartPlacement> placements)
    {
        int count = grid.Length*columns;
        DocumentBlock SkipPreview()
        {
            file.Layout.Warn("sheet-limit");
            return table;
        }
        if (count is 0 or > 4096 || remaining < count || file.Pages.Count >= 128) return SkipPreview();
        remaining -= count;
        var defaults = xml.All("sheetFormatPr").FirstOrDefault();
        var x = new double[columns+1];
        var y = new double[grid.Length+1];
        Array.Fill(x,Size(defaults?.Attr("defaultColWidth"),8.43)*5.25+4);
        Array.Fill(y,Size(defaults?.Attr("defaultRowHeight"),15));
        int work = 20000;
        foreach (var col in xml.All("col"))
        {
            if (!int.TryParse(col.Attr("min"),out int start) || !int.TryParse(col.Attr("max"),out int end) || start < 1) continue;
            for (int c = start; c <= Math.Min(columns,end); c++)
            {
                if (--work < 0) return SkipPreview();
                x[c] = col.Attr("hidden") is "1" or "true" ? 0 : Size(col.Attr("width"),8.43)*5.25+4;
            }
        }
        var fixedHeight = new bool[grid.Length];
        int row = 0;
        foreach (var item in xml.All("row"))
        {
            row = int.TryParse(item.Attr("r"),out int n) ? n : row+1;
            if (row > 0 && row < y.Length)
            {
                y[row] = item.Attr("hidden") is "1" or "true" ? 0 : Size(item.Attr("ht"),y[row]);
                fixedHeight[row-1] = item.Attr("ht").Length != 0 || item.Attr("customHeight") is "1" or "true";
            }
        }
        var margins = xml.All("pageMargins").FirstOrDefault();
        var setup = xml.All("pageSetup").FirstOrDefault();
        double Margin(string key,double fallback) =>
            double.TryParse(margins?.Attr(key),NumberStyles.Float,CultureInfo.InvariantCulture,out double inches) &&
                inches is >= 0 and <= 10 ? inches*72 : fallback;
        // An explicit area uses default margins when the sheet omits them.
        // Never substitute the entire sheet for an unreadable print area.
        bool custom = formula.LocalNames.TryGetValue("_xlnm.Print_Area",out var expression);
        List<Area>? areas = custom ? PrintAreas(expression!,table.Source,grid.Length,columns)
            : [new(0,0,grid.Length,columns)];
        if (areas == null)
        {
            file.Layout.Warn("sheet-print-area");
            return table;
        }
        (double paperWidth,double paperHeight) = setup?.Attr("paperSize") switch
        {
            "1" => (612,792), "5" => (612,1008), "8" => (842,1191), _ => (595.30,841.89)
        };
        if (setup?.Attr("orientation") == "landscape") (paperWidth,paperHeight) = (paperHeight,paperWidth);
        double marginLeft = Margin("left",54), marginTop = Margin("top",54);
        double rightLimit = paperWidth-Margin("right",54), bottomLimit = paperHeight-Margin("bottom",54);
        bool print = (margins != null || custom) && marginLeft < rightLimit && marginTop < bottomLimit;
        if (custom && !print)
        {
            file.Layout.Warn("sheet-print-area");
            return table;
        }
        if (print && setup?.Attr("paperSize") is not ("1" or "5" or "8" or "9")) file.Layout.Warn("sheet-paper");
        x[0] = print ? marginLeft : 8;
        y[0] = print ? marginTop : 8;
        for (int i = 1; i < x.Length; i++) x[i] += x[i-1];
        if (x[^1] <= x[0]) return SkipPreview();

        var spans = new (int H,int W)[count];
        foreach (var (r,c,h,w) in merges)
        {
            for (int i = r; i < r+h; i++)
                for (int j = c; j < c+w; j++) spans[i*columns+j] = (-1,-1);
            spans[r*columns+c] = (h,w);
        }
        // Row heights depend on column widths and merges. Resolve them before
        // converting any cell or chart anchor to absolute page coordinates.
        var wrapped = new Dictionary<int,List<string>>();
        for (int r = 0; r < grid.Length; r++)
        {
            if (fixedHeight[r] || y[r+1] <= 0) continue;
            for (int c = 0; c < grid[r].Length; c++)
            {
                var (h,w) = spans[r*columns+c];
                if (h < 0 || h > 1 || grid[r][c].Length == 0) continue;
                double available = x[c+Math.Max(1,w)]-x[c]-4;
                if (available <= 0) continue;
                var cell = formula.Cell(c+1,r+1);
                var format = At(formats,cell?.Attr("s") is { Length: > 0 } index ? index : "0");
                if (format?.Child("alignment")?.Attr("wrapText") is not ("1" or "true")) continue;
                var font = At(fonts,format.Attr("fontId"));
                double size = Size(font?.Child("sz")?.Attr("val"),11);
                var face = file.Layout.Resolve(font?.Child("name")?.Attr("val") ?? "",font?.Child("b") != null,font?.Child("i") != null);
                var contents = face.Wrap(grid[r][c],available,size,256);
                wrapped[r*columns+c] = contents;
                y[r+1] = Math.Max(y[r+1],contents.Count*size+4);
            }
        }
        for (int i = 1; i < y.Length; i++) y[i] += y[i-1];
        if (y[^1] <= y[0]) return SkipPreview();
        bool over = setup?.Attr("pageOrder") == "overThenDown";
        var tiles = new List<(Band Row,Band Col)>();
        double printScale = 1;
        if (print)
        {
            var titles = PrintTitles(formula);
            bool fit = xml.All("pageSetUpPr").FirstOrDefault()?.Attr("fitToPage") is "1" or "true";
            var rowBreaks = fit ? null : xml.All("rowBreaks").FirstOrDefault();
            var colBreaks = fit ? null : xml.All("colBreaks").FirstOrDefault();
            List<Band>? Down(Area area,double scale) => Paginate(y,(bottomLimit-marginTop)/scale,rowBreaks,
                merges.Select(m=>(m.Row,m.Height)),titles.Rows,area.Top,area.Bottom);
            List<Band>? Across(Area area,double scale) => Paginate(x,(rightLimit-marginLeft)/scale,colBreaks,
                merges.Select(m=>(m.Column,m.Width)),titles.Columns,area.Left,area.Right);
            if (fit)
            {
                int Target(string key) => int.TryParse(setup?.Attr(key),out int n) && n >= 0 ? n : 1;
                int wide = Target("fitToWidth"), tall = Target("fitToHeight");
                // A zero target leaves that axis unconstrained. Search whole
                // percentages using the actual breaks, title strips and merges.
                int low = 10, high = 100, best = 0;
                while (low <= high)
                {
                    int mid = (low+high)/2;
                    if (areas.All(area=>Down(area,mid/100d) is { } vertical && (tall == 0 || vertical.Count <= tall) &&
                        Across(area,mid/100d) is { } horizontal && (wide == 0 || horizontal.Count <= wide)))
                    {
                        best = mid;
                        low = mid+1;
                    }
                    else high = mid-1;
                }
                if (best == 0) file.Layout.Warn("sheet-scale");
                printScale = Math.Max(10,best)/100d;
            }
            else if (int.TryParse(setup?.Attr("scale"),out int percent) && percent is >= 10 and <= 400)
                printScale = percent/100d;
            long cells = 0;
            foreach (var area in areas)
            {
                var down = Down(area,printScale);
                var across = Across(area,printScale);
                if (down == null || across == null || down.Count*across.Count+tiles.Count > 128-file.Pages.Count ||
                    (cells += (long)down.Sum(b=>b.Count)*across.Sum(b=>b.Count)) > remaining+count)
                {
                    if (custom) return SkipPreview();
                    file.Layout.Warn("sheet-pagination");
                    print = false;
                    printScale = 1;
                    for (int i = 0; i < x.Length; i++) x[i] += 8-marginLeft;
                    for (int i = 0; i < y.Length; i++) y[i] += 8-marginTop;
                    break;
                }
                for (int i = 0; i < down.Count*across.Count; i++)
                    tiles.Add((down[over ? i/across.Count : i%down.Count],across[over ? i%across.Count : i/down.Count]));
            }
            if (print)
            {
                remaining -= (int)Math.Max(0,cells-count);
                if (printScale != 1)
                {
                    for (int i = 1; i < x.Length; i++) x[i] = marginLeft+(x[i]-marginLeft)*printScale;
                    for (int i = 1; i < y.Length; i++) y[i] = marginTop+(y[i]-marginTop)*printScale;
                }
            }
        }
        if (!print) tiles.Add((new(0,grid.Length),new(0,columns)));
        if (!print && (x[^1] > 8192 || y[^1] > 8192)) return SkipPreview();
        // Resolve anchors against source cells before skipping empty tiles.
        // Repeated titles occupy space but never duplicate the chart.
        var charts = new Dictionary<int,List<(Part Anchor,DocumentBox Box,DocumentBox Visible)>>();
        double canvasWidth = print ? paperWidth : x[^1]+8, canvasHeight = print ? paperHeight : y[^1]+8;
        int fragments = 0;
        void Add(int tile,Part anchor,DocumentBox box,DocumentBox visible)
        {
            if (++fragments > 4096) throw new InvalidDataException("Too many chart fragments.");
            if (!charts.TryGetValue(tile,out var group)) charts[tile] = group = [];
            group.Add((anchor,box,visible));
        }
        foreach (var anchor in anchors)
        {
            if (ChartBox(anchor,x,y,printScale) is not { } box || anchor.Child("from") is not { } from ||
                !int.TryParse(from.Child("row")?.Text(),out int r) || !int.TryParse(from.Child("col")?.Text(),out int c)) continue;
            if (!print)
            {
                if (box.Right > 8192 || box.Bottom > 8192) { file.Layout.Warn("sheet-limit"); continue; }
                canvasWidth = Math.Max(canvasWidth,box.Right+8);
                canvasHeight = Math.Max(canvasHeight,box.Bottom+8);
                Add(0,anchor,box,box);
                continue;
            }
            double width = box.Right-box.Left, height = box.Bottom-box.Top;
            int home = custom ? 0 : tiles.FindLastIndex(t=>t.Row.Start <= r && t.Col.Start <= c);
            var (rb,cb) = tiles[home];
            if (custom || cb.End < columns && box.Right > x[cb.End]+.0001 ||
                rb.End < grid.Length && box.Bottom > y[rb.End]+.0001)
            {
                // Translate the same geometry into each page. Only the body
                // of a band receives ink, never the repeated title strip.
                for (int tile = 0; tile < tiles.Count; tile++)
                {
                    var (rowBand,colBand) = tiles[tile];
                    double x0 = x[colBand.Titles], y0 = y[rowBand.Titles];
                    double x1 = !custom && colBand.End == columns ? rightLimit : colBand.Origin(x,colBand.End);
                    double y1 = !custom && rowBand.End == grid.Length ? bottomLimit : rowBand.Origin(y,rowBand.End);
                    double px = box.Left-x[colBand.Start]+x0, py = box.Top-y[rowBand.Start]+y0;
                    var visible = new DocumentBox(Math.Max(px,x0),Math.Max(py,y0),Math.Min(px+width,x1),Math.Min(py+height,y1));
                    if (visible.Right-visible.Left <= .0001 || visible.Bottom-visible.Top <= .0001) continue;
                    Add(tile,anchor,new(px,py,px+width,py+height),visible);
                }
                continue;
            }
            // An object beyond the last populated cell has no following
            // page to continue onto. Keep that object inside the print area.
            double minX = x[cb.Titles], minY = y[rb.Titles];
            double left = box.Left-x[cb.Start]+minX, top = box.Top-y[rb.Start]+minY;
            double scale = Math.Min(1,Math.Min((rightLimit-minX)/width,(bottomLimit-minY)/height));
            if (scale <= 0) { file.Layout.Warn("sheet-chart-fit"); continue; }
            width *= scale;
            height *= scale;
            double fittedX = Math.Clamp(left,minX,Math.Max(minX,rightLimit-width));
            double fittedY = Math.Clamp(top,minY,Math.Max(minY,bottomLimit-height));
            if (scale < 1 || fittedX != left || fittedY != top) file.Layout.Warn("sheet-chart-fit");
            box = new(fittedX,fittedY,fittedX+width,fittedY+height);
            Add(home,anchor,box,box);
        }
        var conditional = Conditional(file.Layout,xml,formula,grid.Length,columns);
        bool lines = print ? xml.All("printOptions").FirstOrDefault()?.Attr("gridLines") is "1" or "true" :
            xml.All("sheetView").FirstOrDefault()?.Attr("showGridLines") is not ("0" or "false");
        int initial = file.Pages.Count;
        for (int pageIndex = 0; pageIndex < tiles.Count; pageIndex++)
        {
            var (rowBand,colBand) = tiles[pageIndex];
            var shapes = new List<DocumentShape>();
            var words = new List<DocumentWord>();
            for (int i = 0; i < rowBand.Count; i++)
            for (int j = 0; j < colBand.Count; j++)
            {
                int r = rowBand.Index(i), c = colBand.Index(j);
                var (h,w) = spans[r*columns+c];
                if (h < 0) continue;
                double left = colBand.Origin(x,c), top = rowBand.Origin(y,r);
                double right = left+(x[Math.Min(colBand.End,c+Math.Max(1,w))]-x[c]);
                double bottom = top+(y[Math.Min(rowBand.End,r+Math.Max(1,h))]-y[r]);
                if (right <= left || bottom <= top) continue;
                var cell = formula.Cell(c+1,r+1);
                var overrideStyle = conditional.GetValueOrDefault(r*columns+c);
                var format = At(formats,cell?.Attr("s") is { Length: > 0 } index ? index : "0");
                var pattern = At(fills,format?.Attr("fillId"))?.Child("patternFill");
                int? background = overrideStyle.Background ??
                    (pattern?.Attr("patternType") == "solid" ? Color(pattern.Child("fgColor")) : null);
                if (background is int fill)
                    shapes.Add(new(left,top,right,bottom,fill,0,true));
                if (lines)
                {
                    shapes.Add(new(left,top,right,top+.5,0xd4d4d4,0,true));
                    shapes.Add(new(left,top,left+.5,bottom,0xd4d4d4,0,true));
                    if (c+Math.Max(1,w) == colBand.End) shapes.Add(new(right,top,right+.5,bottom,0xd4d4d4,0,true));
                    if (r+Math.Max(1,h) == rowBand.End) shapes.Add(new(left,bottom,right,bottom+.5,0xd4d4d4,0,true));
                }
                if (c >= grid[r].Length || grid[r][c].Length == 0 || right-left <= 4*printScale) continue;
                string text = grid[r][c];
                var font = At(fonts,format?.Attr("fontId"));
                double size = Math.Min(bottom-top,Size(font?.Child("sz")?.Attr("val"),11)*printScale);
                var alignment = format?.Child("alignment");
                var style = new DocumentTextStyle(font?.Child("name")?.Attr("val") ?? "",size,overrideStyle.Ink ?? Color(font?.Child("color")) ?? 0);
                var metrics = file.Layout.Resolve(style.Font,font?.Child("b") != null,font?.Child("i") != null);
                double padding = (print && alignment?.Attr("wrapText") is not ("1" or "true") ? 1 : 2)*printScale;
                double available = right-left-2*padding;
                if (print && !custom && c == colBand.End-1 && w <= 1 && cell?.Attr("t") is "s" or "inlineStr" or "str" &&
                    alignment?.Attr("wrapText") is not ("1" or "true") &&
                    alignment?.Attr("horizontal") is null or "" or "left" or "general")
                    available = Math.Max(available,rightLimit-left-padding);
                int capacity = (int)Math.Clamp(Math.Floor((bottom-top)/size),1,256);
                var contents = alignment?.Attr("wrapText") is "1" or "true"
                    ? custom ? metrics.Wrap(text,available,size,capacity) :
                        wrapped.GetValueOrDefault(r*columns+c) ?? metrics.Wrap(text,available,size,capacity) : [text];
                double height = contents.Count*size;
                double py = alignment?.Attr("vertical") switch { "top" => top,"center" => (top+bottom-height)/2,_ => Math.Max(top,bottom-height-(print ? size*.2 : 0)) };
                foreach (string content in contents)
                {
                    var shaped = metrics.Shape(content);
                    double width = Math.Min(available,shaped == null ? metrics.Measure(content,size) : shaped.Sum(g=>g.Advance)*size);
                    double free = available-width;
                    double px = left+padding+(alignment?.Attr("horizontal") switch
                    {
                        "center" => free/2, "right" => free, "left" => 0,
                        _ => cell?.Attr("t") is "" or "n" ? free : 0
                    });
                    if (width > 0) words.Add(new(content,new(px,py,px+width,py+size)) { Style = style,
                        Glyphs = OfficeLayout.Face.Place(shaped,px,py,size,width,style.Rgb) });
                    py += size;
                }
            }
            var chartGroup = charts.GetValueOrDefault(pageIndex);
            if (words.Count == 0 && shapes.Count == 0 && chartGroup == null) continue;
            int number = file.Pages.Count+1;
            var clips = new List<DocumentClip>();
            if (chartGroup != null)
            {
                // Cell fills and grid lines precede text. The anchored drawing
                // paints above both, including on continuation pages.
                for (int i = 0; i < shapes.Count; i++)
                    shapes[i] = shapes[i] with { Paint = new DocumentPaint(0,1,"Normal",0) };
                for (int i = 0; i < words.Count; i++)
                    words[i] = words[i] with { Paint = new DocumentPaint(1,1,"Normal",0) };
                foreach (var (anchor,box,visible) in chartGroup)
                {
                    int clip = 0;
                    if (visible != box)
                    {
                        var (l,t,rr,b) = visible;
                        clips.Add(new(new([(l,t,rr,t),(rr,t,rr,b),(rr,b,l,b),(l,b,l,t)],false),0));
                        clip = clips.Count;
                    }
                    foreach (var reference in anchor.All("chart"))
                    {
                        if (placements.Count >= 4096) throw new InvalidDataException("Too many chart placements.");
                        placements.Add(new(reference,number,box,visible,clip));
                    }
                }
            }
            var page = new DocumentPage(number,canvasWidth,canvasHeight)
                { Shapes = shapes.AsReadOnly(), Clips = clips.AsReadOnly() };
            // Keep exactly one logical table for CSV, retrieval and JSON.
            // Subsequent pages only need the positioned display words.
            if (file.Pages.Count == initial)
            {
                var box = new DocumentBox(x[0],y[0],colBand.Origin(x,colBand.End),rowBand.Origin(y,rowBand.End));
                table = table with { PageNumber = number, Box = words.Count == 0 ? null : box, Words = words.AsReadOnly() };
            }
            else page = page with { ArtifactWords = words.AsReadOnly() };
            file.Pages.Add(page);
        }
        return table;
    }
}
