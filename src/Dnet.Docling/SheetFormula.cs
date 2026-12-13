using System.Globalization;

namespace Dnet.Docling;

// A deliberately small numeric grammar. A missing cache never causes an
// external workbook lookup. Unknown expressions remain available as text.
internal sealed class SheetFormula
{
    private readonly Dictionary<(int Col,int Row),Part> cells = [];
    private readonly Dictionary<Part,double?> computed = [];
    private int budget = 1_000_000;

    private readonly Dictionary<string,SheetFormula> workbook;
    private readonly Dictionary<string,string> globalNames;
    internal Dictionary<string,string> LocalNames { get; } = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Part,(int Col,int Row)> followers = [];

    private readonly Dictionary<string,(int Col,int Row,string Formula)> shared = [];
    internal IEnumerable<KeyValuePair<(int Col,int Row),Part>> Cells => cells;

    internal SheetFormula(Part sheet,Dictionary<string,SheetFormula> workbook,Dictionary<string,string> globalNames)
    {
        this.globalNames = globalNames;
        this.workbook = workbook;
        int row = 0;
        foreach (var line in sheet.All("row"))
        {
            row = int.TryParse(line.Attr("r"),out int r) ? r : row+1;
            int column = 0;
            foreach (var cell in line.Children.Where(c => c.Name == "c"))
            {
                string key = cell.Attr("r");
                int p = 0;
                if (key.Length == 0) column++;
                else if (Address(key,ref p) is { } address && p == key.Length) (column,row) = address;
                else throw new InvalidDataException("Invalid cell address.");
                if (column > 16384 || row is < 1 or > 1048576 || cells.Count >= 250000 || !cells.TryAdd((column,row),cell))
                    throw new InvalidDataException("Duplicate or out-of-range spreadsheet cell.");
                if (cell.Child("f") is { } f && f.Attr("t") == "shared")
                {
                    string text = f.Text();
                    if (text.Length == 0) followers[cell] = (column,row);
                    else if (!shared.TryAdd(f.Attr("si"),(column,row,text))) throw new InvalidDataException("Duplicate shared formula.");
                }
            }
        }
    }

    internal static (int Row,int Column,int Height,int Width)? Region(string range)
    {
        int p = 0;
        if (Address(range,ref p) is not { } a) return null;
        if (p == range.Length) return (a.Row-1,a.Col-1,1,1);
        if (range[p++] != ':' || Address(range,ref p) is not { } b || p != range.Length ||
            a.Col > b.Col || a.Row > b.Row) return null;
        return (a.Row-1,a.Col-1,b.Row-a.Row+1,b.Col-a.Col+1);
    }

    internal static (int Row,int Column,int Height,int Width) Merge(string range)
    {
        if (range.Contains(':') && Region(range) is { } span) return span;
        throw new InvalidDataException("Invalid spreadsheet merge.");
    }

    private static (int Col,int Row)? Address(string text,ref int p,int dx = 0,int dy = 0)
    {
        int col = 0, row = 0;
        if (p < text.Length && text[p] == '$') { p++; dx = 0; }
        while (p < text.Length && char.IsAsciiLetter(text[p]))
        {
            col = 26*col+char.ToUpperInvariant(text[p++])-'A'+1;
            if (col > 16384) return null;
        }
        if (p < text.Length && text[p] == '$') { p++; dy = 0; }
        while (p < text.Length && char.IsAsciiDigit(text[p]))
        {
            row = 10*row+text[p++]-'0';
            if (row > 1048576) return null;
        }
        return col == 0 || row == 0 || col+dx is < 1 or > 16384 || row+dy is < 1 or > 1048576
            ? null : (col+dx,row+dy);
    }

