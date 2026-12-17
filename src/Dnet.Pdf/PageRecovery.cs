using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Partial recovery of page artwork. Object IDs refer to the input. Omitted pages include
/// unreachable leaves and missing kids. Physical order may expose abandoned pages. Review before sharing.</summary>
public sealed record PdfPageRecovery(byte[] Bytes,IReadOnlyList<int> RecoveredObjectIds,
    IReadOnlyList<int> OmittedObjectIds,bool UsedPhysicalOrder,int? TruncatedStreamId);

public sealed partial class PdfDocument
{
    /// <summary>Last-resort reconstruction of page content and resources from one damaged classic revision.
    /// Discards annotations, forms, tags, catalog features and metadata. Never use as a sanitizer or for redaction.
    /// With no usable page order, allowPhysicalOrder must be explicitly enabled to include orphan page objects.</summary>
    public static PdfPageRecovery SalvagePages(ReadOnlySpan<byte> pdf,bool allowPhysicalOrder=false)
    {
        if (pdf.Length>MaxBytes || !pdf.StartsWith("%PDF-"u8) ||
            pdf.IndexOf("%%EOF"u8)!=pdf.LastIndexOf("%%EOF"u8) ||
            pdf.IndexOf("startxref"u8)!=pdf.LastIndexOf("startxref"u8)) throw Invalid();
        int eof=pdf.IndexOf("%%EOF"u8);
        if (eof>=0 && !pdf[(eof+5)..].Trim(" \r\n\t"u8).IsEmpty) throw Invalid();
        var bytes=pdf.ToArray();
        var found=ScanClassic(bytes,true,out int catalogId,out _,out var cut);
        if (found.Count==0 || found.Keys.Max()>MaxObjects-2) throw Invalid();
        var doc=new PdfDocument(bytes,found);
        return doc.RecoverLeaves(catalogId,allowPhysicalOrder,cut);
    }

    private PdfDocument(byte[] bytes,Dictionary<int,object> recovered)
    {
        original=bytes;
        objects=recovered;
        next=objects.Keys.Max()+1;
        tree=Add(new Dict { ["/Type"]="/Pages" });
        catalog=new Dict { ["/Type"]="/Catalog",["/Pages"]=tree };
        root=Add(catalog);
        flat=true;
    }

    private static void CheckUnsigned(object value)
    {
        if (value is List<object> array)
            foreach (var item in array) CheckUnsigned(item);
        if (value is not Dict d) return;
        if (d.Get("/Type") is "/Sig" or "/DocTimeStamp" or "/XRef" or "/ObjStm" ||
            d.Get("/FT") is "/Sig" || d.ContainsKey("/ByteRange") || d.ContainsKey("/Encrypt") ||
            d.ContainsKey("/Perms") || d.ContainsKey("/Linearized") ||
            d.Get("/Filter") is "/Standard" or "/Adobe.PubSec") throw Invalid();
        foreach (var child in d.Values) CheckUnsigned(child);
    }

    private static void ReadDamagedIndex(PdfSyntax syntax,string token)
    {
        if (token=="xref")
        {
            int budget=4*MaxObjects+16;
            while ((token=syntax.Next()) is not ("" or "trailer"))
                if (--budget<0 || token is not ("n" or "f") && (token.Length>10 || !token.All(char.IsAsciiDigit)))
                    throw Invalid();
        }
        if (token=="") return;
        if (syntax.Value(syntax.Next()) is not Dict trailer || trailer.ContainsKey("/Prev") ||
            trailer.ContainsKey("/XRefStm")) throw Invalid();
        CheckUnsigned(trailer);
        token=syntax.Next();
        if (token=="") return;
        // Only a final startxref and its offset can follow this single trailer.
        if (token!="startxref") throw Invalid();
        var offset=syntax.Next();
        if (offset!="" && (!offset.All(char.IsAsciiDigit) || syntax.Next()!="")) throw Invalid();
    }

