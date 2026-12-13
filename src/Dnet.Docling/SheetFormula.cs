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

    internal SheetFormula(Part sheet,Dictionary<string,SheetFormula> workbook)
    {
        this.workbook = workbook;
        foreach (var cell in sheet.All("c"))
        {
            string key = cell.Attr("r");
            int p = 0;
            if (Address(key,ref p) is { } address && p == key.Length) cells[address] = cell;
        }
    }

    private static (int Col,int Row)? Address(string text,ref int p)
    {
        int col = 0, row = 0;
        if (p < text.Length && text[p] == '$') p++;
        while (p < text.Length && char.IsAsciiLetter(text[p]))
        {
            col = 26*col+char.ToUpperInvariant(text[p++])-'A'+1;
            if (col > 16384) return null;
        }
        if (p < text.Length && text[p] == '$') p++;
        while (p < text.Length && char.IsAsciiDigit(text[p]))
        {
            row = 10*row+text[p++]-'0';
            if (row > 1048576) return null;
        }
        return col == 0 || row == 0 ? null : (col,row);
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
        if (cell.Child("f")?.Text() is not { Length: > 0 and <= 4096 } text || (budget -= text.Length) < 0) return null;
        var parser = new Expression(this,text);
        double result = parser.Sum(depth);
        return computed[cell] = parser.Done && double.IsFinite(result) ? result : null;
    }

    private sealed class Expression(SheetFormula sheet,string text)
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

        internal double Sum(int depth)
        {
            double n = Product(depth);
            while (true)
                if (Take('+')) n += Product(depth);
                else if (Take('-')) n -= Product(depth);
                else return n;
        }

        private double Product(int depth)
        {
            double n = Atom(depth);
            while (true)
                if (Take('*')) n *= Atom(depth);
                else if (Take('/')) n /= Atom(depth);
                else return n;
        }

        private double Atom(int depth)
        {
            if (depth > 32) return double.NaN;
            if (Take('-')) return -Atom(depth+1);
            if (Take('+')) return Atom(depth+1);
            if (Take('('))
            {
                double n = Sum(depth+1);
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
                return target != null && Address(text,ref p) is { } address && target.cells.TryGetValue(address,out var cell)
                    ? target.Value(cell,depth+1) ?? double.NaN : double.NaN;
            }
            int first = p;
            while (p < text.Length && (char.IsAsciiDigit(text[p]) || text[p] == '.')) p++;
            return double.TryParse(text.AsSpan(first,p-first),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double value)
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

        private double Function(string name,int depth)
        {
            if (depth > 32 || name is not ("SUM" or "MIN" or "MAX" or "COUNT" or "AVERAGE" or "ABS" or "ROUND")) return double.NaN;
            double sum = 0, min = double.PositiveInfinity, max = double.NegativeInfinity, first = 0, last = 0;
            int count = 0;
            void Add(double n)
            {
                if (count++ == 0) first = n;
                last = n;
                min = Math.Min(min,n);
                max = Math.Max(max,n);
                sum += n;
            }
            do
            {
                int start = p;
                var target = Target();
                if (target != null && Address(text,ref p) is { } a && Take(':'))
                {
                    Skip();
                    if (name is "ABS" or "ROUND" || Address(text,ref p) is not { } b || a.Row > b.Row || a.Col > b.Col)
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
                else { p = start; Add(Sum(depth)); }
                if (!double.IsFinite(sum)) return double.NaN;
            } while (Take(','));
            if (!Take(')')) return double.NaN;
            return name switch
            {
                "SUM" => sum, "COUNT" => count, "AVERAGE" => sum/count,
                "MIN" => count == 0 ? 0 : min, "MAX" => count == 0 ? 0 : max,
                "ABS" when count == 1 => Math.Abs(first),
                "ROUND" when count == 2 && last is >= 0 and <= 15 && last == (int)last =>
                    Math.Round(first,(int)last,MidpointRounding.AwayFromZero),
                _ => double.NaN
            };
        }
    }
}
