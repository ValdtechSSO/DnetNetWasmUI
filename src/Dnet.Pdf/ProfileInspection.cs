using System.Buffers.Binary;
using System.Xml;
using System.Xml.Linq;
using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Candidate output profiles supported by the structural inspector.</summary>
public enum PdfOutputProfile
{
    /// <summary>Raster PDF/A-2b with an RGB output intent.</summary>
    Archive2B,
    /// <summary>Tagged PDF/A-2a with an RGB output intent.</summary>
    Archive2A,
    /// <summary>Tagged PDF/UA-1 text.</summary>
    Accessible1,
    /// <summary>CMYK PDF/X-4.</summary>
    PrintX4,
    /// <summary>Tagged PDF 2.0 text for PDF/UA-2.</summary>
    Accessible2
}

public sealed partial class PdfDocument
{
    /// <summary>Checks a reopened file against the library's output conventions for the requested profile.
    /// Findings identify defects or constructs requiring further review. An empty list does not certify conformance.</summary>
    public IReadOnlyList<PdfFinding> InspectProfile(PdfOutputProfile profile)
    {
        if (profile is <PdfOutputProfile.Archive2B or >PdfOutputProfile.Accessible2)
            throw new ArgumentOutOfRangeException(nameof(profile));
        if (original.Length==0 || dirty.Count!=0) throw new InvalidOperationException("Save and reopen before inspecting a profile.");
        bool print=profile==PdfOutputProfile.PrintX4;
        bool ua=profile is PdfOutputProfile.Accessible1 or PdfOutputProfile.Accessible2;
        bool tagged=ua || profile==PdfOutputProfile.Archive2A;
        var findings=new HashSet<PdfFinding>();
        if (print) findings.UnionWith(InspectPrint());
        else
        {
            if (!ProfileMetadata(profile)) findings.Add(new("profile-xmp"));
            if (!ua)
            {
                if (fileId is not List<object> {Count:2}) findings.Add(new("archive-identifier"));
                if (!ArchiveIntent()) findings.Add(new("archive-rgb-intent"));
            }
            if (catalog.Keys.Any(k=>k is "/OpenAction" or "/AA" or "/AcroForm" or "/AF" or "/Names"))
                findings.Add(new("profile-catalog-review"));
        }
        var parents=new Dictionary<string,List<object>>();
        if (tagged)
        {
            if (string.IsNullOrWhiteSpace(PdfReader.FieldText(Resolve(catalog.Get("/Lang"))))) findings.Add(new("missing-language"));
            if (Resolve(catalog.Get("/MarkInfo")) is not Dict marks || marks.Get("/Marked") is not "true" ||
                marks.Get("/Suspects") is "true") findings.Add(new("profile-mark-info"));
            if (ua &&
                (Resolve(catalog.Get("/ViewerPreferences")) is not Dict prefs || prefs.Get("/DisplayDocTitle") is not "true"))
                findings.Add(new("ua-display-title"));
            if (Resolve(catalog.Get("/StructTreeRoot")) is not Dict structure || structure.Get("/K")==null ||
                Resolve(structure.Get("/ParentTree")) is not Dict tree || Resolve(tree.Get("/Nums")) is not List<object> nums ||
                nums.Count%2!=0) findings.Add(new("profile-structure"));
            else
                for (int j=0;j<nums.Count;j+=2)
                    if (nums[j] is not string key || Resolve(nums[j+1]) is not List<object> entries ||
                        !parents.TryAdd(key,entries)) findings.Add(new("profile-parent-tree"));
        }
        if (profile==PdfOutputProfile.Accessible2) InspectUa2();
        void InspectUa2()
        {
            if (!original.AsSpan().StartsWith("%PDF-2.0"u8) || catalog.Get("/Version") is not (null or "/2.0"))
                findings.Add(new("ua2-version"));
            if (Resolve(catalog.Get("/StructTreeRoot")) is not Dict root ||
                Resolve(root.Get("/Namespaces")) is not List<object> {Count:1} names ||
                names[0] is not Reference ns || Resolve(ns) is not Dict mapping ||
                mapping.Get("/Type") is not "/Namespace" || PdfReader.FieldText(mapping.Get("/NS"))!=Pdf2Namespace)
            {
                findings.Add(new("ua2-namespace"));
                return;
            }
            if (root.Get("/K") is not Reference top || Resolve(top) is not Dict document ||
                document.Get("/S") is not "/Document" || !Equals(document.Get("/NS"),ns) ||
                !Equals(document.Get("/P"),catalog.Get("/StructTreeRoot")) ||
                Resolve(document.Get("/K")) is not List<object> kids || kids.Count is 0 or >200000)
            {
                findings.Add(new("ua2-document"));
                return;
            }
            int position=0;
            for (int i=0;i<pages.Count;i++)
            {
                var page=Dictionary(pages[i]);
                if (page.Get("/Tabs") is not "/S") findings.Add(new("ua2-tabs",i));
                if (page.Get("/StructParents") is not string key || !parents.TryGetValue(key,out var entries)) continue;
                foreach (var child in entries)
                {
                    if (position>=kids.Count) { findings.Add(new("ua2-reading-order",i));return; }
                    if (!Equals(kids[position++],child)) findings.Add(new("ua2-reading-order",i));
                    if (Resolve(child) is not Dict tag || !Equals(tag.Get("/NS"),ns) || !Equals(tag.Get("/P"),top) ||
                        tag.Get("/S") is not ("/H1" or "/P")) findings.Add(new("ua2-element",i));
                }
            }
            if (position!=kids.Count) findings.Add(new("ua2-reading-order"));
        }

        int budget=200000;
        for (int i=0;i<pages.Count;i++)
        {
            var page=Dictionary(pages[i]);
            if (page.ContainsKey("/AA") || page.ContainsKey("/Annots")) findings.Add(new("profile-interactivity-review",i));
            if (tagged)
            {
                if (page.Get("/StructParents") is not string key || !parents.Remove(key,out var entries) ||
                    entries.Count==0 || (budget-=entries.Count)<0) findings.Add(new("profile-page-parents",i));
                else
                    for (int j=0;j<entries.Count;j++)
                        if (Resolve(entries[j]) is not Dict tag || !Equals(tag.Get("/Pg"),pages[i]) ||
                            !Equals(tag.Get("/K"),I(j)) || tag.Get("/S")==null || Resolve(tag.Get("/P")) is not Dict)
                            findings.Add(new("profile-marked-content",i));
            }
            var seen=new HashSet<Dict>();
            if (Resolve(Inherited(page,"/Resources")) is Dict resources) Visit(resources,0);
            else findings.Add(new("profile-resources",i));
            if (budget<0) { findings.Add(new("profile-review-limit")); break; }

            void Visit(Dict resources,int depth)
            {
                if (!seen.Add(resources)) return;
                if (depth>32 || --budget<0) { findings.Add(new("profile-review-limit",i)); return; }
                if (Resolve(resources.Get("/Font")) is Dict fonts)
                {
                    if ((budget-=fonts.Count)<0) return;
                    foreach (var item in fonts.Values)
                    {
                        var font=Resolve(item) as Dict;
                        if (!EmbeddedPrintFont(font)) findings.Add(new("profile-font-embedding",i));
                        if (tagged && (font==null || Resolve(font.Get("/ToUnicode")) is not Dict map ||
                            map.Offset==0 || Bytes(map).IsEmpty)) findings.Add(new("profile-unicode-map",i));
                    }
                }
                else if (resources.ContainsKey("/Font")) findings.Add(new("profile-resources",i));
                if (Resolve(resources.Get("/XObject")) is not Dict external || (budget-=external.Count)<0) return;
                foreach (var value in external.Values)
                {
                    if (Resolve(value) is not Dict obj || obj.ContainsKey("/F"))
                        findings.Add(new("profile-xobject-review",i));
                    else if (obj.Get("/Subtype") is "/Form" && Resolve(obj.Get("/Resources")) is Dict nested)
                        Visit(nested,depth+1);
                    else if (obj.Get("/Subtype") is not "/Image") findings.Add(new("profile-xobject-review",i));
                }
            }
        }
        if (parents.Count!=0) findings.Add(new("profile-parent-tree"));
        return findings.ToArray();
    }

