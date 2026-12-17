namespace Dnet.Pdf;

/// <summary>A flat bookmark targeting a zero-based page in the current document.</summary>
public readonly record struct PdfBookmark(string Title,int PageIndex);

public sealed partial class PdfDocument
{
    /// <summary>Replaces all outlines with direct fit-page destinations. Empty input removes the outlines.</summary>
    public void SetBookmarks(ReadOnlySpan<PdfBookmark> entries)
    {
        Writable();
        if (entries.Length > 10000 || next+entries.Length>MaxObjects) throw Invalid();
        if (entries.IsEmpty) { Edit(root).Remove("/Outlines"); return; }
        var names = new string[entries.Length];
        int budget = 1048576;
        for (int i=0;i<entries.Length;i++)
        {
            _ = pages[entries[i].PageIndex];
            if (string.IsNullOrWhiteSpace(entries[i].Title) || (budget-=entries[i].Title.Length)<0)
                throw new ArgumentException("Expected a nonempty bookmark title within the text budget.");
            names[i] = Text(entries[i].Title);
        }
        var outline = new Dict { ["/Type"]="/Outlines", ["/Count"]=I(entries.Length) };
        var parent = Add(outline);
        Reference previous = default;
        for (int i=0;i<entries.Length;i++)
        {
            var item = new Dict { ["/Title"]=names[i], ["/Parent"]=parent,
                ["/Dest"]=new List<object>{pages[entries[i].PageIndex],"/Fit"} };
            var id = Add(item);
            if (i==0) outline["/First"] = id;
            else { item["/Prev"] = previous; Edit(previous)["/Next"] = id; }
            previous = id;
        }
        outline["/Last"] = previous;
        Edit(root)["/Outlines"] = parent;
    }

    /// <summary>Adds a file to a flat embedded-files name tree. Names must be unique printable ASCII basenames.</summary>
    public void Attach(string name,ReadOnlySpan<byte> content)
    {
        Writable();
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.Length>240 ||
            name.Any(c=>c is < ' ' or > '~' or '/' or '\\' or ':')) throw new ArgumentException("Expected a simple filename.",nameof(name));
        if (content.Length>16*1024*1024 || addedBytes+content.Length>MaxBytes) throw Invalid();
        var names = catalog.Get("/Names") is object originalNames ? Copy(Dictionary(originalNames)) : new Dict();
        var embedded = names.Get("/EmbeddedFiles") is object originalFiles ? Copy(Dictionary(originalFiles)) : new Dict();
        if (embedded.ContainsKey("/Kids") || embedded.ContainsKey("/Limits")) throw new NotSupportedException("Hierarchical name tree.");
        var entries = Resolve(embedded.Get("/Names")) switch
        {
            null => new List<object>(),
            List<object> array when array.Count%2==0 && array.Count<2000 => new List<object>(array),
            _ => throw Invalid()
        };
        int at = 0;
        string key = "("+name;
        while (at<entries.Count)
        {
            if (entries[at] is not string existing || !existing.StartsWith('(')) throw Invalid();
            int order = string.CompareOrdinal(existing,key);
            if (order==0) throw new ArgumentException("Duplicate filename.",nameof(name));
            if (order>0) break;
            at += 2;
        }
        var file = StreamObject(new Dict{["/Type"]="/EmbeddedFile"},content.ToArray());
        var spec = Add(new Dict { ["/Type"]="/Filespec", ["/F"]=key, ["/UF"]=Text(name),
            ["/EF"]=new Dict{["/F"]=file,["/UF"]=file} });
        entries.Insert(at,key);
        entries.Insert(at+1,spec);
        embedded["/Names"] = entries;
        names["/EmbeddedFiles"] = embedded;
        Edit(root)["/Names"] = names;
    }

    /// <summary>Removes the embedded-files name tree. Other references and previous revisions may retain payloads.</summary>
    public void RemoveAttachmentIndex()
    {
        Writable();
        if (catalog.Get("/Names") is not object names) return;
        var copy = Copy(Dictionary(names));
        copy.Remove("/EmbeddedFiles");
        Edit(root)["/Names"] = copy;
    }
}
