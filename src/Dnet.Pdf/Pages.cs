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

    private void FlattenTree()
    {
        Writable();
        if (catalog.ContainsKey("/StructTreeRoot") || catalog.ContainsKey("/PageLabels"))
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

    private void Import(PdfDocument source,int[] indices)
    {
        if (indices.Length == 0 || indices.Length > MaxPages-pages.Count || indices.Distinct().Count()!=indices.Length)
            throw new ArgumentException("Expected a nonempty selection of distinct pages.",nameof(indices));
        if (source.catalog.ContainsKey("/StructTreeRoot") ||
            source.catalog.ContainsKey("/OCProperties") || source.HasSignatures)
            throw new NotSupportedException("Importing tagged pages, layers or signatures.");
        var selected = indices.Select(i=>source.pages[i]).ToArray();
        Dict? form = source.SelectedForm(selected);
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
                var copy = (Dict)Clone(source.Materialize(page),0);
                copy["/Parent"] = tree;
                objects[mapped[page.Id].Id] = copy;
            }
            while (pending.TryDequeue(out int id))
            {
                object originalValue = source.objects[id];
                if (originalValue is Dict special && special.Get("/Type") is "/Page" or "/Pages" or "/Catalog")
                    throw new NotSupportedException("Reference outside the selected page set.");
                object value = Clone(originalValue,0);
                if (originalValue is Dict d && (d.Offset != 0 || source.data.ContainsKey(d)))
                {
                    var bytes = source.Bytes(d);
                    if (addedBytes + bytes.Length > MaxBytes) throw Invalid();
                    addedBytes += bytes.Length;
                    data[(Dict)value] = bytes.ToArray();
                }
                objects[mapped[id].Id] = value;
            }
            if (importedForm.HasValue) Edit(root)["/AcroForm"] = importedForm.Value;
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

    // A flat field and its widget share an object. Copying the whole source
    // AcroForm would otherwise drag unselected pages into an extraction.
    private Dict? SelectedForm(Reference[] selected)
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
        var subset = new List<object>();
        foreach (var field in fields)
            if (field is Reference r && widgets.Remove(r))
            {
                var d = Dictionary(field);
                if (d.ContainsKey("/Kids") || d.ContainsKey("/Parent") || d.Get("/FT") is "/Sig")
                    throw new NotSupportedException("Nested or signature field.");
                subset.Add(field);
            }
        if (widgets.Count!=0) throw new NotSupportedException("Expected combined fields and widgets.");
        var form = Copy(source);
        form["/Fields"] = subset;
        return form;
    }
}
