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
            if (evaluator.TryValue(key,out string value))
            {
                controls[key]["/V"] = FieldString(value);
                metadata["form."+key] = value;
                metadata["xfa.calculated."+key] = value;
            }
            else metadata["xfa.unresolved."+key] = "true";
        }
    }

    // Bounded subset of XFA FormCalc. No general script engine, side effects,
    // implicit code execution, external connections or access to XML nodes.
    private sealed class FormCalc(Dictionary<string,Dict> controls,Dictionary<string,string> formulas)
    {
        private readonly Dictionary<string,Value?> cache = [];
        private int work = 100000;

        private static InvalidDataException Invalid() => new("Unsupported XFA calculation.");

        private int outputBudget = 1_000_000;
        private readonly record struct Value(decimal Amount,string? Literal = null)
        {
            public static implicit operator Value(decimal n) => new(n);
            internal string Text => Literal ?? Amount.ToString("0.############################",CultureInfo.InvariantCulture);
            internal decimal Number => Literal == null ? Amount : string.IsNullOrWhiteSpace(Literal) ? 0 :
                decimal.TryParse(Literal,NumberStyles.Number & ~(NumberStyles.AllowThousands | NumberStyles.AllowTrailingSign),
                    CultureInfo.InvariantCulture,out decimal n) ? n : throw Invalid();
        }

        internal bool TryValue(string key,out string value)
        {
            try { value = Resolve(key,0).Text; return true; }
            catch (Exception ex) when (ex is ArithmeticException or InvalidDataException)
            {
                value = "";
                return false;
            }
        }

        private Value Resolve(string key,int depth)
        {
            if (--work < 0 || depth > 32 || !controls.TryGetValue(key,out var control)) throw Invalid();
            if (cache.TryGetValue(key,out var known)) return known ?? throw Invalid();
            cache.Add(key,null); // visiting or failed
            Value value;
            if (formulas.TryGetValue(key,out string? expression))
            {
                int last = key.LastIndexOf('.');
                value = new Expression(this,expression,key[..(last+1)]).Calculate(depth+1);
                if ((outputBudget -= value.Text.Length) < 0) throw Invalid();
            }
            else
            {
                string raw = FieldText(control.Get("/V")) ?? "";
                value = control.Get("/FT") is "/Btn" ? new Value(raw == "Off" ? 0 : 1) : new Value(0,raw);
            }
            cache[key] = value;
            return value;
        }

        private sealed class Expression(FormCalc owner,string text,string scope)
        {
            private int at;
            private readonly Dictionary<string,Value> variables = [];

            private void SkipSpaces()
            {
                while (at < text.Length)
                {
                    if (char.IsWhiteSpace(text[at])) at++;
                    else if (text[at] == ';' || text.AsSpan(at).StartsWith("//",StringComparison.Ordinal))
                        while (at < text.Length && text[at] is not ('\r' or '\n')) at++;
                    else break;
                }
            }

            private bool Take(char c)
            {
                SkipSpaces();
                if (at >= text.Length || text[at] != c) return false;
                at++;
                return true;
            }

            private bool Token(string token)
            {
                SkipSpaces();
                if (!text.AsSpan(at).StartsWith(token,StringComparison.OrdinalIgnoreCase)) return false;
                int next = at+token.Length;
                if (char.IsAsciiLetter(token[0]) && next < text.Length &&
                    (char.IsLetterOrDigit(text[next]) || text[next] == '_')) return false;
                at = next;
                return true;
            }

            internal Value Calculate(int depth)
            {
                var value = Block(depth,true);
                SkipSpaces();
                return at == text.Length ? value : throw Invalid();
            }

            private Value Block(int depth,bool run)
            {
                if (depth > 32) throw Invalid();
                Value last = default;
                bool any = false;
                List<string>? locals = null;
                while (true)
                {
                    if (--owner.work < 0) throw Invalid();
                    SkipSpaces();
                    int start = at;
                    if (at == text.Length || Token("else") || Token("elseif") || Token("endif") ||
                        Token("endfor") || Token("endwhile"))
                    {
                        at = start;
                        if (!any) throw Invalid();
                        break;
                    }
                    any = true;
                    if (Token("for")) last = For(depth+1,run);
                    else if (Token("while")) last = While(depth+1,run);
                    else if (Token("var"))
                    {
                        SkipSpaces();
                        string name = Identifier();
                        last = Take('=') ? Evaluate(depth,run) : default;
                        if (!variables.TryAdd(name,last)) throw Invalid();
                        (locals ??= []).Add(name);
                    }
                    else
                    {
                        if (char.IsLetter(text[at]) || text[at] == '_')
                        {
                            string name = Identifier();
                            SkipSpaces();
                            if (at < text.Length && text[at] == '=' && !Token("=="))
                            {
                                if (!variables.ContainsKey(name)) throw Invalid();
                                at++;
                                last = Evaluate(depth,run);
                                if (run) variables[name] = last;
                                continue;
                            }
                            at = start;
                        }
                        if (Take('$') && !Take('=')) throw Invalid();
                        last = Evaluate(depth,run);
                        break;
                    }
                }
                if (locals != null)
                    foreach (string local in locals) variables.Remove(local);
                return last;
            }

            private Value For(int depth,bool run)
            {
                SkipSpaces();
                string name = Identifier();
                if (!Take('=')) throw Invalid();
                decimal index = Evaluate(depth,run).Number;
                bool up = Token("upto");
                if (!up && !Token("downto")) throw Invalid();
                decimal end = Evaluate(depth,run).Number;
                decimal step = Token("step") ? Evaluate(depth,run).Number : 1;
                if (run && step <= 0 || !Token("do") || !variables.TryAdd(name,default)) throw Invalid();
                int start = at;
                Value result = default;
                for (int i = 0; ; i++)
                {
                    bool active = run && (up ? index <= end : index >= end);
                    if (i >= 1024 && active) throw Invalid();
                    if (!active && i > 0) break;
                    at = start;
                    variables[name] = index;
                    result = Block(depth,active);
                    if (!Token("endfor")) throw Invalid();
                    if (!active || index == end) break;
                    index += up ? step : -step;
                }
                variables.Remove(name);
                return result;
            }

            private Value While(int depth,bool run)
            {
                int start = at;
                Value result = default;
                for (int i = 0; ; i++)
                {
                    at = start;
                    if (!Take('(')) throw Invalid();
                    var condition = Evaluate(depth,run);
                    if (!Take(')') || !Token("do")) throw Invalid();
                    bool active = run && condition.Number != 0;
                    if (i >= 1024 && active) throw Invalid();
                    var next = Block(depth,active);
                    if (!Token("endwhile")) throw Invalid();
                    if (!active) return result;
                    result = next;
                }
            }

            // Consume the entire syntax of skipped branches without resolving fields or doing arithmetic.
            private Value Evaluate(int depth,bool run,int minimum = 1)
            {
                var left = Atom(depth,run);
                while (true)
                {
                    int start = at;
                    string op = Token("or") || Take('|') ? "|" : Token("and") || Take('&') ? "&" :
                        Token("==") || Token("eq") ? "==" : Token("<>") || Token("ne") ? "<>" :
                        Token("<=") || Token("le") ? "<=" : Token(">=") || Token("ge") ? ">=" :
                        Take('<') || Token("lt") ? "<" : Take('>') || Token("gt") ? ">" :
                        Take('+') ? "+" : Take('-') ? "-" : Take('*') ? "*" : Take('/') ? "/" : "";
                    int priority = op switch { ""=>0,"|"=>1,"&"=>2,"==" or "<>"=>3,"+" or "-"=>5,"*" or "/"=>6,_=>4 };
                    if (priority < minimum) { at = start; return left; }
                    bool skip = run && (op == "&" && left.Number == 0 || op == "|" && left.Number != 0);
                    var right = Evaluate(depth+1,run && !skip,priority+1);
                    if (!run) continue;
                    if (skip) { left = op == "&" ? 0 : 1; continue; }
                    if (priority <= 2) left = right.Number == 0 ? 0 : 1;
                    else if (priority <= 4)
                    {
                        int cmp = left.Literal != null && right.Literal != null &&
                            (!IsNumeric(left.Literal) || !IsNumeric(right.Literal)) ?
                            string.CompareOrdinal(left.Literal,right.Literal) : left.Number.CompareTo(right.Number);
                        bool match = op switch
                        {
                            "==" => cmp == 0, "<>" => cmp != 0, "<" => cmp < 0, ">" => cmp > 0,
                            "<=" => cmp <= 0, _ => cmp >= 0
                        };
                        left = match ? 1 : 0;
                    }
                    else left = op switch
                    {
                        "+" => left.Number+right.Number, "-" => left.Number-right.Number,
                        "*" => left.Number*right.Number, _ => left.Number/right.Number
                    };
                }
            }

            private static bool IsNumeric(string value) =>
                decimal.TryParse(value,NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,out _);

            private Value Conditional(int depth,bool run)
            {
                var condition = Evaluate(depth,run);
                bool selected = run && condition.Number != 0;
                if (Take(','))
                {
                    var yes = Evaluate(depth,selected);
                    if (!Take(',')) throw Invalid();
                    var no = Evaluate(depth,run && !selected);
                    if (!Take(')')) throw Invalid();
                    return selected ? yes : no;
                }
                if (!Take(')') || !Token("then")) throw Invalid();
                var result = Block(depth,selected);
                while (Token("elseif"))
                {
                    if (!Take('(')) throw Invalid();
                    condition = Evaluate(depth,run && !selected);
                    if (!Take(')') || !Token("then")) throw Invalid();
                    bool use = run && !selected && condition.Number != 0;
                    var branch = Block(depth,use);
                    if (use) { selected = true; result = branch; }
                }
                if (Token("else"))
                {
                    var branch = Block(depth,run && !selected);
                    if (!selected) result = branch;
                }
                else if (run && !selected) throw Invalid();
                if (!Token("endif")) throw Invalid();
                return result;
            }

            private Value Atom(int depth,bool run)
            {
                if (--owner.work < 0 || depth > 32) throw Invalid();
                if (Take('-')) return -Atom(depth+1,run).Number;
                if (Take('+')) return Atom(depth+1,run).Number;
                if (Token("not")) return Atom(depth+1,run).Number == 0 ? 1 : 0;
                if (Take('('))
                {
                    var result = Evaluate(depth+1,run);
                    return Take(')') ? result : throw Invalid();
                }
                if (Take('"'))
                {
                    int begin = at;
                    while (at < text.Length)
                    {
                        if (text[at++] != '"') continue;
                        if (at < text.Length && text[at] == '"') { at++; continue; }
                        return run ? new Value(0,text[begin..(at-1)].Replace("\"\"","\"")) : default;
                    }
                    throw Invalid();
                }
                int start = at;
                while (at < text.Length && (char.IsAsciiDigit(text[at]) || text[at] == '.')) at++;
                if (at != start)
                {
                    if (!decimal.TryParse(text.AsSpan(start,at-start),NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,out decimal number)) throw Invalid();
                    return run ? number : 0;
                }
                string id = Identifier();
                if (Take('(')) return id.Equals("if",StringComparison.OrdinalIgnoreCase) ? Conditional(depth+1,run) :
                    Function(id.ToLowerInvariant(),depth+1,run);
                if (variables.TryGetValue(id,out var variable)) return run ? variable : default;
                string path = Path(id,false);
                return run ? owner.Resolve(path,depth+1) : default;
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
                            SkipSpaces();
                            int start = at;
                            while (at < text.Length && char.IsAsciiDigit(text[at])) at++;
                            if (at != start) index = text[start..at];
                            else
                            {
                                if (!variables.TryGetValue(Identifier(),out var variable) || variable.Number is < 0 or > 10000 ||
                                    decimal.Truncate(variable.Number) != variable.Number) throw Invalid();
                                index = variable.Number.ToString("0",CultureInfo.InvariantCulture);
                            }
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

            private Value Function(string name,int depth,bool run)
            {
                var args = new List<Value>();
                do
                {
                    // Wildcards are allowed only as full aggregate arguments.
                    SkipSpaces();
                    int start = at;
                    if (name is ("sum" or "avg" or "min" or "max" or "count") && at < text.Length && char.IsLetter(text[at]))
                    {
                        string path = Path(Identifier(),true);
                        if (path.Contains("[*]",StringComparison.Ordinal))
                        {
                            if (run) owner.Collect(path,depth,args);
                            continue;
                        }
                    }
                    at = start;
                    args.Add(Evaluate(depth,run));
                } while (Take(','));
                if (!Take(')')) throw Invalid();
                if (!run) return default;
                if (args.Count == 0) throw Invalid();
                string first = args[0].Text;
                if (name == "count") return args.Count;
                if (name == "oneof" && args.Count >= 2) return args.Skip(1).Any(v => v.Text == first) ? 1 : 0;
                if (name == "choose" && args.Count >= 2)
                {
                    int choice = (int)args[0].Number;
                    return choice >= 1 && choice < args.Count ? args[choice] : new Value(0,"");
                }
                if (name == "substr" && args.Count == 3)
                {
                    int from = Math.Clamp((int)args[1].Number,1,first.Length+1)-1;
                    return new Value(0,first.Substring(from,Math.Clamp((int)args[2].Number,0,first.Length-from)));
                }
                if (name == "space" && args.Count == 1 && args[0].Number is >= 0 and <= 4096)
                    return new Value(0,new string(' ',(int)args[0].Number));
                if (name == "concat")
                {
                    if (args.Sum(v=>v.Text.Length) > 4096) throw Invalid();
                    return new Value(0,string.Concat(args.Select(v=>v.Text)));
                }
                if (args.Count == 1)
                {
                    if (name == "len") return first.Length;
                    if (name == "upper") return new Value(0,first.ToUpperInvariant());
                    if (name == "lower") return new Value(0,first.ToLowerInvariant());
                    if (name == "ltrim") return new Value(0,first.TrimStart());
                    if (name == "rtrim") return new Value(0,first.TrimEnd());
                }
                if (args.Count == 2 && name is "left" or "right")
                {
                    int length = Math.Clamp((int)args[1].Number,0,first.Length);
                    return new Value(0,name == "left" ? first[..length] : first[^length..]);
                }
                var values = args.Select(v => v.Number).ToList();
                return name switch
                {
                    "sum" => values.Sum(),
                    "avg" => values.Average(),
                    "min" => values.Min(),
                    "max" => values.Max(),
                    "within" when values.Count == 3 => values[0] >= values[1] && values[0] <= values[2] ? 1 : 0,
                    "ceil" when values.Count == 1 => Math.Ceiling(values[0]),
                    "floor" when values.Count == 1 => Math.Floor(values[0]),
                    "mod" when values.Count == 2 => values[0]%values[1],
                    "abs" when values.Count == 1 => Math.Abs(values[0]),
                    "round" when values.Count == 1 => Math.Round(values[0],MidpointRounding.AwayFromZero),
                    "round" when values.Count == 2 && values[1] is >= 0 and <= 28 && decimal.Truncate(values[1]) == values[1] =>
                        Math.Round(values[0],(int)values[1],MidpointRounding.AwayFromZero),
                    _ => throw Invalid()
                };
            }
        }

        private bool HasControl(string name) => controls.ContainsKey(name);

        private void Collect(string path,int depth,List<Value> values)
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
