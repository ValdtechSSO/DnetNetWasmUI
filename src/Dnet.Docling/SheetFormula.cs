using System.Globalization;

namespace Dnet.Docling;

// A deliberately small numeric grammar. A missing cache never causes an
// external workbook lookup. Unknown expressions remain available as text.
internal sealed class SheetFormula
{
    private readonly Dictionary<(int Col,int Row),Part> cells = [];
    private readonly Dictionary<Part,double?> computed = [];
    private int budget = 1_000_000;

    internal SheetFormula(Part sheet)
    {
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
            if (text.AsSpan(p).StartsWith("SUM(",StringComparison.OrdinalIgnoreCase))
            {
                p += 4;
                Skip();
                if (Address(text,ref p) is not { } a || !Take(':')) return double.NaN;
                Skip();
                if (Address(text,ref p) is not { } b || !Take(')') || a.Row > b.Row || a.Col > b.Col) return double.NaN;
                double total = 0;
                for (int r = a.Row; r <= b.Row; r++)
                for (int c = a.Col; c <= b.Col; c++)
                {
                    if (--sheet.budget < 0) return double.NaN;
                    if (sheet.cells.TryGetValue((c,r),out var cell) && cell.Attr("t") is "" or "n" &&
                        (cell.Child("f") != null || cell.Child("v") != null)) total += sheet.Value(cell,depth+1) ?? double.NaN;
                }
                return total;
            }
            if (p < text.Length && (char.IsAsciiLetter(text[p]) || text[p] == '$'))
                return Address(text,ref p) is { } address && sheet.cells.TryGetValue(address,out var cell)
                    ? sheet.Value(cell,depth+1) ?? double.NaN : double.NaN;
            int first = p;
            while (p < text.Length && (char.IsAsciiDigit(text[p]) || text[p] == '.')) p++;
            return double.TryParse(text.AsSpan(first,p-first),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double value)
                ? value : double.NaN;
        }
    }
}
