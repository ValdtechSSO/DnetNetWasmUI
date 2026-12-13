using System.Globalization;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private sealed partial class FormCalc
    {
        private sealed partial class Expression
        {
            private void Declare(int depth)
            {
                SkipSpaces();
                string name = Identifier();
                if (!Take('(')) throw Invalid();
                var parameters = new List<string>();
                if (!Take(')'))
                {
                    do
                    {
                        SkipSpaces();
                        string parameter = Identifier();
                        if (parameters.Count >= 32 || !variables.TryAdd(parameter,default)) throw Invalid();
                        parameters.Add(parameter);
                    } while (Take(','));
                    if (!Take(')')) throw Invalid();
                }
                if (!Token("do") || !functions.TryAdd(name,(at,parameters.ToArray()))) throw Invalid();
                Block(depth,false);
                if (!Token("endfunc")) throw Invalid();
                variables.Clear();
            }

            private Value Invoke(string name,List<Value> args,int depth)
            {
                if (depth > 32 || !functions.TryGetValue(name,out var function) ||
                    function.Parameters.Length != args.Count) throw Invalid();
                int resume = at;
                var caller = variables;
                variables = [];
                for (int i = 0; i < args.Count; i++) variables.Add(function.Parameters[i],args[i]);
                at = function.Start;
                var result = Block(depth,true);
                if (!Token("endfunc")) throw Invalid();
                at = resume;
                variables = caller;
                return result;
            }

            private static Value Units(string name,List<Value> args)
            {
                if (args.Count > 2 || name == "unittype" && args.Count != 1) throw Invalid();
                static string Unit(string suffix) => suffix.Trim().ToLowerInvariant() switch
                {
                    "cm" or "centimeters" => "cm", "mm" or "millimeters" => "mm",
                    "pt" or "points" => "pt", "mp" or "millipoints" => "mp", _ => "in"
                };
                static decimal PerInch(string unit) => unit switch
                {
                    "cm"=>2.54m, "mm"=>25.4m, "pt"=>72m, "mp"=>72000m, _=>1m
                };
                string text = args[0].Text.Trim();
                int end = text.Length;
                while (end > 0 && char.IsAsciiLetter(text[end-1])) end--;
                string from = Unit(text[end..]);
                if (!decimal.TryParse(text.AsSpan(0,end).Trim(),NumberStyles.AllowLeadingSign |
                    NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out decimal value))
                    return name == "unittype" ? new Value(0,"in") : throw Invalid();
                if (name == "unittype") return new Value(0,from);
                if (args.Count == 1) return value;
                return value*PerInch(Unit(args[1].Text))/PerInch(from);
            }

            // The first FormCalc day is 1 January 1900. Only deterministic,
            // numeric picture clauses are interpreted. No machine locale.
            private static Value Calendar(string name,List<Value> args)
            {
                if (args.Count > 2 || name == "isodate2num" && args.Count != 1) throw Invalid();
                var epoch = new DateTime(1900,1,1);
                string picture = args.Count == 1 ? "YYYY-MM-DD" : args[1].Text;
                string input = args[0].Text;
                if (name == "isodate2num")
                {
                    int t = input.IndexOf('T');
                    if (t >= 0) input = input[..t];
                    if (input.Length == 4) input += "-01-01";
                    if (input.Length == 7) input += "-01";
                    if (input.Length == 8) picture = "YYYYMMDD";
                }
                if (picture is not ("YYYY-MM-DD" or "YYYYMMDD" or "DD/MM/YYYY" or "MM/DD/YYYY" or
                    "D/M/YYYY" or "M/D/YYYY" or "DD.MM.YYYY" or "DD-MM-YYYY" or "YYYY/MM/DD")) throw Invalid();
                if (name == "num2date")
                {
                    decimal days = args[0].Number;
                    if (days < 1 || days > (DateTime.MaxValue-epoch).Days+1 || decimal.Truncate(days) != days) throw Invalid();
                    var date = epoch.AddDays((int)days-1);
                    string yyyy = date.Year.ToString("D4",CultureInfo.InvariantCulture);
                    string mm = date.Month.ToString("D2",CultureInfo.InvariantCulture);
                    string dd = date.Day.ToString("D2",CultureInfo.InvariantCulture);
                    return new Value(0,picture.Replace("YYYY",yyyy).Replace("MM",mm).Replace("DD",dd)
                        .Replace("M",mm.TrimStart('0')).Replace("D",dd.TrimStart('0')));
                }
                // Numeric pictures need no culture tables or localized parsers in WASM.
                int pos = 0, year = 0, month = 0, day = 0;
                for (int i = 0; i < picture.Length;)
                {
                    char token = picture[i++];
                    if (token is not ('Y' or 'M' or 'D'))
                    {
                        if (pos >= input.Length || input[pos++] != token) throw Invalid();
                        continue;
                    }
                    int digits = 1;
                    while (i < picture.Length && picture[i] == token) { digits++; i++; }
                    int start = pos;
                    while (pos < input.Length && pos-start < Math.Max(2,digits) && char.IsAsciiDigit(input[pos])) pos++;
                    if (pos-start < digits || !int.TryParse(input.AsSpan(start,pos-start),NumberStyles.None,CultureInfo.InvariantCulture,out int number))
                        throw Invalid();
                    if (token == 'Y') year = number;
                    else if (token == 'M') month = number;
                    else day = number;
                }
                if (pos != input.Length || year < 1900 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year,month))
                    throw Invalid();
                return (new DateTime(year,month,day)-epoch).Days+1;
            }

            private static Value Finance(string name,List<Value> args)
            {
                if (name == "npv" && args.Count >= 2 && args[0].Number >= 0)
                {
                    decimal discounted = 0;
                    for (int i = args.Count-1; i > 0; i--)
                        discounted = (discounted+args[i].Number)/(1+args[0].Number);
                    return discounted;
                }
                if (args.Count != 3) throw Invalid();
                double a = (double)args[0].Number, b = (double)args[1].Number, c = (double)args[2].Number;
                if (a <= 0 || b < 0 || c <= 0) throw Invalid();
                if (name is "pmt" or "pv" or "fv")
                {
                    if (b == 0) return name == "pmt" ? args[0].Number/args[2].Number : args[0].Number*args[2].Number;
                    double factor = Math.Pow(1+b,c);
                    if (!double.IsFinite(factor) || factor == 1) throw Invalid();
                    return (decimal)(name switch
                    {
                        "pmt" => a*b/(1-1/factor),
                        "pv" => a*(1-1/factor)/b,
                        _ => a*(factor-1)/b
                    });
                }
                return name switch
                {
                    "rate" when b > 0 => (decimal)(Math.Pow(a/b,1/c)-1),
                    "term" when b > 0 => (decimal)(Math.Log(1+c*b/a)/Math.Log(1+b)),
                    "cterm" when b > 0 => (decimal)(Math.Log(b/c)/Math.Log(1+a)),
                    _ => throw Invalid()
                };
            }
        }
    }
}