    private bool ArchiveIntent()
    {
        if (Resolve(catalog.Get("/OutputIntents")) is not List<object> {Count:1} entries ||
            Resolve(entries[0]) is not Dict intent || intent.Get("/S") is not "/GTS_PDFA1" ||
            Resolve(intent.Get("/DestOutputProfile")) is not Dict icc || icc.Get("/N") is not "3" ||
            icc.Offset==0 || icc.ContainsKey("/Filter")) return false;
        var bytes=Bytes(icc).Span;
        return bytes.Length is >=132 and <=4194304 && BinaryPrimitives.ReadUInt32BigEndian(bytes)==bytes.Length &&
            bytes[8] is 2 or 4 && bytes.Slice(16,4).SequenceEqual("RGB "u8) && bytes.Slice(36,4).SequenceEqual("acsp"u8);
    }

    private bool ProfileMetadata(PdfOutputProfile profile)
    {
        if (Resolve(catalog.Get("/Metadata")) is not Dict metadata || metadata.Get("/Subtype") is not "/XML" ||
            metadata.Offset==0 || metadata.ContainsKey("/Filter") || Bytes(metadata).Length>1048576) return false;
        try
        {
            using var input=new MemoryStream(Bytes(metadata).ToArray(),false);
            using var reader=XmlReader.Create(input,new XmlReaderSettings
                { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576 });
            var xml=XElement.Load(reader);
            XNamespace rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#";
            XNamespace dc="http://purl.org/dc/elements/1.1/";
            bool ua=profile is PdfOutputProfile.Accessible1 or PdfOutputProfile.Accessible2;
            XNamespace ns=ua ? "http://www.aiim.org/pdfua/ns/id/" : "http://www.aiim.org/pdfa/ns/id/";
            var descriptions=xml.DescendantsAndSelf(rdf+"RDF").Elements(rdf+"Description").ToArray();
            bool Matches(string property,string expected)
            {
                var values=descriptions.Attributes(ns+property).Select(a=>a.Value)
                    .Concat(descriptions.Elements(ns+property).Select(e=>e.Value)).Take(2).ToArray();
                return values.Length==1 && values[0]==expected;
            }
            return Matches("part",profile==PdfOutputProfile.Accessible1 ? "1" : "2") &&
                (profile!=PdfOutputProfile.Accessible2 || Matches("rev","2024")) &&
                (ua ? descriptions.Elements(dc+"title").Any(t=>!string.IsNullOrWhiteSpace(t.Value)) :
                    Matches("conformance",profile==PdfOutputProfile.Archive2A ? "A" : "B"));
        }
        catch (XmlException) { return false; }
    }
}
