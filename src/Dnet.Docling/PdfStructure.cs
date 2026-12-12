using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private readonly Dictionary<(Dict Page,int Id),(string? Role,string? Text)> marked = [];

    // The same MCID may appear on different pages. A structure element may
    // use either an integer child or an explicit marked-content reference.
    private void ReadStructure(Dict catalog)
    {
        if (Optional(catalog.Get("/StructTreeRoot")) is not Dict root) return;
        var roles = Optional(root.Get("/RoleMap")) as Dict;
        var seen = new HashSet<object>();
        int budget = 100000;
        Walk(root.Get("/K"),null,null,null,0);

        void Walk(object? value,Dict? page,string? role,string? text,int depth)
        {
            if (--budget < 0 || depth > 64 || Optional(value) is not { } item) return;
            if (item is List<object> array)
            {
                if (!seen.Add(array)) return;
                foreach (var child in array)
                {
                    if (budget <= 0) break;
                    Walk(child,page,role,array.Count == 1 ? text : null,depth+1);
                }
            }
            else if (item is Dict node)
            {
                if (!seen.Add(node) || node.ContainsKey("/Stm")) return;
                page = Optional(node.Get("/Pg")) as Dict ?? page;
                if (Optional(node.Get("/S")) is string name)
                {
                    for (int i = 0; i < 8 && roles?.Get(name) is string alias; i++) name = alias;
                    if (name is not ("/Span" or "/Link" or "/Em" or "/Strong")) role = name;
                }
                text = Optional(node.Get("/ActualText")) as string ?? text;
                Walk(node.Get("/MCID") ?? node.Get("/K"),page,role,text,depth+1);
            }
            else if (page != null && int.TryParse(item as string,out int id) && id >= 0)
                marked.TryAdd((page,id),(role,text));
        }
    }

    private (string? Role,string? Text) Mark(Dict? page,Dict? scope,string? property,Dict? attributes)
    {
        if (attributes == null && property != null && Optional(scope?.Get("/Properties")) is Dict names)
            attributes = Optional(names.Get(property)) as Dict;
        var actual = Optional(attributes?.Get("/ActualText")) as string;
        if (page != null && int.TryParse(attributes?.Get("/MCID") as string,out int id) &&
            marked.TryGetValue((page,id),out var tag)) return (tag.Role,actual ?? tag.Text);
        return (null,actual);
    }
}