    internal Part? Cell(int column,int row) => cells.GetValueOrDefault((column,row));
    // Conditional formatting runs after the sheet has been evaluated. Never
    // spend another sheet's calculation budget on optional preview styles.
    internal double? Numeric(int column,int row)
    {
        if (Cell(column,row) is not { } cell || cell.Attr("t") is not ("" or "n")) return null;
        if (computed.TryGetValue(cell,out var value)) return value;
        return double.TryParse(cell.Child("v")?.Text(),NumberStyles.Float,CultureInfo.InvariantCulture,out double n) &&
            double.IsFinite(n) ? n : null;
    }

    // A preview can only read the current sheet's calculated values. It has
    // a separate work budget, no workbook links and never writes to the cache.
    private readonly bool preview;
    internal SheetFormula(SheetFormula source)
    {
        cells = source.cells;
        computed = source.computed;
        workbook = [];
        globalNames = [];
        preview = true;
        budget = 200000;
    }

    // Resolve only the current sheet. A print expression cannot mutate the
    // calculation cache or look up a different sheet or external workbook.
    internal SheetFormula(SheetFormula source,string name) : this(source)
    {
        workbook[name] = this;
        LocalNames = source.LocalNames;
        globalNames = source.globalNames;
    }

    internal readonly record struct Rectangle(int Left,int Top,int Right,int Bottom);
    internal Rectangle? PrintRange(string text)
    {
        if (text.Length is 0 or > 4096 || (budget -= text.Length) < 0) return null;
        var parser = new Expression(this,text,0,0);
        return parser.Reference(0) is { } area && parser.Done ? area : null;
    }

    internal double? Rule(string text,int dx,int dy)
    {
        if (text.Length is 0 or > 4096 || (budget -= text.Length) < 0) return null;
        var parser = new Expression(this,text[0] == '=' ? text[1..] : text,dx,dy);
        double value = parser.Compare(0);
        return parser.Done && double.IsFinite(value) ? value : null;
    }

    internal double? Value(Part cell,int depth = 0)
    {
        if (cell.Attr("t") is not ("" or "n" or "b") || depth > 32 || --budget < 0) return null;
        if (computed.TryGetValue(cell,out var value)) return value;
        if (preview) return double.TryParse(cell.Child("v")?.Text(),NumberStyles.Float,CultureInfo.InvariantCulture,
            out double number) && double.IsFinite(number) ? number : null;
        computed[cell] = null; // also terminates circular references
        string cached = cell.Child("v")?.Text() ?? "";
        if (cell.Attr("t") == "b" && cached is "true" or "false") return computed[cell] = cached == "true" ? 1 : 0;
        if (cached.Length != 0)
            return computed[cell] = double.TryParse(cached,NumberStyles.Float,CultureInfo.InvariantCulture,out double n) &&
                double.IsFinite(n) ? n : null;
        if (cell.Child("f") is not { } f) return null;
        string text = f.Text();
        int dx = 0, dy = 0;
        if (f.Attr("t") == "shared" && text.Length == 0 && shared.TryGetValue(f.Attr("si"),out var basis))
        {
            if (!followers.TryGetValue(cell,out var pos)) return null;
            text = basis.Formula;
            dx = pos.Col-basis.Col;
            dy = pos.Row-basis.Row;
        }
        if (text.Length is 0 or > 4096 || (budget -= text.Length) < 0) return null;
        var parser = new Expression(this,text,dx,dy);
        double result = parser.Compare(depth);
        return computed[cell] = parser.Done && double.IsFinite(result) ? result : null;
    }

    private sealed class Expression(SheetFormula sheet,string text,int dx,int dy)
    {
        private int p;
        internal bool Done { get { Skip(); return p == text.Length; } }
        private void Skip() { while (p < text.Length && text[p] == ' ') p++; }
        private bool Take(char c)
        {
            Skip();
            if (p >= text.Length || text[p] != c) return false;
            p++;
            return true;
        }

