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

    [Theory]
    [InlineData(0x424242,0)]
    [InlineData(0x424243,6)]
    public void Band_encoder_omits_channels_only_for_neutral_ink(int rgb,int colorType)
    {
        var doc=new PdfDocument();
        doc.AddPage(611,795);
        doc.AddText(0,"Grayscale",32,50);
        doc.AddRectangle(0,new(12,104,235,227),rgb);
        var data=doc.Save();
        using var source=new MemoryStream(data);
        using var output=new ForwardPng();
        PdfPreview.WritePagePng(source,0,output,1);
        var png=output.ToArray();
        Assert.Equal(colorType,png[25]);
        var expected=new PdfPreview(data).Render(0);
        Assert.True(ImageDocument.Load(png)[0].Image.Pixels.SequenceEqual(expected.Pixels));
    }

    [Theory]
    [InlineData(PdfSaveMode.Full)]
    [InlineData(PdfSaveMode.Compact)]
    public void Single_page_does_not_read_an_unrelated_attachment(PdfSaveMode mode)
    {
        var doc=new PdfDocument();
        doc.AddPage(100,100);
        doc.AddText(0,"Visible",10,50);
        byte[] bulk=new byte[2*1024*1024];
        new Random(21).NextBytes(bulk);
        doc.Attach("bulk.bin",bulk);
        byte[] data=doc.Save(mode);
        Assert.True(data.Length>bulk.Length);
        using var source=new PageReadMeter(data);
        var page=PdfPreview.RenderPage(source,0);
        Assert.True(page.Pixels.SequenceEqual(new PdfPreview(data).Render(0).Pixels));
        Assert.InRange(source.Total,1,128*1024);
    }

    [Fact]
    public void Gray_jpeg_half_scan_matches_box_filter_through_odd_edges()
    {
        byte[] Read(string name) => File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),
            "tools/e2e/image-extensions/fixtures/compat",name+".jpg"));
        var data=Read("gray");
        var source=ImageDocument.Load(data)[0].Image;
        int work=0;
        var reduced=new JpegDecoder(data).TryHalfGray(.1,.1,n=>work+=n);
        Assert.NotNull(reduced);
        Assert.Equal((20,19),(reduced.Width,reduced.Height));
        Assert.Equal(source.Width*source.Height,work);
        int Gray(int x,int y) => source.Pixels[4*(Math.Min(y,source.Height-1)*source.Width+Math.Min(x,source.Width-1))];
        for (int y=0;y<source.Height;y+=2)
        for (int x=0;x<source.Width;x+=2)
        {
            byte value=(byte)((Gray(x,y)+Gray(x+1,y)+Gray(x,y+1)+Gray(x+1,y+1)+2)/4);
            var pixel=reduced.Pixels.Slice(4*(y/2*reduced.Width+x/2),4);
            Assert.True(pixel.SequenceEqual((ReadOnlySpan<byte>)[value,value,value,255]));
        }
        foreach (var name in new[]{"420","gray-progressive"})
            Assert.Null(new JpegDecoder(Read(name)).TryHalfGray(.1,.1,_=>Assert.Fail("Unexpected decode.")));
        Assert.Throws<InvalidDataException>(()=>new JpegDecoder(data[..^2]).TryHalfGray(.1,.1,_=>{}));
    }

    [Theory]
    [InlineData(true,0)]
    [InlineData(false,0)]
    [InlineData(false,1)]
    public void Display_xref_checks_packed_slot_and_allows_free_self(bool freeSelf,int slot)
    {
        using var pdf=new MemoryStream();
        void Write(string text) => pdf.Write(Encoding.ASCII.GetBytes(text));
        void Entry(byte type,int value,int index=0) =>
            pdf.Write([type,(byte)(value>>8),(byte)value,(byte)index]);
        Write("%PDF-1.5\n");
        int pages=(int)pdf.Length;
        Write("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        int page=(int)pdf.Length;
        Write("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 64 72] >>\nendobj\n");
        int packed=(int)pdf.Length;
        const string body="1 0 << /Type /Catalog /Pages 2 0 R >>";
        Write($"4 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {body.Length} >>\nstream\n{body}\nendstream\nendobj\n");
        int xref=(int)pdf.Length;
        Write("5 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /W [1 2 1] /Length 24 >>\nstream\n");
        Entry(0,0);
        Entry(2,4,slot);
        Entry(1,pages);
        Entry(1,page);
        Entry(1,packed);
        if (freeSelf) Entry(0,0); else Entry(1,xref);
        Write($"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        pdf.Position=0;
        if (slot==0)
        {
            var output=PdfPreview.RenderPage(pdf,0);
            Assert.Equal((64,72),(output.Width,output.Height));
        }
        else
        {
            Assert.Throws<InvalidDataException>(()=>PdfPreview.RenderPage(pdf,0));
            Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(pdf.ToArray()));
        }
        Assert.Equal(0,pdf.Position);
    }

    [Theory]
    [InlineData(4,120)]
    [InlineData(5,160)]
    [InlineData(0,0)]
    public void Predictor_xref_selects_current_packed_page_across_rewritten_streams(int selected,int width)
    {
        using var pdf=new MemoryStream();
        void Write(string text) => pdf.Write(Encoding.ASCII.GetBytes(text));
        Write("%PDF-1.7\n");
        int root=(int)pdf.Length;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        int pages=(int)pdf.Length;
        Write("2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
        int Group(int id,int size)
        {
            int position=(int)pdf.Length;
            string body=$"3 0 << /Type /Page /Parent 2 0 R /MediaBox [0 0 {size} 200] >>";
            Write($"{id} 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {body.Length} >>\nstream\n{body}\nendstream\nendobj\n");
            return position;
        }
        int first=Group(4,120),last=Group(5,160),xref=(int)pdf.Length;
        using var encoded=new MemoryStream();
        using (var z=new System.IO.Compression.ZLibStream(encoded,System.IO.Compression.CompressionLevel.Fastest,true))
        {
            byte[] previous=new byte[4];
            void Entry(byte type,int value)
            {
                byte[] row=[type,(byte)(value>>8),(byte)value,0];
                z.WriteByte(2);
                for (int j=0;j<4;j++) z.WriteByte(unchecked((byte)(row[j]-previous[j])));
                previous=row;
            }
            Entry(0,0);
            Entry(1,root);
            Entry(1,pages);
            Entry(2,selected==0 ? 4 : selected);
            Entry(1,first);
            Entry(1,last);
            Entry(1,xref);
        }
        Write("6 0 obj\n<< /Type /XRef /Size 7 /Index [0 7] /Root 1 0 R /W [1 2 1] /Filter /FlateDecode ");
        Write($"/DecodeParms << /Columns 4 /Predictor 12 >> /Length {encoded.Length} >>\nstream\n");
        pdf.Write(encoded.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{(selected==0 ? xref+1 : xref)}\n%%EOF\n");
        var data=pdf.ToArray();
        if (selected==0)
        {
            // An untrusted startxref must never arbitrate conflicting values.
            Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(data));
            return;
        }
        var doc=PdfDocument.Open(data);
        Assert.Equal(width,doc.Page(0).MediaBox.Width);
        Assert.Equal(width,PdfDocument.Open(doc.Save()).Page(0).MediaBox.Width);
        Assert.Equal(width,new PdfPreview(data).Render(0).Width);
        pdf.Position=0;
        Assert.Equal(width,PdfPreview.RenderPage(pdf,0).Width);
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
