using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Theory]
    [InlineData("")]
    [InlineData("\r\n")]
    [InlineData("\r\n","/Prev 25")]
    public void Rewritten_index_uses_the_final_trailer_and_preserves_interactive_fields(string separator,string extra="")
    {
        byte[] source=RewrittenForm(separator,extra:extra);
        byte[] original=source.ToArray();
        var doc=PdfDocument.Open(source);
        Assert.Equal(1,doc.RevisionCount);
        Assert.Equal(1,doc.PageCount);
        Assert.Equal(120,new PdfPreview(source).Render(0).Width);
        using var stream=new MemoryStream(source);
        Assert.Equal(120,PdfPreview.RenderPage(stream,0).Width);
        var saved=doc.Save();
        Assert.DoesNotContain("endobj5",Encoding.Latin1.GetString(saved));
        Assert.Equal("old",Assert.Single(DocumentConverter.Convert(saved,"form.pdf").PdfFields).Value);
        var edited=DocumentConverter.WritePdfFields(source,new Dictionary<string,string> { ["name"]="new" });
        Assert.Equal(2,PdfDocument.Open(edited).RevisionCount);
        Assert.Equal("new",Assert.Single(DocumentConverter.Convert(edited,"form.pdf").PdfFields).Value);
        Assert.Equal(1,PdfDocument.Open(edited).PageCount);
        Assert.Equal(original,source);
    }

    [Theory]
    [InlineData("x",0,0)]
    [InlineData("",1,0)]
    [InlineData("",0,-1)]
    [InlineData("\n",0,1,"/Prev 25")]
    [InlineData("",0,0,"/Prev 5")]
    [InlineData("",0,0,"/Encrypt 1 0 R")]
    [InlineData("",0,0,"/XRefStm 5")]
    public void Rewritten_index_requires_unambiguous_boundaries(string separator,int oldDelta,int nextDelta,string extra="")
    {
        var source=RewrittenForm(separator,oldDelta,nextDelta,extra);
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(source));
    }

    [Theory]
    [InlineData("startxref\n","startxref\n1")]
    [InlineData("%%EOF","startxref\n0\n%%EOF")]
    [InlineData("endobj5 0 obj","endobj5 1 obj")]
    [InlineData("/XRef /Size 5","/Form /Size 5")]
    [InlineData("endstream\rendobj5","endstream\r5")]
    public void Rewritten_index_rejects_an_unproven_split(string before,string after)
    {
        string source=Encoding.Latin1.GetString(RewrittenForm(""));
        Assert.Contains(before,source);
        var invalid=Encoding.Latin1.GetBytes(source.Replace(before,after,StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(invalid));
    }

    [Theory]
    [InlineData("/Prev -1")]
    [InlineData("/Prev 99999")]
    [InlineData("/Prev 1 0 R")]
    public void Rewritten_index_does_not_ignore_invalid_previous_pointers(string extra)
    {
        Assert.Throws<NotSupportedException>(()=>PdfDocument.Open(RewrittenForm("\n",extra:extra)));
    }

    private static byte[] RewrittenForm(string separator,int oldDelta=0,int nextDelta=0,string extra="")
    {
        using var pdf=new MemoryStream();
        void Write(string text) => pdf.Write(Encoding.ASCII.GetBytes(text));
        void Entry(int offset) => pdf.Write([(byte)(offset==0 ? 0 : 1),(byte)(offset>>8),(byte)offset,0]);
        Write("%PDF-1.6\r\n");
        int root=(int)pdf.Length;
        Write("1 0 obj << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >> endobj\n");
        int pages=(int)pdf.Length;
        Write("2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj\n");
        int page=(int)pdf.Length;
        Write("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 120 80] /Annots [5 0 R] >> endobj\n");
        int obsolete=(int)pdf.Length;
        Write($"4 0 obj << /Type /XRef /Size 5 /Root 1 0 R /W [1 2 1] /Length 20 {extra} >>\nstream\n");
        Entry(0); Entry(root); Entry(pages); Entry(page); Entry(obsolete);
        Write("\nendstream\rendobj"+separator);
        int widget=(int)pdf.Length;
        Write("5 0 obj << /Subtype /Widget /FT /Tx /T (name) /V (old) /P 3 0 R /Rect [5 5 100 30] >> endobj\n");
        int index=(int)pdf.Length;
        Write("6 0 obj << /Type /XRef /Size 7 /Root 1 0 R /W [1 2 1] /Length 28 >>\nstream\n");
        Entry(0); Entry(root); Entry(pages); Entry(page); Entry(obsolete+oldDelta); Entry(widget+nextDelta); Entry(index);
        Write($"\nendstream\nendobj\nstartxref\n{index}\n%%EOF\n");
        return pdf.ToArray();
    }
}
