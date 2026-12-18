using System.Text;
using Dnet.Docling;
using Dnet.Pdf;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    // One active page, one discarded page, a field with two children and
    // an independent page widget omitted from the indirect /Fields array.
    private static byte[] DamagedForm(string orphan="extra",string other="",string font="13 0 R")
    {
        var pdf=new StringBuilder("%PDF-1.7\n");
        var offsets=new List<int>();
        void Add(string body)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }
        Add("<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>");
        Add("<< /Type /Pages /Count 1 /Kids [3 0 R] >>");
        Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Annots [8 0 R 10 0 R] {other} >>");
        Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Private /DiscardedPage >>");
        Add($"<< /Fields 6 0 R /CO [7 0 R] /DR << /Font << /Helv {font} >> >> >>");
        Add("[7 0 R]");
        Add("<< /FT /Tx /T (shared) /V (original) /Kids [8 0 R 9 0 R] >>");
        Add("<< /Subtype /Widget /Parent 7 0 R /P 4 0 R /Rect [20 50 140 74] >>");
        Add("<< /Subtype /Widget /Parent 7 0 R /P 4 0 R /Rect [10 10 60 32] /AP << /N 11 0 R >> >>");
        Add($"<< /Subtype /Widget /FT /Tx /T ({orphan}) /V (kept) /P 3 0 R /Rect [10 10 60 32] >>");
        Add("<< /Subtype /Form /BBox [0 0 50 22] /Resources << /Font 12 0 R >> /Length 3 >>\nstream\nq Q\nendstream");
        Add("<< /Helv 0 0 R >>");
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        int xref=pdf.Length;
        pdf.Append($"xref\n0 {offsets.Count+1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {offsets.Count+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    [Theory]
    [InlineData(PdfSaveMode.Full)]
    [InlineData(PdfSaveMode.Compact)]
    [InlineData(PdfSaveMode.PreserveNumbers)]
    [InlineData(PdfSaveMode.PreserveReferences)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Rewriting_forms_preserves_widget_values_and_excludes_discarded_pages(PdfSaveMode mode)
    {
        var source=DamagedForm();
        var doc=PdfDocument.Open(source);
        doc.RotatePage(0,90);
        doc.AddText(0,"Edited",20,130);
        var saved=doc.Save(mode);
        var reopened=PdfDocument.Open(saved);
        Assert.Equal(1,reopened.PageCount);
        Assert.Equal(90,reopened.Page(0).Rotation);
        Assert.Equal(2,reopened.AnnotationCount(0));
        if (mode==PdfSaveMode.Incremental) Assert.True(saved.AsSpan().StartsWith(source));
        else Assert.DoesNotContain("/DiscardedPage",Encoding.Latin1.GetString(saved));
        if (mode is PdfSaveMode.Incremental or PdfSaveMode.PreserveNumbers or PdfSaveMode.PreserveReferences)
        {
            Assert.Equal(3,reopened.ReferenceId(8,"/P"));
            Assert.DoesNotContain("/P",reopened.Keys(9));
            Assert.Equal(7,reopened.ReferenceId(9,"/Parent"));
            Assert.Equal(13,reopened.ReferenceId(12,"/Helv"));
            Assert.Contains("/CO",reopened.Keys(5));
        }
        var original=DocumentConverter.Convert(saved,"form.pdf");
        Assert.Equal("original",original.Metadata["form.shared"]);
        Assert.Equal("kept",original.Metadata["form.extra"]);
        var filled=reopened.FillFields(new Dictionary<string,string>{{"extra","updated"}});
        var updated=DocumentConverter.Convert(filled,"form.pdf");
        Assert.Equal("updated",updated.Metadata["form.extra"]);
        Assert.Equal("original",updated.Metadata["form.shared"]);
        var full=reopened.Save();
        Assert.True(PdfDocument.Open(full).Save().AsSpan().SequenceEqual(full));
    }

    [Fact]
    public void Widget_repair_does_not_merge_names_or_bypass_other_dangling_links()
    {
        var doc=PdfDocument.Open(DamagedForm(orphan:"shared"));
        var saved=Encoding.Latin1.GetString(doc.Save(PdfSaveMode.PreserveNumbers));
        Assert.Contains("6 0 obj\n[7 0 R ]",saved);
        Assert.Contains("/Annots [8 0 R 10 0 R ]",saved);
        var linked=PdfDocument.Open(DamagedForm(other:"/Dest [4 0 R /Fit]"));
        Assert.Throws<NotSupportedException>(()=>linked.Save());
        var invalid=PdfDocument.Open(DamagedForm(font:"7 0 R"));
        Assert.Throws<InvalidDataException>(()=>invalid.Save());
    }
}
