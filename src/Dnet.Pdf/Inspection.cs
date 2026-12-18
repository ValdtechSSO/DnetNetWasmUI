namespace Dnet.Pdf;

/// <summary>A structural observation. PageIndex is zero-based or null for a document-wide finding.</summary>
public readonly record struct PdfFinding(string Code,int? PageIndex = null);

public sealed partial class PdfDocument
{
    /// <summary>Sets the catalog language tag. Caller supplies an appropriate language for the content.</summary>
    public void SetLanguage(string language)
    {
        if (!ValidLanguage(language))
            throw new ArgumentException("Expected a language tag.",nameof(language));
        Edit(root)["/Lang"] = "("+language;
    }

    private static bool ValidLanguage(string language) => !string.IsNullOrEmpty(language) && language.Length<=63 &&
        language.Split('-').All(s=>s.Length is >=1 and <=8 && s.All(char.IsAsciiLetterOrDigit));

    /// <summary>Observes selected archival, accessibility and geometry issues. This is not a PDF/A or PDF/UA validator.</summary>
    public IEnumerable<PdfFinding> Inspect()
    {
        if (PageCount == 0) yield return new("empty-document");
        if (Resolve(catalog.Get("/Lang")) is not string { Length: > 1 }) yield return new("missing-language");
        if (!HasTitle()) yield return new("missing-title");
        if (!catalog.ContainsKey("/StructTreeRoot")) yield return new("missing-structure-tree");
        if (!catalog.ContainsKey("/Metadata")) yield return new("missing-xmp");
        if (!catalog.ContainsKey("/OutputIntents")) yield return new("missing-output-intent");
        if (catalog.ContainsKey("/OpenAction")) yield return new("catalog-open-action");
        if (HasSignatures) yield return new("signature-review-required");
        for (int i=0;i<pages.Count;i++)
        {
            var page = Page(i);
            var media = page.MediaBox;
            var crop = page.CropBox;
            if (crop.X < media.X || crop.Y < media.Y || crop.X+crop.Width > media.X+media.Width ||
                crop.Y+crop.Height > media.Y+media.Height) yield return new("crop-outside-media",i);
            if (Dictionary(pages[i]).ContainsKey("/AA")) yield return new("page-actions",i);
        }
    }

    private bool HasTitle()
    {
        if (Resolve(info) is Dict title && title.Get("/Title")!=null) return true;
        if (!catalog.ContainsKey("/Metadata")) return false;
        try { return !string.IsNullOrWhiteSpace(ReadProperties().Title); }
        catch (Exception ex) when (ex is System.Xml.XmlException or NotSupportedException or InvalidDataException)
        { return false; }
    }

    /// <summary>Adds a direct internal navigation link. Both indices start at zero.</summary>
    public void AddPageLink(int index,PdfBox box,int destination)
    {
        var target = pages[destination];
        ArrayEntry(index,"/Annots",annotations).Add(Add(new Dict { ["/Type"]="/Annot", ["/Subtype"]="/Link",
            ["/Rect"]=box.Array(), ["/Dest"]=new List<object>{target,"/Fit"},
            ["/Border"]=new List<object>{"0","0","0"}, ["/P"]=pages[index] }));
    }
}
