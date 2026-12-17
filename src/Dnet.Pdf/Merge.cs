using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Combines two complete unsigned page graphs in a new document. Incoming AcroForm
    /// fields are grouped under fieldPrefix. Supports font resources, default-on layer configurations
    /// and matching flat tagged trees. As with Extract, document metadata and name trees are omitted.</summary>
    public PdfDocument MergeWith(PdfDocument source,string fieldPrefix="imported",CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(fieldPrefix) || fieldPrefix.Length>120 ||
            fieldPrefix.Any(c=>c<' ' || c>'~' || c=='.')) throw new ArgumentException("Expected a flat field prefix.",nameof(fieldPrefix));
        cancellation.ThrowIfCancellationRequested();
        bool tagged=catalog.ContainsKey("/StructTreeRoot");
        if (tagged!=source.catalog.ContainsKey("/StructTreeRoot") ||
            tagged && !Equals(Resolve(catalog.Get("/Lang")),source.Resolve(source.catalog.Get("/Lang"))))
            throw new NotSupportedException("Expected matching tagged documents and languages.");
        // The intermediate catalog is private. Both source graphs survive a failed merge unchanged.
        var result=new PdfDocument();
        result.Import(this,Enumerable.Range(0,PageCount).ToArray(),cancellation:cancellation);
        var root=result.catalog;
        root.Remove("/AcroForm",out var fields);
        root.Remove("/OCProperties",out var layers);
        root.Remove("/StructTreeRoot",out var structure);
        result.Import(source,Enumerable.Range(0,source.PageCount).ToArray(),cancellation:cancellation,joiningTags:tagged);
        if (structure!=null) result.JoinStructure(structure,PageCount);
        if (layers!=null) result.JoinLayers(layers);
        result.JoinFields(fields,fieldPrefix);
        cancellation.ThrowIfCancellationRequested();
        return result;
    }

    private List<object> Entries(Dict d,string key) =>
        Resolve(d.Get(key)) as List<object> ?? throw Invalid();

    private void JoinStructure(object left,int split)
    {
        Dict Parts(object item,out Reference section,out List<object> children,out List<object> numbers)
        {
            var tree=Dictionary(item);
            if (tree.Keys.Any(k=>k is not ("/Type" or "/K" or "/ParentTree" or "/ParentTreeNextKey")))
                throw new NotSupportedException("Custom structure mappings cannot be combined.");
            section=tree.Get("/K") is Reference id ? id : throw Invalid();
            children=Entries(Dictionary(section),"/K");
            numbers=Entries(Dictionary(tree.Get("/ParentTree")),"/Nums");
            return tree;
        }
        var structure=Parts(left,out var parent,out var children,out var numbers);
        Parts(catalog["/StructTreeRoot"],out _,out var incoming,out var keys);
        foreach (var child in incoming)
        {
            Dictionary(child)["/P"]=parent;
            children.Add(child);
        }
        var map=new Dictionary<object,object>();
        for (int p=0;p<pages.Count;p++)
        {
            var page=Dictionary(pages[p]);
            var pairs=p<split ? numbers : keys;
            if (p==0 || p==split)
            {
                map.Clear();
                for (int j=0;j<pairs.Count;j+=2) map.Add(pairs[j],pairs[j+1]);
            }
            if (!map.TryGetValue(page["/StructParents"],out var references)) throw Invalid();
            page["/StructParents"]=I(p);
            if (p==0) numbers.Clear();
            numbers.Add(I(p));
            numbers.Add(references);
        }
        structure["/ParentTreeNextKey"]=I(PageCount);
        catalog["/StructTreeRoot"]=left;
    }

    private void JoinLayers(object left)
    {
        if (catalog.Get("/OCProperties") is not object right) { catalog["/OCProperties"]=left; return; }
        var a=Dictionary(left);
        var b=Dictionary(right);
        var groups=Entries(a,"/OCGs").Concat(Entries(b,"/OCGs")).ToList();
        var config=new Dict();
        foreach (var layers in new[]{a,b})
        {
            var defaults=Dictionary(layers.Get("/D"));
            if (layers.Keys.Any(k=>k is not ("/OCGs" or "/D")) ||
                defaults.Get("/BaseState") is not (null or "/ON") ||
                defaults.Keys.Any(k=>k is not ("/Order" or "/ON" or "/OFF" or "/Locked" or "/RBGroups" or "/AS" or "/Name" or "/BaseState")))
                throw new NotSupportedException("Expected one default-on layer configuration.");
            foreach (string key in new[]{"/Order","/ON","/OFF","/Locked","/RBGroups","/AS"})
            {
                if (!defaults.ContainsKey(key) && key!="/Order") continue;
                if (!config.ContainsKey(key)) config[key]=new List<object>();
                Entries(config,key).AddRange(defaults.ContainsKey(key) ? Entries(defaults,key) : Entries(layers,"/OCGs"));
            }
        }
        catalog["/OCProperties"]=new Dict{["/OCGs"]=groups,["/D"]=config};
    }

    private void JoinFields(object? left,string prefix)
    {
        if (catalog.Get("/AcroForm") is not object right)
        {
            if (left!=null) catalog["/AcroForm"]=left;
            return;
        }
        var form=left==null ? new Dict{["/Fields"]=new List<object>()} : Dictionary(left);
        var fields=Entries(form,"/Fields");
        if (fields.Any(f=>PdfReader.FieldText(Resolve(Dictionary(f).Get("/T")))==prefix))
            throw new ArgumentException("Field prefix already exists.",nameof(prefix));
        var incoming=Dictionary(right);
        if (incoming.Keys.Any(k=>k is not ("/Fields" or "/DR" or "/DA" or "/Q" or "/NeedAppearances")))
            throw new NotSupportedException("Unsupported form settings.");
        var resources=Resolve(form.Get("/DR")) is Dict dr ? Copy(dr) : new Dict();
        var fonts=Resolve(resources.Get("/Font")) is Dict old ? Copy(old) : new Dict();
        var aliases=new Dictionary<string,string>();
        if (Resolve(incoming.Get("/DR")) is Dict source)
        {
            if (source.Keys.Any(k=>k!="/Font")) throw new NotSupportedException("Expected font-only form resources.");
            if (Resolve(source.Get("/Font")) is Dict imported)
            {
                int n=0;
                foreach (var (key,font) in imported)
                {
                    string alias=key;
                    while (fonts.ContainsKey(alias)) alias="/Merge"+I(++n);
                    fonts.Add(alias,font);
                    aliases[key]=alias;
                }
            }
        }
        resources["/Font"]=fonts;
        form["/DR"]=resources;
        var kids=Entries(incoming,"/Fields");
        var group=new Dict{["/T"]="("+prefix,["/Kids"]=kids,["/Q"]=incoming.Get("/Q") ?? "0"};
        var id=Add(group);
        if (incoming.Get("/DA") is object appearance) group["/DA"]=appearance;
        int budget=1_000_000;
        void Rewrite(Dict field)
        {
            if (field.ContainsKey("/A") || field.ContainsKey("/AA") || field.ContainsKey("/DR"))
                throw new NotSupportedException("Field scripts and local resources require explicit migration.");
            if (Resolve(field.Get("/DA")) is string da)
            {
                if (!da.StartsWith('(') || da.Length>4096 || (budget-=da.Length)<0) throw Invalid();
                var tokens=new PdfSyntax(da[1..]){Editing=true};
                var result=new StringBuilder("(");
                while (tokens.Next() is { Length:>0 } token)
                {
                    if (token.StartsWith('/'))
                        token=aliases.TryGetValue(token,out var alias) ? alias : throw new NotSupportedException("Unknown appearance resource.");
                    else if (token is not ("Tf" or "rg" or "g" or "k" or "Tc" or "Tw" or "Tz" or "Ts") &&
                        !double.TryParse(token,NumberStyles.Float,CultureInfo.InvariantCulture,out _))
                        throw new NotSupportedException("Unsupported default appearance operator.");
                    if (result.Length>1) result.Append(' ');
                    result.Append(token);
                }
                field["/DA"]=result.ToString();
            }
            if (field.Get("/Kids")!=null) foreach (var item in Entries(field,"/Kids")) Rewrite(Dictionary(item));
        }
        Rewrite(group);
        foreach (var kid in kids) Dictionary(kid)["/Parent"]=id;
        fields.Add(id);
        if (Resolve(incoming.Get("/NeedAppearances")) is "true") form["/NeedAppearances"]="true";
        if (left==null && group.Get("/DA") is object da) form["/DA"]=da;
        catalog["/AcroForm"]=left ?? Add(form);
    }
}
