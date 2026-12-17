using System.Xml;
using System.Xml.Linq;
using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Common document properties. Author represents one author. A null value removes the corresponding property.</summary>
public sealed record PdfProperties(string? Title=null,string? Author=null,string? Subject=null,string? Keywords=null,string? Creator=null);

public sealed partial class PdfDocument
{
    private static readonly XNamespace RdfNs="http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace DcNs="http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace PdfNs="http://ns.adobe.com/pdf/1.3/";
    private static readonly XNamespace XmpNs="http://ns.adobe.com/xap/1.0/";

    private static string DocumentString(object? token)
    {
        if (token is not string s || !s.StartsWith('(') || s.Length>65536) throw Invalid();
        if (s.StartsWith("(\u00fe\u00ff",StringComparison.Ordinal)) return PdfReader.FieldText(s) ?? throw Invalid();
        if (s.StartsWith("(\u00ef\u00bb\u00bf",StringComparison.Ordinal))
            return Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(s[4..]));
        // PDFDocEncoding, including its non-Latin-1 punctuation and currency range.
        return string.Create(s.Length-1,s,static (span,value)=>
        {
            for (int i=0;i<span.Length;i++)
                span[i]=value[i+1] switch
                {
                    >= (char)24 and <= (char)31=>"˘ˇˆ˙˝˛˚˜"[value[i+1]-24],
                    >= (char)128 and <= (char)158=>"•†‡…—–ƒ⁄‹›−‰„“”‘’‚™ﬁﬂŁŒŠŸŽıłœšž"[value[i+1]-128],
                    (char)160=>'€', (char)127 or (char)159 or (char)173=>'\uFFFD',var c=>c
                };
        });
    }

    private XElement? MetadataRdf()
    {
        if (catalog.Get("/Metadata") is not object token) return null;
        var stream=Dictionary(token);
        if (stream.Get("/Subtype") is not "/XML" || stream.ContainsKey("/F"))
            throw new NotSupportedException("Expected embedded XML metadata.");
        int budget=1048576;
        using var buffer=new MemoryStream(PdfReader.DecodeStream(stream,ref budget,Resolve,Bytes(stream)).ToArray(),false);
        using var reader=XmlReader.Create(buffer,new XmlReaderSettings
            { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576 });
        var xml=XElement.Load(reader,LoadOptions.PreserveWhitespace);
        var rdf=xml.DescendantsAndSelf(RdfNs+"RDF").Take(2).ToArray();
        if (rdf.Length!=1) throw new NotSupportedException("Expected one XMP RDF container.");
        return rdf[0];
    }

    private static IEnumerable<XElement> DocumentDescriptions(XElement rdf) =>
        rdf.Elements(RdfNs+"Description").Where(d=>string.IsNullOrEmpty((string?)d.Attribute(RdfNs+"about")));

    /// <summary>Reads title, author, subject, keywords and creator from Info with a fallback to XMP.
    /// For XMP alternatives prefers x-default. For an author sequence reads the first entry.</summary>
    public PdfProperties ReadProperties()
    {
        var fields=Resolve(info) as Dict;
        var rdf=MetadataRdf();
        string? Read(string key,XName property)
        {
            if (fields?.Get(key) is object item && Resolve(item) is string s && s.StartsWith('(')) return DocumentString(s);
            if (rdf==null) return null;
            foreach (var description in DocumentDescriptions(rdf))
            {
                if (description.Attribute(property) is { } attr) return attr.Value;
                if (description.Element(property) is not { } element) continue;
                var values=element.Elements().Elements(RdfNs+"li");
                return (values.FirstOrDefault(e=>(string?)e.Attribute(XNamespace.Xml+"lang")=="x-default") ??
                    values.FirstOrDefault())?.Value ?? element.Value;
            }
            return null;
        }
        return new(Read("/Title",DcNs+"title"),Read("/Author",DcNs+"creator"),Read("/Subject",DcNs+"description"),
            Read("/Keywords",PdfNs+"Keywords"),Read("/Creator",XmpNs+"CreatorTool"));
    }

    /// <summary>Replaces five Info properties and, by default, their XMP equivalents. Keeps unrelated
    /// properties. Replaces all language alternatives and author entries of the selected properties.</summary>
    public void SetProperties(PdfProperties properties,bool updateXmp=true)
    {
        ArgumentNullException.ThrowIfNull(properties);
        Writable();
        var fields=Resolve(info) is Dict previous ? Copy(previous) : new Dict();
        XElement? rdf=null;
        if (updateXmp)
        {
            rdf=MetadataRdf();
            if (rdf==null)
            {
                rdf=new XElement(RdfNs+"RDF",new XAttribute(XNamespace.Xmlns+"rdf",RdfNs.NamespaceName));
                _=new XElement(XName.Get("xmpmeta","adobe:ns:meta/"),new XAttribute(XNamespace.Xmlns+"x","adobe:ns:meta/"),rdf);
            }
        }
        var changes=new XElement(RdfNs+"Description",new XAttribute(RdfNs+"about",""),
            new XAttribute(XNamespace.Xmlns+"dc",DcNs.NamespaceName),new XAttribute(XNamespace.Xmlns+"pdf",PdfNs.NamespaceName),
            new XAttribute(XNamespace.Xmlns+"xmp",XmpNs.NamespaceName));
        void Set(string key,XName property,string? value,string? list=null)
        {
            if (value==null) fields.Remove(key);
            else fields[key]=Text(XmlConvert.VerifyXmlChars(value));
            if (rdf==null) return;
            foreach (var description in DocumentDescriptions(rdf))
            {
                description.Attribute(property)?.Remove();
                description.Elements(property).Remove();
            }
            if (value==null) return;
            var target=new XElement(property);
            if (list==null) target.Value=value;
            else target.Add(new XElement(RdfNs+list,new XElement(RdfNs+"li",
                list=="Alt" ? new XAttribute(XNamespace.Xml+"lang","x-default") : null,value)));
            changes.Add(target);
        }
        Set("/Title",DcNs+"title",properties.Title,"Alt");
        Set("/Author",DcNs+"creator",properties.Author,"Seq");
        Set("/Subject",DcNs+"description",properties.Subject,"Alt");
        Set("/Keywords",PdfNs+"Keywords",properties.Keywords);
        Set("/Creator",XmpNs+"CreatorTool",properties.Creator);
        if (next+(rdf==null ? 0 : 1)>MaxObjects) throw Invalid();
        if (rdf!=null)
        {
            if (changes.HasElements) rdf.Add(changes);
            var xml=rdf.AncestorsAndSelf().Last();
            var bytes=Encoding.UTF8.GetBytes(xml.ToString(SaveOptions.DisableFormatting));
            if (bytes.Length>1048576) throw Invalid();
            Edit(root)["/Metadata"]=StreamObject(new Dict{["/Type"]="/Metadata",["/Subtype"]="/XML"},bytes);
        }
        info=Add(fields);
    }
}
