using System.Xml;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Exports page notes, reply relationships and multi-line text marks to an XFDF annots packet.</summary>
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
                string? type=item.Get("/Subtype") switch
                {
                    "/Text"=>"text","/Highlight"=>"highlight","/Underline"=>"underline","/StrikeOut"=>"strikeout",_=>null
                };
                if (type==null) continue;
                if (++count>4096 || xml.Length>4*1024*1024) throw Invalid();
                bool note=notes.TryGetValue(i,out var entry);
                var rect=Box(item["/Rect"]);
                string x=N(rect.X), y=N(rect.Y), r=N(rect.X+rect.Width), t=N(rect.Y+rect.Height);
                writer.WriteStartElement(type,Xfdf);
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
                    var color=Resolve(item.Get("/C")) as List<object>;
                    string rgb=type=="highlight" ? "#FFFF00" : "#000000";
                    if (color!=null)
                    {
                        if (color.Count!=3) throw new NotSupportedException("Expected RGB markup.");
                        int Channel(int c)
                        {
                            double n=ReviewNumber(Resolve(color[c]) as string);
                            return n is >=0 and <=1 ? (int)Math.Round(n*255) : throw Invalid();
                        }
                        rgb=$"#{Channel(0):X2}{Channel(1):X2}{Channel(2):X2}";
                    }
                    var points=Resolve(item.Get("/QuadPoints")) as List<object>;
                    if (points?.Count>4096) throw Invalid();
                    string coords=points==null ? $"{x},{t},{r},{t},{x},{y},{r},{y}" :
                        string.Join(",",points.Select(c=>N(ReviewNumber(Resolve(c) as string))));
                    _=ReviewLines(coords,rect);
                    writer.WriteAttributeString("color",rgb);
                    if (Resolve(item.Get("/CA")) is string alpha) writer.WriteAttributeString("opacity",N(ReviewNumber(alpha)));
                    writer.WriteAttributeString("coords",coords);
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

    /// <summary>Creates a new copy with XFDF text notes, same-page replies and multi-line text marks.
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
            if (++count>4096 || reader.NamespaceURI!=Xfdf || reader.LocalName is not ("text" or "highlight" or "underline" or "strikeout"))
                throw new NotSupportedException("Unsupported review packet.");
            string name=reader.GetAttribute("name") ?? "generated-"+I(count);
            if (name.Length is 0 or >1024 || !names.Add(name) ||
                !int.TryParse(reader.GetAttribute("page"),NumberStyles.None,CultureInfo.InvariantCulture,out int page) ||
                (uint)page>=PageCount) throw Invalid();
            var parts=(reader.GetAttribute("rect") ?? "").Split(',',5);
            if (parts.Length!=4) throw Invalid();
            string Number(int i) => parts[i].Trim();
            var box=Box(new List<object>{Number(0),Number(1),Number(2),Number(3)});
            if (reader.LocalName!="text")
            {
                var kind=reader.LocalName switch
                {
                    "underline"=>PdfMarkupKind.Underline,"strikeout"=>PdfMarkupKind.StrikeOut,_=>PdfMarkupKind.Highlight
                };
                string rgb=reader.GetAttribute("color") ?? (kind==PdfMarkupKind.Highlight ? "#FFFF00" : "#000000");
                if (rgb.Length!=7 || rgb[0]!='#' || !int.TryParse(rgb.AsSpan(1),NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,out int color)) throw Invalid();
                double? opacity=reader.GetAttribute("opacity") is string alpha ? ReviewNumber(alpha) : null;
                if (opacity is <0 or >1) throw Invalid();
                PdfBox[] lines=reader.GetAttribute("coords") is string coords ? ReviewLines(coords,box) : [box];
                copy.AddTextMarkup(page,kind,lines,color,opacity);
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
