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
    private static DocumentBox? ChartBox(Part anchor,double[] horizontal,double[] vertical)
    {
        static double? Point(Part? marker,string key,double[] axis)
        {
            if (!int.TryParse(marker?.Child(key)?.Text(),out int i) || i < 0 || i > 4096) return null;
            long.TryParse(marker?.Child(key+"Off")?.Text(),out long offset);
            double origin = i < axis.Length ? axis[i] : axis[^1]+(i-axis.Length+1)*(key == "col" ? 48 : 15);
            return origin+offset/12700d;
        }
        var from = anchor.Child("from");
        var to = anchor.Child("to");
        if (Point(from,"col",horizontal) is not double left || Point(from,"row",vertical) is not double top) return null;
        double? right = Point(to,"col",horizontal), bottom = Point(to,"row",vertical);
        if (anchor.Child("ext") is { } ext && long.TryParse(ext.Attr("cx"),out long w) && long.TryParse(ext.Attr("cy"),out long h))
            (right,bottom) = (left+w/12700d,top+h/12700d);
        return left >= 0 && top >= 0 && right > left && bottom > top && right <= 8192 && bottom <= 8192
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

    // A band covers a half-open range of source cells. Title rows, when
    // present, are painted before the range without changing the table.
    private readonly record struct Band(int Start,int End,int Titles = 0)
    {
        internal int Count => Titles+End-Start;
        internal int Index(int position) => position < Titles ? position : Start+position-Titles;
        internal double Origin(double[] axis,int index) =>
            index < Titles ? axis[index] : axis[Titles]+(axis[index]-axis[Start]);
    }

    private static List<Band>? Paginate(double[] axis,double extent,Part? breaks,
        IEnumerable<(int Start,int Length)> merges,int titles = 0)
    {
        int count = axis.Length-1;
        var joined = new bool[count+1];
        foreach (var (start,length) in merges)
            for (int i = start+1; i < start+length; i++) joined[i] = true;
        if (titles >= count || joined[titles]) titles = 0;
        var manual = new bool[count+1];
        if (breaks != null)
            foreach (var item in breaks.Children)
                if (item.Name == "brk" && item.Attr("man") is "1" or "true" &&
                    int.TryParse(item.Attr("id"),out int id) && id > 0 && id < count)
                    manual[id] = true;
        var result = new List<Band>();
        int first = 0;
        while (first < count)
        {
            int repeat = first == 0 ? 0 : titles;
            double room = extent-(axis[repeat]-axis[0]);
            int end = first;
            while (end < count)
            {
                int next = end+1;
                while (joined[next]) next++;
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

    private static int TitleRows(SheetFormula formula)
    {
        if (!formula.LocalNames.TryGetValue("_xlnm.Print_Titles",out string? expression)) return 0;
        foreach (string range in expression.Split(','))
        {
            string rows = range[(range.LastIndexOf('!')+1)..].Replace("$","",StringComparison.Ordinal);
            if (rows.StartsWith("1:",StringComparison.Ordinal) && int.TryParse(rows.AsSpan(2),out int n) && n > 0) return n;
        }
        return 0;
    }

    internal DocumentBlock Layout(Package file,DocumentBlock table,Part xml,SheetFormula formula,string[][] grid,int columns,
        List<(int Row,int Column,int Height,int Width)> merges,IReadOnlyList<Part> anchors,
        Dictionary<Part,(int Page,DocumentBox Box)> placements)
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
        // A worksheet with an explicit print frame uses physical page
        // coordinates. Keep the compact grid for sheets without margins.
        (double paperWidth,double paperHeight) = setup?.Attr("paperSize") switch
        {
            "1" => (612,792), "5" => (612,1008), "8" => (842,1191), _ => (595.30,841.89)
        };
        if (setup?.Attr("orientation") == "landscape") (paperWidth,paperHeight) = (paperHeight,paperWidth);
        double marginLeft = Margin("left",54), marginTop = Margin("top",54);
        double rightLimit = paperWidth-Margin("right",54), bottomLimit = paperHeight-Margin("bottom",54);
        bool print = margins != null && marginLeft < rightLimit && marginTop < bottomLimit;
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
        List<Band> rows = [new(0,grid.Length)], cols = [new(0,columns)];
        if (print)
        {
            var down = Paginate(y,bottomLimit-marginTop,xml.All("rowBreaks").FirstOrDefault(),
                merges.Select(m=>(m.Row,m.Height)),TitleRows(formula));
            var across = Paginate(x,rightLimit-marginLeft,xml.All("colBreaks").FirstOrDefault(),
                merges.Select(m=>(m.Column,m.Width)));
            if (down == null || across == null || down.Count*across.Count > 128-file.Pages.Count ||
                (down.Sum(b=>b.Count)-grid.Length)*columns > remaining)
            {
                file.Layout.Warn("sheet-pagination");
                print = false;
                for (int i = 0; i < x.Length; i++) x[i] += 8-marginLeft;
                for (int i = 0; i < y.Length; i++) y[i] += 8-marginTop;
            }
            else
            {
                rows = down;
                cols = across;
                remaining -= (rows.Sum(b=>b.Count)-grid.Length)*columns;
            }
        }
        if (!print && (x[^1] > 8192 || y[^1] > 8192)) return SkipPreview();
        // Resolve anchors against source cells before skipping empty tiles.
        // Repeated titles occupy space but never duplicate the chart.
        var charts = new Dictionary<(Band Row,Band Col),List<(Part Anchor,DocumentBox Box)>>();
        double canvasWidth = print ? paperWidth : x[^1]+8, canvasHeight = print ? paperHeight : y[^1]+8;
        foreach (var anchor in anchors)
        {
            if (ChartBox(anchor,x,y) is not { } box || anchor.Child("from") is not { } from ||
                !int.TryParse(from.Child("row")?.Text(),out int r) || !int.TryParse(from.Child("col")?.Text(),out int c)) continue;
            var rb = rows.Last(b=>b.Start <= r);
            var cb = cols.Last(b=>b.Start <= c);
            if (print)
            {
                double left = box.Left-x[cb.Start]+marginLeft, top = box.Top-y[rb.Start]+y[rb.Titles];
                double width = box.Right-box.Left, height = box.Bottom-box.Top;
                // Keep one intact chart on its anchor page. Move an overflowing
                // edge inward, scaling proportionally only if the chart cannot fit.
                double scale = Math.Min(1,Math.Min((rightLimit-marginLeft)/width,(bottomLimit-y[rb.Titles])/height));
                if (scale <= 0) { file.Layout.Warn("sheet-chart-fit"); continue; }
                width *= scale;
                height *= scale;
                double px = Math.Clamp(left,marginLeft,Math.Max(marginLeft,rightLimit-width));
                double py = Math.Clamp(top,y[rb.Titles],Math.Max(y[rb.Titles],bottomLimit-height));
                if (scale < 1 || px != left || py != top) file.Layout.Warn("sheet-chart-fit");
                box = new(px,py,px+width,py+height);
            }
            else
            {
                canvasWidth = Math.Max(canvasWidth,box.Right+8);
                canvasHeight = Math.Max(canvasHeight,box.Bottom+8);
            }
            if (!charts.TryGetValue((rb,cb),out var group)) charts[(rb,cb)] = group = [];
            group.Add((anchor,box));
        }
        var conditional = Conditional(file.Layout,xml,formula,grid.Length,columns);
        bool lines = print ? xml.All("printOptions").FirstOrDefault()?.Attr("gridLines") is "1" or "true" :
            xml.All("sheetView").FirstOrDefault()?.Attr("showGridLines") is not ("0" or "false");
        bool over = setup?.Attr("pageOrder") == "overThenDown";
        int initial = file.Pages.Count;
        for (int pageIndex = 0; pageIndex < rows.Count*cols.Count; pageIndex++)
        {
            var rowBand = rows[over ? pageIndex/cols.Count : pageIndex%rows.Count];
            var colBand = cols[over ? pageIndex%cols.Count : pageIndex/rows.Count];
            var shapes = new List<DocumentShape>();
            var words = new List<DocumentWord>();
            for (int i = 0; i < rowBand.Count; i++)
            for (int c = colBand.Start; c < colBand.End; c++)
            {
                int r = rowBand.Index(i);
                var (h,w) = spans[r*columns+c];
                if (h < 0) continue;
                double left = colBand.Origin(x,c), top = rowBand.Origin(y,r);
                double right = left+(x[c+Math.Max(1,w)]-x[c]), bottom = top+(y[r+Math.Max(1,h)]-y[r]);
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
                if (c >= grid[r].Length || grid[r][c].Length == 0 || right-left <= 4) continue;
                string text = grid[r][c];
                var font = At(fonts,format?.Attr("fontId"));
                double size = Math.Min(bottom-top,Size(font?.Child("sz")?.Attr("val"),11));
                var alignment = format?.Child("alignment");
                var style = new DocumentTextStyle(font?.Child("name")?.Attr("val") ?? "",size,overrideStyle.Ink ?? Color(font?.Child("color")) ?? 0);
                var metrics = file.Layout.Resolve(style.Font,font?.Child("b") != null,font?.Child("i") != null);
                double padding = print && alignment?.Attr("wrapText") is not ("1" or "true") ? 1 : 2;
                double available = right-left-2*padding;
                if (print && c == colBand.End-1 && w <= 1 && cell?.Attr("t") is "s" or "inlineStr" or "str" &&
                    alignment?.Attr("wrapText") is not ("1" or "true") &&
                    alignment?.Attr("horizontal") is null or "" or "left" or "general")
                    available = Math.Max(available,rightLimit-left-padding);
                int capacity = (int)Math.Clamp(Math.Floor((bottom-top)/size),1,256);
                var contents = alignment?.Attr("wrapText") is "1" or "true"
                    ? wrapped.GetValueOrDefault(r*columns+c) ?? metrics.Wrap(text,available,size,capacity) : [text];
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
            var chartGroup = charts.GetValueOrDefault((rowBand,colBand));
            if (words.Count == 0 && shapes.Count == 0 && chartGroup == null) continue;
            int number = file.Pages.Count+1;
            if (chartGroup != null)
            {
                // Cell fills and grid lines precede text. The anchored drawing
                // paints above both, including on continuation pages.
                for (int i = 0; i < shapes.Count; i++)
                    shapes[i] = shapes[i] with { Paint = new DocumentPaint(0,1,"Normal",0) };
                for (int i = 0; i < words.Count; i++)
                    words[i] = words[i] with { Paint = new DocumentPaint(1,1,"Normal",0) };
                foreach (var (anchor,box) in chartGroup)
                    foreach (var reference in anchor.All("chart")) placements[reference] = (number,box);
            }
            var page = new DocumentPage(number,canvasWidth,canvasHeight)
                { Shapes = shapes.AsReadOnly() };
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
