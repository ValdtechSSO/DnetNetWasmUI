using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    // Normalize only the working graph. The original bytes remain available
    // for incremental saves. Record the indirect owner even for inline arrays.
    private void RepairFormReferences()
    {
        if (HasSignatures || catalog.ContainsKey("/Perms") || !catalog.ContainsKey("/AcroForm")) return;
        int formOwner=root.Id;
        if (Read(catalog.Get("/AcroForm"),ref formOwner) is not Dict form || form.ContainsKey("/XFA")) return;
        int fieldsOwner=formOwner;
        // An explicitly empty tree gives no evidence that page widgets should
        // participate in this form. Never synthesize a field tree from scratch.
        if (Read(form.Get("/Fields"),ref fieldsOwner) is not List<object> { Count:>0 } fields) return;

        int budget=1_000_000;
        var active=pages.ToHashSet();
        var visible=new Dictionary<Dict,(Reference Page,int Owner,object Token)>();
        foreach (var page in pages)
        {
            int owner=page.Id;
            if (Read(Dictionary(page).Get("/Annots"),ref owner) is not List<object> annotations) continue;
            foreach (var token in annotations)
            {
                if (--budget<0) return;
                int widgetOwner=owner;
                if (Read(token,ref widgetOwner) is not Dict widget || widget.Get("/Subtype") is not "/Widget") continue;
                if (visible.TryGetValue(widget,out var existing) && existing.Page!=page)
                    visible[widget]=default; // ambiguous placement
                else visible[widget]=(page,widgetOwner,token);
            }
        }

        // Traverse by identity. Neither duplicate partial names nor multiple
        // appearances of one field are grounds for dropping a field.
        var seen=new HashSet<Dict>();
        var names=new HashSet<string>(StringComparer.Ordinal);
        var widgets=new Dictionary<Dict,int>();
        if (!Visit(fields,fieldsOwner,0)) return;
        var candidates=new Dictionary<string,object?>(StringComparer.Ordinal);
        foreach (var (widget,placement) in visible)
        {
            if (placement.Owner==0) continue;
            widgets.TryAdd(widget,placement.Owner);
            if (seen.Contains(widget) || placement.Token is not Reference || widget.ContainsKey("/Parent") ||
                widget.ContainsKey("/Kids") || widget.Get("/FT") is not ("/Tx" or "/Btn" or "/Ch") ||
                Name(widget) is not { Length:>0 } name || name.Contains('.') || names.Contains(name)) continue;
            if (!candidates.TryAdd(name,placement.Token)) candidates[name]=null;
        }
        foreach (var token in candidates.Values)
        {
            if (token==null) continue;
            fields.Add(token);
            dirty.Add(fieldsOwner);
        }

        int resourcesOwner=formOwner;
        var defaults=Read(form.Get("/DR"),ref resourcesOwner) as Dict;
        var fonts=Read(defaults?.Get("/Font"),ref resourcesOwner) as Dict;
        var inspectedFonts=new HashSet<Dict>();
        foreach (var (widget,owner) in widgets)
        {
            // /Annots is authoritative. /P is optional for detached widgets.
            // Never follow an obsolete /P back into a discarded page tree.
            if (visible.TryGetValue(widget,out var placement))
            {
                if (placement.Owner!=0 && widget.Get("/P") is object link && !Equals(link,placement.Page))
                {
                    widget["/P"]=placement.Page;
                    dirty.Add(owner);
                }
            }
            else if (widget.Get("/P") is Reference page && !active.Contains(page) &&
                (!objects.TryGetValue(page.Id,out var target) || target is Dict d && d.Get("/Type") is "/Page"))
            {
                widget.Remove("/P");
                dirty.Add(owner);
            }

            // Some exported appearances contain a null font reference (0 0 R).
            // Reuse only the same resource name from this form's default fonts.
            int container=owner;
            if (fonts==null || Read(widget.Get("/AP"),ref container) is not Dict ap ||
                Read(ap.Get("/N"),ref container) is not Dict normal ||
                Read(normal.Get("/Resources"),ref container) is not Dict resources ||
                Read(resources.Get("/Font"),ref container) is not Dict local || !inspectedFonts.Add(local)) continue;
            foreach (var (key,value) in local)
            {
                if (--budget<0) throw Invalid();
                if (value is not Reference { Id:0,Generation:0 } || fonts.Get(key) is not Reference font ||
                    objects.GetValueOrDefault(font.Id) is not Dict fontDict || fontDict.Get("/Type") is not "/Font") continue;
                local[key]=font;
                dirty.Add(container);
            }
        }

        string? Name(Dict field)
        {
            int owner=0;
            return Read(field.Get("/T"),ref owner) is string { Length:<=2051 } text && text.StartsWith('(')
                ? PdfReader.FieldText(text) : null;
        }

        bool Visit(List<object> nodes,int parent,int depth)
        {
            if (depth>64) return false;
            foreach (var token in nodes)
            {
                if (--budget<0) return false;
                int owner=parent;
                if (Read(token,ref owner) is not Dict field || !seen.Add(field)) continue;
                if (depth==0 && Name(field) is { } name) names.Add(name);
                if (field.Get("/Subtype") is "/Widget") widgets.Add(field,owner);
                if (Read(field.Get("/Kids"),ref owner) is List<object> kids && !Visit(kids,owner,depth+1)) return false;
            }
            return true;
        }

        object? Read(object? token,ref int owner)
        {
            for (int i=0;token is Reference r;i++)
            {
                if (i>=32 || r.Id<=0 || !objects.TryGetValue(r.Id,out token)) return null;
                owner=r.Id;
            }
            return token;
        }
    }
}
