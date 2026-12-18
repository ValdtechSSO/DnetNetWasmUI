using System.Text;
using Dnet.Image.ColorManagement;

namespace Dnet.Pdf.Rendering;

/// <summary>Authors new CMYK print artwork in PDF points. Only the controlled resources added through this API
/// are included. Check the finished PDF/X-4 candidate with the print provider's preflight profile.</summary>
public sealed class PdfPressDocument
{
    private readonly PdfDocument document;

    /// <summary>Starts a blank print job.</summary>
    public PdfPressDocument() : this(new PdfDocument()) { }

    private PdfPressDocument(PdfDocument source) => document=source;

    /// <summary>Starts a print job with selectable, embedded TrueType text in process colors.</summary>
    public static PdfPressDocument FlowRichText(IReadOnlyList<byte[]> fonts,IEnumerable<PdfParagraph> paragraphs,
        PdfFlowOptions? options=null) => new(PdfDocument.FlowRichText(fonts,paragraphs,options));

    /// <summary>Number of pages already composed.</summary>
    public int PageCount => document.PageCount;

    /// <summary>Appends a blank page. Supply its full media size including bleed.</summary>
    public void AddPage(double width=595,double height=842)
    {
        if (!(width>=1 && height>=1 && width<=14400 && height<=14400)) throw new ArgumentOutOfRangeException(nameof(width));
        document.AddPage(width,height);
    }

    /// <summary>Places tightly packed 8-bit CMYK samples already in the output color space.</summary>
    public void AddImage(int page,PdfBox box,int width,int height,ReadOnlySpan<byte> cmyk) =>
        document.AddDeviceImage(page,box,width,height,cmyk,true);

    /// <summary>Fills a rectangle in process color or a named spot ink with the specified process equivalent.</summary>
    public void FillRectangle(int page,PdfBox box,PdfCmyk color,string? spot=null,double tint=1,
        bool overprint=false,double opacity=1)
    {
        _=box.Array();
        document.PaintInk(page,$"{PdfDocument.N(box.X)} {PdfDocument.N(box.Y)} {PdfDocument.N(box.Width)} {PdfDocument.N(box.Height)} re f",
            color,spot,tint,overprint,opacity);
    }

    /// <summary>Fills a closed polygon with a nonzero winding rule. Coordinates start at the lower left.</summary>
    public void FillPolygon(int page,IReadOnlyList<(double X,double Y)> vertices,PdfCmyk color,string? spot=null,
        double tint=1,bool overprint=false,double opacity=1)
    {
        if (vertices.Count is <3 or >16384) throw new ArgumentOutOfRangeException(nameof(vertices));
        var path=new StringBuilder();
        for (int i=0;i<vertices.Count;i++)
        {
            var (x,y)=vertices[i];
            path.Append(PdfDocument.N(x)).Append(' ').Append(PdfDocument.N(y)).Append(i==0 ? " m\n" : " l\n");
        }
        document.PaintInk(page,path.Append("h f").ToString(),color,spot,tint,overprint,opacity);
    }

    /// <summary>Embeds a validated output profile and sets a uniform trim inset without changing the working job.</summary>
    public byte[] Save(string title,string condition,ReadOnlySpan<byte> cmykProfile,double bleed=0)
    {
        PdfDocument.ValidatePrintNames(title,condition);
        if (PageCount==0) throw new InvalidOperationException("Add a page first.");
        for (int i=0;i<PageCount;i++)
        {
            var box=document.Page(i).MediaBox;
            if (!(bleed>=0 && Math.Min(box.Width,box.Height)-2*bleed>=.001)) throw new ArgumentOutOfRangeException(nameof(bleed));
        }
        if (!PdfDocument.PrintProfile(cmykProfile)) throw new ArgumentException("Expected a CMYK printer profile.",nameof(cmykProfile));
        var profile=new IccTransform(IccProfile.Srgb.Bytes,cmykProfile);
        var copy=PdfDocument.Open(document.Save());
        return copy.SavePrint(title,condition,profile.DestinationIcc,bleed);
    }
}
