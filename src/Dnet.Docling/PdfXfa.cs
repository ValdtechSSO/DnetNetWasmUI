using System.Globalization;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private readonly Dictionary<string,string> xfaBindings = [];
    private readonly Dictionary<string,(string On,string Off)> xfaChecks = [];
    private readonly List<(string Key,string Activity,string Script,Dict Field)> xfaEvents = [];

    // Build transient widgets for local XFA templates so the
    // normal page visitor, editing and painting all use the same coordinates.
    // Leave the original placeholder pages alone for unsupported layouts.
    private List<object> FlowXfa(Dict catalog,Part template,Dictionary<string,string> data)
    {
        if (template.Child("subform") is not { } root) return [];
        var fields = new List<object>();
        var formulas = new Dictionary<string,string>();
        var pages = new List<object>();
        var widgets = new List<object>();
        var groups = new HashSet<string>();
        foreach (string key in data.Keys)
        {
            for (int i = key.IndexOf('.'); i >= 0; i = key.IndexOf('.',i+1))
            {
                if (groups.Count >= 20000) return [];
                groups.Add(key[..i]);
            }
        }
        var medium = template.All("medium").FirstOrDefault();
        double width = Points(medium?.Attr("short"),612), height = Points(medium?.Attr("long"),792);
        if (width is < 100 or > 4000 || height is < 100 or > 4000) return [];
        var area = template.All("contentArea").FirstOrDefault();
        double margin = Points(area?.Attr("x"),24), top = Points(area?.Attr("y"),24);
        double right = margin+Points(area?.Attr("w"),width-2*margin);
        double bottom = top+Points(area?.Attr("h"),height-2*top);
        if (right > width+.01 || bottom > height+.01 || right-margin < 20 || bottom-top < 20) return [];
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

        bool Place(Part node,string key,double x,double at,double w,double h)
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
            if (node.Child("caption") is { } caption && caption.Attr("presence") is not ("hidden" or "invisible"))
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
            if (ui?.Attr("multiLine") == "1") flags |= 4096;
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
                string expression = script.Text();
                if ((textBudget -= expression.Length) < 0 || formulas.Count >= 2048) return false;
                flags |= 1;
                formulas[key] = script.Attr("contentType") is "" or "application/x-formcalc" && expression.Length <= 2048
                    ? expression : "";
            }
            foreach (var action in node.Children)
            {
                string activity = action.Name == "validate" ? "validate" : action.Name == "event" ? action.Attr("activity") : "";
                if (activity is not ("initialize" or "exit" or "validate") || action.Child("script") is not { } handler ||
                    handler.Attr("contentType") is not ("" or "application/x-formcalc") ||
                    field.Get("/FT") is not "/Tx" || formulas.ContainsKey(key)) continue;
                var code = handler.Text();
                if (code.Length > 2048 || (textBudget -= code.Length) < 0 || xfaEvents.Count >= 2048) return false;
                if (activity == "initialize" && code.TrimStart().StartsWith("$.",StringComparison.Ordinal))
                {
                    int assign = code.IndexOf('=');
                    if (assign >= 0 && code[..assign].Trim() is "$.presence" or "$.access" or "$.mandatory")
                    {
                        activity = code[2..assign].Trim();
                        code = code[(assign+1)..];
                    }
                }
                xfaEvents.Add((key,activity,code,field));
            }
            field["/Ff"] = flags.ToString(CultureInfo.InvariantCulture);
            fields.Add(field);
            widgets.Add(field);
            return true;
        }

        bool Flow(Part part,string prefix,double left,double available)
        {
            if (--budget < 0 || prefix.Length > 1024 || available < 5) return false;
            if (part.Attr("presence") is "hidden" or "invisible") return true;
            string layout = part.Attr("layout");
            if (layout is not ("" or "position" or "tb" or "lr-tb" or "row" or "table")) return false;
            bool positioned = layout is "" or "position", horizontal = layout is "lr-tb" or "row";
            double origin = y, cursor = left, row = 0;
            if (part.Child("breakBefore")?.Attr("targetType") is "pageArea" or "contentArea") pageBreak = true;
            foreach (var child in part.Children)
            {
                if (--budget < 0) return false;
                if (child.Attr("presence") is "hidden" or "invisible") continue;
                if (child.Name == "exclGroup") return false;
                if (child.Name is not ("subform" or "field" or "draw")) continue;
                string name = child.Attr("name");
                if (name.Length > 256) return false;
                double offset = positioned ? Points(child.Attr("x"),0) : 0;
                double w = Math.Min(Points(child.Attr("w"),available),available-offset);
                double h = Math.Clamp(Points(child.Attr("h"),22),10,bottom-top);
                if (w < 5) return false;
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
                double x = horizontal ? cursor : left+offset;
                double at = positioned ? origin+Points(child.Attr("y"),0) : y;
                if (child.Name == "subform")
                {
                    var occur = child.Child("occur");
                    int max = int.TryParse(occur?.Attr("max"),out int count) ? count : 1;
                    if (max == -1) max = 10001;
                    double previousY = y;
                    y = at;
                    for (int i = 0; i < max; i++)
                    {
                        string path = prefix+name+"["+i+"]";
                        if (name.Length == 0 && i > 0 || !groups.Contains(path) &&
                            (i > 0 || occur?.Attr("min") == "0")) break;
                        if (!Flow(child,name.Length == 0 ? prefix : path+".",x,w)) return false;
                    }
                    if (positioned) y = Math.Max(y,previousY);
                    else if (horizontal) { row = Math.Max(row,y-at); cursor += w; y = previousY; }
                    continue;
                }
                if (name.Length == 0 && child.Name == "field") continue;
                string key = prefix+name+"[0]";
                if (key.Length > 1024 || fields.Count >= 10000 || (textBudget -= key.Length) < 0) return false;
                if (at+h > height+.01 || !Place(child,key,x,at,w,h)) return false;
                if (horizontal) { cursor += w; row = Math.Max(row,h); }
                else y = Math.Max(y,at+h);
            }
            y += row;
            if (part.Child("breakAfter")?.Attr("targetType") is "pageArea" or "contentArea") pageBreak = true;
            return true;
        }
        AddPage();
        string rootName = root.Attr("name");
        if (rootName.Length > 256 || !Flow(root,rootName == "" ? "" : rootName+"[0].",margin,right-margin) || fields.Count == 0) return [];
        xfaFormulas = formulas;
        if (xfaBindings.Count > 0) metadata["xfa.datasets"] = "bound";
        catalog["/Pages"] = new Dict
        {
            ["/Type"] = "/Pages", ["/Kids"] = pages,
            ["/MediaBox"] = new List<object> { "0","0",Number(width),Number(height) }
        };
        metadata["xfa.layout"] = root.Attr("layout") switch
        {
            "tb" => "top-to-bottom", "lr-tb" or "row" => "left-to-right", "table" => "table", _ => "positioned"
        };
        return fields;
    }
}
