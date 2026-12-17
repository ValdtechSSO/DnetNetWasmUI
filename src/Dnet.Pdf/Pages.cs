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
        if (source.catalog.ContainsKey("/AcroForm") || source.catalog.ContainsKey("/StructTreeRoot") ||
            source.catalog.ContainsKey("/OCProperties") || source.HasSignatures)
            throw new NotSupportedException("Importing interactive forms, tagged pages, layers or signatures.");
        var selected = indices.Select(i=>source.pages[i]).ToArray();
        FlattenTree();
        int checkpoint = next;
        long budget = addedBytes;
        var mapped = new Dictionary<int,Reference>();
        var pending = new Queue<int>();
        try
        {
            foreach (var page in selected) mapped.Add(page.Id,Add(new Dict()));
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
}
