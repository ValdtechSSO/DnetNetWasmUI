namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Recovers an unsigned classic PDF cut off after its last complete object, without a trailer.
    /// Requires a unique catalog, direct stream lengths and no previous revision. Writes only the reachable graph.
    /// Review the result manually. Trailer metadata and identifiers cannot be recovered.</summary>
    public static byte[] RecoverMissingTrailer(ReadOnlySpan<byte> pdf)
    {
        if (pdf.Length>MaxBytes-128 || !pdf.StartsWith("%PDF-"u8) || pdf.IndexOf("%%EOF"u8)>=0 ||
            pdf.IndexOf("startxref"u8)>=0) throw Invalid();
        var found=ScanClassic(pdf.ToArray(),false,out int rootId,out int end,out _);
        int max=found.Count>0 ? found.Keys.Max() : 0;
        if (rootId==0) throw Invalid();
        byte[] trailer=Encoding.ASCII.GetBytes($"\ntrailer << /Size {I(max+1)} /Root {I(rootId)} 0 R >>\n%%EOF\n");
        var recovered=new byte[end+trailer.Length];
        pdf[..end].CopyTo(recovered);
        trailer.CopyTo(recovered,end);
        return new PdfDocument(recovered).Save(PdfSaveMode.PreserveNumbers);
    }

    private static Dictionary<int,object> ScanClassic(byte[] bytes,bool salvage,out int rootId,out int end,out int? truncated,int startAt=0,List<int>? repairs=null,bool preview=false)
    {
        var input=new Dnet.Docling.PdfSyntax(new Dnet.Docling.PdfInput(bytes)) { Editing=true,Position=startAt };
        rootId=end=0;
        truncated=null;
        var found=new Dictionary<int,object>();
        while (input.Next() is { Length:>0 } token)
        {
            if (salvage && token is ("xref" or "trailer"))
            {
                ReadDamagedIndex(input,token);
                break;
            }
            if (token=="xref")
            {
                // Refuse to discard a later revision or objects after a damaged table.
                int entries=0;
                while (input.Next() is { Length:>0 } first)
                {
                    if (!int.TryParse(first,NumberStyles.None,CultureInfo.InvariantCulture,out int start) ||
                        !int.TryParse(input.Next(),NumberStyles.None,CultureInfo.InvariantCulture,out int count) ||
                        count<1 || count>MaxObjects+1-entries || start>MaxObjects+1-count) throw Invalid();
                    entries+=count;
                    for (int i=0;i<count;i++)
                    {
                        var offset=input.Next();
                        var generation=input.Next();
                        if (offset.Length!=10 || generation.Length!=5 || !offset.All(char.IsAsciiDigit) ||
                            !generation.All(char.IsAsciiDigit) || input.Next() is not ("n" or "f")) throw Invalid();
                    }
                }
                break;
            }
            if (!int.TryParse(token,out int id) || id is <1 or >MaxObjects || found.ContainsKey(id) ||
                input.Next()!="0" || input.Next()!="obj") throw Invalid();

            var value=input.Value(input.Next());
            string marker=input.Next();
            if (salvage) CheckUnsigned(value,preview);
            if (value is Dict dict)
            {
                if (dict.Get("/Type") is "/XRef" or "/ObjStm" or "/Sig" or "/DocTimeStamp" ||
                    dict.ContainsKey("/Linearized") || dict.ContainsKey("/ByteRange") || dict.ContainsKey("/Encrypt") ||
                    dict.Get("/Filter") is "/Standard" or "/Adobe.PubSec") throw Invalid();
                if (dict.Get("/Type") is "/Catalog")
                {
                    if (rootId!=0 || marker=="stream") throw Invalid();
                    rootId=id;
                }
                if (marker=="stream")
                {
                    object? size=dict.Get("/Length");
                    if (salvage && size is Reference {Generation:0} lengthId) size=found.GetValueOrDefault(lengthId.Id);
                    bool known=int.TryParse(size as string,out int length) && length>=0 && length<=MaxBytes;
                    if (!known && repairs==null) throw Invalid();
                    if (salvage)
                    {
                        int start=input.Position;
                        while (start<bytes.Length && bytes[start]==' ') start++;
                        if (start<bytes.Length && bytes[start]=='\r') start++;
                        if (start<bytes.Length && bytes[start]=='\n') start++;
                        if (repairs!=null)
                        {
                            var bytesLeft=bytes.AsSpan(start);
                            if (!known || length>bytesLeft.Length || !bytesLeft[length..].TrimStart(" \r\n\t"u8).StartsWith("endstream"u8))
                            {
                                int markerAt=bytesLeft.IndexOf("endstream"u8);
                                if (markerAt>=0)
                                {
                                    var payload=bytesLeft[..markerAt];
                                    if (payload.IsEmpty || payload[^1] is not (10 or 13) || payload.IndexOf("endobj"u8)>=0 ||
                                        payload.IndexOf(" obj"u8)>=0 || payload.IndexOf("trailer"u8)>=0 || payload.IndexOf("xref"u8)>=0)
                                        throw Invalid();
                                    length=markerAt-(payload.EndsWith("\r\n"u8) ? 2 : 1);
                                    repairs.Add(id);
                                }
                                else if (!known) throw Invalid();
                            }
                        }
                        dict["/Length"]=I(length);
                        if (length>bytes.Length-start)
                        {
                            var tail=bytes.AsSpan(start);
                            if (tail.IndexOf("endstream"u8)>=0 || tail.IndexOf("endobj"u8)>=0 ||
                                tail.IndexOf(" obj"u8)>=0 || tail.IndexOf("trailer"u8)>=0) throw Invalid();
                            truncated=id;
                            break;
                        }
                    }
                    input.SkipStream(dict);
                    marker=input.Next();
                }
            }
            if (marker!="endobj") throw Invalid();
            found.Add(id,value);
            end=input.Position;
        }
        return found;
    }

    /// <summary>Combines the MergeWith page graphs and restores local outline hierarchies, displayed labels and
    /// embedded file payloads. Labels become literal prefixes. Duplicate attachment names fail the whole merge.</summary>
    public PdfDocument MergeDossiers(PdfDocument source,string fieldPrefix="imported",CancellationToken cancellation=default)
    {
        var result=MergeWith(source,fieldPrefix,cancellation);
        var outline=ReadOutline().Concat(source.ReadOutline().Select(item=>item with {PageIndex=item.PageIndex+PageCount}));
        result.SetOutline(outline.ToArray());
        if (catalog.ContainsKey("/PageLabels") || source.catalog.ContainsKey("/PageLabels"))
            result.SetPageLabels(PageLabels().Concat(source.PageLabels())
                .Select((label,i)=>new PdfLabelRange(i,PdfLabelStyle.PrefixOnly,label)).ToArray());
        int budget=64*1024*1024;
        foreach (var doc in new[]{this,source})
            foreach (var (entry,_,_,stream) in doc.AttachmentEntries())
            {
                cancellation.ThrowIfCancellationRequested();
                int limit=Math.Min(budget,16*1024*1024);
                var payload=Dnet.Docling.PdfReader.DecodeStream(stream,ref limit,doc.Resolve,doc.Bytes(stream,budget));
                budget-=payload.Length;
                result.Attach(entry.FileName,payload.Span);
            }
        return result;
    }
}
