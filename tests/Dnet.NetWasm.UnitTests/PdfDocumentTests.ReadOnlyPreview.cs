using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    private static string ArtStream(string body,string options="") =>
        $"<< {options} /Length {body.Length} >>\nstream\n{body}\nendstream";

    private static byte[] DamagedArt(string paint,string extra="",string attributes="",string resources="",
        string catalog="",string contents="4 0 R",bool complete=true)
    {
        string[] objects=[
            $"<< /Type /Catalog /Pages 2 0 R {catalog} >>",
            "<< /Type /Pages /Count 2 /Kids [3 0 R 5 0 R] /MediaBox [0 0 80 90] >>",
            $"<< /Type /Page /Parent 2 0 R /Resources << {resources} >> /Contents {contents} {attributes} >>",
            ArtStream(paint),
            "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>",
            ArtStream("0 0 1 rg 0 0 80 90 re f"),
            extra=="" ? "<< >>" : extra];
        var pdf=new StringBuilder("%PDF-1.6\n");
        for (int i=0;i<objects.Length;i++) pdf.Append($"{i+1} 0 obj\n{objects[i]}\nendobj\n");
        if (complete) pdf.Append("trailer << /Size 8 /Root 1 0 R >>\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private const string RedMark="1 0 0 rg 0 0 80 90 re f";

    [Theory]
    [InlineData("image.omitted","/Broken Do","/XObject << /Broken 7 0 R >>","/Subtype /Image /Width 1 /Height 1 /Filter /Bad","x")]
    [InlineData("form.omitted","/Broken Do","/XObject << /Broken 7 0 R >>","/Subtype /Form /BBox [0 0 80 90] /Group << /S /Transparency >>","0 1 0 rg 0 0 80 90 re f (unterminated")]
    [InlineData("font.omitted","BT /Broken 10 Tf (hidden) Tj ET","/Font << /Broken 7 0 R >>","/Subtype /Type0 /Encoding /Identity-H /ToUnicode 6 0 R","x")]
    [InlineData("text.unmapped","BT /Broken 10 Tf <0001> Tj ET","/Font << /Broken 7 0 R >>","/Subtype /Type0 /Encoding /Identity-H","x")]
    public void Isolated_preview_keeps_unrelated_artwork_and_reports_the_object(string code,string op,
        string resources,string options,string stream)
    {
        var bytes=DamagedArt($"{RedMark} {op} {op}",ArtStream(stream,options),resources:resources);
        var source=bytes.ToArray();
        var preview=new PdfReadOnlyPreview(bytes);
        var view=preview.Render(0);
        Assert.Equal(new PdfPreviewNotice(code,0,7),Assert.Single(view.Notices));
        Assert.Equal(new PdfPreview(DamagedArt(RedMark)).Render(0).ToPng(),view.Image!.ToPng());
        Assert.Empty(preview.Render(1).Notices);
        Assert.Equal(source,bytes);
    }

    [Fact]
    public void Isolated_preview_skips_damaged_stream_and_dangling_annotation()
    {
        var bytes=DamagedArt(RedMark,ArtStream("bad","/Filter /Bad"),"/Annots [99 0 R]",contents:"[7 0 R 4 0 R]");
        Assert.Throws<InvalidDataException>(()=>new PdfPreview(bytes));
        var view=new PdfReadOnlyPreview(bytes).Render(0);
        Assert.Contains(new PdfPreviewNotice("content.omitted",0,7),view.Notices);
        Assert.Contains(new PdfPreviewNotice("annotation.omitted",0,99),view.Notices);
        Assert.Equal(new PdfPreview(DamagedArt(RedMark)).Render(0).ToPng(),view.Image!.ToPng());
    }

    [Fact]
    public void Isolated_preview_does_not_cross_a_broken_token_or_poison_a_neighbor()
    {
        var bytes=DamagedArt("(unterminated");
        var preview=new PdfReadOnlyPreview(bytes);
        var broken=preview.Render(0);
        Assert.Null(broken.Image);
        Assert.Equal("page.unavailable",Assert.Single(broken.Notices).Code);
        var good=preview.Render(1);
        Assert.Empty(good.Notices);
        Assert.Equal(new PdfPreview(DamagedArt("")).Render(1).ToPng(),good.Image!.ToPng());
        Assert.Throws<ArgumentOutOfRangeException>(()=>preview.Render(2));
        Assert.Throws<ArgumentOutOfRangeException>(()=>preview.Render(0,double.NaN));
        Assert.Throws<OperationCanceledException>(()=>preview.Render(1,1,new CancellationToken(true)));
    }

    [Fact]
    public void Isolated_preview_skips_invalid_sibling_geometry_and_bounds_repeated_faults()
    {
        var preview=new PdfReadOnlyPreview(DamagedArt("",attributes:"/CropBox 89 0 R"));
        Assert.Null(preview.Render(0).Image);
        Assert.NotNull(preview.Render(1).Image);
        var annotations=string.Join(" ",Enumerable.Range(100,300).Select(id=>$"{id} 0 R"));
        var many=new PdfReadOnlyPreview(DamagedArt(RedMark,attributes:$"/Annots [{annotations}]")).Render(0);
        Assert.Equal(129,many.Notices.Count);
        Assert.Equal("notices.truncated",many.Notices[^1].Code);
        Assert.NotNull(many.Image);
    }

    [Fact]
    public void Isolated_preview_distinguishes_blank_from_missing_artwork()
    {
        var missing=new PdfReadOnlyPreview(DamagedArt("",contents:"99 0 R")).Render(0);
        Assert.Null(missing.Image);
        Assert.Contains(new PdfPreviewNotice("content.omitted",0,99),missing.Notices);
        var blank=new PdfReadOnlyPreview(DamagedArt("")).Render(0);
        Assert.NotNull(blank.Image);
        Assert.Empty(blank.Notices);
    }

    [Fact]
    public void Isolated_preview_requires_opt_in_for_classic_reconstruction()
    {
        var bytes=DamagedArt(RedMark,complete:false);
        Assert.Throws<InvalidDataException>(()=>new PdfReadOnlyPreview(bytes));
        var preview=new PdfReadOnlyPreview(bytes,true);
        Assert.Equal(2,preview.PageCount);
        Assert.Equal(new PdfPreviewNotice("structure.rebuilt",null,null),Assert.Single(preview.Notices));
        Assert.Equal(new PdfPreview(DamagedArt(RedMark)).Render(0).ToPng(),preview.Render(0).Image!.ToPng());
    }

    [Fact]
    public void Isolated_preview_keeps_protected_encrypted_and_ambiguous_documents_closed()
    {
        Assert.Throws<PdfPasswordRequiredException>(()=>new PdfReadOnlyPreview(Sample().SaveEncrypted("reader","owner"),true));
        foreach (var guard in new[]{"/Perms << >>","/AcroForm << /XFA 7 0 R >>","/Other << /Type /Sig /ByteRange [0 1 2 3] >>"})
        {
            Assert.Throws<NotSupportedException>(()=>new PdfReadOnlyPreview(DamagedArt("",catalog:guard),true));
            Assert.Throws<InvalidDataException>(()=>new PdfReadOnlyPreview(DamagedArt("",catalog:guard,complete:false),true));
        }
        byte[] source=DamagedArt(RedMark);
        Assert.Throws<NotSupportedException>(()=>new PdfReadOnlyPreview([..source,..source],true));
    }
}
