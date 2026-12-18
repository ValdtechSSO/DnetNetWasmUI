using System.Xml;
using System.Xml.Linq;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfXfaSession
{
    /// <summary>Replaces all data rows of a repeating subform under a named root in one
    /// XDP stream or separate template and datasets streams. Index parents as section[1].row.
    /// Supports relative nested leaf bindings. Supply scalar inputs by template name. Recalculates and reflows
    /// atomically. SaveDynamic starts from a rewritten snapshot after this operation.</summary>
    public void ReplaceRows(string subform,IReadOnlyList<IReadOnlyDictionary<string,string>> rows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subform);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count>4096) throw new ArgumentOutOfRangeException(nameof(rows));
        var doc=PdfDocument.Open(SaveDynamic());
        var next=doc.ReplaceXdpRows(subform,rows);
        next=PdfReader.WriteFields(next,new Dictionary<string,string>(),calculations,refreshXfa:true);
        var view=PdfDocument.XfaView(next,null,trueType,calculations,editableFragments:editableFragments);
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
        int available=2097152;
        XElement Load(object? packet,string expected)
        {
            if (packet is not Reference id || Dictionary(id) is not {Offset:>0} stream ||
                stream.Keys.Any(key=>key is not ("/Length" or "/Filter" or "/DecodeParms"))) throw Unsupported();
            var bytes=PdfReader.DecodeStream(stream,ref available,Resolve,Bytes(stream,2097152));
            using var input=new MemoryStream(bytes.ToArray(),false);
            using var reader=XmlReader.Create(input,new XmlReaderSettings
                { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2097152 });
            var value=XElement.Load(reader,LoadOptions.PreserveWhitespace);
            if (value.Name.LocalName!=expected || value.Descendants().Any(e=>e.Name.LocalName is "Signature" or "signature"))
                throw Unsupported();
            return value;
        }
        XElement template,datasets,writable;
        List<object>? packets=null;
        int datasetIndex=-1;
        if (Resolve(form.Get("/XFA")) is List<object> array)
        {
            if (array.Count is <4 or >256 || array.Count%2!=0) throw Unsupported();
            packets=new(array);
            int templateIndex=-1;
            for (int i=0;i<array.Count;i+=2)
            {
                switch (PdfReader.FieldText(Resolve(array[i])))
                {
                    case "template" when templateIndex<0: templateIndex=i+1; break;
                    case "datasets" when datasetIndex<0: datasetIndex=i+1; break;
                    case "template" or "datasets" or "signature" or "signatures" or null: throw Unsupported();
                }
            }
            if (templateIndex<0 || datasetIndex<0) throw Unsupported();
            template=Load(array[templateIndex],"template");
            writable=datasets=Load(array[datasetIndex],"datasets");
        }
        else
        {
            writable=Load(form.Get("/XFA"),"xdp");
            template=One(writable,"template");
            datasets=One(writable,"datasets");
        }
        var rootForm=One(template,"subform");
        string rootName=(string?)rootForm.Attribute("name") ?? throw Unsupported();
        var parent=One(One(datasets,"data"),rootName);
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
            if (target.Length is 0 or >1024 || target.Split('.') is not {Length:<=16} parts ||
                parts.Any(part=>part.Length==0 || part.Any(c=>!char.IsLetterOrDigit(c) && c is not ('_' or '-'))) ||
                !fields.TryAdd(target,(key,field.Elements().Any(e=>e.Name.LocalName=="calculate")))) throw Unsupported();
        }
        int inputs=fields.Values.Count(f=>!f.Calculated);
        if (inputs==0 || fields.Values.Select(f=>f.Key).Distinct().Count()!=fields.Count ||
            group.Descendants().Any(e=>e.Name.LocalName=="subform") ||
            (long)fields.Count*rows.Count>4096) throw Unsupported();
        var old=parent.Elements().Where(e=>e.Name.LocalName==name).ToArray();
        var branches=new HashSet<string>(StringComparer.Ordinal);
        foreach (string target in fields.Keys)
            for (int i=0;i<target.Length;i++)
                if (target[i]=='.')
                {
                    if (fields.ContainsKey(target[..i])) throw Unsupported();
                    branches.Add(target[..i]);
                }
        void Validate(XElement element,string prefix)
        {
            if (element.Name.Namespace!=parent.Name.Namespace || element.HasAttributes ||
                element.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value))) throw Unsupported();
            var seen=new HashSet<XName>();
            foreach (var child in element.Elements())
            {
                string key=prefix+child.Name.LocalName;
                if (!seen.Add(child.Name) || child.Name.Namespace!=parent.Name.Namespace || child.HasAttributes) throw Unsupported();
                if (branches.Contains(key)) Validate(child,key+".");
                else if (child.HasElements || !fields.ContainsKey(key)) throw Unsupported();
            }
        }
        foreach (var row in old) Validate(row,"");
        int budget=1_000_000;
        foreach (var row in rows)
        {
            if (row.Count!=inputs || (budget-=name.Length)<0) throw new ArgumentException("Incomplete or oversized row.",nameof(rows));
            var element=new XElement(parent.Name.Namespace+name);
            var containers=new Dictionary<string,XElement>(StringComparer.Ordinal);
            foreach (var (target,field) in fields)
            {
                string? value="0";
                if (!field.Calculated && !row.TryGetValue(field.Key,out value) || value==null || value.Length>4096 ||
                    (budget-=target.Length+value.Length+1)<0) throw new ArgumentException("Invalid row field.",nameof(rows));
                var at=element;
                string prefix="";
                var steps=target.Split('.');
                foreach (string step in steps[..^1])
                {
                    prefix+=step+".";
                    if (!containers.TryGetValue(prefix,out var next))
                    {
                        next=new XElement(parent.Name.Namespace+step);
                        at.Add(next);
                        containers.Add(prefix,next);
                    }
                    at=next;
                }
                at.Add(new XElement(parent.Name.Namespace+steps[^1],value));
            }
            if (old.Length==0) parent.Add(element);
            else old[0].AddBeforeSelf(element);
        }
        foreach (var row in old) row.Remove();
        using var output=new MemoryStream();
        using (var writer=XmlWriter.Create(output,new XmlWriterSettings
            { Encoding=new UTF8Encoding(false),OmitXmlDeclaration=true,NewLineHandling=NewLineHandling.Entitize }))
            writable.WriteTo(writer);
        if (output.Length>2097152) throw Invalid();
        var updated=StreamObject(new Dict(),output.ToArray());
        if (packets==null) form["/XFA"]=updated;
        else
        {
            packets[datasetIndex]=updated;
            form["/XFA"]=packets;
        }
        return Save();
    }
}