        internal double Compare(int depth)
        {
            double left = Sum(depth);
            string? op = Take('<') ? Take('=') ? "<=" : Take('>') ? "<>" : "<" :
                Take('>') ? Take('=') ? ">=" : ">" : Take('=') ? "=" : null;
            if (op == null) return left;
            double right = Sum(depth);
            if (!double.IsFinite(left) || !double.IsFinite(right)) return double.NaN;
            bool match = op switch
            {
                "<" => left < right, ">" => left > right, "<=" => left <= right, ">=" => left >= right,
                "<>" => left != right, _ => left == right
            };
            return match ? 1 : 0;
        }

        private double Sum(int depth)
        {
            double n = Product(depth);
            while (true)
                if (Take('+')) n += Product(depth);
                else if (Take('-')) n -= Product(depth);
                else return n;
        }

        private double Product(int depth)
        {
            double n = Power(depth);
            while (true)
                if (Take('*')) n *= Power(depth);
                else if (Take('/')) n /= Power(depth);
                else return n;
        }

        private double Power(int depth)
        {
            double Percent()
            {
                double n = Atom(depth);
                while (Take('%')) n /= 100;
                return n;
            }
            double result = Percent();
            while (Take('^')) result = Math.Pow(result,Percent());
            return result;
        }

        private double Atom(int depth)
        {
            if (depth > 32) return double.NaN;
            if (Take('-')) return -Atom(depth+1);
            if (Take('+')) return Atom(depth+1);
            if (Take('('))
            {
                double n = Compare(depth+1);
                return Take(')') ? n : double.NaN;
            }
            if (p < text.Length && (char.IsLetter(text[p]) || text[p] is '$' or '\'' or '_'))
            {
                int start = p;
                while (p < text.Length && (char.IsAsciiLetter(text[p]) || text[p] is '.' or '_')) p++;
                int end = p;
                if (Take('('))
                {
                    string function = text[start..end].ToUpperInvariant();
                    if (function.StartsWith("_XLFN.",StringComparison.Ordinal)) function = function[6..];
                    return Function(function,depth+1);
                }
                p = start;
                var target = Target();
                if (target == null) return double.NaN;
                int reference = p;
                if (Address(text,ref p,dx,dy) is { } address && (p == text.Length || !NameChar(text[p])))
                    return target.cells.TryGetValue(address,out var cell) ? target.Value(cell,depth+1) ?? double.NaN : double.NaN;
                p = reference;
                string name = Name();
                if (name.Equals("TRUE",StringComparison.OrdinalIgnoreCase)) return 1;
                if (name.Equals("FALSE",StringComparison.OrdinalIgnoreCase)) return 0;
                if (Definition(target,name) is not { } expression) return double.NaN;
                double n = expression.Compare(depth+1);
                return expression.Done ? n : double.NaN;
            }
            int first = p;
            while (p < text.Length && (char.IsAsciiDigit(text[p]) || text[p] == '.')) p++;
            if (p < text.Length && text[p] is 'E' or 'e')
            {
                p++;
                if (p < text.Length && text[p] is '+' or '-') p++;
                while (p < text.Length && char.IsAsciiDigit(text[p])) p++;
            }
            return double.TryParse(text.AsSpan(first,p-first),NumberStyles.Float,CultureInfo.InvariantCulture,out double value)
                ? value : double.NaN;
        }

        private static bool NameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '.';

        private string Name()
        {
            int start = p;
            while (p < text.Length && NameChar(text[p])) p++;
            return text[start..p];
        }

        private Expression? Definition(SheetFormula target,string name)
        {
            string? value = target.LocalNames.GetValueOrDefault(name) ?? target.globalNames.GetValueOrDefault(name);
            if (value == null || (target.budget -= value.Length) < 0) return null;
            // A defined name belongs to its defining scope. Never shift it
            // when a shared formula is expanded at another grid position.
            return new Expression(target,value,0,0);
        }

