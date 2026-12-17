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
        var input=new Dnet.Docling.PdfSyntax(new Dnet.Docling.PdfInput(pdf.ToArray())) { Editing=true };
        int rootId=0,end=0,max=0;
        var seen=new HashSet<int>();
        while (input.Next() is { Length:>0 } token)
        {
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
            if (!int.TryParse(token,out int id) || id is <1 or >MaxObjects || !seen.Add(id) ||
                input.Next()!="0" || input.Next()!="obj") throw Invalid();
            max=Math.Max(max,id);
            var value=input.Value(input.Next());
            string marker=input.Next();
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
                    if (!int.TryParse(dict.Get("/Length") as string,out int length) || length<0) throw Invalid();
                    input.SkipStream(dict);
                    marker=input.Next();
                }
            }
            if (marker!="endobj") throw Invalid();
            end=input.Position;
        }
        if (rootId==0) throw Invalid();
        byte[] trailer=Encoding.ASCII.GetBytes($"\ntrailer << /Size {I(max+1)} /Root {I(rootId)} 0 R >>\n%%EOF\n");
        var recovered=new byte[end+trailer.Length];
        pdf[..end].CopyTo(recovered);
        trailer.CopyTo(recovered,end);
        return new PdfDocument(recovered).Save(PdfSaveMode.PreserveNumbers);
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
