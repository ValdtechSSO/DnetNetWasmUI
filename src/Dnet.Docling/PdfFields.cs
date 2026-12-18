using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    internal static string? FieldText(object? item) => item switch
    {
        string s when s.StartsWith("(\u00fe\u00ff",StringComparison.Ordinal) =>
            Encoding.BigEndianUnicode.GetString(Encoding.Latin1.GetBytes(s[3..])),
        string s when s.StartsWith('(') || s.StartsWith('/') => s[1..],
        _ => null
    };

    private bool PasswordField(Dict field)
    {
        for (int i = 0; i < 32; i++)
        {
            if (int.TryParse(Optional(field.Get("/Ff")) as string,out int flags)) return (flags&8192) != 0;
            if (Optional(field.Get("/Parent")) is not Dict parent) return false;
            field = parent;
        }
        return true;
    }

    private void ReadFields(Dict catalog,IReadOnlyDictionary<string,string>? replacements,bool importingXfa=false)
    {
        if (Optional(catalog.Get("/AcroForm")) is not Dict form) return;
        var fields = Optional(form.Get("/Fields")) as List<object> ?? [];
        if (form.ContainsKey("/XFA")) metadata["xfa.present"] = "true";
        var xfa = ReadXfa(form,out var template,displayOnly && fields.Count!=0);
        var seen = new HashSet<Dict>();
        int budget = 1_000_000;
        if (fields.Count == 0 && template != null && Optional(catalog.Get("/NeedsRendering")) is "true")
        {
            // Import only scripts actually consumed by the bounded expression parser and layout engine.
            // Keep the conservative compatibility warning for general extraction.
            HashSet<Part>? accepted=importingXfa ? [] : null;
            FlowXfa(catalog,template,xfa,controls=>Visit(controls,"",0),accepted);
            if (template.All("script").Any(s=>accepted!=null ? !accepted.Contains(s) :
                s.Attr("contentType") is not ("" or "application/x-formcalc")))
                metadata["compatibility.xfa-script"] = "true";
            if (xfaFormulas == null) metadata["compatibility.xfa-layout"] = "true";
            if (metadata.Keys.Any(k=>k.StartsWith("xfa.unresolved.",StringComparison.Ordinal)))
                metadata["compatibility.xfa-script"] = "true";
            return;
        }
        if (displayOnly)
        {
            // Fixed-layout XFA values are needed only by widgets on the selected page.
            if (xfa.Count>0) displayValues=xfa;
            return;
        }
        if (form.ContainsKey("/XFA")) metadata["compatibility.xfa-layout"] = "true";
        Visit(fields,"",0);

        void Visit(List<object> nodes,string prefix,int depth)
        {
            if (depth > 32) return;
            foreach (var node in nodes)
            {
                if (--budget < 0 || seen.Count >= 10000) return;
                if (Optional(node) is not Dict field || !seen.Add(field) || PasswordField(field)) continue;
                string name = FieldText(Optional(field.Get("/T"))) ?? "";
                string key = prefix.Length == 0 ? name : name.Length == 0 ? prefix : prefix+"."+name;
                if (key.Length > 1024 || (budget -= key.Length) < 0) return;
                var raw = Optional(field.Get("/V"));
                string? value;
                if (raw is List<object> choices)
                {
                    var text = new StringBuilder();
                    foreach (var choice in choices.Take(256))
                    {
                        if (FieldText(Optional(choice)) is not { } entry) continue;
                        if (text.Length != 0) text.Append(", ");
                        if (entry.Length > budget-text.Length) return;
                        text.Append(entry);
                    }
                    value = text.ToString();
                }
                else value = FieldText(raw);
                if (name.Length != 0 && key.Length <= 1024)
                {
                    if (field.Get("/FT") is "/Sig" && raw is Dict signature) RecordSignature(key,signature);
                    if (value == null && field.Get("/FT") is "/Tx" or "/Ch" && xfa.TryGetValue(key,out var bound))
                    {
                        value = bound;
                        field["/V"] = FieldString(value);
                        changed.Add(field);
                    }
                    if (raw is not List<object>)
                        value = PrepareField(field,key,value,replacements,ref budget);
                }
                if (key.Length != 0 && value != null && (budget -= value.Length) >= 0)
                    metadata.TryAdd("form."+key,value);
                if (Optional(field.Get("/Kids")) is List<object> children) Visit(children,key,depth+1);
            }
        }
    }

    private Dictionary<string,string>? displayValues;

    private void BindDisplayValues(List<object> annotations)
    {
        if (displayValues==null) return;
        int budget=1_000_000;
        var ancestors=new List<Dict>();
        foreach (var item in annotations)
        {
            if (Optional(item) is not Dict widget || PasswordField(widget)) continue;
            ancestors.Clear();
            for (Dict? field=widget;field!=null;field=Optional(field.Get("/Parent")) as Dict)
            {
                if (ancestors.Count>32 || --budget<0) return;
                ancestors.Add(field);
            }
            string key="";
            for (int i=ancestors.Count-1;i>=0;i--)
            {
                var field=ancestors[i];
                string? name=FieldText(Optional(field.Get("/T")));
                if (string.IsNullOrEmpty(name)) continue;
                if (name.Length>1024 || (budget-=key.Length+name.Length)<0) return;
                key=key.Length==0 ? name : key+"."+name;
                if (field.Get("/FT") is "/Tx" or "/Ch" && Optional(field.Get("/V"))==null &&
                    displayValues.TryGetValue(key,out var bound))
                {
                    field["/V"]=FieldString(bound);
                    changed.Add(field);
                }
            }
        }
    }

    // Only the members designated by this revision can replace live objects.
    // Validate both the member ID and its ordinal in the stream header.
    private void ReadPackedUpdates(Dictionary<int,(int Stream,int Slot)> packed, Dictionary<int,int> offsets)
    {
        static NotSupportedException Unsupported() => new("Unsupported PDF object stream revision.");
        foreach (var group in packed.GroupBy(p => p.Value.Stream))
        {
            if (!offsets.ContainsKey(group.Key) || objects[group.Key] is not Dict container ||
                container.Get("/Type") is not "/ObjStm" || !int.TryParse(container.Get("/N") as string,out int count) ||
                count is < 1 or > 100000 || !int.TryParse(container.Get("/First") as string,out int start)) throw Unsupported();
            string text = StreamText(container);
            if (start <= 0 || start >= text.Length) throw Unsupported();
            var header = new PdfSyntax(text[..start]);
            var slots = new (int Id,int Offset)[count];
            for (int i = 0; i < count; i++)
            {
                if (!int.TryParse(header.Next(),out int member) || !int.TryParse(header.Next(),out int offset) ||
                    offset < 0 || offset >= text.Length-start || i > 0 && offset <= slots[i-1].Offset) throw Unsupported();
                slots[i] = (member,offset);
            }
            foreach (var (member,entry) in group)
            {
                int slot = entry.Slot;
                if (slot >= count || slots[slot].Id != member) throw Unsupported();
                int stop = slot+1 < count ? start+slots[slot+1].Offset : text.Length;
                var inputObject = new PdfSyntax(text[(start+slots[slot].Offset)..stop]) { Editing = editing };
                objects[member] = inputObject.Value(inputObject.Next());
                if (inputObject.Next() != "") throw Unsupported();
            }
        }
    }
}
