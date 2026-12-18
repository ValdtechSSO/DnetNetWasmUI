using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    private string WidgetName(Dict widget)
    {
        var parts=new Stack<string>();
        int budget=1024;
        for (int depth=0;depth<32;depth++)
        {
            if (widget.Get("/T") is object token)
            {
                string name=PdfReader.FieldText(Resolve(token)) ?? throw Invalid();
                if (name.Length==0 || (budget-=name.Length+1)<0) throw Invalid();
                parts.Push(name);
            }
            if (widget.Get("/Parent") is not object parent)
                return parts.Count==0 ? throw Invalid() : string.Join(".",parts);
            widget=Dictionary(parent);
        }
        throw Invalid();
    }

    private Dictionary<string,string> ReadAutomationFields(IReadOnlyList<string>? names)
    {
        var values=new Dictionary<string,string>(StringComparer.Ordinal);
        if (names is null or {Count:0}) return values;
        if (names.Count>128 || names.Any(n=>string.IsNullOrEmpty(n) || n.Length>1024))
            throw new ArgumentException("Invalid field selection.",nameof(names));
        var selected=names.ToHashSet(StringComparer.Ordinal);
        if (selected.Count!=names.Count) throw new ArgumentException("Duplicate field selection.",nameof(names));
        var form=Dictionary(catalog.Get("/AcroForm"));
        if (form.ContainsKey("/XFA") || Resolve(form.Get("/Fields")) is not List<object> roots)
            throw new NotSupportedException("Expected AcroForm fields without XFA.");
        var seen=new HashSet<Dict>();
        int budget=65536;
        void Visit(object node,string prefix,string? type,int restricted,int depth)
        {
            var field=Dictionary(node);
            if (depth>=32 || seen.Count>=8192 || !seen.Add(field)) throw Invalid();
            if (field.Get("/Ff") is object ff)
            {
                if (!int.TryParse(Resolve(ff) as string,NumberStyles.Integer,CultureInfo.InvariantCulture,out int flags))
                    throw Invalid();
                restricted|=flags&(8192|1048576);
            }
            type=Resolve(field.Get("/FT")) as string ?? type;
            string name=prefix;
            if (field.Get("/T") is object part)
            {
                string partial=PdfReader.FieldText(Resolve(part)) ?? throw Invalid();
                if (partial.Length is 0 or >1024 || partial.Contains('.')) throw Invalid();
                name=prefix.Length==0 ? partial : prefix+"."+partial;
                if (name.Length>1024) throw Invalid();
                if (selected.Contains(name))
                {
                    if (restricted!=0 || type is not ("/Tx" or "/Btn" or "/Ch"))
                        throw new NotSupportedException("Only non-sensitive scalar fields are readable.");
                    var raw=Resolve(field.Get("/V") ?? field.Get("/DV"));
                    string value=raw is null or "null" ? "" : PdfReader.FieldText(raw) ?? throw Invalid();
                    if (value.Length>4096 || (budget-=name.Length+value.Length)<0 || !values.TryAdd(name,value))
                        throw Invalid();
                }
            }
            if (Resolve(field.Get("/Kids")) is List<object> kids)
                foreach (var kid in kids) Visit(kid,name,type,restricted,depth+1);
        }
        foreach (var rootField in roots) Visit(rootField,"",null,0,0);
        if (values.Count!=selected.Count) throw new ArgumentException("Unknown field selection.",nameof(names));
        return values;
    }
}
