using System.Text;
using System.Xml;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    internal sealed record HybridField(string Type,string Value,bool Editable,bool Calculated,string Binding);

    // Evaluate the XFA independently of the fixed page tree. Only the dataset
    // stream and the validated values cross back into the original document.
    internal static (int Id,byte[] Packet,Dictionary<string,HybridField> Fields) HybridValues(
        byte[] source,IReadOnlyDictionary<string,string> edits)
    {
        var reader=new PdfReader(new PdfInput(source)) { editing=true };
        var root=reader.Index(null);
        if (reader.Optional(root.Get("/AcroForm")) is not Dict form ||
            reader.Optional(form.Get("/Fields")) is not List<object> { Count:>0 } ||
            root.ContainsKey("/Perms")) throw new NotSupportedException();
        form["/Fields"]=new List<object>();
        root["/NeedsRendering"]="true";
        var pages=reader.CompleteLayout(root,edits);
        var inputs=reader.editable.Select(f=>f.Name).ToHashSet(StringComparer.Ordinal);
        var fields=new Dictionary<string,HybridField>(StringComparer.Ordinal);
        foreach (Dict page in (List<object>)pages["/Kids"])
        foreach (Dict widget in (List<object>)page["/Annots"])
        {
            if (FieldText(widget.Get("/T")) is not string path) continue;
            if (!reader.xfaBindings.TryGetValue(path,out var binding) || widget.Get("/FT") is not string type ||
                !fields.TryAdd(path,new(type,FieldText(widget.Get("/V")) ?? "",inputs.Contains(path),
                    reader.xfaFormulas!.ContainsKey(path),binding))) throw new NotSupportedException();
        }
        if (fields.Count==0 || fields.Count!=reader.xfaBindings.Count ||
            reader.xfaBindings.Values.Distinct().Count()!=fields.Count) throw new NotSupportedException();
        reader.UpdateDatasets(form,edits);
        return (reader.datasetId,reader.datasetRevision!,fields);
    }

    private byte[]? datasetRevision;
    private int datasetId;

    private void UpdateDatasets(Dict form,IReadOnlyDictionary<string,string> edits)
    {
        static NotSupportedException Unsupported() => new("XFA requires a single writable dataset and unambiguous leaf bindings.");
        if (metadata.Keys.Any(k => k.StartsWith("xfa.invalid.",StringComparison.Ordinal) ||
            k.StartsWith("xfa.unresolved.",StringComparison.Ordinal))) throw Unsupported();
        object? target = form.Get("/XFA");
        if (Optional(target) is List<object> packets)
        {
            target = null;
            if (packets.Count > 256 || packets.Count%2 != 0) throw Unsupported();
            for (int i = 0; i < packets.Count; i += 2)
            {
                string? name = FieldText(Optional(packets[i]));
                if (name is "signature" or "signatures") throw Unsupported();
                if (name != "datasets") continue;
                if (target != null) throw Unsupported();
                target = packets[i+1];
            }
        }
        if (target is not Reference { Generation: 0 } reference || Optional(target) is not Dict { Offset: > 0 } stream ||
            stream.Keys.Any(k => k is not ("/Length" or "/Filter" or "/DecodeParms"))) throw Unsupported();
        datasetId = reference.Id;
        var updates = new Dictionary<string,string>();
        foreach (var key in edits.Keys)
        {
            if (!xfaBindings.TryGetValue(key,out var path) || !metadata.TryGetValue("form."+key,out var value)) throw Unsupported();
            if (xfaChecks.TryGetValue(key,out var check)) value = value == "Yes" ? check.On : check.Off;
            if (!updates.TryAdd(path,value)) throw Unsupported();
        }
        foreach (var key in xfaFormulas!.Keys)
            if (xfaBindings.TryGetValue(key,out var path) && !updates.TryAdd(path,metadata["form."+key])) throw Unsupported();

        int budget = 2*1024*1024;
        using var input = new MemoryStream(ReadStream(stream,ref budget).ToArray(),false);
        using var reader = XmlReader.Create(input,new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2*1024*1024 });
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output,new XmlWriterSettings
            { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize }))
        {
            int data = -1, packet = -1, replacing = -1;
            bool found = false;
            var parents = new Stack<(string Path,Dictionary<string,int> Counts)>();
            while (reader.Read())
            {
                if (reader.Depth > 80 || output.Length > 2*1024*1024) throw Unsupported();
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (replacing >= 0 || reader.LocalName is "Signature" or "signature") throw Unsupported();
                    bool empty = reader.IsEmptyElement;
                    string local = reader.LocalName;
                    writer.WriteStartElement(reader.Prefix,local,reader.NamespaceURI);
                    writer.WriteAttributes(reader,true);
                    if (data >= 0)
                    {
                        var parent = parents.Peek();
                        int index = parent.Counts.GetValueOrDefault(local);
                        parent.Counts[local] = index+1;
                        if (local.IndexOfAny(['.','[',']']) >= 0) throw Unsupported();
                        string path = parent.Path+local+"["+index+"]";
                        if (path.Length > 1024) throw Unsupported();
                        if (updates.Remove(path,out var value))
                        {
                            writer.WriteString(value);
                            if (!empty) replacing = reader.Depth;
                        }
                        if (!empty) parents.Push((path+".",[]));
                    }
                    else if (local == "datasets" && !empty) packet = reader.Depth;
                    else if (local == "data" && packet >= 0 && reader.Depth == packet+1 && !empty)
                    {
                        if (found) throw Unsupported();
                        found = true;
                        data = reader.Depth;
                        parents.Push(("",[]));
                    }
                    if (empty) writer.WriteEndElement();
                }
                else if (reader.NodeType == XmlNodeType.EndElement)
                {
                    if (data >= 0) parents.Pop();
                    if (reader.Depth == data) data = -1;
                    if (reader.Depth == packet) packet = -1;
                    if (reader.Depth == replacing) replacing = -1;
                    writer.WriteFullEndElement();
                }
                else if (replacing < 0)
                {
                    switch (reader.NodeType)
                    {
                        case XmlNodeType.Text: case XmlNodeType.Whitespace: case XmlNodeType.SignificantWhitespace:
                            writer.WriteString(reader.Value); break;
                        case XmlNodeType.CDATA: writer.WriteCData(reader.Value); break;
                        case XmlNodeType.Comment: writer.WriteComment(reader.Value); break;
                        case XmlNodeType.ProcessingInstruction: writer.WriteProcessingInstruction(reader.Name,reader.Value); break;
                    }
                }
            }
        }
        if (updates.Count != 0 || output.Length > 2*1024*1024) throw Unsupported();
        datasetRevision = output.ToArray();
    }
}
