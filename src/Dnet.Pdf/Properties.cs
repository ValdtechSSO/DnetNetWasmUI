using System.Xml;
using System.Xml.Linq;
using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Common document properties. Author represents one author. A null value removes the corresponding property.</summary>
public sealed record PdfProperties(string? Title=null,string? Author=null,string? Subject=null,string? Keywords=null,string? Creator=null);

/// <summary>Localized XMP alternatives and a creator sequence. Use x-default for the Info title
/// and subject. The first author supplies the Info author. Empty collections remove values.</summary>
public sealed record PdfLocalizedProperties(IReadOnlyDictionary<string,string> Titles,
    IReadOnlyDictionary<string,string> Subjects,IReadOnlyList<string> Authors);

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

    /// <summary>Reads language alternatives and ordered authors from XMP with an Info fallback.
    /// Language keys are case-insensitive. Ambiguous duplicate entries are rejected.</summary>
    public PdfLocalizedProperties ReadLocalizedProperties()
    {
        var rdf=MetadataRdf();
        var fields=Resolve(info) as Dict;
        IEnumerable<(string Language,string Text)> Values(string name,string fallback,string container)
        {
            XName property=DcNs+name;
            int count=0;
            if (rdf!=null)
                foreach (var description in DocumentDescriptions(rdf))
                {
                    if (description.Attribute(property) is { } attr)
                    {
                        if (++count>256) throw Invalid();
                        yield return ("x-default",attr.Value);
                    }
                    foreach (var element in description.Elements(property))
                    {
                        if (!element.HasElements)
                        {
                            if (++count>256) throw Invalid();
                            yield return ("x-default",element.Value);
                            continue;
                        }
                        var list=element.Element(RdfNs+container) ?? throw new NotSupportedException("Unsupported XMP list.");
                        foreach (var item in list.Elements(RdfNs+"li"))
                        {
                            if (++count>256) throw Invalid();
                            yield return ((string?)item.Attribute(XNamespace.Xml+"lang") ?? "x-default",item.Value);
                        }
                    }
                }
            if (count==0 && fields?.Get(fallback) is object itemValue)
                yield return ("x-default",DocumentString(Resolve(itemValue)));
        }
        Dictionary<string,string> Alternatives(string name,string fallback)
        {
            var entries=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (language,text) in Values(name,fallback,"Alt"))
                if (!ValidLanguage(language) || !entries.TryAdd(language,text))
                    throw new InvalidDataException("Invalid or repeated language.");
            return entries;
        }
        return new(Alternatives("title","/Title"),Alternatives("description","/Subject"),
            Values("creator","/Author","Seq").Select(entry=>entry.Text).ToArray());
    }

    /// <summary>Replaces XMP title and subject alternatives and authors. Preserves unrelated metadata.
    /// Each nonempty alternative list must include x-default. Up to 256 entries per property.</summary>
    public void SetLocalizedProperties(PdfLocalizedProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        int budget=1048576;
        string Validate(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length>32766 || (budget-=value.Length)<0)
                throw new ArgumentException("Expected nonempty metadata within the text budget.");
            return XmlConvert.VerifyXmlChars(value);
        }
        Dictionary<string,string> Normalize(IReadOnlyDictionary<string,string> source)
        {
            var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (language,value) in source)
                if (values.Count>=256 || !ValidLanguage(language) || !values.TryAdd(language,Validate(value)))
                    throw new ArgumentException("Invalid or repeated language.");
            if (values.Count!=0 && !values.ContainsKey("x-default")) throw new ArgumentException("Missing x-default.");
            return values;
        }
        var titles=Normalize(properties.Titles);
        var subjects=Normalize(properties.Subjects);
        if (properties.Authors.Count>256) throw new ArgumentException("Too many authors.");
        var authors=properties.Authors.Select(Validate).ToArray();
        WriteProperties(new(titles.GetValueOrDefault("x-default"),authors.FirstOrDefault(),
            subjects.GetValueOrDefault("x-default")),true,new(titles,subjects,authors));
    }

    /// <summary>Replaces five Info properties and, by default, their XMP equivalents. Keeps unrelated
    /// properties. Replaces all language alternatives and author entries of the selected properties.</summary>
    public void SetProperties(PdfProperties properties,bool updateXmp=true) => WriteProperties(properties,updateXmp,null);

    private void WriteProperties(PdfProperties properties,bool updateXmp,PdfLocalizedProperties? localized)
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
            if (localized!=null && list=="Seq")
                target.Add(new XElement(RdfNs+"Seq",localized.Authors.Select(author=>new XElement(RdfNs+"li",author))));
            else if (localized!=null && list=="Alt")
            {
                var values=key=="/Title" ? localized.Titles : localized.Subjects;
                var lang=XNamespace.Xml+"lang";
                var alt=new XElement(RdfNs+"Alt",new XElement(RdfNs+"li",new XAttribute(lang,"x-default"),value));
                foreach (var (code,translation) in values)
                    if (!code.Equals("x-default",StringComparison.OrdinalIgnoreCase))
                        alt.Add(new XElement(RdfNs+"li",new XAttribute(lang,code),translation));
                target.Add(alt);
            }
            else if (list==null) target.Value=value;
            else target.Add(new XElement(RdfNs+list,new XElement(RdfNs+"li",
                list=="Alt" ? new XAttribute(XNamespace.Xml+"lang","x-default") : null,value)));
            changes.Add(target);
        }
        Set("/Title",DcNs+"title",properties.Title,"Alt");
        Set("/Author",DcNs+"creator",properties.Author,"Seq");
        Set("/Subject",DcNs+"description",properties.Subject,"Alt");
        if (localized==null)
        {
            Set("/Keywords",PdfNs+"Keywords",properties.Keywords);
            Set("/Creator",XmpNs+"CreatorTool",properties.Creator);
        }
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