        // References use inclusive, one-based Excel coordinates until the
        // preview intersects them with its finite grid. No range is expanded.
        internal Rectangle? Reference(int depth,bool allowRange = true)
        {
            if (depth > 24 || --sheet.budget < 0 || Target() != sheet) return null;
            int start = p;
            Rectangle area;
            if (Address(text,ref p) is { } cell && (p == text.Length || !NameChar(text[p])))
                area = new(cell.Col,cell.Row,cell.Col,cell.Row);
            else
            {
                p = start;
                Take('$');
                string name = Name();
                if (name.Length == 0) return null;
                if (Take('('))
                {
                    if (name.StartsWith("_xlfn.",StringComparison.OrdinalIgnoreCase)) name = name[6..];
                    bool offset = name.Equals("OFFSET",StringComparison.OrdinalIgnoreCase);
                    if (!offset && !name.Equals("INDEX",StringComparison.OrdinalIgnoreCase)) return null;
                    if (Reference(depth+1) is not { } basis || !Take(',')) return null;
                    int? Integer()
                    {
                        double value = Compare(depth+1);
                        return value is >= -1048576 and <= 1048576 && value == Math.Truncate(value) ? (int)value : null;
                    }
                    if (Integer() is not int row) return null;
                    int? column = Take(',') ? Integer() : offset ? null : 1;
                    if (column is not int col) return null;
                    if (offset)
                    {
                        int? height = Take(',') ? Integer() : basis.Bottom-basis.Top+1;
                        int? width = Take(',') ? Integer() : basis.Right-basis.Left+1;
                        if (height is not > 0 || width is not > 0) return null;
                        int left = basis.Left+col, top = basis.Top+row;
                        area = new(left,top,left+width.Value-1,top+height.Value-1);
                    }
                    else
                    {
                        if (row < 0 || col < 0 || row > basis.Bottom-basis.Top+1 || col > basis.Right-basis.Left+1) return null;
                        int x = basis.Left+col-1, y = basis.Top+row-1;
                        area = new(col == 0 ? basis.Left : x,row == 0 ? basis.Top : y,
                            col == 0 ? basis.Right : x,row == 0 ? basis.Bottom : y);
                    }
                    if (!Take(')')) return null;
                }
                else if (allowRange && Take(':'))
                {
                    Take('$');
                    string last = Name();
                    if (last.Length == 0) return null;
                    string address = name.All(char.IsAsciiLetter) && last.All(char.IsAsciiLetter)
                        ? name+"1:"+last+"1048576" : "A"+name+":XFD"+last;
                    if (Region(address) is not { } span) return null;
                    return new(span.Column+1,span.Row+1,span.Column+span.Width,span.Row+span.Height);
                }
                else
                {
                    if (Definition(sheet,name) is not { } defined) return null;
                    defined.Take('=');
                    if (defined.Reference(depth+1) is not { } value || !defined.Done) return null;
                    area = value;
                }
            }
            if (area.Left < 1 || area.Top < 1 || area.Right > 16384 || area.Bottom > 1048576) return null;
            if (!allowRange || !Take(':')) return area;
            if (Reference(depth+1,false) is not { } end || end.Right < area.Left || end.Bottom < area.Top) return null;
            return new(area.Left,area.Top,end.Right,end.Bottom);
        }

        private double RangeMeasure(string name,int depth)
        {
            if (Reference(depth+1) is not { } area || !Take(')')) return double.NaN;
            if (name == "ROWS") return area.Bottom-area.Top+1;
            if (name == "COLUMNS") return area.Right-area.Left+1;
            int total = 0;
            foreach (var ((col,row),cell) in sheet.cells)
            {
                if (--sheet.budget < 0) return double.NaN;
                if (row < area.Top || row > area.Bottom || col < area.Left || col > area.Right) continue;
                if (name == "COUNTA" ? cell.Child("v") != null || cell.Child("is") != null || cell.Child("f") != null :
                    cell.Attr("t") is "" or "n" && sheet.Value(cell,depth+1) != null) total++;
            }
            return total;
        }

