using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // One contiguous classic xref, no incremental, encrypted or hybrid revisions.
    // The usual indexer remains responsible for every other layout.
    private int[]? classicOffsets;
    private PdfSyntax? classicSyntax;

    private Dict? TryDisplayCatalog()
    {
        int begin=Math.Max(0,bytes.Length-4096);
        var tail=bytes.AsSpan(begin,bytes.Length-begin);
        int eof=tail.LastIndexOf("%%EOF"u8);
        if (eof<0 || !bytes.WhiteSpace(begin+eof+5)) return null;
        int marker=tail[..eof].LastIndexOf("startxref"u8);
        if (marker<0 || !int.TryParse(tail[(marker+9)..eof],out int at) || at<5 || at>=begin+marker ||
            !bytes.AsSpan(at,4).SequenceEqual("xref"u8)) return null;
        var input=new PdfSyntax(bytes) { Position=at, Tokens=displayTokens };
        if (input.Next()!="xref" || input.Next()!="0" || !int.TryParse(input.Next(),out int count) ||
            count is <2 or >100000) return null;
        int start=input.Position;
        while (start<begin+marker && bytes[start] is 9 or 10 or 13 or 32) start++;
        if (20*count>begin+marker-start) return null;
        var offsets=new int[count];
        for (int i=0;i<count;i++)
        {
            int row=start+i*20;
            // Keep the 32 KiB tokenizer window even for large tables.
            _=bytes[row];
            var entry=bytes.AsSpan(row,20);
            if (entry[10]!=32 || entry[16]!=32 || entry[18] is not (13 or 32) || entry[19] is not (10 or 13))
                return null;
            if (entry[17]=='f') continue;
            if (i==0 || entry[17]!='n' || !entry.Slice(11,5).SequenceEqual("00000"u8) ||
                !int.TryParse(entry[..10],out int offset) || offset<5 || offset>=at) return null;
            offsets[i]=offset;
        }
        input.Position=start+20*count;
        if (input.Next()!="trailer" || input.Value(input.Next()) is not Dict trailer ||
            trailer.ContainsKey("/Prev") || trailer.ContainsKey("/Encrypt") || trailer.ContainsKey("/XRefStm") ||
            !int.TryParse(trailer.Get("/Size") as string,out int size) || size!=count ||
            trailer.Get("/Root") is not Reference { Generation:0 } root ||
            input.Next()!="startxref" || input.Position!=begin+marker+9) return null;
        classicOffsets=offsets;
        classicSyntax=input;
        return Dictionary(root);
    }

    private object? ReadClassicObject(int id)
    {
        var offsets=classicOffsets!;
        if ((uint)id>=offsets.Length || offsets[id]==0) return null;
        var input=classicSyntax!;
        input.Position=offsets[id];
        if (!int.TryParse(input.Next(),out int actual) || actual!=id || input.Next()!="0" || input.Next()!="obj")
            throw new InvalidDataException("Invalid PDF object offset.");
        var value=input.Value(input.Next());
        string end=input.Next();
        if (value is Dict dict && end=="stream")
        {
            input.SkipStream(dict);
            end=input.Next();
        }
        if (end!="endobj") throw new InvalidDataException("Missing endobj.");
        return objects[id]=value;
    }
}
