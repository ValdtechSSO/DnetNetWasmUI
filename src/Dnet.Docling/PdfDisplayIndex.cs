using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // One complete index, no incremental, encrypted or hybrid revisions.
    // The usual indexer remains responsible for every other layout.
    private int[]? displayOffsets;
    private PdfSyntax? displaySyntax;

    private Dict? TryDisplayCatalog()
    {
        int begin=Math.Max(0,bytes.Length-4096);
        var tail=bytes.AsSpan(begin,bytes.Length-begin);
        int eof=tail.LastIndexOf("%%EOF"u8);
        if (eof<0 || !bytes.WhiteSpace(begin+eof+5)) return null;
        int marker=tail[..eof].LastIndexOf("startxref"u8);
        if (marker<0 || !int.TryParse(tail[(marker+9)..eof],out int at) || at<5 || at>=begin+marker) return null;
        var input=new PdfSyntax(bytes) { Position=at, Tokens=displayTokens };
        if (!bytes.AsSpan(at,4).SequenceEqual("xref"u8)) return TryStreamCatalog(input,at,begin+marker);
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
        displayOffsets=offsets;
        displaySyntax=input;
        return Dictionary(root);
    }

    private int[]? displaySlots;

    // Negative offsets identify an object stream. Only inflate it when a
    // requested resource lives there. Restrict this path to direct metadata.
    private Dict? TryStreamCatalog(PdfSyntax input,int at,int marker)
    {
        if (!input.NextInteger(out int self) || self<=0 || input.Next()!="0" || input.Next()!="obj" ||
            input.Value(input.Next()) is not Dict trailer || trailer.Get("/Type") is not "/XRef" ||
            trailer.Get("/Root") is not Reference { Generation:0 } root ||
            trailer.Get("/Length") is not string || input.Next()!="stream") return null;
        input.SkipStream(trailer);
        if (input.Next()!="endobj" || input.Next()!="startxref" || input.Position!=marker+9 ||
            CompleteStreamIndex(trailer,self,at) is not { } index) return null;
        displayOffsets=index.Offsets;
        displaySlots=index.Slots;
        displaySyntax=input;
        if (displayOffsets[self]==at) objects[self]=trailer;
        return Dictionary(root);
    }

    // Only a complete, self-contained base index can decide which physical
    // copies are current. Incremental and hybrid indexes have separate rules.
    private (int[] Offsets,int[] Slots)? CompleteStreamIndex(Dict trailer,int self,int at)
    {
        if (self<=0 || trailer.ContainsKey("/Prev") || trailer.ContainsKey("/Encrypt") || trailer.ContainsKey("/XRefStm") ||
            trailer.Get("/Filter") is not (null or "/FlateDecode") ||
            !int.TryParse(trailer.Get("/Size") as string,out int size) || size is <2 or >100000 || self>=size ||
            trailer.Get("/Index") is { } index && (index is not List<object> { Count:2 } ranges ||
                ranges[0] is not "0" || !int.TryParse(ranges[1] as string,out int n) || n!=size) ||
            trailer.Get("/W") is not List<object> { Count:3 } widths || widths[0] is not "1" ||
            !int.TryParse(widths[1] as string,out int w) || w is <1 or >4 ||
            !int.TryParse(widths[2] as string,out int g) || g is <1 or >4) return null;
        // A PNG predictor adds one filter byte to each encoded xref row.
        bool predicted=trailer.Get("/DecodeParms")!=null;
        if (predicted && (trailer.Get("/DecodeParms") is not Dict parms ||
            !int.TryParse(parms.Get("/Predictor") as string,out int predictor) || predictor is <10 or >15 ||
            parms.Get("/Colors") is not (null or "1") || parms.Get("/BitsPerComponent") is not (null or "8") ||
            !int.TryParse(parms.Get("/Columns") as string,out int columns) || columns!=1+w+g)) return null;
        int length=size*(1+w+g);
        int budget=length+(predicted ? size : 0);
        var data=ReadStream(trailer,ref budget).Span;
        if (data.Length!=length) throw new InvalidDataException("Invalid PDF index length.");
        var offsets=new int[size];
        var slots=new int[size];
        for (int id=0;id<size;id++)
        {
            int kind=data[0],value=Number(data.Slice(1,w)),generation=Number(data.Slice(1+w,g));
            data=data[(1+w+g)..];
            if (kind==0) continue;
            if (id==0 || value<=0) return null;
            if (kind==1 && generation==0 && value<=(id==self ? at : at-1)) offsets[id]=value;
            else if (kind==2 && value<size && generation>=0 && generation<size)
            {
                offsets[id]=-value;
                slots[id]=generation;
            }
            else return null;
        }
        // Some producers mark the trailer stream itself as free. In that
        // case it is available only through startxref, never as a resource.
        if (offsets[self]!=0 && offsets[self]!=at) return null;
        return (offsets,slots);

        static int Number(ReadOnlySpan<byte> field)
        {
            int value=0;
            foreach (byte b in field) value=unchecked((value<<8)|b);
            return value;
        }
    }

    private bool loadingGroup;

    private object ReadDisplayGroup(int group,int requested)
    {
        var offsets=displayOffsets!;
        if (loadingGroup || offsets[group]<=0 || GetObject(group) is not Dict container ||
            container.Get("/Type") is not "/ObjStm" ||
            !int.TryParse(container.Get("/N") as string,out int count) || count<=0 || count>offsets.Length ||
            !int.TryParse(container.Get("/First") as string,out int start) || start<1)
            throw new InvalidDataException("Invalid PDF object stream.");
        loadingGroup=true;
        var stream=PdfInput.Packed(StreamData(container));
        loadingGroup=false;
        var header=new PdfSyntax(stream);
        var values=new PdfSyntax(stream) { Tokens=displayTokens };
        int previous=-1;
        for (int i=0;i<count;i++)
        {
            if (!header.NextInteger(out int member) || !header.NextInteger(out int position) ||
                header.Position>start || position<=previous || position>=stream.Length-start ||
                member<=0 || member>=offsets.Length)
                throw new InvalidDataException("Invalid PDF object stream slot.");
            previous=position;
            if (offsets[member]!=-group) continue;
            if (displaySlots![member]!=i) throw new InvalidDataException("Invalid PDF object stream slot.");
            objects[member]=new PackedValue(values,start+position);
        }
        if (!objects.ContainsKey(requested)) throw new InvalidDataException("Missing packed PDF object.");
        return GetObject(requested)!;
    }

    private object? ReadDisplayObject(int id)
    {
        var offsets=displayOffsets!;
        if ((uint)id>=offsets.Length || offsets[id]==0) return null;
        if (offsets[id]<0) return ReadDisplayGroup(-offsets[id],id);
        var input=displaySyntax!;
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