    private PdfPageRecovery RecoverLeaves(int catalogId,bool allowPhysicalOrder,int? cut)
    {
        var leaves=objects.Where(pair=>pair.Value is Dict d && d.Get("/Type") is "/Page")
            .Select(pair=>pair.Key).ToArray();
        if (leaves.Length is 0 or >MaxPages) throw Invalid();
        var missing=new HashSet<int>();
        var order=new List<int>();
        var parents=new Dictionary<int,int>();
        var visited=new HashSet<int>();
        int budget=2_000_000;
        void Walk(int id,int parent,int depth)
        {
            if (id<=0 || id>MaxObjects || depth>64 || !visited.Add(id)) throw Invalid();
            if (id==tree.Id || id==root.Id || objects.GetValueOrDefault(id) is not Dict node)
            {
                missing.Add(id);
                return;
            }
            if (parent!=0) parents.Add(id,parent);
            if (node.Get("/Type") is "/Page") { order.Add(id); return; }
            object? children=node.Get("/Kids");
            if (children is Reference {Generation:0} listId) children=objects.GetValueOrDefault(listId.Id);
            if (node.Get("/Type") is not "/Pages" || children is not List<object> kids)
            {
                missing.Add(id);
                return;
            }
            foreach (var child in kids)
                if (child is Reference {Generation:0} kid) Walk(kid.Id,id,depth+1);
                else throw Invalid();
        }
        if (catalogId!=0 && Dictionary(new Reference(catalogId)).Get("/Pages") is Reference {Generation:0} start &&
            start.Id!=tree.Id && objects.GetValueOrDefault(start.Id) is Dict branch && branch.Get("/Type") is "/Pages")
            Walk(start.Id,0,0);
        else
        {
            var candidates=objects.Where(p=>p.Key!=tree.Id && p.Value is Dict d &&
                d.Get("/Type") is "/Pages" && !d.ContainsKey("/Parent")).Take(2).ToArray();
            if (candidates.Length==1) Walk(candidates[0].Key,0,0);
        }
        bool physical=order.Count==0;
        if (physical)
        {
            if (!allowPhysicalOrder) throw new NotSupportedException("No usable page order. Orphan recovery requires explicit consent.");
            order.AddRange(leaves);
            parents.Clear();
        }
        foreach (int id in order)
        {
            var page=new Dict { ["/Type"]="/Page" };
            try
            {
                var source=Dictionary(new Reference(id));
                foreach (string key in new[]{"/Contents","/Group","/UserUnit","/TrimBox","/ArtBox","/BleedBox"})
                    if (source.Get(key) is object item) page[key]=item;
                int at=id;
                for (int depth=0;depth<=64;depth++)
                {
                    if (--budget<0) throw new NotSupportedException("Page recovery work limit.");
                    foreach (string key in Inheritable)
                        if (source.Get(key) is object item) page.TryAdd(key,item);
                    if (physical)
                    {
                        if (source.Get("/Parent") is not Reference {Generation:0} parent) break;
                        at=parent.Id;
                    }
                    else
                    {
                        if (!parents.TryGetValue(at,out int ancestorId)) break;
                        at=ancestorId;
                    }
                    if (at==tree.Id || objects.GetValueOrDefault(at) is not Dict ancestor || ancestor.Get("/Type") is not "/Pages") break;
                    if (depth==64) throw Invalid();
                    source=ancestor;
                }
                CheckPageDependencies(page,ref budget);
                _=Box(page.Get("/MediaBox") ?? throw Invalid());
                if (page.Get("/CropBox") is object box) _=Box(box);
                if (page.Get("/Rotate") is object rotate &&
                    (!int.TryParse(Resolve(rotate) as string,out int angle) || angle%90!=0)) throw Invalid();
                if (page.Get("/Resources") is object resources && Resolve(resources) is not Dict) throw Invalid();
                if (page.Get("/Contents") is object contents)
                {
                    var value=Resolve(contents);
                    if (value is List<object> list)
                    {
                        foreach (var item in list) if (Resolve(item) is not Dict {Offset:>0}) throw Invalid();
                    }
                    else if (value is not Dict {Offset:>0}) throw Invalid();
                }
            }
            catch (InvalidDataException) { missing.Add(id); continue; }
            page["/Parent"]=tree;
            objects[id]=page;
            pages.Add(new Reference(id));
        }
        if (pages.Count==0) throw Invalid();
        var kept=pages.Select(p=>p.Id).ToArray();
        missing.UnionWith(leaves.Except(kept));
        return new(Save(),Array.AsReadOnly(kept),Array.AsReadOnly(missing.Order().ToArray()),physical,cut);
    }

    private void CheckPageDependencies(Dict page,ref int budget)
    {
        var seen=new HashSet<int>();
        var pending=new Stack<object>(page.Values);
        while (pending.TryPop(out var value))
        {
            if (--budget<0) throw new NotSupportedException("Page recovery work limit.");
            if (value is Reference id)
            {
                if (id.Generation!=0 || !objects.TryGetValue(id.Id,out var nextValue)) throw Invalid();
                if (seen.Add(id.Id)) pending.Push(nextValue);
            }
            else if (value is Dict dict)
            {
                if (dict.Get("/Type") is "/Page" or "/Pages" or "/Catalog" or "/Annot" or "/Action" ||
                    dict.ContainsKey("/AA") || dict.ContainsKey("/JS") || dict.ContainsKey("/OpenAction")) throw Invalid();
                foreach (var item in dict.Values) pending.Push(item);
            }
            else if (value is List<object> list) foreach (var item in list) pending.Push(item);
        }
    }
}
