using System.Text;
using Dnet.Docling;
using Dnet.Image;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Theory]
    [InlineData(0,1.0)]
    [InlineData(1,1.25)]
    [InlineData(2,1.0)]
    public void Streamed_page_matches_full_rgba_and_restores_input(int index,double scale)
    {
        var doc=new PdfDocument();
        for (int page=0;page<3;page++)
        {
            doc.AddPage(595,843);
            for (int row=0;row<50;row++) doc.AddText(page,$"Page {page}, row {row} (text)",23,20+row*16);
        }
        doc.AddTextField(0,"field",new(35,400,120,21),"Café");
        doc.RotatePage(1,90);
        doc.AddImage(2,new(42,44,124,180),2,1,[250,20,20,30,40,255]);
        byte[] pdf=doc.Save();
        using var source=new MemoryStream([1,2,3,..pdf]);
        source.Position=3;
        var expected=new PdfPreview(pdf).Render(index,scale);
        var actual=PdfPreview.RenderPage(source,index,scale);
        Assert.Equal(3,source.Position);
        Assert.True(actual.Pixels.SequenceEqual(expected.Pixels));
        using var destination=new ForwardPng();
        PdfPreview.WritePagePng(source,index,destination,scale);
        Assert.True(destination.CanWrite);
        Assert.Equal(3,source.Position);
        var decoded=ImageDocument.Load(destination.ToArray())[0].Image;
        Assert.Equal((expected.Width,expected.Height),(decoded.Width,decoded.Height));
        Assert.True(decoded.Pixels.SequenceEqual(expected.Pixels));
    }

    [Fact]
    public void Single_page_does_not_read_an_unrelated_attachment()
    {
        var doc=new PdfDocument();
        doc.AddPage(100,100);
        doc.AddText(0,"Visible",10,50);
        byte[] bulk=new byte[2*1024*1024];
        new Random(21).NextBytes(bulk);
        doc.Attach("bulk.bin",bulk);
        byte[] data=doc.Save();
        Assert.True(data.Length>bulk.Length);
        using var source=new PageReadMeter(data);
        var page=PdfPreview.RenderPage(source,0);
        Assert.True(page.Pixels.SequenceEqual(new PdfPreview(data).Render(0).Pixels));
        Assert.InRange(source.Total,1,128*1024);
    }

    private sealed class PageReadMeter(byte[] bytes) : MemoryStream(bytes,false)
    {
        public int Total { get; private set; }
        public override int Read(Span<byte> buffer)
        {
            int length=base.Read(buffer);
            Total+=length;
            return length;
        }
    }

    private sealed class ForwardPng : MemoryStream
    {
        public override bool CanSeek=>false;
        public override long Seek(long offset,SeekOrigin loc)=>throw new NotSupportedException();
        public override long Position
        {
            get=>throw new NotSupportedException();
            set=>throw new NotSupportedException();
        }
    }

    [Fact]
    public void Single_page_uses_latest_revision_and_preserves_crop_and_rotation()
    {
        var initial=Sample().Save();
        var doc=PdfDocument.Open(initial);
        doc.RotatePage(1,90);
        doc.CropPage(1,new(10,10,200,260));
        doc.AddText(1,"Revised",25,120);
        var data=doc.Save(PdfSaveMode.Incremental);
        using var input=new MemoryStream(data);
        var region=new PageRegion(8,24,150,210);
        var expected=new PdfPreview(data).Render(1,1,region);
        var actual=PdfPreview.RenderPage(input,1,1,region);
        Assert.Equal((210,150),(actual.Width,actual.Height));
        Assert.True(expected.Pixels.SequenceEqual(actual.Pixels));
        Assert.False(new PdfPreview(initial).Render(1,1,region).Pixels.SequenceEqual(actual.Pixels));
    }

    [Fact]
    public void Single_page_skips_unselected_content_and_honors_errors_and_cancellation()
    {
        var pdf=Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n"+
            "2 0 obj << /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 42 51] >> endobj\n"+
            "3 0 obj << /Type /Page /Parent 2 0 R /Contents 99 0 R >> endobj\n"+
            "4 0 obj << /Type /Page /Parent 2 0 R >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF");
        using var input=new MemoryStream(pdf);
        Assert.Throws<InvalidDataException>(()=>PdfPreview.RenderPage(input,0));
        Assert.Equal(0,input.Position);
        var page=PdfPreview.RenderPage(input,1);
        Assert.Equal((42,51),(page.Width,page.Height));
        Assert.Throws<ArgumentOutOfRangeException>(()=>PdfPreview.RenderPage(input,2));
        Assert.Throws<ArgumentOutOfRangeException>(()=>PdfPreview.RenderPage(input,0,double.NaN));
        Assert.Throws<ArgumentException>(()=>PdfPreview.WritePagePng(input,1,input));
        Assert.Throws<OperationCanceledException>(()=>PdfPreview.WritePagePng(input,1,Stream.Null,cancellation:new(true)));
        Assert.Equal(0,input.Position);
    }

    [Fact]
    public void Single_page_refuses_protected_input_and_does_not_consume_it()
    {
        var bytes=File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling/fixtures/aes256.pdf"));
        using var stream=new MemoryStream(bytes);
        Assert.Throws<PdfPasswordRequiredException>(()=>PdfPreview.RenderPage(stream,0));
        Assert.Equal(0,stream.Position);
    }

    [Fact]
    public void Split_rectangle_clip_matches_general_raster_at_fractional_edges()
    {
        static byte[] Draw(string path)
        {
            string body="q "+path+" W n 0 0 1 rg 0 0 600 800 re f Q";
            return Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n"+
                "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 600 800] >> endobj\n"+
                "3 0 obj << /Type /Page /Parent 2 0 R /Contents 4 0 R >> endobj\n"+
                $"4 0 obj << /Length {body.Length} >> stream\n{body}\nendstream\nendobj\n"+
                "trailer << /Root 1 0 R >>\n%%EOF");
        }
        const string edges="10.25 420 m 10.25 200.125 l 310.5 200.125 l 310.5 420 l 310.5 601.75 l 10.25 601.75 l h";
        // An extra cancelling triangle forces the general nonzero winding path.
        var reference=new PdfPreview(Draw(edges+" 20 400 m 50 450 l 20 400 l h")).Render(0);
        using var source=new MemoryStream(Draw(edges));
        var direct=PdfPreview.RenderPage(source,0);
        Assert.True(reference.Pixels.SequenceEqual(direct.Pixels));
        Assert.Equal(0,direct.Pixels[(400*600+100)*4]);
        Assert.Equal(255,direct.Pixels[(400*600+5)*4]);
    }
}
