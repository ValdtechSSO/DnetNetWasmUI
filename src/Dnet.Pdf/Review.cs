using System.Xml;

namespace Dnet.Pdf;

/// <summary>A text note with its zero-based position in the page annotation array.</summary>
public readonly record struct PdfNote(int Position,string Author,string Message,int? ReplyTo);

public sealed partial class PdfDocument
{
    /// <summary>Adds a threaded reply to a text annotation on the same page.</summary>
    public void ReplyToNote(int index,int position,string message,string author)
    {
        Writable();
        var list = ArrayEntry(index,"/Annots",annotations);
        if (list[position] is not Reference r || Dictionary(r).Get("/Subtype") is not "/Text")
            throw new NotSupportedException("An indirect text note is required.");
        var parent = Dictionary(r);
        var box = Box(parent.Get("/Rect") ?? throw Invalid());
        AddNote(index,box,message,author);
        var reply = Dictionary(list[^1]);
        reply["/IRT"] = r;
        reply["/RT"] = "/R";
    }

    /// <summary>Reads text notes and resolves reply targets. ASCII and UTF-16BE are supported.</summary>
    public IEnumerable<PdfNote> Notes(int index)
    {
        if (Resolve(Dictionary(pages[index]).Get("/Annots")) is not List<object> array) yield break;
        var positions = new Dictionary<Reference,int>();
        for (int i=0;i<array.Count;i++) if (array[i] is Reference id) positions[id]=i;
        for (int i=0;i<array.Count;i++)
        {
            var d = Dictionary(array[i]);
            if (d.Get("/Subtype") is not "/Text") continue;
            int? reply = d.Get("/IRT") is Reference parent && positions.TryGetValue(parent,out int at) ? at : null;
            yield return new(i,Read(d.Get("/T")),Read(d.Get("/Contents")),reply);
        }
        string Read(object? token)
        {
            if (Resolve(token) is not string s || !s.StartsWith('(')) return "";
            return s.StartsWith("(\u00fe\u00ff",StringComparison.Ordinal)
                ? Encoding.BigEndianUnicode.GetString(Encoding.Latin1.GetBytes(s[3..])) : s[1..];
        }
    }

    private const string Xfdf = "http://ns.adobe.com/xfdf/";

    /// <summary>Exports editable scalar fields in XFDF. Password fields and external file references are omitted.</summary>
    public string ExportXfdf()
    {
        var text = new StringBuilder();
        using var writer = XmlWriter.Create(text,new XmlWriterSettings { OmitXmlDeclaration=true });
        writer.WriteStartElement("xfdf",Xfdf);
        writer.WriteStartElement("fields",Xfdf);
        foreach (var field in PreviewModel(Save()).PdfFields)
        {
            writer.WriteStartElement("field",Xfdf);
            writer.WriteAttributeString("name",field.Name);
            writer.WriteElementString("value",Xfdf,field.Value);
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.Flush();
        return text.ToString();
    }

    /// <summary>Returns a filled copy from a flat scalar XFDF field list. The incremental revision retains earlier values.</summary>
    public byte[] FillXfdf(string xml)
    {
        if (xml.Length > 4*1024*1024) throw Invalid();
        using var source = new StringReader(xml);
        using var reader = XmlReader.Create(source,new XmlReaderSettings
        {
            XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=4*1024*1024
        });
        var values = new Dictionary<string,string>(StringComparer.Ordinal);
        reader.MoveToContent();
        reader.ReadStartElement("xfdf",Xfdf);
        reader.MoveToContent();
        reader.ReadStartElement("fields",Xfdf);
        while (reader.MoveToContent()==XmlNodeType.Element)
        {
            string name = reader.GetAttribute("name") ?? throw Invalid();
            if (values.Count>=4096 || name.Length is 0 or >4096) throw Invalid();
            reader.ReadStartElement("field",Xfdf);
            reader.MoveToContent();
            string value = reader.ReadElementContentAsString("value",Xfdf);
            if (value.Length>4096 || !values.TryAdd(name,value)) throw Invalid();
            reader.MoveToContent();
            reader.ReadEndElement();
        }
        reader.ReadEndElement();
        reader.MoveToContent();
        reader.ReadEndElement();
        if (reader.MoveToContent()!=XmlNodeType.None || values.Count==0) throw Invalid();
        return FillFields(values);
    }
}
