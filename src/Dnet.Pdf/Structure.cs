namespace Dnet.Pdf;

/// <summary>One positioned line of Latin-1 text. Lines are supplied in reading order on each page.</summary>
public readonly record struct PdfTextLine(string Text,double X,double Baseline,double FontSize = 12,bool Heading = false);

public sealed partial class PdfDocument
{
    /// <summary>Creates equally sized pages of headings and paragraphs with a structure tree, parent tree,
    /// language and basic XMP. Does not embed Courier or assert PDF/UA or PDF/A compliance.</summary>
    public static PdfDocument TaggedText(string title,string language,IEnumerable<IEnumerable<PdfTextLine>> content,
        double width = 595,double height = 842)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Any(c=>char.IsControl(c) || char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF'))
            throw new ArgumentException("Expected an XML-compatible title.",nameof(title));
        var doc = new PdfDocument();
        doc.SetTitle(title);
        doc.SetLanguage(language);
        var structure = new Dict { ["/Type"]="/StructTreeRoot" };
        var treeId = doc.Add(structure);
        var children = new List<object>();
        var section = doc.Add(new Dict { ["/Type"]="/StructElem", ["/S"]="/Document", ["/P"]=treeId, ["/K"]=children });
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
                parents.Add(element);
                children.Add(element);
                if (!doc.pageFonts.TryGetValue(id.Id,out string? font))
                    doc.pageFonts[id.Id] = font = doc.Resource(index,"/Font",doc.Font());
                doc.Paint(index,$"{role} << /MCID {mcid} >> BDC\nBT {font} {N(line.FontSize)} Tf "+
                    $"{N(line.X)} {N(line.Baseline)} Td <{Latin(line.Text)}> Tj ET\nEMC");
            }
            if (parents.Count==0) throw new ArgumentException("Expected at least one line per page.");
        }
        if (doc.PageCount==0) throw new ArgumentException("Expected at least one page.");
        structure["/ParentTree"] = doc.Add(new Dict { ["/Nums"]=numbers });
        structure["/ParentTreeNextKey"] = I(doc.PageCount);
        doc.catalog["/StructTreeRoot"] = treeId;
        doc.catalog["/MarkInfo"] = new Dict { ["/Marked"]="true" };
        doc.catalog["/ViewerPreferences"] = new Dict { ["/DisplayDocTitle"]="true" };
        string safeTitle = title.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;");
        string xml = $"""
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">
                  <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{safeTitle}</rdf:li></rdf:Alt></dc:title>
                  <dc:language><rdf:Bag><rdf:li>{language}</rdf:li></rdf:Bag></dc:language>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            """;
        doc.catalog["/Metadata"] = doc.StreamObject(new Dict{["/Type"]="/Metadata",["/Subtype"]="/XML"},Encoding.UTF8.GetBytes(xml));
        return doc;
    }
}
