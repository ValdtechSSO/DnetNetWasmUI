using System.Xml;
using System.Xml.Linq;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfXfaSession
{
    /// <summary>Replaces all data rows of a repeating subform under a named root in a single
    /// uncompressed XDP packet. Index parent rows as section[1].row. Supply scalar inputs by template name. Calculated fields are regenerated. Recalculates and reflows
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
        if (xdp.Name.LocalName!="xdp" || xdp.Descendants().Any(e=>e.Name.LocalName is "Signature" or "signature"))
            throw Unsupported();
        var rootForm=One(One(xdp,"template"),"subform");
        string rootName=(string?)rootForm.Attribute("name") ?? throw Unsupported();
        var parent=One(One(One(xdp,"datasets"),"data"),rootName);
        if (name.Length>1024 || rootForm.Elements().Any(e=>e.Name.LocalName=="bind")) throw Unsupported();
        var path=name.Split('.');
        if (path.Length>32) throw Unsupported();
        foreach (var step in path[..^1])
        {
            int open=step.IndexOf('[');
            if (open<=0 || !step.EndsWith(']') ||
                !int.TryParse(step.AsSpan(open+1,step.Length-open-2),NumberStyles.None,CultureInfo.InvariantCulture,out int index) ||
                index>=4096) throw new ArgumentException("Expected indexed parent subforms.",nameof(name));
            string part=step[..open];
            rootForm=One(rootForm,"subform",part);
            if (rootForm.Elements().Any(e=>e.Name.LocalName=="bind")) throw Unsupported();
            parent=parent.Elements(parent.Name.Namespace+part).ElementAtOrDefault(index) ??
                throw new ArgumentOutOfRangeException(nameof(name));
        }
        name=path[^1];
        var group=One(rootForm,"subform",name);
        if (group.Elements().Any(e=>e.Name.LocalName=="bind")) throw Unsupported();
        var occur=One(group,"occur");
        int Limit(string key,int fallback) => occur.Attribute(key) is { } attr ?
            int.TryParse(attr.Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n) ? n : throw Unsupported() : fallback;
        int min=Limit("min",1),max=Limit("max",1);
        if (min<0 || max< -1 || rows.Count<min || max!=-1 && rows.Count>max || rows.Count==0 && Limit("initial",min)>0)
            throw new ArgumentOutOfRangeException(nameof(rows),"Row count conflicts with occur.");
        var fields=new Dictionary<string,(string Key,bool Calculated)>(StringComparer.Ordinal);
        foreach (var field in group.Elements().Where(e=>e.Name.LocalName=="field"))
        {
            string key=(string?)field.Attribute("name") ?? throw Unsupported();
            var bind=field.Elements().FirstOrDefault(e=>e.Name.LocalName=="bind");
            string target=key;
            if (bind!=null)
            {
                string reference=(string?)One(field,"bind").Attribute("ref") ?? throw Unsupported();
                if ((string?)bind.Attribute("match") is not (null or "dataRef") ||
                    !reference.StartsWith("$.",StringComparison.Ordinal)) throw Unsupported();
                target=reference[2..];
            }
            if (target.Length==0 || target.Any(c=>!char.IsLetterOrDigit(c) && c is not ('_' or '-')) ||
                !fields.TryAdd(target,(key,field.Elements().Any(e=>e.Name.LocalName=="calculate")))) throw Unsupported();
        }
        int inputs=fields.Values.Count(f=>!f.Calculated);
        if (inputs==0 || fields.Values.Select(f=>f.Key).Distinct().Count()!=fields.Count ||
            group.Descendants().Any(e=>e.Name.LocalName=="subform") ||
            (long)fields.Count*rows.Count>4096) throw Unsupported();
        var old=parent.Elements().Where(e=>e.Name.LocalName==name).ToArray();
        var allowed=fields.Keys.ToHashSet(StringComparer.Ordinal);
        if (old.Any(r=>r.Name.Namespace!=parent.Name.Namespace || r.HasAttributes ||
            r.Elements().Any(c=>c.Name.Namespace!=parent.Name.Namespace || c.HasAttributes || c.HasElements ||
                !allowed.Contains(c.Name.LocalName)))) throw Unsupported();
        int budget=1_000_000;
        foreach (var row in rows)
        {
            if (row.Count!=inputs || (budget-=name.Length)<0) throw new ArgumentException("Incomplete or oversized row.",nameof(rows));
            var element=new XElement(parent.Name.Namespace+name);
            foreach (var (target,field) in fields)
            {
                string? value="0";
                if (!field.Calculated && !row.TryGetValue(field.Key,out value) || value==null || value.Length>4096 ||
                    (budget-=target.Length+value.Length+1)<0) throw new ArgumentException("Invalid row field.",nameof(rows));
                element.Add(new XElement(parent.Name.Namespace+target,value));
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
