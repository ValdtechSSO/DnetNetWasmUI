using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

/// <summary>A source structure element in a tagged PDF. The parent chain is independent of inferred headings.</summary>
public sealed class DocumentStructureNode
{
    internal DocumentStructureNode(int index, DocumentStructureNode? parent, string role, string? title, string? language, string? alt)
    {
        Index = index;
        Parent = parent;
        Role = role;
        Title = title;
        Language = language;
        AlternativeText = alt;
    }

    /// <summary>Zero-based index in the document's source structure, in depth-first order.</summary>
    public int Index { get; }
    internal int RowSpan { get; set; } = 1;
    internal int ColumnSpan { get; set; } = 1;
    /// <summary>Containing source element, or null for a top-level element.</summary>
    public DocumentStructureNode? Parent { get; }
    /// <summary>Resolved structure type without the PDF name prefix, such as Sect, H2 or P.</summary>
    public string Role { get; }
    /// <summary>Optional title supplied by the PDF author.</summary>
    public string? Title { get; }
    /// <summary>Language declared directly on this element, if present.</summary>
    public string? Language { get; }
    /// <summary>Accessible description supplied by the author.</summary>
    public string? AlternativeText { get; }
}

internal sealed record PdfTag(int Order, DocumentStructureNode Owner, string? Text);

internal sealed partial class PdfReader
{
    private readonly List<DocumentStructureNode> structure = [];
    private readonly Dictionary<(Dict Scope,int Id),PdfTag?> marked = [];
    private readonly Dictionary<int,List<object>> parentTree = [];

    // When /Pg is absent, a page or form's StructParents key selects a
    // reverse index. The array position is the MCID, not the reading order.
    private void ReadStructure(Dict catalog)
    {
        if (Optional(catalog.Get("/StructTreeRoot")) is not Dict root) return;
        var roles = Optional(root.Get("/RoleMap")) as Dict;
        var seen = new HashSet<object>();
        int budget = 100000, order = 0, strings = 4 * 1024 * 1024;
        Walk(root.Get("/K"),null,null,null,null,null,0);
        IndexParents(root.Get("/ParentTree"),0);

        string? Label(Dict node,string key)
        {
            if (Optional(node.Get(key)) is not string value || value.Length > Math.Min(strings,16384)) return null;
            strings -= value.Length;
            return FieldText(value);
        }

        void IndexParents(object? value,int depth)
        {
            if (--budget < 0 || depth > 64 || Optional(value) is not Dict node || !seen.Add(node)) return;
            if (Optional(node.Get("/Nums")) is List<object> pairs)
                for (int i = 0; i+1 < pairs.Count && --budget >= 0; i += 2)
                    if (int.TryParse(Optional(pairs[i]) as string,out int key) && key >= 0 &&
                        Optional(pairs[i+1]) is List<object> array)
                        parentTree.TryAdd(key,array);
            if (Optional(node.Get("/Kids")) is List<object> kids)
                foreach (var child in kids)
                {
                    if (budget <= 0) break;
                    IndexParents(child,depth+1);
                }
        }

        void Walk(object? value,Dict? scope,Dict? element,DocumentStructureNode? parent,
            DocumentStructureNode? owner,string? text,int depth)
        {
            if (--budget < 0 || depth > 64 || Optional(value) is not { } item) return;
            if (item is List<object> array)
            {
                if (!seen.Add(array)) return;
                foreach (var child in array)
                {
                    if (budget <= 0) break;
                    int before = order;
                    Walk(child,scope,element,parent,owner,text,depth+1);
                    // A replacement covers the entire marked sequence. Only
                    // its first logical child emits text. Later children still
                    // retain their painted words and source coordinates.
                    if (text != null && order != before) text = "(";
                }
            }
            else if (item is Dict node)
            {
                if (!seen.Add(node) || node.Get("/Type") is "/OBJR") return;
                if (node.Get("/Pg") is { } pg) scope = Optional(pg) as Dict;
                if (node.Get("/Stm") is { } stream)
                {
                    if (Optional(stream) is not Dict form) return;
                    scope = form;
                }
                if (Optional(node.Get("/S")) is string name && name.StartsWith('/') && name.Length is > 1 and <= 256)
                {
                    for (int i = 0; i < 8 && Optional(roles?.Get(name)) is string alias &&
                        alias.StartsWith('/') && alias.Length is > 1 and <= 256; i++) name = alias;
                    element = node;
                    parent = new(structure.Count,parent,name[1..],Label(node,"/T"),Label(node,"/Lang"),Label(node,"/Alt"));
                    if (name is "/TD" or "/TH" && Optional(node.Get("/A")) is Dict attributes)
                    {
                        if (int.TryParse(attributes.Get("/RowSpan") as string,out int h) && h > 0) parent.RowSpan = h;
                        if (int.TryParse(attributes.Get("/ColSpan") as string,out int w) && w > 0) parent.ColumnSpan = w;
                    }
                    structure.Add(parent);
                    // Inline spans keep the paragraph. A list item's label and
                    // body frequently have intermediate P elements of their own.
                    if (owner == null || parent.Role is "Document" or "Part" or "Sect" or "Div" or "L"
                        or "LI" or "Figure" or "Caption" or "Note" or "Formula" or "Code"
                        or "BlockQuote" or "H" or "H1" or "H2" or "H3" or "H4" or "H5" or "H6" or "Title"
                        or "Table" or "TD" or "TH" || parent.Role == "P" && owner.Role is not ("LI" or "BlockQuote" or "TD" or "TH"))
                        owner = parent;
                }
                text = Optional(node.Get("/ActualText")) as string ?? text;
                Walk(node.Get("/MCID") ?? node.Get("/K"),scope,element,parent,owner,text,depth+1);
            }
            else if ((scope ?? element) is { } key && owner != null && int.TryParse(item as string,out int id) && id >= 0)
            {
                // Duplicate claims cannot establish an unambiguous semantic order.
                if (!marked.TryAdd((key,id),new(order++,owner,text))) marked[(key,id)] = null;
            }
        }
    }

    private (PdfTag? Tag,string? Text) Mark(Dict scope,Dict? resources,string? property,Dict? attributes)
    {
        if (attributes == null && property != null && Optional(resources?.Get("/Properties")) is Dict names)
            attributes = Optional(names.Get(property)) as Dict;
        var actual = Optional(attributes?.Get("/ActualText")) as string;
        if (!int.TryParse(Optional(attributes?.Get("/MCID")) as string,out int id) || id < 0) return (null,actual);
        if (!marked.TryGetValue((scope,id),out var tag) &&
            int.TryParse(Optional(scope.Get("/StructParents")) as string,out int key) &&
            parentTree.TryGetValue(key,out var parents) && id < parents.Count && Optional(parents[id]) is Dict parent)
            marked.TryGetValue((parent,id),out tag);
        return (tag,actual ?? tag?.Text);
    }
}
