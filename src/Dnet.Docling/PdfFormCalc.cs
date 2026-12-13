using System.Globalization;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private Dictionary<string,string>? xfaFormulas;

    // Evaluate after all inputs have been validated. A failed calculation
    // keeps its original value, but cannot supply that stale value downstream.
    private void CalculateFields(List<object> fields,Dictionary<string,string> formulas)
    {
        var controls = new Dictionary<string,Dict>();
        foreach (var item in fields)
            if (item is Dict field && FieldText(field.Get("/T")) is string name && !controls.TryAdd(name,field))
                return;
        var evaluator = new FormCalc(controls,formulas);
        foreach (string key in formulas.Keys)
        {
            if (evaluator.TryValue(key,out decimal result))
            {
                string value = result.ToString("0.############################",CultureInfo.InvariantCulture);
                controls[key]["/V"] = FieldString(value);
                metadata["form."+key] = value;
                metadata["xfa.calculated."+key] = value;
            }
            else metadata["xfa.unresolved."+key] = "true";
        }
    }

    // Numeric subset of XFA FormCalc. No general script engine, side effects,
    // implicit code execution, external connections or access to XML nodes.
    private sealed class FormCalc(Dictionary<string,Dict> controls,Dictionary<string,string> formulas)
    {
        private readonly Dictionary<string,decimal?> cache = [];
        private int work = 100000;

        private static InvalidDataException Invalid() => new("Unsupported XFA calculation.");

        internal bool TryValue(string key,out decimal value)
        {
            try { value = Resolve(key,0); return true; }
            catch (Exception ex) when (ex is ArithmeticException or InvalidDataException)
            {
                value = 0;
                return false;
            }
        }

        private decimal Resolve(string key,int depth)
        {
            if (--work < 0 || depth > 32 || !controls.TryGetValue(key,out var control)) throw Invalid();
            if (cache.TryGetValue(key,out var known)) return known ?? throw Invalid();
            cache.Add(key,null); // visiting or failed
            decimal value;
            if (formulas.TryGetValue(key,out string? expression))
            {
                int last = key.LastIndexOf('.');
                value = new Expression(this,expression,key[..(last+1)]).Calculate(depth+1);
            }
            else
            {
                string raw = FieldText(control.Get("/V")) ?? "";
                if (control.Get("/FT") is "/Btn") value = raw == "Off" ? 0 : 1;
                else if (string.IsNullOrWhiteSpace(raw)) value = 0;
                else if (!decimal.TryParse(raw,NumberStyles.Number & ~(NumberStyles.AllowThousands | NumberStyles.AllowTrailingSign),
                    CultureInfo.InvariantCulture,out value)) throw Invalid();
            }
            cache[key] = value;
            return value;
        }

        private sealed class Expression(FormCalc owner,string text,string scope)
        {
            private int at;

            private void SkipSpaces()
            {
                while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
            }

            private bool Take(char c)
            {
                SkipSpaces();
                if (at >= text.Length || text[at] != c) return false;
                at++;
                return true;
            }

            internal decimal Calculate(int depth)
            {
                if (Take('$') && !Take('=')) throw Invalid();
                decimal result = Sum(depth);
                Take(';');
                while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
                return at == text.Length ? result : throw Invalid();
            }

            private decimal Sum(int depth)
            {
                decimal result = Product(depth);
                while (true)
                {
                    if (Take('+')) result += Product(depth);
                    else if (Take('-')) result -= Product(depth);
                    else return result;
                }
            }

            private decimal Product(int depth)
            {
                decimal result = Atom(depth);
                while (true)
                {
                    if (Take('*')) result *= Atom(depth);
                    else if (Take('/')) result /= Atom(depth);
                    else return result;
                }
            }

            private decimal Atom(int depth)
            {
                if (--owner.work < 0 || depth > 32) throw Invalid();
                if (Take('-')) return -Atom(depth+1);
                if (Take('+')) return Atom(depth+1);
                if (Take('('))
                {
                    decimal result = Sum(depth+1);
                    return Take(')') ? result : throw Invalid();
                }
                int start = at;
                while (at < text.Length && (char.IsAsciiDigit(text[at]) || text[at] == '.')) at++;
                if (at != start)
                {
                    if (!decimal.TryParse(text.AsSpan(start,at-start),NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,out decimal number)) throw Invalid();
                    return number;
                }
                string id = Identifier();
                if (Take('(')) return Function(id.ToLowerInvariant(),depth+1);
                return owner.Resolve(Path(id,false),depth+1);
            }

            private string Identifier()
            {
                int start = at;
                while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] == '_')) at++;
                return start != at ? text[start..at] : throw Invalid();
            }

            private string Path(string first,bool wildcard)
            {
                string path = "";
                while (true)
                {
                    string index = "0";
                    if (Take('['))
                    {
                        if (wildcard && Take('*')) index = "*";
                        else
                        {
                            int start = at;
                            while (at < text.Length && char.IsAsciiDigit(text[at])) at++;
                            if (at == start) throw Invalid();
                            index = text[start..at];
                        }
                        if (!Take(']')) throw Invalid();
                    }
                    path += first+"["+index+"]";
                    if (path.Length > 1024) throw Invalid();
                    if (!Take('.')) break;
                    path += ".";
                    first = Identifier();
                }
                return owner.HasControl(scope+path) || path.Contains("[*]",StringComparison.Ordinal) ? scope+path : path;
            }

            private decimal Function(string name,int depth)
            {
                if (name is not ("sum" or "avg" or "min" or "max" or "round" or "abs" or "count")) throw Invalid();
                var values = new List<decimal>();
                do
                {
                    // Wildcards are allowed only as full aggregate arguments.
                    SkipSpaces();
                    int start = at;
                    if (name is not ("round" or "abs") && at < text.Length && char.IsLetter(text[at]))
                    {
                        string path = Path(Identifier(),true);
                        if (path.Contains("[*]",StringComparison.Ordinal))
                        {
                            owner.Collect(path,depth,values);
                            continue;
                        }
                    }
                    at = start;
                    values.Add(Sum(depth));
                } while (Take(','));
                if (!Take(')') || values.Count == 0) throw Invalid();
                return name switch
                {
                    "sum" => values.Sum(),
                    "avg" => values.Average(),
                    "min" => values.Min(),
                    "max" => values.Max(),
                    "count" => values.Count,
                    "abs" when values.Count == 1 => Math.Abs(values[0]),
                    "round" when values.Count == 1 => Math.Round(values[0],MidpointRounding.AwayFromZero),
                    "round" when values.Count == 2 && values[1] is >= 0 and <= 28 && decimal.Truncate(values[1]) == values[1] =>
                        Math.Round(values[0],(int)values[1],MidpointRounding.AwayFromZero),
                    _ => throw Invalid()
                };
            }
        }

        private bool HasControl(string name) => controls.ContainsKey(name);

        private void Collect(string path,int depth,List<decimal> values)
        {
            int star = path.IndexOf("[*]",StringComparison.Ordinal);
            int before = values.Count;
            foreach (string name in controls.Keys)
            {
                if (--work < 0) throw Invalid();
                if (!name.AsSpan().StartsWith(path.AsSpan(0,star+1),StringComparison.Ordinal)) continue;
                int close = name.IndexOf(']',star+1);
                if (close > star+1 && name.AsSpan(close).SequenceEqual(path.AsSpan(star+2)))
                    values.Add(Resolve(name,depth+1));
            }
            if (values.Count == before) throw Invalid();
        }
    }
}
