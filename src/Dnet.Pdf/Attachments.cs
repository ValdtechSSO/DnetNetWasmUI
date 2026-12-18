using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>An entry in the embedded-files name tree. Key identifies the entry. FileName is untrusted display text.</summary>
public readonly record struct PdfAttachment(string Key,string FileName,string? Description,int EncodedBytes);

public sealed partial class PdfDocument
{
    /// <summary>Lists up to 1000 embedded files without decoding their contents or opening external paths.</summary>
    public IReadOnlyList<PdfAttachment> Attachments() =>
        AttachmentEntries().Select(e=>e.Entry).ToArray();

    /// <summary>Returns the decoded bytes for one embedded-file key. The caller chooses any output location.
    /// The decode budget is at most 16 MiB and includes intermediate filter results.</summary>
    public byte[] ReadAttachment(string key,int maxBytes=16*1024*1024)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (maxBytes is <1 or >16*1024*1024) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        var entry=AttachmentEntries().FirstOrDefault(e=>e.Entry.Key==key);
        if (entry.Stream==null) throw new KeyNotFoundException("Unknown attachment key.");
        return PdfReader.DecodeStream(entry.Stream,ref maxBytes,Resolve,Bytes(entry.Stream)).ToArray();
    }

    /// <summary>Removes one entry and flattens the remaining embedded-files name tree. Other references
    /// and previous revisions can retain the file. Returns false if the key does not exist.</summary>
    public bool RemoveAttachment(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        Writable();
        var entries=AttachmentEntries();
        if (entries.RemoveAll(e=>e.Entry.Key==key)==0) return false;
        if (entries.Count==0) RemoveAttachmentIndex();
        else
        {
            var names=Copy(Dictionary(catalog.Get("/Names")));
            var remaining=new List<object>(2*entries.Count);
            foreach (var entry in entries) { remaining.Add(entry.Raw); remaining.Add(entry.Spec); }
            names["/EmbeddedFiles"]=new Dict{["/Names"]=remaining};
            Edit(root)["/Names"]=names;
        }
        return true;
    }

    private List<(PdfAttachment Entry,string Raw,object Spec,Dict Stream)> AttachmentEntries()
    {
        var entries=new List<(PdfAttachment,string,object,Dict)>();
        if (catalog.Get("/Names") is not object names ||
            Dictionary(names).Get("/EmbeddedFiles") is not object treeNode) return entries;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        int budget=1048576;
        string Read(object value)
        {
            if (Resolve(value) is not string s || !s.StartsWith('(') || (budget-=s.Length)<0) throw Invalid();
            return DocumentString(s);
        }
        string? last=null;
        foreach (var (token,spec) in TreePairs(treeNode,"/Names",1000))
        {
            if (token is not string raw || string.CompareOrdinal(last,raw)>=0) throw Invalid();
            last=raw;
            string key=Read(raw);
            if (!seen.Add(key)) throw Invalid();
            var file=Dictionary(spec);
            var contents=Dictionary(file.Get("/EF"));
            var stream=Dictionary(contents.Get("/UF") ?? contents.Get("/F"));
            if (stream.ContainsKey("/F") || file.Get("/FS") is "/URL")
                throw new NotSupportedException("External file references are not supported.");
            string name=(file.Get("/UF") ?? file.Get("/F")) is object label ? Read(label) : key;
            string? description=file.Get("/Desc") is object desc ? Read(desc) : null;
            entries.Add((new(key,name,description,data.TryGetValue(stream,out var content) ? content.Length : SourceLength(stream,LargeLimit)),raw,spec,stream));
        }
        return entries;
    }
}
