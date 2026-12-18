using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Combines two complete unsigned page graphs in a new document. Incoming AcroForm
    /// fields are grouped under fieldPrefix. Supports font resources, default-on layer configurations
    /// and nested tagged trees with compatible custom maps. As with Extract, document metadata and name trees are omitted.</summary>
    public PdfDocument MergeWith(PdfDocument source,string fieldPrefix="imported",CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(fieldPrefix) || fieldPrefix.Length>120 ||
            fieldPrefix.Any(c=>c<' ' || c>'~' || c=='.')) throw new ArgumentException("Expected a flat field prefix.",nameof(fieldPrefix));
        cancellation.ThrowIfCancellationRequested();
        bool tagged=catalog.ContainsKey("/StructTreeRoot");
        if (tagged!=source.catalog.ContainsKey("/StructTreeRoot"))
            throw new NotSupportedException("Expected two tagged or two untagged documents.");
        // The intermediate catalog is private. Both source graphs survive a failed merge unchanged.
        var result=new PdfDocument();
        result.Import(this,Enumerable.Range(0,PageCount).ToArray(),cancellation:cancellation,joiningTags:tagged);
        var root=result.catalog;
        root.Remove("/AcroForm",out var fields);
        root.Remove("/OCProperties",out var layers);
        root.Remove("/StructTreeRoot",out var structure);
        var language=root.Get("/Lang");
        result.Import(source,Enumerable.Range(0,source.PageCount).ToArray(),cancellation:cancellation,joiningTags:tagged);
        if (structure!=null) result.JoinStructure(structure,PageCount,language);
        if (layers!=null) result.JoinLayers(layers);
        result.JoinFields(fields,fieldPrefix);
        cancellation.ThrowIfCancellationRequested();
        return result;
    }

    private List<object> Entries(Dict d,string key) =>
        Resolve(d.Get(key)) as List<object> ?? throw Invalid();

    private void JoinStructure(object left,int split,object? language)
    {
        var numbers=new List<object>();
        int budget=1_000_000;
        (Dict Root,Reference Top,List<object> Kids) ReadTree(object item,int start,int end)
        {
            var tree=Dictionary(item);
            if (tree.Keys.Any(k=>k is not ("/Type" or "/K" or "/ParentTree" or "/ParentTreeNextKey" or
                "/RoleMap" or "/ClassMap" or "/Namespaces")) || tree.Get("/K") is not Reference top ||
                Dictionary(top).Get("/S") is not "/Document" || !Equals(Dictionary(top).Get("/P"),item))
                throw new NotSupportedException("Expected a Document root without ID or extension trees.");
            var tags=new HashSet<Reference>();
            void CheckTags(Reference parent,List<object> children,int depth)
            {
                if (depth>64 || (budget-=children.Count)<0) throw Invalid();
                foreach (var entry in children)
                {
                    if (entry is not Reference id || !tags.Add(id)) throw Invalid();
                    var tag=Dictionary(id);
                    if (!Equals(tag.Get("/P"),parent) || tag.Get("/S") is not string) throw Invalid();
                    if (Resolve(tag.Get("/K")) is List<object> nested) CheckTags(id,nested,depth+1);
                    else if (tag.Get("/K") is Reference child && Dictionary(child).Get("/S")!=null)
                        CheckTags(id,[child],depth+1);
                }
            }
            CheckTags(top,Entries(Dictionary(top),"/K"),0);
            var keys=new Dictionary<string,object>();
            var seen=new HashSet<Dict>();
            void ReadKeys(Dict node,int depth)
            {
                if (depth>32 || !seen.Add(node) || --budget<0) throw Invalid();
                if (node.ContainsKey("/Kids"))
                {
                    if (node.ContainsKey("/Nums")) throw Invalid();
                    foreach (var kid in Entries(node,"/Kids")) ReadKeys(Dictionary(kid),depth+1);
                    return;
                }
                var pairs=Entries(node,"/Nums");
                if (pairs.Count%2!=0 || (budget-=pairs.Count)<0) throw Invalid();
                for (int j=0;j<pairs.Count;j+=2)
                    if (pairs[j] is not string key || !keys.TryAdd(key,pairs[j+1])) throw Invalid();
            }
            ReadKeys(Dictionary(tree.Get("/ParentTree")),0);
            void Remap(Dict obj,string name,Reference page)
            {
                if (obj.Get(name) is not string key || !keys.Remove(key,out var entry)) throw Invalid();
                if (name=="/StructParents")
                {
                    if (Resolve(entry) is not List<object> array || (budget-=array.Count)<0) throw Invalid();
                    for (int j=0;j<array.Count;j++)
                        if (array[j] is not Reference leafId || !tags.Contains(leafId) ||
                            Dictionary(leafId) is not { } leaf || !Equals(leaf.Get("/Pg"),page) ||
                            !Equals(leaf.Get("/K"),I(j))) throw Invalid();
                }
                else if (entry is not Reference link || !tags.Contains(link) ||
                    Resolve(Dictionary(link).Get("/K")) is not Dict objr || objr.Get("/Type") is not "/OBJR" ||
                    !ReferenceEquals(Resolve(objr.Get("/Obj")),obj)) throw Invalid();
                numbers.Add(obj[name]=I(numbers.Count/2));
                numbers.Add(entry);
            }
            for (int i=start;i<end;i++)
            {
                var page=Dictionary(pages[i]);
                Remap(page,"/StructParents",pages[i]);
                if (Resolve(page.Get("/Annots")) is List<object> annotations)
                    foreach (var annotation in annotations)
                        if (Dictionary(annotation) is { } a && a.ContainsKey("/StructParent")) Remap(a,"/StructParent",pages[i]);
            }
            if (keys.Count!=0) throw new NotSupportedException("Unmapped structure parents.");
            return (tree,top,Entries(Dictionary(top),"/K"));
        }
        var (root,top,children)=ReadTree(left,0,split);
        var (other,incoming,items)=ReadTree(catalog["/StructTreeRoot"],split,pages.Count);
        foreach (string key in new[]{"/RoleMap","/ClassMap"})
        {
            if (other.Get(key) is not object value) continue;
            var map=root.Get(key) is object old ? Copy(Dictionary(old)) : new Dict();
            foreach (var (name,target) in Dictionary(value))
                if (!map.TryAdd(name,target) && !Equals(map[name],target))
                    throw new NotSupportedException("Conflicting custom structure mapping: "+name);
            root[key]=map;
        }
        if (other.ContainsKey("/Namespaces"))
        {
            var namespaces=root.ContainsKey("/Namespaces") ? Entries(root,"/Namespaces") : new List<object>();
            foreach (var entry in Entries(other,"/Namespaces"))
            {
                var definition=Dictionary(entry);
                if (definition.Get("/NS") is not string uri) throw Invalid();
                if (namespaces.Count>=256) throw Invalid();
                var existing=namespaces.FirstOrDefault(n=>Equals(Dictionary(n).Get("/NS"),uri));
                if (existing==null) { namespaces.Add(entry); continue; }
                if (uri!="("+Pdf2Namespace || definition.Count!=2 || Dictionary(existing).Count!=2)
                    throw new NotSupportedException("Overlapping custom namespaces.");
                foreach (var tag in objects.Values.OfType<Dict>())
                    if (Equals(tag.Get("/NS"),entry)) tag["/NS"]=existing;
            }
            root["/Namespaces"]=namespaces;
            catalog["/Version"]="/2.0";
        }
        var incomingLanguage=Dictionary(incoming).Get("/Lang") ?? catalog.Get("/Lang");
        if (language!=null) catalog["/Lang"]=language;
        foreach (var item in items)
        {
            var child=Dictionary(item);
            if (!Equals(child.Get("/P"),incoming)) throw Invalid();
            child["/P"]=top;
            if (incomingLanguage!=null && !Equals(incomingLanguage,Dictionary(top).Get("/Lang") ?? language))
                child.TryAdd("/Lang",incomingLanguage);
            children.Add(item);
        }
        root["/ParentTree"]=Add(new Dict { ["/Nums"]=numbers });
        root["/ParentTreeNextKey"]=I(numbers.Count/2);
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
