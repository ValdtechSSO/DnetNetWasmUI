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

    private readonly record struct Icon(string Set,int Index,bool HideValue);
    private readonly record struct Highlight(int? Background,int? Ink,bool Stop,Icon? Icon = null);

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
            if (type is not ("expression" or "cellIs" or "colorScale" or "iconSet"))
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
            var iconSet = type == "iconSet" ? rule.Child("iconSet") : null;
            var set = iconSet?.Attr("iconSet") is { Length: > 0 } attr ? attr : "3TrafficLights1";
            var thresholds = iconSet?.All("cfvo").Take(4).ToArray();
            var limits = thresholds is { Length: 3 } ? Limits(thresholds,targets.Select(Number).OfType<double>().Order().ToArray()) : null;
            if (type == "iconSet" && (limits == null || set is not ("3TrafficLights1" or "3TrafficLights2" or "3Flags" or "3Arrows" or "3ArrowsGray")))
            {
                layout.Warn("sheet-rule");
                continue;
            }
            foreach (int i in targets)
            {
                var old = result.GetValueOrDefault(i);
                if (old.Stop) continue;
                double? Limit(int n) => n < bounds.Length ?
                    evaluator.Rule(bounds[n],i%columns-origin.Value.Column,i/columns-origin.Value.Row) : null;
                if (type == "iconSet")
                {
                    if (Number(i) is not double number || old.Icon != null) continue;
                    int level = 0;
                    for (int n = 1; n <= 2; n++)
                        if (number > limits![n] || number == limits[n] && thresholds![n].Attr("gte") is not ("false" or "0")) level = n;
                    if (iconSet!.Attr("reverse") is "true" or "1") level = 2-level;
                    result[i] = old with { Icon = new Icon(set,level,iconSet.Attr("showValue") is "false" or "0"), Stop = stop };
                    continue;
                }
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
                result[i] = new(old.Background ?? fill,old.Ink ?? ink,stop,old.Icon);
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
        var limits = Limits(stops,values);
        if (limits == null) return null;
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

    private static DocumentShape Symbol(Icon icon,double x,double y,double size)
    {
        int rgb = icon.Set == "3ArrowsGray" ? 0x777777 :
            icon.Index == 0 ? 0xd63030 : icon.Index == 1 ? 0xf0ad00 : 0x33994a;
        (double X,double Y)[] points = icon.Set switch
        {
            "3Flags" => [(.1,1),(.1,0),(.95,.12),(.85,.55),(.22,.45),(.22,1)],
            "3Arrows" or "3ArrowsGray" when icon.Index == 1 => [(0,.25),(.5,.25),(.5,0),(1,.5),(.5,1),(.5,.75),(0,.75)],
            "3Arrows" or "3ArrowsGray" when icon.Index == 0 => [(.25,0),(.75,0),(.75,.5),(1,.5),(.5,1),(0,.5),(.25,.5)],
            "3Arrows" or "3ArrowsGray" => [(.25,1),(.25,.5),(0,.5),(.5,0),(1,.5),(.75,.5),(.75,1)],
            _ => Enumerable.Range(0,16).Select(i=>(.5+.5*Math.Cos(i*Math.PI/8),.5+.5*Math.Sin(i*Math.PI/8))).ToArray()
        };
        var edges = new (double,double,double,double)[points.Length];
        for (int i = 0; i < edges.Length; i++)
        {
            var a = points[i];
            var b = points[(i+1)%points.Length];
            edges[i] = (x+a.X*size,y+a.Y*size,x+b.X*size,y+b.Y*size);
        }
        return new(x,y,x+size,y+size,rgb,0,true) { Path = new(Array.AsReadOnly(edges),false) };
    }

    private static double[]? Limits(Part[] stops,double[] values)
    {
        if (values.Length == 0) return null;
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
        return limits;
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

    private readonly record struct Titles(int Start,int End)
    {
        internal int Count => End-Start;
    }

    // A band covers a half-open range of source cells. Repeated titles
    // are painted before the range without changing the logical table.
    private readonly record struct Band(int Start,int End,Titles Repeat = default)
    {
        internal int Count => Repeat.Count+End-Start;
        internal int Index(int position) => position < Repeat.Count ? Repeat.Start+position : Start+position-Repeat.Count;
        internal double BodyStart(double[] axis) => axis[0]+(axis[Repeat.End]-axis[Repeat.Start]);
        internal double Origin(double[] axis,int index) => index < Start
            ? axis[0]+(axis[index]-axis[Repeat.Start]) : BodyStart(axis)+(axis[index]-axis[Start]);
    }

    private static List<Band>? Paginate(double[] axis,double extent,Part? breaks,
        IEnumerable<(int Start,int Length)> merges,Titles titles,int startAt,int stop)
    {
        int count = axis.Length-1;
        var joined = new bool[count+1];
        foreach (var (start,length) in merges)
            for (int i = start+1; i < start+length; i++) joined[i] = true;
        if (titles.End >= stop || joined[titles.Start] || joined[titles.End] ||
            startAt > titles.Start && startAt < titles.End) titles = default;
        // A title strip must remain intact on the first page containing it.
        for (int i = titles.Start+1; i < titles.End; i++) joined[i] = true;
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
            Titles repeat = first >= titles.End ? titles : default;
            double room = extent-(axis[repeat.End]-axis[repeat.Start]);
            int end = first;
            while (end < stop)
            {
                int next = end+1;
                while (next < stop && joined[next]) next++;
                if (axis[next]-axis[first] > room+.0001) break;
                end = next;
                if (manual[end] && (end <= titles.Start || end > titles.End)) break;
            }
            if (end <= first || first == titles.Start && end == titles.End || result.Count == 128) return null;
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
        int depth = 0;
        int start = expression.StartsWith('=') ? 1 : 0;
        for (int i = start; i < expression.Length; i++)
        {
            if (expression[i] == '\'') quoted = !quoted;
            if (quoted) continue;
            if (expression[i] == '(') depth++;
            if (expression[i] == ')') depth--;
            if (depth != 0 || expression[i] != ',') continue;
            yield return expression[start..i].Trim();
            start = i+1;
        }
        yield return quoted ? "" : expression[start..].Trim();
    }

    private static List<Area>? PrintAreas(string expression,SheetFormula evaluator,int rows,int columns)
    {
        var areas = new List<Area>();
        foreach (var range in Ranges(expression))
        {
            if (evaluator.PrintRange(range) is not { } region || areas.Count == 128) return null;
            if (region.Top > rows || region.Left > columns) continue;
            areas.Add(new(region.Top-1,region.Left-1,Math.Min(rows,region.Bottom),Math.Min(columns,region.Right)));
        }
        return areas.Count == 0 ? null : areas;
    }

    private static (Titles Rows,Titles Columns) PrintTitles(SheetFormula formula)
    {
        if (!formula.LocalNames.TryGetValue("_xlnm.Print_Titles",out string? expression)) return default;
        Titles rows = default, columns = default;
        foreach (string range in Ranges(expression))
        {
            string axis = range[(range.LastIndexOf('!')+1)..].Trim().Replace("$","",StringComparison.Ordinal);
            int colon = axis.IndexOf(':');
            if (colon < 1 || colon == axis.Length-1) continue;
            string first = axis[..colon], last = axis[(colon+1)..];
            if (int.TryParse(first,out int a) && int.TryParse(last,out int b) && a > 0 && b >= a)
                rows = new(a-1,b);
            else if (first.Length <= 3 && last.Length <= 3 && first.All(char.IsAsciiLetter) && last.All(char.IsAsciiLetter) &&
                SheetFormula.Region(first+"1") is { } left && SheetFormula.Region(last+"1") is { } right && left.Column <= right.Column)
                columns = new(left.Column,right.Column+1);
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
        if (count == 0 || remaining < count || file.Pages.Count >= 128) return SkipPreview();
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
        List<Area>? areas = custom ? PrintAreas(expression!,new SheetFormula(formula,table.Source ?? ""),grid.Length,columns)
            : [new(0,0,grid.Length,columns)];
        if (areas == null)
        {
            file.Layout.Warn("sheet-print-area");
            return table;
        }
        // Only an existing CT_PageSetup supplies the paperSize default (Letter).
        // Without that element retain the preview's A4 fallback.
        string? paper = setup?.Attr("paperSize");
        (double paperWidth,double paperHeight) = paper switch
        {
            null when setup == null => (595.30,841.89),
            null or "" or "1" or "2" => (612,792), "3" or "17" => (792,1224), "4" => (1224,792),
            "5" => (612,1008), "6" => (396,612), "7" => (522,756), "8" => (842,1191),
            "11" => (419.53,595.28), "14" => (612,936), _ => (595.30,841.89)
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
        if (print && paper is not (null or "" or "1" or "2" or "3" or "4" or "5" or "6" or "7" or "8" or "9" or "11" or "14" or "17")) file.Layout.Warn("sheet-paper");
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
        var verticalWraps = new List<(int Row,int Height,double Required)>();
        for (int r = 0; r < grid.Length; r++)
        {
            if (y[r+1] <= 0) continue;
            for (int c = 0; c < grid[r].Length; c++)
            {
                var (h,w) = spans[r*columns+c];
                if (h < 0 || h <= 1 && fixedHeight[r] || grid[r][c].Length == 0) continue;
                double available = x[c+Math.Max(1,w)]-x[c]-4;
                if (available <= 0) continue;
                var cell = formula.Cell(c+1,r+1);
                var format = At(formats,cell?.Attr("s") is { Length: > 0 } index ? index : "0");
                if (format?.Child("alignment")?.Attr("wrapText") is not ("1" or "true")) continue;
                var font = At(fonts,format.Attr("fontId"));
                double size = Size(font?.Child("sz")?.Attr("val"),11);
                var face = file.Layout.Resolve(font?.Child("name")?.Attr("val") ?? "",font?.Child("b") != null,font?.Child("i") != null);
                var contents = face.Wrap(grid[r][c],available,size,256);
                double required = contents.Count*size+4;
                if (h > 1) verticalWraps.Add((r,h,required));
                else
                {
                    wrapped[r*columns+c] = contents;
                    y[r+1] = Math.Max(y[r+1],required);
                }
            }
        }
        // Resolve normal cells first. Grow only the last flexible row in a
        // merged range, preserving hidden rows and explicit heights.
        foreach (var (firstRow,height,required) in verticalWraps)
        {
            int last = -1;
            double available = 0;
            for (int i = firstRow; i < firstRow+height; i++)
            {
                available += y[i+1];
                if (!fixedHeight[i] && y[i+1] > 0) last = i;
            }
            if (last >= 0 && required > available) y[last+1] += required-available;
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
            else if (string.IsNullOrEmpty(setup?.Attr("scale")))
            {
                // An unsplittable column can exceed the printable width.
                // Preserve manual scale choices and resolve the default once
                // for the whole print job, with a visible substitution warning.
                double widest = 0;
                foreach (var area in areas)
                    for (int c = area.Left; c < area.Right; c++) widest = Math.Max(widest,x[c+1]-x[c]);
                if (widest > rightLimit-marginLeft && widest <= (rightLimit-marginLeft)*10)
                {
                    printScale = Math.Floor(100*(rightLimit-marginLeft)/widest)/100;
                    file.Layout.Warn("sheet-auto-scale");
                }
            }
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
                    double x0 = colBand.BodyStart(x), y0 = rowBand.BodyStart(y);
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
            double minX = cb.BodyStart(x), minY = rb.BodyStart(y);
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
                if (overrideStyle.Icon is { } icon)
                {
                    double extent = Math.Min(11*printScale,Math.Min(bottom-top,right-left-4*printScale));
                    shapes.Add(Symbol(icon,left+2*printScale,(top+bottom-extent)/2,extent));
                    if (icon.HideValue) continue;
                    left += extent+printScale;
                    if (right-left <= 4*printScale) { file.Layout.Warn("text-clipped"); continue; }
                }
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
