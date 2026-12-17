using System.Xml;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Exports page notes, reply relationships and rectangular highlights to an XFDF annots packet.</summary>
    public string ExportReviewXfdf()
    {
        var xml=new StringBuilder();
        using var writer=XmlWriter.Create(xml,new XmlWriterSettings { OmitXmlDeclaration=true });
        writer.WriteStartElement("xfdf",Xfdf);
        writer.WriteStartElement("annots",Xfdf);
        int count=0;
        for (int page=0;page<PageCount;page++)
        {
            if (Resolve(Dictionary(pages[page]).Get("/Annots")) is not List<object> array) continue;
            var notes=Notes(page).ToDictionary(n=>n.Position);
            string Id(int position) => "p"+I(page)+"a"+I(position);
            for (int i=0;i<array.Count;i++)
            {
                var item=Dictionary(array[i]);
                if (item.Get("/Subtype") is not ("/Text" or "/Highlight")) continue;
                if (++count>4096 || xml.Length>4*1024*1024) throw Invalid();
                bool note=notes.TryGetValue(i,out var entry);
                var rect=Box(item["/Rect"]);
                string x=N(rect.X), y=N(rect.Y), r=N(rect.X+rect.Width), t=N(rect.Y+rect.Height);
                writer.WriteStartElement(note ? "text" : "highlight",Xfdf);
                writer.WriteAttributeString("page",I(page));
                writer.WriteAttributeString("name",Id(i));
                writer.WriteAttributeString("rect",$"{x},{y},{r},{t}");
                if (note)
                {
                    writer.WriteAttributeString("title",entry.Author);
                    if (entry.ReplyTo is int parent) writer.WriteAttributeString("inreplyto",Id(parent));
                    writer.WriteElementString("contents",Xfdf,entry.Message);
                }
                else
                {
                    writer.WriteAttributeString("color","#FFFF00");
                    writer.WriteAttributeString("coords",$"{x},{t},{r},{t},{x},{y},{r},{y}");
                }
                writer.WriteEndElement();
            }
        }
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.Flush();
        if (xml.Length>4*1024*1024) throw Invalid();
        return xml.ToString();
    }

    /// <summary>Creates a new copy with XFDF text notes, same-page replies and rectangular highlights.
    /// No actions, appearances or file references are imported. Unsupported annotations are rejected.</summary>
    public PdfDocument WithReviewXfdf(string xml)
    {
        if (xml.Length>4*1024*1024) throw Invalid();
        var copy=Open(Save());
        using var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings
        {
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024
        });
        reader.MoveToContent();
        reader.ReadStartElement("xfdf",Xfdf);
        reader.MoveToContent();
        bool empty=reader.IsEmptyElement;
        reader.ReadStartElement("annots",Xfdf);
        var notes=new Dictionary<string,(int Page,Reference Id)>(StringComparer.Ordinal);
        var parents=new Dictionary<string,string>(StringComparer.Ordinal);
        var names=new HashSet<string>(StringComparer.Ordinal);
        int count=0;
        while (!empty && reader.MoveToContent()==XmlNodeType.Element)
        {
            if (++count>4096 || reader.NamespaceURI!=Xfdf || reader.LocalName is not ("text" or "highlight"))
                throw new NotSupportedException("Unsupported review packet.");
            string name=reader.GetAttribute("name") ?? "generated-"+I(count);
            if (name.Length is 0 or >1024 || !names.Add(name) ||
                !int.TryParse(reader.GetAttribute("page"),NumberStyles.None,CultureInfo.InvariantCulture,out int page) ||
                (uint)page>=PageCount) throw Invalid();
            var parts=(reader.GetAttribute("rect") ?? "").Split(',',5);
            if (parts.Length!=4) throw Invalid();
            string Number(int i) => parts[i].Trim();
            var box=Box(new List<object>{Number(0),Number(1),Number(2),Number(3)});
            if (reader.LocalName=="highlight")
            {
                if (reader.GetAttribute("coords") is string coords && coords.Split(',',9).Length!=8)
                    throw new NotSupportedException("Expected a single rectangular highlight.");
                copy.Highlight(page,box);
                reader.Skip();
                continue;
            }
            string author=reader.GetAttribute("title") ?? "";
            if (reader.GetAttribute("inreplyto") is string parent) parents.Add(name,parent);
            bool blank=reader.IsEmptyElement;
            reader.ReadStartElement("text",Xfdf);
            string message="";
            if (!blank)
            {
                if (reader.MoveToContent()==XmlNodeType.Element)
                    message=reader.ReadElementContentAsString("contents",Xfdf);
                reader.MoveToContent();
                reader.ReadEndElement();
            }
            copy.AddNote(page,box,message,author);
            notes.Add(name,(page,(Reference)copy.annotations[copy.pages[page].Id][^1]));
        }
        if (!empty) reader.ReadEndElement();
        reader.MoveToContent();
        reader.ReadEndElement();
        if (reader.MoveToContent()!=XmlNodeType.None) throw Invalid();
        foreach (var (name,parent) in parents)
        {
            var item=notes[name];
            if (!notes.TryGetValue(parent,out var target) || target.Page!=item.Page) throw Invalid();
            string? at=parent;
            for (int depth=0;at!=null;depth++)
            {
                if (depth>=64 || at==name) throw Invalid();
                parents.TryGetValue(at,out at);
            }
            var reply=copy.Dictionary(item.Id);
            reply["/IRT"]=target.Id;
            reply["/RT"]="/R";
        }
        return copy;
    }
}