        private (SheetFormula Target,(int Col,int Row) Start,(int Col,int Row) End)? Range(bool named)
        {
            var target = Target();
            if (target == null) return null;
            int start = p;
            if (Address(text,ref p,dx,dy) is { } a && Take(':'))
            {
                Skip();
                return Address(text,ref p,dx,dy) is { } b ? (target,a,b) : null;
            }
            if (!named) return null;
            p = start;
            if (Definition(target,Name()) is not { } expression || expression.Range(false) is not { } range || !expression.Done)
                return null;
            return range;
        }

        private SheetFormula? Target()
        {
            Skip();
            int start = p;
            if (Take('\''))
            {
                while (p < text.Length)
                {
                    if (text[p++] != '\'') continue;
                    if (p < text.Length && text[p] == '\'') { p++; continue; }
                    string name = text[(start+1)..(p-1)].Replace("''","'");
                    return Take('!') ? sheet.workbook.GetValueOrDefault(name) : null;
                }
                return null;
            }
            while (p < text.Length && (char.IsLetterOrDigit(text[p]) || text[p] is '_' or '.')) p++;
            if (p < text.Length && text[p] == '!') return sheet.workbook.GetValueOrDefault(text[start..p++]);
            p = start;
            return sheet;
        }

        // Find argument boundaries before evaluating either branch so that
        // an unused self-reference never enters the dependency cache.
        private double Conditional(bool onError,int depth)
        {
            var args = new List<string>();
            int start = p, level = 0;
            char quote = '\0';
            for (; p < text.Length; p++)
            {
                char c = text[p];
                if (quote != 0) { if (quote == c) quote = '\0'; continue; }
                if (c is '\'' or '"') { quote = c; continue; }
                if (c == '(') level++;
                else if (c == ')' && level > 0) level--;
                else if (level == 0 && c is ',' or ')')
                {
                    if (args.Count == 3 || start == p) return double.NaN;
                    args.Add(text[start..p]);
                    start = p+1;
                    if (c != ')') continue;
                    p++;
                    if (args.Count < 2 || onError && args.Count != 2) return double.NaN;
                    double n = Eval(args[0]);
                    if (onError) return double.IsFinite(n) ? n : Eval(args[1]);
                    if (!double.IsFinite(n)) return double.NaN;
                    return n != 0 ? Eval(args[1]) : args.Count == 3 ? Eval(args[2]) : 0;
                }
            }
            return double.NaN;

            double Eval(string expression)
            {
                var nested = new Expression(sheet,expression,dx,dy);
                double result = nested.Compare(depth);
                return nested.Done ? result : double.NaN;
            }
        }

