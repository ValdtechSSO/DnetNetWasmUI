using System.Globalization;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // AcroForm shares the bounded scalar parser, never the XFA node resolver.
    internal static string AcroCalculation(string source,Func<string,string> read,string? input=null,bool validate=false) =>
        FormCalc.AcroCalculation(source,read,input,validate);

    private sealed partial class FormCalc
    {
        internal static string AcroCalculation(string source,Func<string,string> read,string? input=null,bool validate=false) =>
            new CalculationScript(new FormCalc([],[],[],null,null),source,"",0,read,input,validate).Run();

        // Calculation statements share the SOM resolver, cycle detection and work budget with FormCalc.
        // No general property lookup, host calls, code generation, prototype chain or object mutation.
        private sealed class CalculationScript(FormCalc owner,string source,string scope,int nesting,Func<string,string>? read=null,
            string? input=null,bool validate=false)
        {
            private readonly Dictionary<string,Scalar> locals=new(StringComparer.Ordinal);
            private readonly HashSet<string> constants=new(StringComparer.Ordinal);
            private sealed record Helper(int Start,string[] Parameters);
            private Dictionary<string,Helper>? helpers;
            private int at;
            private string? output;
            private bool accepted=true;

            private readonly record struct Scalar(double Value,string? Literal=null,string[]? Nodes=null,bool Boolean=false)
            {
                internal static Scalar Number(double n) => double.IsFinite(n) ? new(n) : throw Invalid();
                internal static Scalar String(string s) => s.Length<=4096 ? new(0,s) : throw Invalid();
                internal static Scalar Bool(bool b) => new(b ? 1 : 0,Boolean:true);
                internal double Numeric => Nodes!=null ? throw Invalid() : Literal==null ? Value :
                    string.IsNullOrWhiteSpace(Literal) ? 0 : double.TryParse(Literal,NumberStyles.Float,
                        CultureInfo.InvariantCulture,out double n) && double.IsFinite(n) ? n : throw Invalid();
                internal string Text => Nodes!=null ? throw Invalid() : Literal ?? (Boolean ? Value!=0 ? "true" : "false" :
                    Value==0 ? "0" : Value.ToString("R",CultureInfo.InvariantCulture));
                internal bool Truth => Nodes!=null || (Literal==null ? Value!=0 : Literal.Length!=0);
            }

            internal string Run()
            {
                Skip();
                while (at<source.Length)
                {
                    Statement(0,true);
                    Skip();
                }
                if (validate) return accepted && source.Length!=0 ? "true" : "false";
                return output ?? throw Invalid();
            }

            private static bool Letter(char c) => char.IsAsciiLetter(c) || c=='_';
            private static bool Part(char c) => Letter(c) || char.IsAsciiDigit(c);
            private char Current => at<source.Length ? source[at] : '\0';

            private void Skip()
            {
                int begin=at;
                while (at<source.Length)
                {
                    if (char.IsWhiteSpace(Current)) at++;
                    else if (source.AsSpan(at).StartsWith("//",StringComparison.Ordinal))
                        while (at<source.Length && Current is not ('\r' or '\n')) at++;
                    else break;
                }
                if ((owner.work-=1+at-begin)<0) throw Invalid();
            }

            private bool Take(string token)
            {
                Skip();
                if (!source.AsSpan(at).StartsWith(token,StringComparison.Ordinal)) return false;
                int next=at+token.Length;
                if (Letter(token[^1]) && next<source.Length && Part(source[next])) return false;
                at=next;
                return true;
            }

            private void Need(string token)
            {
                if (!Take(token)) throw Invalid();
            }

            private string Name()
            {
                Skip();
                if (!Letter(Current)) throw Invalid();
                int start=at++;
                while (Part(Current)) at++;
                return at-start<=128 ? source[start..at] : throw Invalid();
            }

            private void Body(int depth,bool run)
            {
                if (depth>24) throw Invalid();
                if (!Take("{")) { Statement(depth+1,run); return; }
                var existing=locals.Keys.ToArray();
                while (!Take("}")) Statement(depth+1,run);
                foreach (string local in locals.Keys.Except(existing).ToArray())
                {
                    locals.Remove(local);
                    constants.Remove(local);
                }
            }

            // A helper is one expression with its own parameters. Validate it before
            // publishing the name so calls can only target earlier declarations.
            private void DeclareHelper()
            {
                string name=Name();
                helpers ??= new(StringComparer.Ordinal);
                if (helpers.Count>=16 || helpers.ContainsKey(name) || locals.ContainsKey(name) || Reserved(name))
                    throw Invalid();
                Need("(");
                var parameters=new List<string>();
                if (!Take(")"))
                {
                    do
                    {
                        string parameter=Name();
                        if (parameters.Count>=8 || Reserved(parameter) || parameter==name ||
                            helpers.ContainsKey(parameter) || parameters.Contains(parameter)) throw Invalid();
                        parameters.Add(parameter);
                    } while (Take(","));
                    Need(")");
                }
                Need("{");
                Need("return");
                int start=at;
                Skip();
                if (source.AsSpan(start,at-start).IndexOfAny('\r','\n')>=0) throw Invalid();
                var helper=new Helper(at,parameters.ToArray());
                var check=Frame(helper);
                foreach (string parameter in helper.Parameters) check.locals.Add(parameter,default);
                check.Expression(1,false);
                at=check.at;
                Take(";");
                Need("}");
                Take(";");
                helpers.Add(name,helper);
            }

            private static bool Reserved(string name) => name is "this" or "Math" or "xfa" or "event" or
                "getField" or "Number" or "String" or "true" or "false" or "function" or "return" or "eval" or "Function";

            private CalculationScript Frame(Helper helper) =>
                new(owner,source,scope,nesting,read,input,validate) { at=helper.Start, helpers=helpers, output=output };

            private Scalar Invoke(Helper helper,int depth,bool run)
            {
                Need("(");
                var frame=Frame(helper);
                for (int i=0;i<helper.Parameters.Length;i++)
                {
                    if (i!=0) Need(",");
                    frame.locals.Add(helper.Parameters[i],Expression(depth+1,run));
                }
                Need(")");
                return run ? frame.Expression(depth+1,true) : default;
            }

            private void Statement(int depth,bool run)
            {
                if (depth>24) throw Invalid();
                if (depth==0 && Take("function")) { DeclareHelper(); return; }
                if (Take("if"))
                {
                    Need("(");
                    bool condition=Expression(depth+1,run).Truth;
                    Need(")");
                    Body(depth+1,run && condition);
                    if (Take("else")) Body(depth+1,run && !condition);
                    return;
                }
                if (Take("for"))
                {
                    Need("(");
                    if (!Take("let") && !Take("var")) throw Invalid();
                    string counter=Name();
                    Need("=");
                    Need("0");
                    Need(";");
                    Need(counter);
                    Need("<");
                    double limit=Expression(depth+1,run).Numeric;
                    if (!(limit>=0 && limit<=4096 && Math.Truncate(limit)==limit)) throw Invalid();
                    Need(";");
                    Need(counter);
                    Need("++");
                    Need(")");
                    if (!constants.Add(counter) || !locals.TryAdd(counter,default)) throw Invalid();
                    int start=at;
                    for (int i=0;i<Math.Max(1,limit);i++)
                    {
                        at=start;
                        locals[counter]=Scalar.Number(i);
                        Body(depth+1,run && limit>0);
                    }
                    locals.Remove(counter);
                    constants.Remove(counter);
                    return;
                }
                bool constant=Take("const");
                if (constant || Take("var") || Take("let"))
                {
                    string name=Name();
                    Need("=");
                    var value=Expression(depth+1,run);
                    if (locals.Count>=64 || helpers?.ContainsKey(name)==true || name is "this" or "Math" or "xfa" || !locals.TryAdd(name,value)) throw Invalid();
                    if (constant) constants.Add(name);
                }
                else if (validate && Take("AFRange_Validate"))
                {
                    Need("(");
                    bool lower=Expression(depth+1,run).Truth;
                    double min=Argument(depth+1,run).Numeric;
                    bool upper=Argument(depth+1,run).Truth;
                    double max=Argument(depth+1,run).Numeric;
                    Need(")");
                    if (run && !string.IsNullOrWhiteSpace(input))
                    {
                        double n=Scalar.String(input).Numeric;
                        accepted=(!lower || n>=min) && (!upper || n<=max);
                    }
                }
                else if (input!=null && !validate && Take("AFNumber_Format")) FormatNumber(depth,run,false);
                else if (input!=null && !validate && Take("AFPercent_Format")) FormatNumber(depth,run,true);
                else if (read!=null && input==null && Take("AFSimple_Calculate"))
                {
                    Need("(");
                    string operation=Quoted();
                    Need(",");
                    bool array=Take("[");
                    if (!array) { Take("new"); Need("Array"); Need("("); }
                    double total=operation=="PRD" ? 1 : 0;
                    int count=0;
                    do
                    {
                        if (++count>256) throw Invalid();
                        string name=Quoted();
                        double n=run ? Scalar.String(read(name)).Numeric : 0;
                        total=operation switch
                        {
                            "SUM" or "AVG"=>total+n, "PRD"=>total*n,
                            "MIN"=>count==1 ? n : Math.Min(total,n),
                            "MAX"=>count==1 ? n : Math.Max(total,n),
                            _=>throw Invalid()
                        };
                    } while (Take(","));
                    Need(array ? "]" : ")");
                    Need(")");
                    if (run) output=Scalar.Number(operation=="AVG" ? total/count : total).Text;
                }
                else if (read!=null ? Take("event") : Take("this"))
                {
                    Need(".");
                    Need(validate ? "rc" : read!=null ? "value" : "rawValue");
                    Need("=");
                    var value=Expression(depth+1,run);
                    if (run && validate)
                    {
                        if (!value.Boolean) throw Invalid();
                        accepted=value.Truth;
                    }
                    else if (run) output=value.Text;
                }
                else
                {
                    string name=Name();
                    if (!locals.TryGetValue(name,out var left) || constants.Contains(name)) throw Invalid();
                    string op=Take("+=") ? "+" : Take("-=") ? "-" : Take("*=") ? "*" : Take("/=") ? "/" : "";
                    if (op=="") Need("=");
                    var right=Expression(depth+1,run);
                    if (run) locals[name]=op=="" ? right : Binary(left,op,right);
                }
                if (!Take(";") && at!=source.Length && Current!='}') throw Invalid();
            }

            private static readonly string[] Operators=["===","!==","==","!=","&&","||","<=",">=","<",">","+","-","*","/","%"];

            private Scalar Expression(int depth,bool run,int minimum=1)
            {
                if (depth>32) throw Invalid();
                Scalar left=Atom(depth,run);
                while (true)
                {
                    Skip();
                    string? op=null;
                    foreach (string token in Operators)
                        if (source.AsSpan(at).StartsWith(token,StringComparison.Ordinal)) { op=token; break; }
                    int priority=op switch { null=>0,"||"=>1,"&&"=>2,"==" or "!=" or "===" or "!=="=>3,
                        "<" or "<=" or ">" or ">="=>4, "+" or "-"=>5, _=>6 };
                    if (op==null || priority<minimum) break;
                    at+=op.Length;
                    bool use=run && !(op=="&&" && !left.Truth || op=="||" && left.Truth);
                    var right=Expression(depth+1,use,priority+1);
                    if (use) left=priority<=2 ? right : Binary(left,op,right);
                }
                if (minimum==1 && Take("?"))
                {
                    var yes=Expression(depth+1,run && left.Truth);
                    Need(":");
                    var no=Expression(depth+1,run && !left.Truth);
                    return left.Truth ? yes : no;
                }
                return left;
            }

            private static Scalar Binary(Scalar a,string op,Scalar b)
            {
                if (op=="+" && (a.Literal!=null || b.Literal!=null)) return Scalar.String(a.Text+b.Text);
                if (op is "===" or "!==" && (a.Boolean!=b.Boolean || (a.Literal==null)!=(b.Literal==null)))
                    return Scalar.Bool(op=="!==");
                if (op is "+" or "-" or "*" or "/" or "%")
                    return Scalar.Number(op switch { "+"=>a.Numeric+b.Numeric,"-"=>a.Numeric-b.Numeric,
                        "*"=>a.Numeric*b.Numeric,"/"=>a.Numeric/b.Numeric,_=>a.Numeric%b.Numeric });
                int cmp=a.Literal!=null && b.Literal!=null ? string.CompareOrdinal(a.Literal,b.Literal) :
                    a.Numeric.CompareTo(b.Numeric);
                return Scalar.Bool(op switch { "==" or "==="=>cmp==0,"!=" or "!=="=>cmp!=0,
                    "<"=>cmp<0,"<="=>cmp<=0,">"=>cmp>0,">="=>cmp>=0,_=>throw Invalid() });
            }

            private string Quoted()
            {
                Skip();
                if (Current is not ('\'' or '"')) throw Invalid();
                char quote=source[at++];
                int start=at;
                while (at<source.Length && Current!=quote)
                {
                    if (Current is '\\' or '\n' or '\r') throw Invalid();
                    at++;
                }
                if (at==source.Length || at-start>4096) throw Invalid();
                return source[start..at++];
            }

            private bool RequireField()
            {
                Need(".");
                Need("getField");
                return true;
            }

            private Scalar Atom(int depth,bool run)
            {
                if (depth>32) throw Invalid();
                if (Take("!")) return Scalar.Bool(!Atom(depth+1,run).Truth);
                if (Take("-")) return Scalar.Number(-Atom(depth+1,run).Numeric);
                if (Take("+")) return Scalar.Number(Atom(depth+1,run).Numeric);
                Scalar value;
                if (Take("(")) { value=Expression(depth+1,run); Need(")"); }
                else if (Current is '\'' or '"') value=Scalar.String(Quoted());
                else if (char.IsAsciiDigit(Current))
                {
                    int start=at;
                    while (char.IsAsciiDigit(Current) || Current=='.') at++;
                    if (!double.TryParse(source.AsSpan(start,at-start),NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,out double n)) throw Invalid();
                    value=Scalar.Number(n);
                }
                else if (Take("true")) value=Scalar.Bool(true);
                else if (Take("false")) value=Scalar.Bool(false);
                else if (Take("Math"))
                {
                    Need(".");
                    var method=Name();
                    Need("(");
                    var a=Expression(depth+1,run);
                    var b=method is "min" or "max" or "pow" ? Argument(depth+1,run) : default;
                    Need(")");
                    value=Scalar.Number(method switch
                    {
                        "max"=>Math.Max(a.Numeric,b.Numeric),"min"=>Math.Min(a.Numeric,b.Numeric),
                        "round"=>Math.Floor(a.Numeric+.5),"floor"=>Math.Floor(a.Numeric),
                        "ceil"=>Math.Ceiling(a.Numeric),"abs"=>Math.Abs(a.Numeric),
                        "sqrt"=>Math.Sqrt(a.Numeric),"trunc"=>Math.Truncate(a.Numeric),
                        "pow"=>Math.Pow(a.Numeric,b.Numeric), _=>throw Invalid()
                    });
                }
                else if (input!=null && Take("event"))
                {
                    Need(".");
                    Need("value");
                    value=Scalar.String(output ?? input);
                }
                else if (read!=null && (Take("this") ? RequireField() : Take("getField")))
                {
                    Need("(");
                    string key=Quoted();
                    Need(")");
                    Need(".");
                    bool text=Take("valueAsString");
                    if (!text) Need("value");
                    string raw=run ? read(key) : "";
                    value=!text && double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)
                        ? Scalar.Number(n) : Scalar.String(raw);
                }
                else if (read==null && Take("xfa"))
                {
                    Need(".");
                    bool single=Take("resolveNode");
                    if (!single) Need("resolveNodes");
                    Need("(");
                    string path=Quoted();
                    Need(")");
                    if (path.Length>512) throw Invalid();
                    string Component(string name)
                    {
                        int open=name.IndexOf('[');
                        string id=open<0 ? name : name[..open];
                        if (id.Length==0 || !Letter(id[0]) || !id.All(Part)) throw Invalid();
                        if (open<0) return name+"[0]";
                        if (!single && name[open..]=="[*]") return name;
                        if (!name.EndsWith(']') || !int.TryParse(name.AsSpan(open+1,name.Length-open-2),
                            NumberStyles.None,CultureInfo.InvariantCulture,out int index) || index>9999) throw Invalid();
                        return id+"["+index.ToString(CultureInfo.InvariantCulture)+"]";
                    }
                    string pattern=string.Join(".",path.Split('.').Select(Component));
                    if (single)
                    {
                        Need(".");
                        Need("rawValue");
                        if (run) value=Scalar.String(owner.Resolve(owner.FindPath(scope,pattern,false,false),nesting+1).Text);
                        else value=default;
                    }
                    else value=new Scalar(0,Nodes:run ? owner.Matches(pattern).ToArray() : []);
                }
                else
                {
                    var name=Name();
                    if (name is "Number" or "String")
                    {
                        Need("(");
                        var arg=Expression(depth+1,run);
                        Need(")");
                        value=name=="Number" ? Scalar.Number(arg.Numeric) : Scalar.String(arg.Text);
                    }
                    else if (helpers!=null && helpers.TryGetValue(name,out var helper))
                        value=Invoke(helper,depth,run);
                    else if (!locals.TryGetValue(name,out value))
                    {
                        if (read!=null) throw Invalid();
                        if (name=="this")
                        {
                            Need(".");
                            Need("parent");
                            Need(".");
                            name=Name();
                        }
                        Need(".");
                        Need("rawValue");
                        if (run) value=Scalar.String(owner.Resolve(owner.FindPath(scope,name+"[0]",false,false),nesting+1).Text);
                    }
                }
                while (Take("."))
                {
                    string member=Name();
                    if (member=="length")
                    {
                        if (run) value=Scalar.Number(value.Nodes?.Length ?? value.Literal?.Length ?? throw Invalid());
                        continue;
                    }
                    Need("(");
                    if (member=="item")
                    {
                        double index=Expression(depth+1,run).Numeric;
                        Need(")");
                        Need(".");
                        Need("rawValue");
                        if (run)
                        {
                            if (value.Nodes==null || !(index>=0 && index<value.Nodes.Length && (int)index==index)) throw Invalid();
                            value=Scalar.String(owner.Resolve(value.Nodes[(int)index],nesting+1).Text);
                        }
                    }
                    else if (member=="replace")
                    {
                        string part=Expression(depth+1,run).Text;
                        Need(",");
                        string replacement=Expression(depth+1,run).Text;
                        Need(")");
                        if (!run) continue;
                        string s=value.Literal ?? throw Invalid();
                        if (replacement.Contains('$') || (owner.work-=s.Length+part.Length+replacement.Length)<0)
                            throw Invalid();
                        int match=s.IndexOf(part,StringComparison.Ordinal);
                        if (match>=0) value=Scalar.String(s[..match]+replacement+s[(match+part.Length)..]);
                    }
                    else if (member is "slice" or "substring")
                    {
                        double start=Expression(depth+1,run).Numeric;
                        double? end=Take(",") ? Expression(depth+1,run).Numeric : null;
                        Need(")");
                        if (!run) continue;
                        string s=value.Literal ?? throw Invalid();
                        int Index(double n)
                        {
                            n=Math.Truncate(n);
                            if (member=="slice" && n<0) n+=s.Length;
                            return (int)Math.Clamp(n,0,s.Length);
                        }
                        int a=Index(start),b=end==null ? s.Length : Index(end.Value);
                        if (member=="substring" && b<a) (a,b)=(b,a);
                        value=Scalar.String(s[a..Math.Max(a,b)]);
                    }
                    else if (member is "includes" or "startsWith" or "endsWith" or "indexOf")
                    {
                        string part=Expression(depth+1,run).Text;
                        Need(")");
                        if (!run) continue;
                        string s=value.Literal ?? throw Invalid();
                        if ((owner.work-=s.Length+part.Length)<0) throw Invalid();
                        value=member switch
                        {
                            "includes"=>Scalar.Bool(s.Contains(part,StringComparison.Ordinal)),
                            "startsWith"=>Scalar.Bool(s.StartsWith(part,StringComparison.Ordinal)),
                            "endsWith"=>Scalar.Bool(s.EndsWith(part,StringComparison.Ordinal)),
                            _=>Scalar.Number(s.IndexOf(part,StringComparison.Ordinal))
                        };
                    }
                    else if (member=="toFixed")
                    {
                        double digits=Expression(depth+1,run).Numeric;
                        Need(")");
                        if (run)
                        {
                            if (value.Literal!=null || value.Boolean || !(digits>=0 && digits<=20 && digits==(int)digits)) throw Invalid();
                            value=Scalar.String(Fixed(value.Numeric,(int)digits));
                        }
                    }
                    else
                    {
                        Need(")");
                        if (member is not ("toUpperCase" or "toLowerCase" or "trim")) throw Invalid();
                        if (!run) continue;
                        var s=value.Literal ?? throw Invalid();
                        value=Scalar.String(member switch { "toUpperCase"=>s.ToUpperInvariant(),"toLowerCase"=>s.ToLowerInvariant(),_=>s.Trim() });
                    }
                }
                return run ? value : default;
            }

            private void FormatNumber(int depth,bool run,bool percent)
            {
                Need("(");
                double places=Expression(depth+1,run).Numeric;
                double style=Argument(depth+1,run).Numeric;
                double negative=0;
                string symbol=percent ? "%" : "";
                bool before=false;
                if (!percent)
                {
                    negative=Argument(depth+1,run).Numeric;
                    double currencyStyle=Argument(depth+1,run).Numeric;
                    symbol=Argument(depth+1,run).Text;
                    before=Argument(depth+1,run).Truth;
                    if (currencyStyle!=0 || symbol.Length>32) throw Invalid();
                }
                Need(")");
                if (!run) return;
                if (places is <0 or >12 || (int)places!=places || style is not (0 or 1 or 2 or 3) ||
                    negative is not (0 or 2)) throw Invalid();
                if (string.IsNullOrWhiteSpace(input)) { output=""; return; }
                double number=Scalar.String(input).Numeric*(percent ? 100 : 1);
                string digits=Fixed(Math.Abs(number),(int)places);
                int whole=digits.Length-(places==0 ? 0 : (int)places+1);
                if (style>=2) digits=digits.Replace('.',',');
                if (style is 0 or 2)
                    for (int i=whole-3;i>0;i-=3) digits=digits.Insert(i,style==0 ? "," : ".");
                output=before ? symbol+digits : digits+symbol;
                if (number<0) output=negative==2 ? "("+output+")" : "-"+output;
            }

            private static string Fixed(double number,int digits)
            {
                if (Math.Abs(number)>=1e21) throw Invalid();
                // Only exact binary ties differ between fixed-point formatting and JS toFixed.
                // A tie at d decimals has an odd numerator over exactly 2^(d+1).
                double scaled=Math.Abs(number)*(1L<<(digits+1));
                bool tie=scaled<9007199254740992d && scaled%2==1;
                string result=Math.Abs(number).ToString("F"+digits.ToString(CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
                if (tie && scaled%4==1)
                {
                    // The even neighbour was below the exact halfway point.
                    result=result[..^1]+(char)(result[^1]+1);
                }
                return number<0 ? "-"+result : result;
            }

            private Scalar Argument(int depth,bool run)
            {
                Need(",");
                return Expression(depth,run);
            }
        }
    }
}
