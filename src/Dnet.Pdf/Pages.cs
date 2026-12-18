namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    private static readonly string[] Inheritable = ["/MediaBox","/CropBox","/Rotate","/Resources"];

    private static Dict Copy(Dict source)
    {
        var copy = new Dict();
        foreach (var (key,value) in source) copy.Add(key,value);
        return copy;
    }

    private Dict Materialize(Reference id)
    {
        var page = Dictionary(id);
        var copy = Copy(page);
        foreach (string key in Inheritable)
            if (Inherited(page,key) is object item) copy[key] = item;
        copy.Remove("/Parent");
        return copy;
    }

    private void FlattenTree(bool preserveOrder=false)
    {
        Writable();
        if (!preserveOrder && (catalog.ContainsKey("/StructTreeRoot") || catalog.ContainsKey("/PageLabels")))
            throw new NotSupportedException("Page assembly requires an untagged document without page labels.");
        if (flat) return;
        var leaves = pages.Select(Materialize).ToArray();
        for (int i=0;i<pages.Count;i++)
        {
            leaves[i]["/Parent"] = tree;
            objects[pages[i].Id] = leaves[i];
            dirty.Add(pages[i].Id);
        }
        foreach (string key in Inheritable) Edit(tree).Remove(key);
        flat = true;
    }

    private void UpdateTree()
    {
        var d = Edit(tree);
        d["/Count"] = I(pages.Count);
        d["/Kids"] = new List<object>(pages.Cast<object>());
    }

    /// <summary>Inserts a blank page. Omit the position to append.</summary>
    public void AddPage(double width = 595,double height = 842,int? position = null)
    {
        int at = position ?? pages.Count;
        if ((uint)at > pages.Count || pages.Count >= MaxPages) throw new ArgumentOutOfRangeException(nameof(position));
        var box = new PdfBox(0,0,width,height).Array();
        FlattenTree();
        pages.Insert(at,Add(new Dict { ["/Type"]="/Page", ["/Parent"]=tree, ["/MediaBox"]=box, ["/Resources"]=new Dict() }));
    }

    /// <summary>Moves one page to a zero-based final position.</summary>
    public void MovePage(int from,int to)
    {
        var page = pages[from];
        _ = pages[to];
        FlattenTree();
        pages.RemoveAt(from);
        pages.Insert(to,page);
    }

    /// <summary>Removes one page. Dangling destinations block saving.</summary>
    public void RemovePage(int index)
    {
        _ = pages[index];
        if (pages.Count == 1 || catalog.ContainsKey("/AcroForm"))
            throw new InvalidOperationException("Keep at least one page and remove form dependencies before deleting pages.");
        FlattenTree();
        pages.RemoveAt(index);
    }

    /// <summary>Rotates one page clockwise by a multiple of 90 degrees.</summary>
    public void RotatePage(int index,int degrees)
    {
        if (degrees%90 != 0) throw new ArgumentOutOfRangeException(nameof(degrees));
        int rotation = (Page(index).Rotation+degrees%360+360)%360;
        Edit(pages[index])["/Rotate"] = I(rotation);
    }

    /// <summary>Changes the visible crop box. Content outside the crop remains in the file.</summary>
    public void CropPage(int index,PdfBox box)
    {
        var media = Page(index).MediaBox;
        if (box.X < media.X || box.Y < media.Y || box.X+box.Width > media.X+media.Width ||
            box.Y+box.Height > media.Y+media.Height) throw new ArgumentOutOfRangeException(nameof(box));
        Edit(pages[index])["/CropBox"] = box.Array();
    }

    /// <summary>Appends all pages, preserving shared resources and direct links within the selection.</summary>
    public void Append(PdfDocument source) => Import(source,Enumerable.Range(0,source.PageCount).ToArray());

    /// <summary>Creates a new document with the requested distinct pages, in order, without catalog metadata.</summary>
    public PdfDocument Extract(params int[] indices)
    {
        var copy = new PdfDocument();
        copy.Import(this,indices);
        return copy;
    }

    /// <summary>Duplicates a page after its original. Pages with dependencies on other pages require a wider selection.</summary>
    public void DuplicatePage(int index)
    {
        Import(this,[index]);
        MovePage(PageCount-1,index+1);
    }

    private void Import(PdfDocument source,int[] indices,AppearanceMode? artworkAppearances=null,
        CancellationToken cancellation=default,bool joiningTags=false)
    {
        if (indices.Length == 0 || indices.Length > MaxPages-pages.Count || indices.Distinct().Count()!=indices.Length)
            throw new ArgumentException("Expected a nonempty selection of distinct pages.",nameof(indices));
        if (source.HasSignatures) throw new NotSupportedException("Importing signatures.");
        var selected = indices.Select(i=>source.pages[i]).ToArray();
        var replacements=new Dictionary<int,Dict>();
        var dependencies=new Dict();
        if (source.catalog.Get("/OCProperties") is object layers)
        {
            if (catalog.ContainsKey("/OCProperties") || artworkAppearances==null && selected.Length!=source.PageCount)
                throw new NotSupportedException("Layer configurations require a whole document and a layer-free target.");
            dependencies["/OCProperties"]=layers;
        }
        if (artworkAppearances!=null)
        {
            foreach (string key in new[]{"/OutputIntents","/Version","/Extensions"})
                if (source.catalog.Get(key) is object item) dependencies[key]=item;
            if (source.original.AsSpan().StartsWith("%PDF-2.0"u8)) dependencies["/Version"]="/2.0";
        }
        else if (source.catalog.ContainsKey("/StructTreeRoot"))
        {
            if (PageCount!=0 && !joiningTags) throw new NotSupportedException("Tagged pages require a new target.");
            if (joiningTags)
            {
                if (selected.Length!=source.PageCount) throw Invalid();
                foreach (string key in new[]{"/StructTreeRoot","/MarkInfo","/Lang","/Version"})
                    if (source.catalog.Get(key) is object item) dependencies[key]=item;
            }
            else source.SelectedTags(selected,replacements,dependencies);
        }
        Dict? form = artworkAppearances==null ? source.SelectedForm(selected,replacements) : null;
        Dict? combined = null;
        if (form != null && catalog.ContainsKey("/AcroForm"))
        {
            var target = Dictionary(catalog.Get("/AcroForm"));
            var existing = SimpleFields(target);
            var incoming = source.SimpleFields(form);
            var names = existing.Select(f=>Dictionary(f).Get("/T")).ToHashSet();
            foreach (var item in incoming)
                if (!names.Add(source.Dictionary(item).Get("/T")))
                    throw new NotSupportedException("Duplicate field name across documents.");
            combined = Copy(target);
            combined["/Fields"] = new List<object>(existing);
        }
        FlattenTree();
        int checkpoint = next;
        long budget = addedBytes;
        var mapped = new Dictionary<int,Reference>();
        var pending = new Queue<int>();
        try
        {
            foreach (var page in selected) mapped.Add(page.Id,Add(new Dict()));
            var extra=(Dict)Clone(dependencies,0);
            Reference? importedForm = null;
            if (form!=null)
            {
                if (combined==null) importedForm = Add(Clone(form,0));
                else
                {
                    var all = (List<object>)combined["/Fields"];
                    foreach (var item in (List<object>)form["/Fields"]) all.Add(Clone(item,0));
                    importedForm = Add(combined);
                }
            }
            foreach (var page in selected)
            {
                cancellation.ThrowIfCancellationRequested();
                var materialized=source.Materialize(page);
                if (artworkAppearances is AppearanceMode include) materialized=source.ArtworkPage(materialized,include);
                var copy = (Dict)Clone(materialized,0);
                copy["/Parent"] = tree;
                objects[mapped[page.Id].Id] = copy;
            }
            while (pending.TryDequeue(out int id))
            {
                cancellation.ThrowIfCancellationRequested();
                object originalValue = replacements.TryGetValue(id,out var replacement) ? replacement : source.objects[id];
                if (originalValue is Dict special && special.Get("/Type") is "/Page" or "/Pages" or "/Catalog")
                    throw new NotSupportedException("Reference outside the selected page set.");
                object value = Clone(originalValue,0);
                if (originalValue is Dict d && (d.Offset != 0 || source.data.ContainsKey(d)))
                {
                    var bytes = source.Bytes(d,MaxBytes-addedBytes);
                    if (addedBytes + bytes.Length > MaxBytes) throw Invalid();
                    addedBytes += bytes.Length;
                    data[(Dict)value] = source.windowed==null ? bytes.ToArray() : bytes;
                }
                objects[mapped[id].Id] = value;
            }
            if (importedForm.HasValue) extra["/AcroForm"]=importedForm.Value;
            foreach (var (key,value) in extra) Edit(root)[key]=value;
            foreach (var page in selected) pages.Add(mapped[page.Id]);
        }
        catch
        {
            for (int i=checkpoint; i<next;i++)
            {
                if (objects.Remove(i,out object? obj) && obj is Dict d) data.Remove(d);
                dirty.Remove(i);
            }
            next = checkpoint;
            addedBytes = budget;
            throw;
        }

        object Clone(object value,int depth)
        {
            if (depth > 64) throw Invalid();
            if (value is Reference r)
            {
                if (r.Generation != 0 || !source.objects.ContainsKey(r.Id) || source==this && r.Id>=checkpoint) throw Invalid();
                if (mapped.TryGetValue(r.Id,out var id)) return id;
                pending.Enqueue(r.Id);
                return mapped[r.Id] = Add("null");
            }
            if (value is List<object> array) return array.Select(item=>Clone(item,depth+1)).ToList();
            if (value is not Dict dict) return value;
            var result = new Dict();
            foreach (var (key,item) in dict) result[key] = Clone(item,depth+1);
            return result;
        }
    }

    // A shared default appearance is safe only for matching built-in font resources.
    private List<object> SimpleFields(Dict form)
    {
        if (form.Count!=3 || form.Get("/DA") is not "(/DnField 12 Tf 0 g" ||
            form.Get("/Fields") is not List<object> fields || Resolve(form.Get("/DR")) is not Dict {Count:1} resources ||
            Resolve(resources.Get("/Font")) is not Dict {Count:1} fonts ||
            Resolve(fonts.Get("/DnField")) is not Dict {Count:4} font || font.Get("/BaseFont") is not "/Courier" ||
            font.Get("/Subtype") is not "/Type1" || font.Get("/Encoding") is not "/WinAnsiEncoding")
            throw new NotSupportedException("Incompatible form resources.");
        foreach (var entry in fields)
        {
            var field = Dictionary(entry);
            if (field.Get("/T") is not string key || !key.StartsWith('(') || key.StartsWith("(\u00fe\u00ff",StringComparison.Ordinal) ||
                field.Get("/FT") is not ("/Ch" or "/Tx" or "/Btn") || field.ContainsKey("/Kids") || field.ContainsKey("/Parent"))
                throw new NotSupportedException("Expected flat named text, choice or button fields.");
        }
        return fields;
    }

    private void SelectedTags(Reference[] selected,Dictionary<int,Dict> replacements,Dict dependencies)
    {
        static NotSupportedException Unsupported() => new("Expected a flat tagged document with per-page MCID arrays.");
        var structure=Dictionary(catalog["/StructTreeRoot"]);
        if (structure.Get("/K") is not Reference section || Dictionary(section).Get("/S") is not "/Document" ||
            Resolve(Dictionary(section).Get("/K")) is not List<object> children ||
            structure.Get("/ParentTree") is not Reference parents ||
            Resolve(Dictionary(parents).Get("/Nums")) is not List<object> numbers || numbers.Count%2!=0 ||
            structure.ContainsKey("/IDTree")) throw Unsupported();
        var byPage=new Dictionary<Reference,List<object>>();
        var byKey=new Dictionary<string,object>();
        for (int i=0;i<numbers.Count;i+=2)
            if (numbers[i] is not string key || !byKey.TryAdd(key,numbers[i+1])) throw Unsupported();
        foreach (var item in children)
        {
            var child=Dictionary(item);
            if (child.Get("/Pg") is not Reference page || child.Get("/K") is not string ||
                !Equals(child.Get("/P"),section)) throw Unsupported();
            if (!byPage.TryGetValue(page,out var list)) byPage.Add(page,list=[]);
            list.Add(item);
        }
        var keep=new List<object>();
        var entries=new SortedDictionary<int,object>();
        foreach (var page in selected)
        {
            var obj=Dictionary(page);
            if (obj.Get("/StructParents") is not string key || !byKey.TryGetValue(key,out var array) ||
                !int.TryParse(key,out int index) || index<0 || !entries.TryAdd(index,array) ||
                !byPage.TryGetValue(page,out var list) || Resolve(array) is not List<object> links ||
                links.Count!=list.Count || obj.ContainsKey("/Annots")) throw Unsupported();
            for (int i=0;i<links.Count;i++)
                if (!Equals(Dictionary(links[i]).Get("/Pg"),page) || !Equals(Dictionary(links[i]).Get("/K"),I(i)))
                    throw Unsupported();
            keep.AddRange(list);
        }
        var document=Copy(Dictionary(section));
        document["/K"]=keep;
        replacements.Add(section.Id,document);
        var subset=new List<object>();
        foreach (var (key,array) in entries) { subset.Add(I(key)); subset.Add(array); }
        replacements.Add(parents.Id,new Dict{["/Nums"]=subset});
        foreach (string key in new[]{"/StructTreeRoot","/MarkInfo","/Lang"})
            if (catalog.Get(key) is object item) dependencies[key]=item;
    }

    // Prune unselected siblings at every field level before cloning the graph.
    private Dict? SelectedForm(Reference[] selected,Dictionary<int,Dict> replacements)
    {
        if (catalog.Get("/AcroForm") is not object value) return null;
        var source = Dictionary(value);
        if (source.ContainsKey("/XFA") || source.ContainsKey("/CO") ||
            Resolve(source.Get("/Fields")) is not List<object> fields)
            throw new NotSupportedException("Cannot isolate calculated or XFA fields.");
        var widgets = new HashSet<Reference>();
        foreach (var id in selected)
            if (Resolve(Dictionary(id).Get("/Annots")) is List<object> annotations)
                foreach (var item in annotations)
                    if (Dictionary(item).Get("/Subtype") is "/Widget")
                    {
                        if (item is not Reference r) throw new NotSupportedException("Inline widget.");
                        widgets.Add(r);
                    }
        if (widgets.Count==0) return null;
        var seen=new HashSet<Reference>();
        List<object> Filter(List<object> items,Reference? parent,int depth)
        {
            var kept=new List<object>();
            foreach (var item in items)
            {
                if (depth>32 || item is not Reference id || !seen.Add(id)) throw Invalid();
                var field=Dictionary(id);
                if (!Equals(field.Get("/Parent"),parent) || field.Get("/FT") is "/Sig")
                    throw new NotSupportedException("Inconsistent or signature field tree.");
                if (Resolve(field.Get("/Kids")) is List<object> children)
                {
                    var subset=Filter(children,id,depth+1);
                    if (subset.Count==0) continue;
                    var copy=Copy(field);
                    copy["/Kids"]=subset;
                    replacements.Add(id.Id,copy);
                }
                else if (!widgets.Remove(id)) continue;
                kept.Add(id);
            }
            return kept;
        }
        var subset=Filter(fields,null,0);
        if (widgets.Count!=0) throw new NotSupportedException("A widget has no field.");
        var form = Copy(source);
        form["/Fields"] = subset;
        return form;
    }
}
