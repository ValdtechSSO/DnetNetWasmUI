using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Returns the byte count needed for a tentative first-page preview, or zero when
    /// unknown. Supply the first 1024 bytes. The declared file length is checked when provided.</summary>
    public static int FirstPageByteCount(ReadOnlySpan<byte> prefix,long? fileLength=null)
    {
        if (!prefix.StartsWith("%PDF-"u8)) return 0;
        try
        {
            var input=new PdfSyntax(Encoding.Latin1.GetString(prefix[..Math.Min(prefix.Length,1024)])){Editing=true};
            if (!int.TryParse(input.Next(),out _) || input.Next()!="0" || input.Next()!="obj" ||
                input.Value(input.Next()) is not Dict header || input.Next()!="endobj" ||
                header.Get("/Linearized") is not ("1" or "1.0") ||
                header.Get("/P") is not (null or "0") ||
                !int.TryParse(header.Get("/N") as string,out int pages) || pages is <1 or >MaxPages ||
                !int.TryParse(header.Get("/L") as string,out int total) || total>MaxBytes ||
                fileLength!=null && total!=fileLength ||
                !int.TryParse(header.Get("/E") as string,out int end) || end<=input.Position || end>=total)
                return 0;
            return end;
        }
        catch (InvalidDataException) { return 0; }
    }

    // Only the first section may be consulted. Never expose a mutable or savable
    // partial original, and never follow a /Prev pointer beyond the received range.
    internal static byte[] FirstPageSnapshot(ReadOnlySpan<byte> prefix)
    {
        int end=FirstPageByteCount(prefix);
        if (end==0 || end>prefix.Length) throw Invalid();
        var bytes=prefix[..end].ToArray();
        var input=new PdfSyntax(new PdfInput(bytes)){Editing=true};
        input.Next(); input.Next(); input.Next();
        var header=(Dict)input.Value(input.Next());
        if (!int.TryParse(header.Get("/O") as string,out int first) ||
            input.Next()!="endobj" || input.Next()!="xref") throw Invalid();
        int remaining=MaxObjects+1;
        var offsets=new Dictionary<int,int>();
        while (input.Next() is string key && key!="trailer")
        {
            if (!int.TryParse(key,out int id) || id<0 || !int.TryParse(input.Next(),out int count) ||
                count<1 || count>remaining || id>MaxObjects+1-count) throw Invalid();
            remaining-=count;
            for (int i=0;i<count;i++)
            {
                if (!int.TryParse(input.Next(),out int offset) || !int.TryParse(input.Next(),out int generation))
                    throw Invalid();
                string status=input.Next();
                if (status=="f") continue;
                if (status!="n" || generation!=0 || offset<0 || offset>=end || !offsets.TryAdd(id+i,offset))
                    throw Invalid();
            }
        }
        if (input.Value(input.Next()) is not Dict trailer || trailer.ContainsKey("/Encrypt") ||
            trailer.ContainsKey("/XRefStm") || input.Next()!="startxref" || input.Next()!="0" ||
            !offsets.TryGetValue(first,out int position) || position<input.Position ||
            !bytes.AsSpan(position).StartsWith(Encoding.ASCII.GetBytes(I(first)+" 0 obj"))) throw Invalid();
        var found=ScanClassic(bytes,false,out int root,out _,out _,input.Position);
        if (root==0 || !Equals(trailer.Get("/Root"),new Reference(root)) || found.Keys.Max()>MaxObjects-2 ||
            found.GetValueOrDefault(root) is not Dict catalog || catalog.Keys.Any(k=>k is "/Perms" or "/AcroForm" or "/OCProperties") ||
            found.GetValueOrDefault(first) is not Dict page || page.Get("/Type") is not "/Page" ||
            !page.ContainsKey("/MediaBox") || page.ContainsKey("/Annots")) throw Invalid();
        var doc=new PdfDocument(bytes,found);
        page["/Parent"]=doc.tree;
        doc.pages.Add(new(first));
        return doc.Save();
    }
}