        private double Function(string name,int depth)
        {
            if (depth > 32) return double.NaN;
            if (name is "IF" or "IFERROR") return Conditional(name == "IFERROR",depth);
            if (sheet.preview && sheet.workbook.Count != 0 && name is "COUNT" or "COUNTA" or "ROWS" or "COLUMNS")
                return RangeMeasure(name,depth);
            if (name is "TRUE" or "FALSE" && Take(')')) return name == "TRUE" ? 1 : 0;
            if (name is not ("MEDIAN" or "SUMSQ" or "VAR.S" or "STDEV.S" or "VAR.P" or "STDEV.P" or "AND" or "OR" or "NOT" or "INT" or "SQRT" or "POWER" or "ROUNDUP" or "ROUNDDOWN" or
                "PRODUCT" or "MOD" or "SUM" or "MIN" or "MAX" or "COUNT" or "AVERAGE" or "ABS" or "ROUND")) return double.NaN;
            double product = 1, sum = 0, min = double.PositiveInfinity, max = double.NegativeInfinity, first = 0, last = 0;
            List<double>? sorted = name == "MEDIAN" ? [] : null;
            double mean = 0, varianceSum = 0, sumSquares = 0;
            bool all = true, any = false;
            int count = 0;
            void Add(double n)
            {
                if (count++ == 0) first = n;
                sorted?.Add(n);
                if (name == "SUMSQ") sumSquares += n*n;
                if (name is "VAR.S" or "STDEV.S" or "VAR.P" or "STDEV.P")
                {
                    double delta = n-mean;
                    mean += delta/count;
                    varianceSum += delta*(n-mean);
                }
                last = n;
                min = Math.Min(min,n);
                max = Math.Max(max,n);
                sum += n;
                product *= n;
                all &= n != 0;
                any |= n != 0;
            }
            do
            {
                int start = p;
                if (Range(true) is { } range)
                {
                    var (target,a,b) = range;
                    if (name is not ("MEDIAN" or "SUMSQ" or "VAR.S" or "STDEV.S" or "VAR.P" or "STDEV.P" or "AND" or "OR" or "SUM" or "PRODUCT" or "COUNT" or "MIN" or "MAX" or "AVERAGE") ||
                        a.Row > b.Row || a.Col > b.Col) return double.NaN;
                    for (int r = a.Row; r <= b.Row; r++)
                    for (int c = a.Col; c <= b.Col; c++)
                    {
                        if (--sheet.budget < 0) return double.NaN;
                        if (!target.cells.TryGetValue((c,r),out var cell)) continue;
                        if (cell.Attr("t") == "e") return double.NaN;
                        if ((cell.Attr("t") is "" or "n" || cell.Attr("t") == "b" && name is "AND" or "OR") && (cell.Child("f") != null || cell.Child("v") != null))
                            Add(target.Value(cell,depth+1) ?? double.NaN);
                    }
                }
                else { p = start; Add(Compare(depth)); }
                if (!double.IsFinite(sum)) return double.NaN;
            } while (Take(','));
            if (!Take(')')) return double.NaN;
            if (sorted != null && count > 0)
            {
                sorted.Sort();
                return (sorted[(count-1)/2]+sorted[count/2])/2;
            }
            return name switch
            {
                "SUMSQ" => sumSquares,
                "VAR.S" when count > 1 => varianceSum/(count-1),
                "VAR.P" when count > 0 => varianceSum/count,
                "STDEV.S" when count > 1 => Math.Sqrt(varianceSum/(count-1)),
                "STDEV.P" when count > 0 => Math.Sqrt(varianceSum/count),
                "AND" when count > 0 => all ? 1 : 0, "OR" when count > 0 => any ? 1 : 0,
                "NOT" when count == 1 => first == 0 ? 1 : 0,
                "INT" when count == 1 => Math.Floor(first),
                "SQRT" when count == 1 => Math.Sqrt(first),
                "POWER" when count == 2 => Math.Pow(first,last),
                "ROUNDUP" or "ROUNDDOWN" when count == 2 && last is >= -15 and <= 15 && last == (int)last =>
                    Math.Sign(first)*(name == "ROUNDUP" ? Math.Ceiling(Math.Abs(first)*Math.Pow(10,last)) :
                        Math.Floor(Math.Abs(first)*Math.Pow(10,last)))/Math.Pow(10,last),
                "SUM" => sum, "COUNT" => count, "AVERAGE" => sum/count,
                "MIN" => count == 0 ? 0 : min, "MAX" => count == 0 ? 0 : max,
                "PRODUCT" => count > 0 ? product : 0,
                "MOD" when count == 2 && last != 0 => first-last*Math.Floor(first/last),
                "ABS" when count == 1 => Math.Abs(first),
                "ROUND" when count == 2 && last is >= -15 and < 0 && last == (int)last =>
                    Math.Round(first/Math.Pow(10,-last),MidpointRounding.AwayFromZero)*Math.Pow(10,-last),
                "ROUND" when count == 2 && last is >= 0 and <= 15 && last == (int)last =>
                    Math.Round(first,(int)last,MidpointRounding.AwayFromZero),
                _ => double.NaN
            };
        }
    }
}
