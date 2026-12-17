using System.Xml;
using System.Xml.Linq;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfXfaSession
{
    /// <summary>Replaces all data rows of a direct repeating subform under a named root in a single
    /// uncompressed XDP packet. Each row supplies all scalar fields by name. Recalculates and reflows
    /// atomically. SaveDynamic starts from a rewritten snapshot after this operation.</summary>
    public void ReplaceRows(string subform,IReadOnlyList<IReadOnlyDictionary<string,string>> rows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subform);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count>4096) throw new ArgumentOutOfRangeException(nameof(rows));
        var doc=PdfDocument.Open(SaveDynamic());
        var next=doc.ReplaceXdpRows(subform,rows);
        next=PdfReader.WriteFields(next,new Dictionary<string,string>(),calculations,refreshXfa:true);
        var view=PdfDocument.XfaView(next,null,trueType,calculations);
        source=next;
        edits.Clear();
        Current=view;
    }
}

public sealed partial class PdfDocument
{
    internal byte[] ReplaceXdpRows(string name,IReadOnlyList<IReadOnlyDictionary<string,string>> rows)
    {
        Writable();
        static NotSupportedException Unsupported() => new("Expected one XDP packet with simple, named, bound rows.");
        static XElement One(XElement parent,string local,string? name=null)
        {
            var entries=parent.Elements().Where(e=>e.Name.LocalName==local &&
                (name==null || (string?)e.Attribute("name")==name)).Take(2).ToArray();
            return entries.Length==1 ? entries[0] : throw Unsupported();
        }
        var form=Dictionary(catalog.Get("/AcroForm"));
        if (form.Get("/XFA") is not Reference packet || Dictionary(packet) is not { } stream ||
            stream.Keys.Any(key=>key!="/Length")) throw Unsupported();
        using var input=new MemoryStream(Bytes(stream,2097152).ToArray(),false);
        using var reader=XmlReader.Create(input,new XmlReaderSettings
            { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2097152 });
        var xdp=XElement.Load(reader,LoadOptions.PreserveWhitespace);
        if (xdp.Name.LocalName!="xdp" || xdp.Descendants().Any(e=>e.Name.LocalName is "Signature" or "signature" or "bind"))
            throw Unsupported();
        var rootForm=One(One(xdp,"template"),"subform");
        string rootName=(string?)rootForm.Attribute("name") ?? throw Unsupported();
        var group=One(rootForm,"subform",name);
        var occur=One(group,"occur");
        int Limit(string key,int fallback) => occur.Attribute(key) is { } attr ?
            int.TryParse(attr.Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n) ? n : throw Unsupported() : fallback;
        int min=Limit("min",1),max=Limit("max",1);
        if (min<0 || max< -1 || rows.Count<min || max!=-1 && rows.Count>max || rows.Count==0 && Limit("initial",min)>0)
            throw new ArgumentOutOfRangeException(nameof(rows),"Row count conflicts with occur.");
        var fields=group.Elements().Where(e=>e.Name.LocalName=="field").Select(e=>
            (string?)e.Attribute("name") ?? throw Unsupported()).ToArray();
        if (fields.Length==0 || fields.Distinct().Count()!=fields.Length ||
            group.Descendants().Any(e=>e.Name.LocalName is "subform" or "calculate") ||
            (long)fields.Length*rows.Count>4096) throw Unsupported();
        var parent=One(One(One(xdp,"datasets"),"data"),rootName);
        var old=parent.Elements().Where(e=>e.Name.LocalName==name).ToArray();
        var allowed=fields.ToHashSet(StringComparer.Ordinal);
        if (old.Any(r=>r.Name.Namespace!=parent.Name.Namespace || r.HasAttributes ||
            r.Elements().Any(c=>c.Name.Namespace!=parent.Name.Namespace || c.HasAttributes || c.HasElements ||
                !allowed.Contains(c.Name.LocalName)))) throw Unsupported();
        int budget=1_000_000;
        foreach (var row in rows)
        {
            if (row.Count!=fields.Length || (budget-=name.Length)<0) throw new ArgumentException("Incomplete or oversized row.",nameof(rows));
            var element=new XElement(parent.Name.Namespace+name);
            foreach (string field in fields)
            {
                if (!row.TryGetValue(field,out var value) || value==null || value.Length>4096 ||
                    (budget-=field.Length+value.Length+1)<0) throw new ArgumentException("Invalid row field.",nameof(rows));
                element.Add(new XElement(parent.Name.Namespace+field,value));
            }
            if (old.Length==0) parent.Add(element);
            else old[0].AddBeforeSelf(element);
        }
        foreach (var row in old) row.Remove();
        using var output=new MemoryStream();
        using (var writer=XmlWriter.Create(output,new XmlWriterSettings
            { Encoding=new UTF8Encoding(false),OmitXmlDeclaration=true,NewLineHandling=NewLineHandling.Entitize }))
            xdp.WriteTo(writer);
        if (output.Length>2097152) throw Invalid();
        data[stream]=output.ToArray();
        return Save();
    }
}
