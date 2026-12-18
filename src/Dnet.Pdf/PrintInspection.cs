using System.Xml;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Checks selected structural requirements of the CMYK print output produced by this library.
    /// Inspect the reopened file. Unsupported resources are reported. This does not certify PDF/X conformance,
    /// interpret arbitrary content operators or measure ink coverage or effective resolution.</summary>
    public IReadOnlyList<PdfFinding> InspectPrint()
    {
        var findings=new List<PdfFinding>();
        if (!original.AsSpan().StartsWith("%PDF-1.6"u8)) findings.Add(new("print-version"));
        if (PageCount==0) findings.Add(new("empty-document"));
        if (catalog.Keys.Any(k=>k is "/AcroForm" or "/AA" or "/OpenAction" or "/Names" or "/AF" or "/OCProperties"))
            findings.Add(new("print-catalog-review"));
        if (Resolve(info) is not Dict properties || PdfReader.FieldText(properties.Get("/GTS_PDFXVersion"))!="PDF/X-4" ||
            properties.Get("/Trapped") is not ("/True" or "/False") || properties.Get("/Title")==null ||
            properties.Get("/CreationDate")==null || properties.Get("/ModDate")==null || fileId==null)
            findings.Add(new("print-identification"));
        if (!PrintXmp()) findings.Add(new("print-xmp"));
        if (Resolve(catalog.Get("/OutputIntents")) is not List<object> { Count:1 } intents ||
            Resolve(intents[0]) is not Dict output || output.Get("/S") is not "/GTS_PDFX" ||
            string.IsNullOrWhiteSpace(PdfReader.FieldText(output.Get("/OutputConditionIdentifier"))) ||
            Resolve(output.Get("/DestOutputProfile")) is not Dict icc || icc.Get("/N") is not "4" ||
            icc.ContainsKey("/Filter") || icc.Offset==0 || !PrintProfile(Bytes(icc).Span))
            findings.Add(new("print-output-intent"));

        var inks=new Dictionary<string,string>(StringComparer.Ordinal);
        int budget=100000;
        for (int i=0;i<pages.Count;i++)
        {
            var page=Dictionary(pages[i]);
            if (page.ContainsKey("/Annots") || page.ContainsKey("/AA")) findings.Add(new("print-interactivity",i));
            if (!PrintBoxes(page)) findings.Add(new("print-boxes",i));
            if (page.ContainsKey("/Group") && (Resolve(page.Get("/Group")) is not Dict group ||
                group.Get("/S") is not "/Transparency" || group.Get("/CS") is not "/DeviceCMYK"))
                findings.Add(new("print-blending-space",i));
            if (Resolve(Inherited(page,"/Resources")) is not Dict resources)
            {
                findings.Add(new("print-resources",i));
                continue;
            }
            foreach (string category in resources.Keys)
            {
                if (category=="/ProcSet") continue;
                if (Resolve(resources[category]) is not Dict entries || (budget-=entries.Count+1)<0)
                {
                    findings.Add(new("print-resource-review",i));
                    if (budget<0) return findings;
                    continue;
                }
                foreach (var entry in entries.Values)
                {
                    object? item=Resolve(entry);
                    bool supported=category switch
                    {
                        "/Font"=>EmbeddedPrintFont(item),
                        "/XObject"=>item is Dict image && image.Get("/Subtype") is "/Image" &&
                            image.Get("/ColorSpace") is "/DeviceCMYK" && !image.ContainsKey("/F") &&
                            !image.ContainsKey("/OPI") && !image.ContainsKey("/Alternates") && image.Offset>0,
                        "/ColorSpace"=>PrintSeparation(item,inks),
                        "/ExtGState"=>item is Dict state && state.Keys.All(k=>k is "/Type" or "/OP" or "/op" or "/OPM" or "/ca"),
                        _=>false
                    };
                    if (!supported)
                    {
                        findings.Add(new(category switch
                        {
                            "/Font"=>"print-font", "/ColorSpace"=>"print-separation",
                            "/XObject"=>"print-xobject", _=>"print-resource-review"
                        },i));
                        break;
                    }
                }
            }
        }
        return findings;
    }

    private bool PrintBoxes(Dict page)
    {
        static bool Contains(PdfBox a,PdfBox b) => a.X<=b.X && a.Y<=b.Y &&
            a.X+a.Width+.000001>=b.X+b.Width && a.Y+a.Height+.000001>=b.Y+b.Height;
        try
        {
            if (page.ContainsKey("/ArtBox") || page.Get("/TrimBox") is not object trim ||
                page.Get("/BleedBox") is not object bleed || Inherited(page,"/MediaBox") is not object media) return false;
            var outer=Box(media);
            var crop=Inherited(page,"/CropBox") is object box ? Box(box) : outer;
            return Contains(outer,crop) && Contains(crop,Box(bleed)) && Contains(Box(bleed),Box(trim));
        }
        catch (InvalidDataException) { return false; }
    }

    private bool EmbeddedPrintFont(object? item) =>
        item is Dict font && font.Get("/Subtype") is "/Type0" &&
        Resolve(font.Get("/DescendantFonts")) is List<object> { Count:1 } children &&
        Resolve(children[0]) is Dict child && Resolve(child.Get("/FontDescriptor")) is Dict descriptor &&
        Resolve(descriptor.Get("/FontFile2")) is Dict file && file.Offset>0 && !file.ContainsKey("/F") && Bytes(file).Length>0;

    private bool PrintSeparation(object? item,Dictionary<string,string> inks)
    {
        if (item is not List<object> { Count:4 } space || space[0] is not "/Separation" ||
            space[1] is not string name || space[2] is not "/DeviceCMYK" || Resolve(space[3]) is not Dict function ||
            function.Get("/FunctionType") is not "2" || function.Get("/N") is not "1" ||
            function.Get("/Domain") is not List<object> domain || domain is not ["0","1"] ||
            function.Get("/C0") is not List<object> paper || paper is not ["0","0","0","0"] ||
            function.Get("/C1") is not List<object> { Count:4 } full ||
            full.Any(v=>!double.TryParse(v as string,NumberStyles.Float,CultureInfo.InvariantCulture,out double n) ||
                !(n>=0 && n<=1))) return false;
        string key=string.Join(" ",full);
        return inks.TryAdd(name,key) || inks[name]==key;
    }

    private bool PrintXmp()
    {
        if (Resolve(catalog.Get("/Metadata")) is not Dict xmp || xmp.Get("/Subtype") is not "/XML" ||
            xmp.Offset==0 || xmp.ContainsKey("/Filter") || Bytes(xmp).Length>1048576) return false;
        try
        {
            using var input=new MemoryStream(Bytes(xmp).ToArray(),false);
            using var reader=XmlReader.Create(input,new XmlReaderSettings
                { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576 });
            bool found=false;
            while (reader.Read())
            {
                if (reader.Depth>32) return false;
                if (reader.NodeType==XmlNodeType.Element && reader.LocalName=="Description" &&
                    reader.NamespaceURI=="http://www.w3.org/1999/02/22-rdf-syntax-ns#" &&
                    reader.GetAttribute("GTS_PDFXVersion","http://www.npes.org/pdfx/ns/id/")=="PDF/X-4" &&
                    !string.IsNullOrWhiteSpace(reader.GetAttribute("RenditionClass","http://ns.adobe.com/xap/1.0/mm/")))
                    found=true;
            }
            return found;
        }
        catch (XmlException) { return false; }
    }
}
