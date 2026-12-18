using System.Globalization;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private readonly Dictionary<string,string> xfaBindings = [];
    private readonly Dictionary<string,(string On,string Off)> xfaChecks = [];
    // Recognize a single local assignment for the default bounded evaluator.
    private static bool JavaScript(Part script) =>
        script.Attr("contentType") is "application/x-javascript" or "application/javascript" or "text/javascript";

    private static string? XfaExpression(Part script,bool calculation = false)
    {
        string source = script.Text().Trim();
        if (source.Length is 0 or > 2048) return null;
        if (script.Attr("contentType") is "" or "application/x-formcalc") return source;
        if (!JavaScript(script))
            return null;
        if (source.EndsWith(';')) source = source[..^1].TrimEnd();
        int assign = source.IndexOf('=');
        if (assign < 0 || assign+1 == source.Length || source[assign+1] == '=') return null;
        string target = source[..assign].TrimEnd();
        if (target != "this.rawValue" && (calculation || target is not ("this.presence" or "this.access" or "this.mandatory")))
            return null;
        var output = new System.Text.StringBuilder();
        string? condition = null, yes = null;
        bool numeric = true, addition = false;
        for (int i = assign+1; i < source.Length;)
        {
            char c = source[i++];
            if (char.IsWhiteSpace(c)) { output.Append(' '); continue; }
            if (c is '\'' or '"')
            {
                numeric = false;
                int end = source.IndexOf(c,i);
                if (end < 0 || source.AsSpan(i,end-i).IndexOfAny('\\','"','\n') >= 0) return null;
                output.Append('"').Append(source,i,end-i).Append('"');
                i = end+1;
            }
            else if (char.IsAsciiLetter(c) || c == '_')
            {
                int start = i-1;
                while (i < source.Length && (char.IsAsciiLetterOrDigit(source[i]) || source[i] is '_' or '.')) i++;
                string field = source[start..i];
                bool convert = field == "Number" && i < source.Length && source[i] == '(';
                if (convert)
                {
                    int end = source.IndexOf(')',++i);
                    if (end < 0) return null;
                    field = source[i..end].Trim();
                    if (field.Any(ch=>!char.IsAsciiLetterOrDigit(ch) && ch is not ('_' or '.'))) return null;
                    i = end+1;
                    output.Append("(0+");
                }
                else numeric = false;
                if (field == "this.rawValue") output.Append("$.rawValue");
                else if (field.EndsWith(".rawValue",StringComparison.Ordinal) && !field.Contains("..",StringComparison.Ordinal))
                    output.Append(field.StartsWith("this.parent.",StringComparison.Ordinal) ? field[5..] : field);
                else return null;
                if (convert) output.Append(')');
            }
            else if (c == '?' && condition == null) { condition = output.ToString(); output.Clear(); }
            else if (c == ':' && condition != null && yes == null) { yes = output.ToString(); output.Clear(); }
            else if (c is '=' or '!' && i < source.Length && source[i] == '=') { i++; output.Append(c == '!' ? "<>" : "=="); }
            else if (c is '<' or '>')
            {
                output.Append(c);
                if (i < source.Length && source[i] == '=') { output.Append('='); i++; }
            }
            else if (c == '/' && i < source.Length && source[i] is '/' or '*') return null;
            else if (c == '+') { addition = true; output.Append(c); }
            else if (char.IsAsciiDigit(c) || c is '.' or '(' or ')' or '-' or '*' or '/') output.Append(c);
            else return null;
        }
        // Avoid silently turning string concatenation into numeric addition.
        if (addition && !numeric || condition != null && yes == null) return null;
        string expression = condition == null ? output.ToString() : $"If({condition},{yes},{output})";
        return target == "this.rawValue" ? expression : "$"+target[4..]+" = "+expression;
    }

    // A reviewed handler may assign one property of its own node. Classify the
    // target before dispatch so a property handler cannot become a value event.
    private string? ReviewedProperty(Part script)
    {
        if (scriptHost==null || !JavaScript(script)) return null;
        string source=script.Text().TrimStart();
        int equals=source.IndexOf('=');
        if (equals<0 || equals+1>=source.Length || source[equals+1]=='=') return null;
        return source[..equals].TrimEnd() switch
        {
            "this.presence" => "presence", "this.access" => "access", "this.mandatory" => "mandatory", _ => null
        };
    }

    private sealed record XfaAction(string Key,string Activity,string Script,Dict Field,string Trigger)
    {
        internal int ExternalId { get; init; }
        internal int Order => Trigger switch { "initialize"=>0,"enter"=>1,"change"=>2,"exit"=>3,"ready"=>4,"docReady"=>5,_=>6 };
    }
    private readonly List<XfaAction> xfaEvents = [];
    private readonly Dictionary<string,string> xfaJavaScript = [];
    private IReadOnlyDictionary<string,Func<string,Func<string,string>,string>>? xfaHandlers;

    // Build transient widgets for local XFA templates so the
    // normal page visitor, editing and painting all use the same coordinates.
    // Leave the original placeholder pages alone for unsupported layouts.
    private void FlowXfa(Dict catalog,Part template,Dictionary<string,string> data,Action<List<object>> prepare,HashSet<Part>? accepted)
    {
        if (template.Child("subform") is not { } root) return;
        var layout = new OfficeLayout(metadata);
        var textMetrics = layout.Resolve("Helvetica");
        var fields = new List<object>();
        var controls = new Dictionary<string,Dict>();
        bool reflow = false, autoHeight = false;
        // Hold references, not early values. Edits and calculations finish before measurement.
        var samples=new Dictionary<Part,List<Dict>>();
        var measured=new Dictionary<Part,double>();
        var displayed = new HashSet<string>();
        var formulas = new Dictionary<string,string>();
        var pages = new List<object>();
        var widgets = new List<object>();
        var groups = new HashSet<string>();
        foreach (string key in data.Keys)
        {
            for (int i = key.IndexOf('.'); i >= 0; i = key.IndexOf('.',i+1))
            {
                if (groups.Count >= 20000) return;
                groups.Add(key[..i]);
            }
        }
        var medium = template.All("medium").FirstOrDefault();
        double width = Points(medium?.Attr("short"),612), height = Points(medium?.Attr("long"),792);
        if (width is < 100 or > 4000 || height is < 100 or > 4000) return;
        var area = template.All("contentArea").FirstOrDefault();
        double margin = Points(area?.Attr("x"),24), top = Points(area?.Attr("y"),24);
        double right = margin+Points(area?.Attr("w"),width-2*margin);
        double bottom = top+Points(area?.Attr("h"),height-2*top);
        if (right > width+.01 || bottom > height+.01 || right-margin < 20 || bottom-top < 20) return;
        // Keep top-origin geometry while staging. Only the final page knows the
        // extra height required by all of its parallel columns.
        double normalBottom=bottom, maximumBottom=14400-(height-bottom);
        var expanded=new Dictionary<List<object>,double>();
        double PageBottom(List<object> items)=>expanded.GetValueOrDefault(items,bottom);
        double y = top;
        bool pageBreak = false;
        int budget = 30000, textBudget = 1_000_000;
        static string Number(double n) => n.ToString("0.###",CultureInfo.InvariantCulture);
        static double Points(string? value,double fallback)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 20) return fallback;
            double unit = value.Length > 2 ? value[^2..] switch
            {
                "in" => 72, "cm" => 72/2.54, "mm" => 72/25.4, "pt" => 1, _ => 0
            } : 0;
            return double.TryParse(unit == 0 ? value : value[..^2],NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out double n) && n > 0 ? n*(unit == 0 ? 1 : unit) : fallback;
        }
        void AddPage()
        {
            widgets = [];
            pages.Add(new Dict { ["/Type"] = "/Page", ["/Annots"] = widgets });
            y = top;
        }
        static List<object> Rect(double x,double y,double w,double h,double height) =>
            [Number(x),Number(height-y-h),Number(x+w),Number(height-y)];

        static string? Binding(string prefix,string reference,string fallback)
        {
            if (reference.Length == 0) return fallback;
            if (reference.Length > 1024) return null;
            foreach (string start in new[] { "xfa.datasets.data.","$record.","$.","$data." })
            {
                if (!reference.StartsWith(start,StringComparison.Ordinal)) continue;
                if (start != "$.") prefix = "";
                reference = reference[start.Length..];
                break;
            }
            foreach (var step in reference.Split('.'))
            {
                if (step.Length == 0 || step.Any(c => !char.IsLetterOrDigit(c) && c is not ('_' or '-' or '[' or ']'))) return null;
                prefix += step+(step.EndsWith(']') ? "." : "[0].");
                if (prefix.Length > 1025) return null;
            }
            return prefix[..^1];
        }

        bool Place(Part node,string key,double x,double at,double w,double h,string? fragment = null,bool continuation = false,int sourceStart=0,int sourceEnd=0)
        {
            string Text(Part? part) => part?.Child("value")?.Children.FirstOrDefault(c => c.Name != "#")?.Text() ?? "";
            bool Label(string text,double left,double y,double width,double heightOfLabel)
            {
                if (text.Length == 0) return true;
                if (text.Length > 4096 || (textBudget -= text.Length) < 0 || widgets.Count >= 10000) return false;
                widgets.Add(new Dict { ["/Subtype"] = "/Widget", ["/FT"] = "/Tx", ["/Ff"] = "1",
                    ["/Rect"] = Rect(left,y,width,heightOfLabel,height), ["/DA"] = "(/Helv 11 Tf", ["/V"] = FieldString(text) });
                return true;
            }
            if (node.Name == "draw") return Label(Text(node),x,at,w,h);
            var ui = node.Child("ui")?.Children.FirstOrDefault(c=>c.Name is not ("#" or "extras"));
            if (ui?.Name is "passwordEdit" or "signature" or "button" or "imageEdit") return true;
            if (ui?.Name is not (null or "textEdit" or "numericEdit" or "dateTimeEdit" or "choiceList" or "checkButton")) return false;
            if (!continuation && node.Child("caption") is { } caption && caption.Attr("presence") is not ("hidden" or "invisible"))
            {
                string side = caption.Attr("placement");
                bool vertical = side is "top" or "bottom";
                double extent = vertical ? h : w;
                double size = Math.Min(extent-5,Points(caption.Attr("reserve"),vertical ? 16 : extent/3));
                if (!Label(Text(caption),side == "right" ? x+w-size : x,side == "bottom" ? at+h-size : at,
                    vertical ? w : size,vertical ? size : h)) return false;
                if (vertical) { if (side == "top") at += size; h -= size; }
                else { if (side != "right") x += size; w -= size; }
            }
            if (reflow)
            {
                if (!controls.TryGetValue(key,out var existing)) return false;
                if (fragment != null)
                {
                    // Keep source offsets on transient widgets only. A session can
                    // edit slices without inserting line breaks for soft wraps.
                    var copy = new Dict();
                    foreach (var entry in existing)
                        if (entry.Key != "/T") copy[entry.Key] = entry.Value;
                    copy["/DnPath"]=existing["/T"];
                    copy["/DnOriginal"]=existing["/V"];
                    copy["/DnStart"]=sourceStart;
                    copy["/DnEnd"]=sourceEnd;
                    copy["/V"] = FieldString(fragment);
                    existing = copy;
                }
                existing["/Rect"] = Rect(x,at,w,h,height);
                displayed.Add(key);
                widgets.Add(existing);
                return true;
            }
            var bound = Binding(key[..(key.LastIndexOf('.')+1)],node.Child("bind")?.Attr("ref") ?? "",key);
            if (bound == null) return false;
            bool linked = node.Child("bind")?.Attr("match") != "none" && data.ContainsKey(bound);
            if (linked) xfaBindings[key] = bound;
            string value = linked ? data[bound] : Text(node);
            if (value.Length > 4096 || (textBudget -= value.Length) < 0 || widgets.Count >= 10000) return false;
            int flags = node.Attr("access") is "" or "open" ? 0 : 1;
            var field = new Dict
            {
                ["/Subtype"] = "/Widget", ["/T"] = FieldString(key), ["/FT"] = "/Tx",
                ["/V"] = FieldString(value), ["/Rect"] = Rect(x,at,w,h,height),
                ["/DA"] = "(/Helv "+Number(Math.Min(96,Points(node.Child("font")?.Attr("size"),12)))+" Tf",
                ["/Q"] = node.Child("para")?.Attr("hAlign") switch { "center" => "1", "right" => "2", _ => "0" }
            };
            if (ui?.Attr("multiLine") is "1" or "true")
            {
                flags |= 4096;
                if (node.Attr("h").Length == 0) autoHeight = true;
            }
            if (int.TryParse(node.Child("value")?.Child("text")?.Attr("maxChars"),out int max) && max > 0)
                field["/MaxLen"] = max.ToString(CultureInfo.InvariantCulture);
            if (ui?.Name is "choiceList" or "checkButton")
            {
                var items = node.Children.Where(c=>c.Name=="items").ToArray();
                var labels = items.FirstOrDefault(i => i.Attr("save") != "1") ?? items.FirstOrDefault();
                var codes = items.FirstOrDefault(i => i.Attr("save") == "1") ?? labels;
                string[] Options(Part? item) => item?.Children.Where(c=>c.Name!="#").Select(c=>c.Text()).ToArray() ?? [];
                var names = Options(labels);
                var values = Options(codes);
                if (names.Length != values.Length || names.Length > 4096) return false;
                if (ui.Name == "checkButton")
                {
                    xfaChecks[key] = (values.FirstOrDefault() ?? "1",values.ElementAtOrDefault(1) ?? "0");
                    field["/FT"] = "/Btn";
                    field["/V"] = value == (values.FirstOrDefault() ?? "1") ? "/Yes" : "/Off";
                    field["/MK"] = new Dict { ["/BC"] = new List<object> { "0" } };
                }
                else
                {
                    var choices = new List<object>();
                    for (int j = 0; j < names.Length; j++)
                    {
                        if ((textBudget -= names[j].Length+values[j].Length+1) < 0) return false;
                        choices.Add(new List<object> { FieldString(values[j]),FieldString(names[j]) });
                    }
                    field["/FT"] = "/Ch";
                    field["/Opt"] = choices;
                    if (ui.Attr("open") != "always") flags |= 131072;
                    if (ui.Attr("textEntry") == "1") flags |= 262144;
                }
            }
            if (node.Child("calculate")?.Child("script") is { } script && field.Get("/FT") is "/Tx")
            {
                if ((textBudget -= script.Text().Length) < 0 || formulas.Count >= 2048) return false;
                flags |= 1;
                string source=script.Text();
                string? expression=XfaExpression(script,true);
                if (JavaScript(script) &&
                    source.Length is >0 and <=16384 && (scriptHost!=null || expression==null || xfaHandlers?.ContainsKey(source)==true))
                {
                    xfaJavaScript[key]=source;
                    expression=source;
                }
                formulas[key] = expression ?? "";
                if (formulas[key].Length == 0) metadata["compatibility.xfa-script"] = "true";
                else accepted?.Add(script);
            }
            if (node.Child("validate")?.Attr("nullTest") is ("error" or "warning") and var required)
            {
                if (xfaEvents.Count >= 2048) return false;
                xfaEvents.Add(new(key,"mandatory","\""+required+"\"",field,"initialize"));
            }
            foreach (var action in node.Children)
            {
                string activity = action.Name == "validate" ? "validate" : action.Name == "event" ? action.Attr("activity") : "";
                if (activity.Length == 0 || action.Child("script") is not { } handler) continue;
                // Keep recognized property assignments on their native path. An opted-in
                // scalar event can only write the current text field or return a validation result.
                string? expression=XfaExpression(handler);
                bool external=scriptHost!=null && JavaScript(handler) &&
                    expression?.TrimStart().StartsWith("$.",StringComparison.Ordinal)!=true;
                if (activity is not ("initialize" or "enter" or "change" or "exit" or "ready" or "docReady" or "validate") ||
                    (external ? handler.Text() : expression) is not string code)
                {
                    metadata["compatibility.xfa-script"] = "true";
                    continue;
                }
                string trigger = activity;
                if (code.Length > (external ? 16384 : 2048) || (textBudget -= code.Length) < 0 || xfaEvents.Count >= 2048) return false;
                if (external && activity!="validate" && ReviewedProperty(handler) is string property)
                    activity=property;
                if (!external) code = code.TrimStart();
                if (!external && code.StartsWith("$.",StringComparison.Ordinal))
                {
                    int assign = code.IndexOf('=');
                    if (assign >= 0 && code[..assign].Trim() is "$.presence" or "$.access" or "$.mandatory")
                    {
                        activity = code[2..assign].Trim();
                        code = code[(assign+1)..];
                    }
                }
                if (activity is "presence" or "mandatory" or "access" ||
                    field.Get("/FT") is "/Tx" && !formulas.ContainsKey(key))
                {
                    xfaEvents.Add(new(key,activity,code,field,trigger) { ExternalId=external ? xfaEvents.Count+1 : 0 });
                    accepted?.Add(handler);
                }
                else metadata["compatibility.xfa-script"] = "true";
            }
            field["/Ff"] = flags.ToString(CultureInfo.InvariantCulture);
            if (!controls.TryAdd(key,field)) return false;
            if (samples.TryGetValue(node,out var cells)) cells.Add(field);
            fields.Add(field);
            widgets.Add(field);
            return true;
        }

        static int SpanOf(Part cell,int remaining)
        {
            string value=cell.Attr("colSpan");
            if (value.Length==0) return 1;
            if (value=="-1") return remaining;
            return int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int span) ? span : 0;
        }

        // Resolve the shared grid once per table, before expanding the data rows.
        // Use the widest explicit or measured single cell in each automatic column.
        double[]? TableColumns(Part table,double available)
        {
            string widths=table.Attr("columnWidths");
            if (widths.Length>4096) return null;
            var specs=widths.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if (specs.Length==0)
            {
                int count=0;
                foreach (var row in table.Children)
                {
                    if (row.Attr("layout") is not ("row" or "rl-row")) continue;
                    int across=0;
                    foreach (var cell in row.Children)
                    {
                        if (--budget<0) return null;
                        if (cell.Name is not ("field" or "draw" or "subform")) continue;
                        int span=SpanOf(cell,1);
                        if (span<1 || span>128-across) return null;
                        across+=span;
                    }
                    count=Math.Max(count,across);
                }
                if (count==0) return null;
                specs=Enumerable.Repeat("-1",count).ToArray();
            }
            if (specs.Length>128) return null;
            var columns=new double[specs.Length];
            var preferred=new double[specs.Length];
            var flexible=new HashSet<int>();
            for (int i=0;i<specs.Length;i++)
                if (specs[i]!="-1") columns[i]=Points(specs[i],0);
            foreach (var row in table.Children)
            {
                if (row.Name!="subform" || row.Attr("layout") is not ("row" or "rl-row")) continue;
                int index=0;
                foreach (var cell in row.Children)
                {
                    if (--budget<0) return null;
                    if (cell.Name is not ("field" or "draw" or "subform")) continue;
                    int span=SpanOf(cell,columns.Length-index);
                    if (span<1 || span>columns.Length-index) return null;
                    if (span==1 && specs[index]=="-1")
                    {
                        double explicitWidth=Points(cell.Attr("w"),0);
                        columns[index]=Math.Max(columns[index],explicitWidth);
                        if (explicitWidth==0 && cell.Name=="subform") flexible.Add(index);
                        if (explicitWidth==0 && cell.Name is "field" or "draw")
                        {
                            if (!reflow)
                            {
                                samples.TryAdd(cell,[]);
                                autoHeight=true;
                            }
                            else if (!measured.ContainsKey(cell))
                            {
                                double size=Math.Min(96,Points(cell.Child("font")?.Attr("size"),12));
                                double Natural(string value) => value.ReplaceLineEndings("\n").Split('\n')
                                    .Max(line=>textMetrics.Measure(line,size))+6;
                                double needed=Points(cell.Attr("minW"),16);
                                if (cell.Name=="draw")
                                    needed=Math.Max(needed,Natural(cell.Child("value")?.Text() ?? ""));
                                else if (samples.TryGetValue(cell,out var instances))
                                    foreach (var field in instances)
                                        needed=Math.Max(needed,Natural(FieldText(field.Get("/V")) ?? ""));
                                if (cell.Child("caption") is { } caption && caption.Attr("placement") is not ("top" or "bottom"))
                                    needed+=Points(caption.Attr("reserve"),needed/2);
                                measured[cell]=Math.Min(needed,Points(cell.Attr("maxW"),needed));
                            }
                            preferred[index]=Math.Max(preferred[index],measured.GetValueOrDefault(cell,16));
                        }
                    }
                    index+=span;
                }
            }
            double extra=0;
            for (int i=0;i<columns.Length;i++)
            {
                if (specs[i]=="-1") columns[i]=Math.Max(10,columns[i]);
                if (columns[i]<5) return null;
                extra+=Math.Max(0,preferred[i]-columns[i]);
            }
            double room=available-columns.Sum();
            if (room<-.01) return null;
            double scale=extra==0 ? 0 : Math.Clamp(room/extra,0,1);
            for (int i=0;i<columns.Length;i++)
                columns[i]+=scale*Math.Max(0,preferred[i]-columns[i]);
            if (flexible.Count!=0 && room>extra)
                foreach (int i in flexible) columns[i]+=(room-extra)/flexible.Count;
            return columns;
        }

        static bool Intact(Part node) => node.Child("keep")?.Attr("intact") is "pageArea" or "contentArea";

        bool MergeCell(List<object> items,double? stretch=null)
        {
            if ((budget-=items.Count)<0 || items.Count>10000-widgets.Count) return false;
            foreach (Dict widget in items)
            {
                var rect=(List<object>)widget["/Rect"];
                double Read(int index)=>double.Parse((string)rect[index],CultureInfo.InvariantCulture);
                double high=Read(3)-(y-top), low=stretch.HasValue ? high-stretch.Value : Read(1)-(y-top);
                if (low<height-PageBottom(widgets)-.01 || high>height-top+.01 || high<=low) return false;
                rect[1]=Number(low);
                rect[3]=Number(high);
                widgets.Add(widget);
            }
            return true;
        }

        // A nested grid cell is its own vertical flow. Stage each column at the
        // content origin, then merge like-numbered pages. Moving a row must not
        // instantiate controls or dispatch events a second time.
        bool NestedRow(Part part,string prefix,double left,double available,double[] grid,bool reverse)
        {
            var parentPages=pages;
            var parentWidgets=widgets;
            double parentY=y;
            bool nextPage=pageBreak, after=false;
            var columns=new List<(List<object> Pages,Part Cell)>();
            int column=0, count=1;
            double offset=0, extent=Points(part.Attr("h"),0);
            if (extent>bottom-top+.01) return false;
            foreach (var cell in part.Children)
            {
                if (--budget<0 || cell.Name=="exclGroup") return false;
                if (cell.Name is not ("subform" or "field" or "draw")) continue;
                string path=prefix+cell.Attr("name")+"[0]";
                string state=cell.Attr("presence");
                if (reflow && cell.Child("occur")==null)
                    state=metadata.GetValueOrDefault("xfa.presence."+path) ?? state;
                if (state=="hidden" && (reflow || cell.Child("event")==null)) continue;
                int span=SpanOf(cell,grid.Length-column);
                if (span<1 || span>grid.Length-column) return false;
                double w=0;
                for (int i=0;i<span;i++) w+=grid[column++];
                double x=reverse ? left+available-offset-w : left+offset;
                offset+=w;
                pages=[];
                pageBreak=false;
                AddPage();
                var wrapper=new Part("gridCell") { Attributes=new() { ["layout"]="tb" } };
                wrapper.Children.Add(cell);
                if (!Flow(wrapper,prefix,x,w) || pages.Count>128 || y>PageBottom(widgets)+.01 ||
                    pages.Count>1 && (Intact(part) || cell.Name!="subform" && Intact(cell))) return false;
                after |= pageBreak;
                columns.Add((pages,cell));
                double end=Math.Max(y-top,pages.Count==1 ? Points(cell.Attr("h"),0) : 0);
                if (pages.Count>count) { count=pages.Count; extent=end; }
                else if (pages.Count==count) extent=Math.Max(extent,end);
            }
            if (extent>maximumBottom-top+.01) return false;
            pages=parentPages;
            widgets=parentWidgets;
            y=parentY;
            if (nextPage || count>1 || y+extent>bottom+.01)
            {
                if (widgets.Count!=0) AddPage();
                y=top;
            }
            if (pages.Count+count-1>128) return false;
            for (int i=0;i<count;i++)
            {
                if (i>0) AddPage();
                double limit=bottom;
                foreach (var columnPages in columns)
                    if (i<columnPages.Pages.Count)
                        limit=Math.Max(limit,PageBottom((List<object>)((Dict)columnPages.Pages[i])["/Annots"]));
                if (i==count-1 && y+extent>limit+.01) return false;
                if (limit>bottom) expanded[widgets]=limit;
                foreach (var (staged,cell) in columns)
                {
                    if (i>=staged.Count) continue;
                    var items=(List<object>)((Dict)staged[i])["/Annots"];
                    bool stretch=cell.Name!="subform" && staged.Count==1 && items.Count==1 && cell.Child("caption")==null;
                    if (!MergeCell(items,stretch ? count==1 ? extent : limit-top : null)) return false;
                }
            }
            y+=extent;
            pageBreak=after || part.Child("breakAfter")?.Attr("targetType") is "pageArea" or "contentArea";
            return true;
        }

        bool Flow(Part part,string prefix,double left,double available,double[]? grid=null,bool staged=false)
        {
            if (--budget < 0 || prefix.Length > 1024 || available < 5) return false;
            if (part == root && part.Attr("presence") is "hidden" or "invisible") return true;
            string layout = part.Attr("layout");
            if (layout is not ("" or "position" or "tb" or "lr-tb" or "rl-tb" or "row" or "rl-row" or "table")) return false;
            if (!staged && (Intact(part) || grid!=null && part.Children.Any(c=>c.Name=="field" && Intact(c))))
            {
                // Measure one occurrence without a premature page break or a
                // second execution of its scripts. A forced internal break still
                // conflicts with keep, as does a group over the PDF size limit.
                var outer=(pages,widgets,y,pageBreak,bottom);
                pages=[];
                pageBreak=false;
                bottom=maximumBottom;
                AddPage();
                if (!Flow(part,prefix,left,available,grid,true) || pages.Count!=1) return false;
                var group=widgets;
                bool after=pageBreak;
                double extent=Math.Max(y-top,Points(part.Attr("h"),0));
                if (extent>bottom-top+.01) return false;
                (pages,widgets,y,pageBreak,bottom)=outer;
                if (pageBreak || part.Child("breakBefore")?.Attr("targetType") is "pageArea" or "contentArea" ||
                    y+extent>bottom+.01)
                {
                    if (widgets.Count!=0) AddPage();
                    y=top;
                }
                if (extent>bottom-top+.01) expanded[widgets]=top+extent;
                if (pages.Count>128 || !MergeCell(group)) return false;
                y+=extent;
                pageBreak=after;
                return true;
            }
            bool positioned = layout is "" or "position", reverse = layout is "rl-tb" or "rl-row";
            bool horizontal = reverse || layout is "lr-tb" or "row";
            double[]? columns=null;
            if (layout=="table" && (part.Attr("columnWidths").Length!=0 ||
                part.Children.Any(c=>c.Attr("layout") is "row" or "rl-row")) &&
                (columns=TableColumns(part,available))==null) return false;
            int column=0;
            double rowHeight=0;
            if (part.Child("breakBefore")?.Attr("targetType") is "pageArea" or "contentArea") pageBreak = true;
            if (grid!=null)
            {
                if (part.Children.Any(c=>c.Name=="subform"))
                    return NestedRow(part,prefix,left,available,grid,reverse);
                // Measure all cells before moving a repeated row onto the next page.
                rowHeight=Points(part.Attr("h"),0);
                int atColumn=0;
                double start=0;
                var cells=new List<(Part Node,string Key,double X,double Width,List<string>? Lines,double Advance,double Label,List<int> Starts)>();
                bool canSplit=!Intact(part);
                foreach (var cell in part.Children)
                {
                    if (--budget<0) return false;
                    if (cell.Name is not ("draw" or "field" or "subform")) continue;
                    string path=prefix+cell.Attr("name")+"[0]";
                    string state=reflow ? metadata.GetValueOrDefault("xfa.presence."+path) ?? cell.Attr("presence") : cell.Attr("presence");
                    if (reflow && state=="hidden") continue;
                    int span=SpanOf(cell,grid.Length-atColumn);
                    if (span<1 || span>grid.Length-atColumn) return false;
                    double w=0;
                    for (int i=0;i<span;i++) w+=grid[atColumn++];
                    double h=Math.Max(10,Points(cell.Attr("h"),22));
                    List<string>? lines=null;
                    double advance=0,label=0;
                    var starts=new List<int>();
                    canSplit &= state!="invisible" && h<=bottom-top && !Intact(cell);
                    if (reflow && cell.Name=="field" && cell.Attr("h").Length==0 &&
                        controls.TryGetValue(path,out var field) && int.TryParse(field.Get("/Ff") as string,out int flags) &&
                        (flags&4096)!=0 && FieldText(field.Get("/V")) is string value)
                    {
                        double font=Math.Min(96,Points(cell.Child("font")?.Attr("size"),12));
                        double usable=w;
                        if (cell.Child("caption") is { } caption && caption.Attr("presence") is not ("hidden" or "invisible"))
                        {
                            if (caption.Attr("placement") is "top" or "bottom") label=Points(caption.Attr("reserve"),16);
                            else usable-=Points(caption.Attr("reserve"),w/3);
                        }
                        advance=font*1.25;
                        lines=textMetrics.Wrap(value,Math.Max(1,usable-4),font,4097,starts);
                        h=Math.Max(Points(cell.Attr("minH"),22),lines.Count*advance+4+label);
                        if (h>Points(cell.Attr("maxH"),double.PositiveInfinity)+.01) return false;
                        canSplit &= label+advance+4<=bottom-top;
                    }
                    rowHeight=Math.Max(rowHeight,h);
                    cells.Add((cell,path,reverse ? left+available-start-w : left+start,w,lines,advance,label,starts));
                    start+=w;
                }
                if (rowHeight>bottom-top+.01)
                {
                    if (!reflow || !canSplit || !cells.Any(c=>c.Lines!=null) || Points(part.Attr("h"),0)>bottom-top)
                        return false;
                    if (widgets.Count!=0) AddPage();
                    pageBreak=false;
                    var offsets=new int[cells.Count];
                    bool first=true, more;
                    do
                    {
                        if (!first) AddPage();
                        if (pages.Count>128 || (budget-=cells.Count)<0) return false;
                        more=false;
                        double extent=22;
                        for (int i=0;i<cells.Count;i++)
                        {
                            var cell=cells[i];
                            if (cell.Lines==null) continue;
                            double label=first ? cell.Label : 0;
                            int capacity=(int)Math.Min(4097,Math.Floor((bottom-top-4-label)/cell.Advance));
                            int take=Math.Min(capacity,cell.Lines.Count-offsets[i]);
                            if (take<=0) continue;
                            double h=label+take*cell.Advance+4;
                            string fragment=string.Join("\n",cell.Lines.GetRange(offsets[i],take));
                            int last=offsets[i]+take-1;
                            if (!Place(cell.Node,cell.Key,cell.X,top,cell.Width,h,fragment,!first,
                                cell.Starts[offsets[i]],cell.Starts[last]+cell.Lines[last].Length)) return false;
                            offsets[i]+=take;
                            more |= offsets[i]<cell.Lines.Count;
                            extent=Math.Max(extent,h);
                        }
                        if (first)
                            foreach (var cell in cells)
                                if (cell.Lines==null && !Place(cell.Node,cell.Key,cell.X,top,cell.Width,bottom-top)) return false;
                        y=top+extent;
                        first=false;
                    } while (more);
                    pageBreak=part.Child("breakAfter")?.Attr("targetType") is "pageArea" or "contentArea";
                    return true;
                }
                if (pageBreak || y+rowHeight>bottom+.01)
                {
                    if (widgets.Count!=0) AddPage();
                    pageBreak=false;
                    y=top;
                }
            }
            double origin = y, cursor = left, row = 0;
            foreach (var child in part.Children)
            {
                if (--budget < 0) return false;
                if (child.Name == "exclGroup") return false;
                if (child.Name is not ("subform" or "field" or "draw")) continue;
                string name = child.Attr("name");
                if (name.Length > 256) return false;
                string key = prefix+name+"[0]";
                string presence = child.Attr("presence");
                List<(string Script,string Trigger,bool External)>? handlers = null;
                if (name.Length > 0 && child.Name is "field" or "subform")
                {
                    if (reflow)
                    {
                        presence = child.Name == "subform" && child.Child("occur") != null
                            ? "visible" : metadata.GetValueOrDefault("xfa.presence."+key) ?? presence;
                    }
                    else foreach (var action in child.Children)
                    {
                        if (action.Name != "event" || action.Attr("activity") is not ("initialize" or "ready" or "docReady" or "enter" or "change" or "exit") ||
                            action.Child("script") is not { } handler) continue;
                        string? expression=XfaExpression(handler);
                        bool external=expression==null && ReviewedProperty(handler)=="presence";
                        if (!external && expression==null) continue;
                        string code=external ? handler.Text() : expression!;
                        int assign = code.IndexOf('=');
                        if (!external && (assign < 0 || code[..assign].Trim() != "$.presence")) continue;
                        if (child.Name == "subform")
                        {
                            if (action.Attr("activity") is not ("initialize" or "ready" or "docReady")) continue;
                            if (code.Length > (external ? 16384 : 2048) || handlers?.Count >= 2048) return false;
                            accepted?.Add(handler);
                            (handlers ??= []).Add((external ? code : code[(assign+1)..],action.Attr("activity"),external));
                        }
                        // Instantiate for calculation only. If evaluation fails,
                        // the second pass falls back to the template's state.
                        presence = "visible";
                    }
                }
                if (presence == "hidden") continue;
                bool invisible = presence == "invisible";
                double offset = positioned ? Points(child.Attr("x"),0) : 0;
                double w = part.Name=="gridCell" ? available : Math.Min(Points(child.Attr("w"),available),available-offset);
                double requestedHeight=Points(child.Attr("h"),22);
                if (bottom==maximumBottom && requestedHeight>bottom-top+.01) return false;
                double h = Math.Clamp(requestedHeight,10,bottom-top);
                if (grid!=null)
                {
                    int span=SpanOf(child,grid.Length-column);
                    if (span<1 || span>grid.Length-column) return false;
                    w=0;
                    for (int i=0;i<span;i++) w+=grid[column++];
                    h=rowHeight;
                }
                if (w < 5) return false;
                if (grid==null && reflow && !positioned && child.Name == "field" && child.Attr("h").Length == 0 &&
                    controls.TryGetValue(key,out var multiline) && int.TryParse(multiline.Get("/Ff") as string,out int flags) &&
                    (flags&4096) != 0 && FieldText(multiline.Get("/V")) is string value)
                {
                    double font = Math.Min(96,Points(child.Child("font")?.Attr("size"),12));
                    double usable = w, captionHeight = 0;
                    if (child.Child("caption") is { } caption && caption.Attr("presence") is not ("hidden" or "invisible"))
                    {
                        if (caption.Attr("placement") is "top" or "bottom") captionHeight = Points(caption.Attr("reserve"),16);
                        else usable -= Points(caption.Attr("reserve"),w/3);
                    }
                    var starts=new List<int>();
                    var lines = textMetrics.Wrap(value,Math.Max(1,usable-4),font,4097,starts);
                    double min = Points(child.Attr("minH"),22), max = Points(child.Attr("maxH"),double.PositiveInfinity);
                    double line = font*1.25, needed = lines.Count*line+4+captionHeight;
                    h = Math.Min(bottom-top,Math.Max(min,Math.Min(max,needed)));
                    if (!horizontal && !invisible && needed > bottom-top && max >= needed &&
                        bottom-top >= line+4+captionHeight && child.Child("keep")?.Attr("intact") is not ("pageArea" or "contentArea"))
                    {
                        for (int first = 0; first < lines.Count;)
                        {
                            double label = first == 0 ? captionHeight : 0;
                            if (pageBreak || first > 0 || y+label+line+4 > bottom)
                            {
                                if (widgets.Count != 0) AddPage();
                                pageBreak = false;
                                origin = y = top;
                            }
                            if (pages.Count > 128 || --budget < 0) return false;
                            int take = (int)Math.Min(lines.Count-first,Math.Floor((bottom-y-label-4)/line+.0001));
                            if (take < 1) return false;
                            double extent = label+take*line+4;
                            string fragment = string.Join("\n",lines.GetRange(first,take));
                            int last=first+take-1;
                            if (!Place(child,key,left,y,w,extent,fragment,first != 0,
                                starts[first],starts[last]+lines[last].Length)) return false;
                            first += take;
                            y += extent;
                        }
                        continue;
                    }
                    if (needed > h+.01) metadata["compatibility.xfa-clipped"] = "true";
                }
                if (horizontal && cursor+w > left+available+.01) { y += row; cursor = left; row = 0; }
                if (pageBreak || !positioned && y+h > bottom+.01)
                {
                    if (widgets.Count != 0) AddPage();
                    pageBreak = false;
                    origin = y = top;
                    cursor = left;
                    row = 0;
                }
                if (pages.Count > 128) return false;
                double x = reverse ? left+available-(cursor-left)-w : horizontal ? cursor : left+offset;
                double at = positioned ? origin+Points(child.Attr("y"),0) : y;
                if (invisible)
                {
                    if (horizontal) { cursor += w; row = Math.Max(row,h); }
                    else y = Math.Max(y,at+h);
                    continue;
                }
                if (child.Name == "subform")
                {
                    var occur = child.Child("occur");
                    int max = int.TryParse(occur?.Attr("max"),out int count) ? count : 1;
                    if (max == -1) max = 10001;
                    int min = int.TryParse(occur?.Attr("min"),out int lower) ? lower : 1;
                    int initial = int.TryParse(occur?.Attr("initial"),out int start) ? start : min;
                    if (min < 0 || initial < 0 || max < 0) return false;
                    int required = groups.Contains(key) ? min : Math.Max(min,initial);
                    double previousY = y;
                    y = at;
                    for (int i = 0; i < max; i++)
                    {
                        string path = prefix+name+"["+i+"]";
                        if (name.Length == 0 && i > 0 || i >= required && !groups.Contains(path)) break;
                        if (--budget < 0 || path.Length > 1024) return false;
                        if (reflow && name.Length > 0)
                        {
                            string state = metadata.GetValueOrDefault("xfa.presence."+path) ?? child.Attr("presence");
                            if (state == "hidden") continue;
                            if (state == "invisible") { y += h; continue; }
                        }
                        if (handlers != null)
                            foreach (var (script,trigger,external) in handlers)
                            {
                                if (xfaEvents.Count >= 2048 || (textBudget -= script.Length) < 0) return false;
                                xfaEvents.Add(new(path,"presence",script,new Dict(),trigger) { ExternalId=external ? xfaEvents.Count+1 : 0 });
                            }
                        var childGrid=child.Attr("layout") is "row" or "rl-row" ? columns : null;
                        if (!Flow(child,name.Length == 0 ? prefix : path+".",x,w,childGrid)) return false;
                    }
                    if (positioned) y = Math.Max(y,previousY);
                    else if (horizontal) { row = Math.Max(row,y-at); cursor += w; y = previousY; }
                    continue;
                }
                if (name.Length == 0 && child.Name == "field") continue;
                if (key.Length > 1024 || !reflow && fields.Count >= 10000 || (textBudget -= key.Length) < 0) return false;
                if (at+h > Math.Max(height,bottom)+.01 || !Place(child,key,x,at,w,h)) return false;
                if (horizontal) { cursor += w; row = Math.Max(row,h); }
                else y = Math.Max(y,at+h);
            }
            y += Math.Max(row,rowHeight);
            if (part.Child("breakAfter")?.Attr("targetType") is "pageArea" or "contentArea") pageBreak = true;
            return true;
        }
        AddPage();
        string rootName = root.Attr("name");
        if (rootName.Length > 256 || !Flow(root,rootName == "" ? "" : rootName+"[0].",margin,right-margin) || fields.Count == 0) return;
        xfaFormulas = formulas;
        prepare(fields);
        if (formulas.Count > 0 || xfaEvents.Count > 0) CalculateFields(fields,formulas);
        // Keep the validated field objects. Only geometry and captions are
        // rebuilt, so exit scripts and field updates cannot run twice.
        if (autoHeight || xfaEvents.Any(e=>e.Activity == "presence"))
        {
            reflow = true;
            pages.Clear();
            expanded.Clear();
            pageBreak = false;
            budget = 30000;
            textBudget = 1_000_000;
            AddPage();
            if (!Flow(root,rootName == "" ? "" : rootName+"[0].",margin,right-margin))
                throw new InvalidDataException("XFA reflow exceeded the layout limits.");
            editable.RemoveAll(f => controls.ContainsKey(f.Name) && !displayed.Contains(f.Name));
            metadata["xfa.reflow"] = "true";
        }
        foreach (Dict page in pages)
        {
            var items=(List<object>)page["/Annots"];
            if (!expanded.TryGetValue(items,out double limit)) continue;
            double extra=limit-normalBottom;
            if (extra<=0 || height+extra>14400) return;
            page["/MediaBox"]=new List<object> { "0","0",Number(width),Number(height+extra) };
            foreach (Dict widget in items)
            {
                var rect=(List<object>)widget["/Rect"];
                for (int i=1;i<=3;i+=2)
                    rect[i]=Number(double.Parse((string)rect[i],CultureInfo.InvariantCulture)+extra);
            }
            metadata["xfa.expanded-page"]="true";
        }
        if (xfaBindings.Count > 0) metadata["xfa.datasets"] = "bound";
        catalog["/Pages"] = new Dict
        {
            ["/Type"] = "/Pages", ["/Kids"] = pages,
            ["/MediaBox"] = new List<object> { "0","0",Number(width),Number(height) }
        };
        metadata["xfa.layout"] = root.Attr("layout") switch
        {
            "tb" => "top-to-bottom", "lr-tb" or "row" => "left-to-right",
            "rl-tb" or "rl-row" => "right-to-left", "table" => "table", _ => "positioned"
        };
    }
}
