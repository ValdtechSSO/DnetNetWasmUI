using System.Globalization;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // AcroForm shares the bounded scalar parser, never the XFA node resolver.
    internal static string AcroCalculation(string source,Func<string,string> read) =>
        FormCalc.AcroCalculation(source,read);

    private sealed partial class FormCalc
    {
        internal static string AcroCalculation(string source,Func<string,string> read) =>
            new CalculationScript(new FormCalc([],[],[],null,null),source,"",0,read).Run();

        // Calculation statements share the SOM resolver, cycle detection and work budget with FormCalc.
        // No general property lookup, host calls, code generation, prototype chain or object mutation.
        private sealed class CalculationScript(FormCalc owner,string source,string scope,int nesting,Func<string,string>? read=null)
        {
            private readonly Dictionary<string,Scalar> locals=new(StringComparer.Ordinal);
            private readonly HashSet<string> constants=new(StringComparer.Ordinal);
            private int at;
            private string? output;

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

            private void Statement(int depth,bool run)
            {
                if (depth>24) throw Invalid();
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
                    if (locals.Count>=64 || name is "this" or "Math" or "xfa" || !locals.TryAdd(name,value)) throw Invalid();
                    if (constant) constants.Add(name);
                }
                else if (read!=null && Take("AFSimple_Calculate"))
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
                    Need(read!=null ? "value" : "rawValue");
                    Need("=");
                    var value=Expression(depth+1,run);
                    if (run) output=value.Text;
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
                        "pow"=>Math.Pow(a.Numeric,b.Numeric), _=>throw Invalid()
                    });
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
                    Need("resolveNodes");
                    Need("(");
                    string path=Quoted();
                    Need(")");
                    if (path.Length>512) throw Invalid();
                    string Component(string name)
                    {
                        string id=name.EndsWith("[*]",StringComparison.Ordinal) ? name[..^3] : name;
                        if (id.Length==0 || !Letter(id[0]) || !id.All(Part)) throw Invalid();
                        return name==id ? name+"[0]" : name;
                    }
                    string pattern=string.Join(".",path.Split('.').Select(Component));
                    value=new Scalar(0,Nodes:run ? owner.Matches(pattern).ToArray() : []);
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
