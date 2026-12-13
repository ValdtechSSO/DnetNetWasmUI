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
    private double[] horizontal = [], vertical = [];

    internal DocumentBox? ChartBox(Part anchor)
    {
        if (horizontal.Length == 0) return null;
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

    private Dictionary<int,Part> Conditional(Part xml,SheetFormula formula,int rows,int columns)
    {
        var result = new Dictionary<int,Part>();
        if (differential.Length == 0) return result;
        var rules = xml.All("conditionalFormatting").SelectMany(group => group.All("cfRule")
            .Select(rule => (Group:group,Rule:rule))).Take(256)
            .OrderBy(item => int.TryParse(item.Rule.Attr("priority"),out int n) ? n : int.MaxValue);
        int budget = 100000;
        foreach (var (group,rule) in rules)
        {
            if (rule.Attr("type") != "cellIs" || At(differential,rule.Attr("dxfId")) is not { } style) continue;
            var bounds = rule.All("formula").Take(2).Select(f=>f.Text()).ToArray();
            if (bounds.Length == 0 || !double.TryParse(bounds[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double a)) continue;
            bool second = double.TryParse(bounds.ElementAtOrDefault(1),NumberStyles.Float,CultureInfo.InvariantCulture,out double b);
            string areas = group.Attr("sqref");
            if (areas.Length > 4096) continue;
            foreach (string area in areas.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                if (SheetFormula.Region(area) is not { } region) continue;
                for (int r = region.Row; r < Math.Min(rows,region.Row+region.Height); r++)
                for (int c = region.Column; c < Math.Min(columns,region.Column+region.Width); c++)
                {
                    if (--budget < 0) return result;
                    int index = r*columns+c;
                    if (result.ContainsKey(index) || formula.Numeric(c+1,r+1) is not double value) continue;
                    bool match = rule.Attr("operator") switch
                    {
                        "greaterThan" => value > a, "greaterThanOrEqual" => value >= a,
                        "lessThan" => value < a, "lessThanOrEqual" => value <= a,
                        "equal" => value == a, "notEqual" => value != a,
                        "between" when second => value >= a && value <= b,
                        "notBetween" when second => value < a || value > b, _ => false
                    };
                    if (!match) continue;
                    result.TryAdd(index,style);
                }
            }
        }
        return result;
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

    internal DocumentBlock Layout(Package file,DocumentBlock table,Part xml,SheetFormula formula,string[][] grid,int columns,
        List<(int Row,int Column,int Height,int Width)> merges)
    {
        horizontal = vertical = [];
        int count = grid.Length*columns;
        if (count is 0 or > 4096 || remaining < count || file.Pages.Count >= 128) return table;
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
                if (--work < 0) return table;
                x[c] = col.Attr("hidden") is "1" or "true" ? 0 : Size(col.Attr("width"),8.43)*5.25+4;
            }
        }
        int row = 0;
        foreach (var item in xml.All("row"))
        {
            row = int.TryParse(item.Attr("r"),out int n) ? n : row+1;
            if (row > 0 && row < y.Length)
                y[row] = item.Attr("hidden") is "1" or "true" ? 0 : Size(item.Attr("ht"),y[row]);
        }
        x[0] = y[0] = 8;
        for (int i = 1; i < x.Length; i++) x[i] += x[i-1];
        for (int i = 1; i < y.Length; i++) y[i] += y[i-1];
        if (x[^1] > 8192 || y[^1] > 8192 || x[^1] <= 8 || y[^1] <= 8) return table;

        var spans = new (int H,int W)[count];
        foreach (var (r,c,h,w) in merges)
        {
            for (int i = r; i < r+h; i++)
                for (int j = c; j < c+w; j++) spans[i*columns+j] = (-1,-1);
            spans[r*columns+c] = (h,w);
        }
        var conditional = Conditional(xml,formula,grid.Length,columns);
        var shapes = new List<DocumentShape>();
        var words = new List<DocumentWord>();
        bool lines = xml.All("sheetView").FirstOrDefault()?.Attr("showGridLines") is not ("0" or "false");
        for (int r = 0; r < grid.Length; r++)
        for (int c = 0; c < columns; c++)
        {
            var (h,w) = spans[r*columns+c];
            if (h < 0) continue;
            double left = x[c], top = y[r], right = x[c+Math.Max(1,w)], bottom = y[r+Math.Max(1,h)];
            if (right <= left || bottom <= top) continue;
            var cell = formula.Cell(c+1,r+1);
            var overrideStyle = conditional.GetValueOrDefault(r*columns+c);
            var highlight = overrideStyle?.Child("fill")?.Child("patternFill");
            var format = At(formats,cell?.Attr("s") ?? "0");
            var pattern = At(fills,format?.Attr("fillId"))?.Child("patternFill");
            int? background = Color(highlight?.Child("bgColor")) ?? Color(highlight?.Child("fgColor")) ??
                (pattern?.Attr("patternType") == "solid" ? Color(pattern.Child("fgColor")) : null);
            if (background is int fill)
                shapes.Add(new(left,top,right,bottom,fill,0,true));
            if (lines)
            {
                shapes.Add(new(left,top,right,top+.5,0xd4d4d4,0,true));
                shapes.Add(new(left,top,left+.5,bottom,0xd4d4d4,0,true));
                if (right == x[^1]) shapes.Add(new(right,top,right+.5,bottom,0xd4d4d4,0,true));
                if (bottom == y[^1]) shapes.Add(new(left,bottom,right,bottom+.5,0xd4d4d4,0,true));
            }
            if (c >= grid[r].Length || grid[r][c].Length == 0 || right-left <= 4) continue;
            string text = grid[r][c];
            var font = At(fonts,format?.Attr("fontId"));
            double size = Math.Min(bottom-top,Size(font?.Child("sz")?.Attr("val"),11));
            double width = Math.Min(right-left-4,text.Length*size*.52);
            double free = right-left-4-width;
            var alignment = format?.Child("alignment");
            double px = left+2+(alignment?.Attr("horizontal") switch
            {
                "center" => free/2, "right" => free, "left" => 0,
                _ => cell?.Attr("t") is "" or "n" ? free : 0
            });
            double py = alignment?.Attr("vertical") switch { "top" => top,"center" => (top+bottom-size)/2,_ => bottom-size };
            words.Add(new(text,new(px,py,px+width,py+size))
                { Style = new(font?.Child("name")?.Attr("val") ?? "",size,Color(overrideStyle?.Child("font")?.Child("color")) ?? Color(font?.Child("color")) ?? 0) });
        }
        if (words.Count == 0) return table;
        horizontal = x;
        vertical = y;
        int number = file.Pages.Count+1;
        file.Pages.Add(new(number,x[^1]+8,y[^1]+8) { Shapes = shapes.AsReadOnly() });
        return table with { PageNumber = number, Box = new(8,8,x[^1],y[^1]), Words = words.AsReadOnly() };
    }
}
