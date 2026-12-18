namespace Dnet.Pdf;

/// <summary>One positioned line of Latin-1 text. Lines are supplied in reading order on each page.</summary>
public readonly record struct PdfTextLine(string Text,double X,double Baseline,double FontSize = 12,bool Heading = false);

public sealed partial class PdfDocument
{
    /// <summary>Creates equally sized pages of headings and paragraphs with a structure tree, parent tree,
    /// language and basic XMP. Does not embed Courier or assert PDF/UA or PDF/A compliance.</summary>
    public static PdfDocument TaggedText(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        double width = 595,double height = 842) =>
        BuildTagged(title,language,content,width,height,null,false);

    /// <summary>Creates a tagged PDF/A-2a candidate with selectable text and an embedded TrueType face.
    /// Supply a font licensed for embedding and an sRGB profile. Validate the output independently.</summary>
    public static byte[] TaggedArchive(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        ReadOnlySpan<byte> trueType,ReadOnlySpan<byte> srgb,double width = 595,double height = 842)
    {
        var doc = BuildTagged(title,language,content,width,height,new EmbeddedFace(trueType),false);
        doc.SetOutputIntent(srgb);
        return doc.Save();
    }

    /// <summary>Creates a PDF/UA-1 candidate with an embedded TrueType face. Use pre-positioned left-to-right
    /// text without complex shaping. Verify reading order, language, headings and accessibility independently.</summary>
    public static byte[] AccessibleText(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        ReadOnlySpan<byte> trueType,double width = 595,double height = 842) =>
        BuildTagged(title,language,content,width,height,new EmbeddedFace(trueType),true).Save();

    private const string Pdf2Namespace="http://iso.org/pdf2/ssn";

    /// <summary>Creates a PDF 2.0 candidate for PDF/UA-2 with a standard structure namespace,
    /// embedded TrueType text, H1 headings and paragraphs. Validate independently and review reading order.</summary>
    public static byte[] AccessibleText2(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        ReadOnlySpan<byte> trueType,double width=595,double height=842) =>
        BuildTagged(title,language,content,width,height,new EmbeddedFace(trueType),true,true).Save();

    private static PdfDocument BuildTagged(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        double width,double height,EmbeddedFace? face,bool accessible,bool ua2=false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Any(c=>char.IsControl(c) || char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF'))
            throw new ArgumentException("Expected an XML-compatible title.",nameof(title));
        var doc = new PdfDocument();
        if (ua2) doc.catalog["/Version"]="/2.0";
        else doc.SetTitle(title);
        doc.SetLanguage(language);
        var fontId = face==null ? doc.Font() : doc.Add(new Dict());
        var structure = new Dict { ["/Type"]="/StructTreeRoot" };
        var treeId = doc.Add(structure);
        var children = new List<object>();
        var document=new Dict { ["/Type"]="/StructElem", ["/S"]="/Document", ["/P"]=treeId, ["/K"]=children };
        if (ua2)
        {
            var ns=doc.Add(new Dict { ["/Type"]="/Namespace",["/NS"]="("+Pdf2Namespace });
            structure["/Namespaces"]=new List<object>{ns};
            document["/NS"]=ns;
        }
        var section=doc.Add(document);
        structure["/K"] = section;
        var numbers = new List<object>();
        foreach (var lines in content)
        {
            int index = doc.PageCount;
            doc.AddPage(width,height);
            var id = doc.pages[index];
            var page = doc.Edit(id);
            page["/StructParents"] = I(index);
            page["/Tabs"] = "/S";
            var parents = new List<object>();
            numbers.Add(I(index));
            numbers.Add(doc.Add(parents));
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line.Text) || !(line.FontSize >= .01 && line.FontSize<=4096))
                    throw new ArgumentException("Expected nonempty text and a positive font size.");
                string role = line.Heading ? "/H1" : "/P";
                string mcid = I(parents.Count);
                var element = doc.Add(new Dict { ["/Type"]="/StructElem", ["/S"]=role, ["/P"]=section, ["/Pg"]=id, ["/K"]=mcid });
                if (ua2) doc.Dictionary(element)["/NS"]=document["/NS"];
                parents.Add(element);
                children.Add(element);
                if (!doc.pageFonts.TryGetValue(id.Id,out string? font))
                    doc.pageFonts[id.Id] = font = doc.Resource(index,"/Font",fontId);
                doc.Paint(index,$"{role} << /MCID {mcid} >> BDC\nBT {font} {N(line.FontSize)} Tf "+
                    $"{N(line.X)} {N(line.Baseline)} Td <{face?.Encode(line.Text) ?? Latin(line.Text)}> Tj ET\nEMC");
            }
            if (parents.Count==0) throw new ArgumentException("Expected at least one line per page.");
        }
        if (doc.PageCount==0) throw new ArgumentException("Expected at least one page.");
        structure["/ParentTree"] = doc.Add(new Dict { ["/Nums"]=numbers });
        structure["/ParentTreeNextKey"] = I(doc.PageCount);
        doc.catalog["/StructTreeRoot"] = treeId;
        doc.catalog["/MarkInfo"] = new Dict { ["/Marked"]="true" };
        doc.catalog["/ViewerPreferences"] = new Dict { ["/DisplayDocTitle"]="true" };
        face?.Finish(doc,doc.Dictionary(fontId));
        string profile = face==null ? "" : ua2
            ? "<rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"2\" pdfuaid:rev=\"2024\"/>"
            : accessible
            ? "<rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"1\"/>"
            : "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\" pdfaid:part=\"2\" pdfaid:conformance=\"A\"/>";
        string safeTitle = title.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;");
        string xml = $"""
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">
                  <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{safeTitle}</rdf:li></rdf:Alt></dc:title>
                  <dc:language><rdf:Bag><rdf:li>{language}</rdf:li></rdf:Bag></dc:language>
                </rdf:Description>
                {profile}
              </rdf:RDF>
            </x:xmpmeta>
            """;
        doc.catalog["/Metadata"] = doc.StreamObject(new Dict{["/Type"]="/Metadata",["/Subtype"]="/XML"},Encoding.UTF8.GetBytes(xml));
        return doc;
    }
}
