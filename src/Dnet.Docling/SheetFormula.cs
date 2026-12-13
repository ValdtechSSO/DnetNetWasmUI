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

    private readonly Dictionary<string,(int Col,int Row,string Formula)> shared = [];
    internal IEnumerable<KeyValuePair<(int Col,int Row),Part>> Cells => cells;

    internal SheetFormula(Part sheet,Dictionary<string,SheetFormula> workbook)
    {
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
                if (cell.Child("f") is { } f && f.Attr("t") == "shared" && f.Text() is { Length: > 0 } text &&
                    !shared.TryAdd(f.Attr("si"),(column,row,text))) throw new InvalidDataException("Duplicate shared formula.");
            }
        }
    }

    internal static (int Row,int Column,int Height,int Width) Merge(string range)
    {
        int p = 0;
        if (Address(range,ref p) is not { } a || p >= range.Length || range[p++] != ':' ||
            Address(range,ref p) is not { } b || p != range.Length || a.Col > b.Col || a.Row > b.Row)
            throw new InvalidDataException("Invalid spreadsheet merge.");
        return (a.Row-1,a.Col-1,b.Row-a.Row+1,b.Col-a.Col+1);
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

    internal double? Value(Part cell,int depth = 0)
    {
        if (cell.Attr("t") is not ("" or "n") || depth > 32 || --budget < 0) return null;
        if (computed.TryGetValue(cell,out var value)) return value;
        computed[cell] = null; // also terminates circular references
        string cached = cell.Child("v")?.Text() ?? "";
        if (cached.Length != 0)
            return computed[cell] = double.TryParse(cached,NumberStyles.Float,CultureInfo.InvariantCulture,out double n) &&
                double.IsFinite(n) ? n : null;
        if (cell.Child("f") is not { } f) return null;
        string text = f.Text();
        int dx = 0, dy = 0;
        if (f.Attr("t") == "shared" && text.Length == 0 && shared.TryGetValue(f.Attr("si"),out var basis))
        {
            int p = 0;
            if (Address(cell.Attr("r"),ref p) is not { } pos) return null;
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
                while (p < text.Length && char.IsAsciiLetter(text[p])) p++;
                int end = p;
                if (Take('(')) return Function(text[start..end].ToUpperInvariant(),depth+1);
                p = start;
                var target = Target();
                return target != null && Address(text,ref p,dx,dy) is { } address && target.cells.TryGetValue(address,out var cell)
                    ? target.Value(cell,depth+1) ?? double.NaN : double.NaN;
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
            if (name is not ("PRODUCT" or "MOD" or "SUM" or "MIN" or "MAX" or "COUNT" or "AVERAGE" or "ABS" or "ROUND")) return double.NaN;
            double product = 1, sum = 0, min = double.PositiveInfinity, max = double.NegativeInfinity, first = 0, last = 0;
            int count = 0;
            void Add(double n)
            {
                if (count++ == 0) first = n;
                last = n;
                min = Math.Min(min,n);
                max = Math.Max(max,n);
                sum += n;
                product *= n;
            }
            do
            {
                int start = p;
                var target = Target();
                if (target != null && Address(text,ref p,dx,dy) is { } a && Take(':'))
                {
                    Skip();
                    if (name is "ABS" or "ROUND" or "MOD" || Address(text,ref p,dx,dy) is not { } b || a.Row > b.Row || a.Col > b.Col)
                        return double.NaN;
                    for (int r = a.Row; r <= b.Row; r++)
                    for (int c = a.Col; c <= b.Col; c++)
                    {
                        if (--sheet.budget < 0) return double.NaN;
                        if (!target.cells.TryGetValue((c,r),out var cell)) continue;
                        if (cell.Attr("t") == "e") return double.NaN;
                        if (cell.Attr("t") is "" or "n" && (cell.Child("f") != null || cell.Child("v") != null))
                            Add(target.Value(cell,depth+1) ?? double.NaN);
                    }
                }
                else { p = start; Add(Compare(depth)); }
                if (!double.IsFinite(sum)) return double.NaN;
            } while (Take(','));
            if (!Take(')')) return double.NaN;
            return name switch
            {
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
