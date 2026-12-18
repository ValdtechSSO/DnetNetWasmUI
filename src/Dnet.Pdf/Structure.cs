namespace Dnet.Pdf;

/// <summary>One positioned line of Latin-1 text. Lines are supplied in reading order on each page.</summary>
public readonly record struct PdfTextLine(string Text,double X,double Baseline,double FontSize = 12,bool Heading = false);

/// <summary>One PDF 2.0 structure element. Supply ordered children for grouping roles, a line for text,
/// an RGB image and bounds for Figure, or a checkbox name and bounds for Form. Use human-readable labels.</summary>
public sealed record PdfAccessibleElement(string Role,params PdfAccessibleElement[] Children)
{
    /// <summary>Positioned text for H1–H6, P, Lbl, LBody, TH or TD.</summary>
    public PdfTextLine? Line { get; init; }
    /// <summary>Figure image. Bounds determine the displayed size.</summary>
    public PdfFlowImage? Image { get; init; }
    /// <summary>Page rectangle for a figure or checkbox.</summary>
    public PdfBox Bounds { get; init; }
    /// <summary>Alternative text for a figure or accessible label for a checkbox.</summary>
    public string? Label { get; init; }
    /// <summary>Unique field name for a checkbox.</summary>
    public string? CheckBox { get; init; }
    /// <summary>Initial checkbox value.</summary>
    public bool Checked { get; init; }
    /// <summary>List marker style for labeled lists. Supply Decimal, Disc, Circle, Square, UpperRoman,
    /// LowerRoman, UpperAlpha or LowerAlpha to match the visible labels.</summary>
    public string Numbering { get; init; }="Decimal";
    /// <summary>Column span of a table cell.</summary>
    public int Columns { get; init; }=1;
    /// <summary>Row span of a table cell.</summary>
    public int Rows { get; init; }=1;
    /// <summary>Use row scope for a TH instead of column scope.</summary>
    public bool RowHeader { get; init; }
}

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

    private static bool ListStyle(string value) => value is "Decimal" or "Disc" or "Circle" or "Square" or
        "UpperRoman" or "LowerRoman" or "UpperAlpha" or "LowerAlpha";

    private static bool AllowedChild(string parent,string child) => parent switch
    {
        "Table"=>child=="TR",
        "TR"=>child is "TH" or "TD",
        "L"=>child=="LI",
        "LI"=>child is "Lbl" or "LBody",
        "Document" or "Div" or "Sect" or "LBody" or "TD" or "TH" =>
            child is "Sect" or "Div" or "Table" or "L" or "Figure" or "Form" or "P" or
                "H1" or "H2" or "H3" or "H4" or "H5" or "H6",
        _=>false
    };

    private const string Pdf2Namespace="http://iso.org/pdf2/ssn";

    /// <summary>Creates a PDF 2.0 candidate for PDF/UA-2 with a standard structure namespace,
    /// embedded TrueType text, H1 headings and paragraphs. Validate independently and review reading order.</summary>
    public static byte[] AccessibleText2(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        ReadOnlySpan<byte> trueType,double width=595,double height=842) =>
        BuildTagged(title,language,content,width,height,new EmbeddedFace(trueType),true,true).Save();

    /// <summary>Creates a PDF/UA-2 candidate with per-page structure in reading order. Positions and
    /// table semantics come from the caller. Validate the output independently before publishing it.</summary>
    public static byte[] AccessibleContent2(string title,string language,IEnumerable<IEnumerable<PdfAccessibleElement>> pages,
        ReadOnlySpan<byte> trueType,double width=595,double height=842) =>
        BuildElements(title,language,pages,width,height,new EmbeddedFace(trueType),true,true).Save();

    private static PdfDocument BuildTagged(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        double width,double height,EmbeddedFace? face,bool accessible,bool ua2=false) =>
        BuildElements(title,language,content.Select(lines=>lines.Select(line=>
            new PdfAccessibleElement(line.Heading ? "H1" : "P"){Line=line})),width,height,face,accessible,ua2);

    private static PdfDocument BuildElements(string title,string language,IEnumerable<IEnumerable<PdfAccessibleElement>> content,
        double width,double height,EmbeddedFace? face,bool accessible,bool ua2)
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
        int budget=200000;
        foreach (var lines in content)
        {
            int index = doc.PageCount;
            doc.AddPage(width,height);
            var id = doc.pages[index];
            var page = doc.Edit(id);
            page["/StructParents"] = I(numbers.Count/2);
            page["/Tabs"] = "/S";
            var parents = new List<object>();
            numbers.Add(I(numbers.Count/2));
            numbers.Add(doc.Add(parents));
            foreach (var node in lines) Append(node,section,children,"Document",0);
            void Append(PdfAccessibleElement node,Reference parent,List<object> target,string owner,int depth)
            {
                if (--budget<0 || depth>32 || !AllowedChild(owner,node.Role))
                    throw new ArgumentException("Invalid structure hierarchy.");
                string role="/"+node.Role;
                var tag=new Dict { ["/Type"]="/StructElem", ["/S"]=role, ["/P"]=parent, ["/Pg"]=id };
                var element=doc.Add(tag);
                if (ua2) tag["/NS"]=document["/NS"];
                target.Add(element);
                if (node.Role=="L")
                {
                    if (!ListStyle(node.Numbering)) throw Invalid();
                    tag["/A"]=new Dict { ["/O"]="/List",["/ListNumbering"]="/"+node.Numbering };
                }
                if (node.Role is "TH" or "TD")
                {
                    if (node.Columns is <1 or >1000 || node.Rows is <1 or >1000) throw Invalid();
                    var attributes=new Dict { ["/O"]="/Table",["/ColSpan"]=I(node.Columns),["/RowSpan"]=I(node.Rows) };
                    if (node.Role=="TH") attributes["/Scope"]=node.RowHeader ? "/Row" : "/Column";
                    tag["/A"]=attributes;
                }
                if (node.Children.Length!=0)
                {
                    if (node.Line!=null || node.Image!=null || node.CheckBox!=null) throw Invalid();
                    var group=new List<object>();
                    tag["/K"]=group;
                    foreach (var child in node.Children) Append(child,element,group,node.Role,depth+1);
                    return;
                }
                if (role is "/Form" or "/Figure")
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(node.Label);
                    if (node.Line!=null) throw Invalid();
                    tag["/Alt"]=Text(node.Label);
                }
                if (role=="/Form")
                {
                    if (node.Image!=null || node.CheckBox==null) throw Invalid();
                    doc.AddCheckBox(index,node.CheckBox,node.Bounds,node.Checked);
                    var widget=doc.annotations[id.Id][^1];
                    var field=doc.Dictionary(widget);
                    field["/Contents"]=field["/TU"]=Text(node.Label!);
                    field["/StructParent"]=I(numbers.Count/2);
                    numbers.Add(field["/StructParent"]);
                    numbers.Add(element);
                    tag["/K"]=new Dict { ["/Type"]="/OBJR",["/Obj"]=widget,["/Pg"]=id };
                    return;
                }
                string mcid=I(parents.Count);
                tag["/K"]=mcid;
                parents.Add(element);
                if (node.CheckBox!=null) throw Invalid();
                if (role=="/Figure")
                {
                    var image=node.Image ?? throw Invalid();
                    tag["/A"]=new Dict { ["/O"]="/Layout",["/BBox"]=node.Bounds.Array() };
                    doc.AddDeviceImage(index,node.Bounds,image.Width,image.Height,image.Rgb,false,mcid);
                    return;
                }
                if (node.Image!=null || node.Role is "Sect" or "Div" or "Table" or "TR" or "L" or "LI" ||
                    node.Line is not PdfTextLine line || string.IsNullOrWhiteSpace(line.Text) ||
                    !(line.FontSize >= .01 && line.FontSize<=4096))
                    throw new ArgumentException("Expected a text leaf and positive font size.");
                if (!doc.pageFonts.TryGetValue(id.Id,out string? font))
                    doc.pageFonts[id.Id] = font = doc.Resource(index,"/Font",fontId);
                doc.Paint(index,$"{role} << /MCID {mcid} >> BDC\nBT {font} {N(line.FontSize)} Tf "+
                    $"{N(line.X)} {N(line.Baseline)} Td <{face?.Encode(line.Text) ?? Latin(line.Text)}> Tj ET\nEMC");
            }
            if (parents.Count==0) throw new ArgumentException("Expected at least one line per page.");
        }
        if (doc.PageCount==0) throw new ArgumentException("Expected at least one page.");
        structure["/ParentTree"] = doc.Add(new Dict { ["/Nums"]=numbers });
        structure["/ParentTreeNextKey"] = I(numbers.Count/2);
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
