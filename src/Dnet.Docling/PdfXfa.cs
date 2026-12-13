using System.Globalization;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // A constrained top-to-bottom XFA form. Build transient widgets so the
    // normal page visitor, editing and painting all use the same coordinates.
    // Leave the original placeholder pages alone for unsupported layouts.
    private List<object> FlowXfa(Dict catalog,Part template,Dictionary<string,string> data)
    {
        if (template.Child("subform") is not { } root) return [];
        var fields = new List<object>();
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
        double y = 24;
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
            y = 24;
        }
        bool Flow(Part part,string prefix)
        {
            if (--budget < 0 || prefix.Length > 1024) return false;
            if (part.Attr("presence") is "hidden" or "invisible") return true;
            if (part.Attr("layout") != "tb") return false;
            foreach (var child in part.Children)
            {
                if (--budget < 0) return false;
                if (child.Attr("presence") is "hidden" or "invisible") continue;
                if (child.Name is "draw" or "exclGroup" or "breakBefore" or "breakAfter") return false;
                if (child.Name is not ("subform" or "field")) continue;
                string name = child.Attr("name");
                if (name.Length > 256 || child.Child("bind")?.Attr("ref").Length > 0) return false;
                if (child.Name == "subform")
                {
                    var occur = child.Child("occur");
                    int max = int.TryParse(occur?.Attr("max"),out int count) ? count : 1;
                    if (max == -1) max = 10001;
                    for (int i = 0; i < max; i++)
                    {
                        string path = prefix+name+"["+i+"]";
                        if (name.Length == 0 && i > 0 || !groups.Contains(path) &&
                            (i > 0 || occur?.Attr("min") == "0")) break;
                        if (!Flow(child,name.Length == 0 ? prefix : path+".")) return false;
                    }
                    continue;
                }
                if (name.Length == 0 || child.Child("ui") is { } ui &&
                    ui.Children.Any(item => item.Name is not ("textEdit" or "#" or "extras"))) continue;
                string key = prefix+name+"[0]";
                if (key.Length > 1024 || fields.Count >= 10000 || (textBudget -= key.Length) < 0) return false;
                double h = Math.Clamp(Points(child.Attr("h"),22),10,height-48);
                double w = Math.Clamp(Points(child.Attr("w"),width-48),10,width-48);
                if (pages.Count == 0 || y+h > height-24) AddPage();
                if (pages.Count > 128) return false;
                string value = data.GetValueOrDefault(key) ?? child.Child("value")?.Child("text")?.Text() ?? "";
                if (value.Length > 4096 || (textBudget -= value.Length) < 0) return false;
                var field = new Dict
                {
                    ["/Subtype"] = "/Widget", ["/T"] = FieldString(key), ["/FT"] = "/Tx",
                    ["/V"] = FieldString(value), ["/Ff"] = child.Attr("access") is "" or "open" ? "0" : "1",
                    ["/DA"] = "(/Helv 12 Tf", ["/Rect"] = new List<object>
                        { "24",Number(height-y-h),Number(24+w),Number(height-y) }
                };
                fields.Add(field);
                widgets.Add(field);
                y += h;
            }
            return true;
        }
        string rootName = root.Attr("name");
        if (rootName.Length > 256 || !Flow(root,rootName == "" ? "" : rootName+"[0].") || fields.Count == 0) return [];
        catalog["/Pages"] = new Dict
        {
            ["/Type"] = "/Pages", ["/Kids"] = pages,
            ["/MediaBox"] = new List<object> { "0","0",Number(width),Number(height) }
        };
        metadata["xfa.layout"] = "top-to-bottom";
        return fields;
    }
}
