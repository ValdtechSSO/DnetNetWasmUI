using System.Text;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Outline_keeps_nested_closed_destinations_across_edits()
    {
        var doc=Sample();
        PdfOutlineItem[] entries=[new("Primero",0),new("Índice",1,1,false),new("Αθήνα",0,2),
            new("Detalle",1,1),new("Final",1)];
        doc.SetOutline(entries);
        Assert.Equal(entries,doc.ReadOutline());
        var bytes=doc.Save();
        Assert.Contains("/Count -1",Encoding.Latin1.GetString(bytes));
        var reopened=PdfDocument.Open(bytes);
        reopened.MovePage(1,0);
        var moved=PdfDocument.Open(reopened.Save(PdfSaveMode.Incremental));
        Assert.Equal(entries.Select(e=>e with {PageIndex=1-e.PageIndex}),moved.ReadOutline());
        Assert.Throws<ArgumentException>(()=>doc.SetOutline([new("Broken",1,1)]));
        Assert.Equal(bytes,doc.Save());
        Assert.Equal(entries,PdfDocument.Open(doc.SaveLinearized()).ReadOutline());
        doc.SetOutline([]);
        Assert.Empty(PdfDocument.Open(doc.Save()).ReadOutline());
    }

    [Fact]
    public void Outline_rejects_cycles_without_accessing_an_external_action()
    {
        var doc=Sample();
        doc.SetBookmarks([new("One",0),new("Two",1)]);
        var raw=Encoding.Latin1.GetString(doc.Save());
        int first=int.Parse(raw.Split("/First ")[1].Split(' ')[0]);
        int next=int.Parse(raw.Split("/Next ")[1].Split(' ')[0]);
        string cycle=raw.Replace($"/Next {next} 0 R",$"/Next {first} 0 R");
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(Encoding.Latin1.GetBytes(cycle)).ReadOutline());
    }

    [Fact]
    public void Hierarchical_name_and_number_trees_keep_independent_catalog_entries()
    {
        var doc=PdfDocument.Open("""
            %PDF-1.7
            1 0 obj << /Type /Catalog /Pages 2 0 R /Outlines 4 0 R /PageLabels << /Kids [6 0 R] >>
              /Names << /Dests << /Kids [7 0 R] >> /EmbeddedFiles << /Kids [8 0 R] >> >> >> endobj
            2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj
            3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] >> endobj
            4 0 obj << /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >> endobj
            5 0 obj << /Title (Index) /Parent 4 0 R /A << /S /GoTo /D (intro) >> >> endobj
            6 0 obj << /Nums [0 << /S /R /St 9 >>] >> endobj
            7 0 obj << /Names [(intro) << /D [3 0 R /Fit] >>] >> endobj
            8 0 obj << /Names [(entry) << /F (Display.txt) /EF << /F 9 0 R >> >>] >> endobj
            9 0 obj << /Type /EmbeddedFile /Length 4 >> stream
            Test
            endstream
            endobj
            trailer << /Root 1 0 R /Size 10 >>
            %%EOF
            """u8);
        Assert.Equal("IX",Assert.Single(doc.PageLabels()));
        Assert.Equal("Display.txt",Assert.Single(doc.Attachments()).FileName);
        Assert.Equal("Test",Encoding.ASCII.GetString(doc.ReadAttachment("entry")));
        Assert.True(doc.RemoveAttachment("entry"));
        var result=PdfDocument.Open(doc.Save());
        Assert.Empty(result.Attachments());
        Assert.Equal(new PdfOutlineItem("Index",0),Assert.Single(result.ReadOutline()));
    }

    [Fact]
    public void Logical_page_numbers_switch_styles_without_changing_content()
    {
        var doc=Sample();
        for (int i=0;i<6;i++) doc.AddPage();
        doc.SetPageLabels([new(0,PdfLabelStyle.PrefixOnly,"Portada"),new(1,PdfLabelStyle.RomanLower,"",4),
            new(3,PdfLabelStyle.Decimal,"Cap. "),new(5,PdfLabelStyle.LettersUpper,"Anexo ",26)]);
        string[] labels=["Portada","iv","v","Cap. 1","Cap. 2","Anexo Z","Anexo AA","Anexo BB"];
        Assert.Equal(labels,PdfDocument.Open(doc.Save()).PageLabels());
        Assert.Throws<ArgumentException>(()=>doc.SetPageLabels([new(1)]));
        Assert.Throws<ArgumentException>(()=>doc.SetPageLabels([new(0),new(0)]));
        Assert.Throws<NotSupportedException>(()=>doc.SetPageLabels([new(0,PdfLabelStyle.RomanUpper,Start:3999)]));
        Assert.Equal(labels,doc.PageLabels());
        doc.SetPageLabels([]);
        doc.MovePage(0,1);
        Assert.Equal("8",doc.PageLabels()[7]);
    }

    [Fact]
    public void Embedded_file_selection_decodes_compact_streams_and_removes_only_the_requested_key()
    {
        var doc=Sample();
        var payload=Enumerable.Repeat((byte)77,4096).ToArray();
        doc.Attach("z.bin",payload);
        doc.Attach("a.txt","Hello"u8);
        var compact=PdfDocument.Open(doc.Save(PdfSaveMode.Compact));
        var entries=compact.Attachments();
        Assert.Equal(["a.txt","z.bin"],entries.Select(e=>e.FileName).ToArray());
        Assert.True(entries[1].EncodedBytes<payload.Length);
        Assert.Throws<InvalidDataException>(()=>compact.ReadAttachment("z.bin",64));
        Assert.Equal(payload,compact.ReadAttachment("z.bin"));
        Assert.False(compact.RemoveAttachment("unknown"));
        Assert.True(compact.RemoveAttachment("a.txt"));
        var result=PdfDocument.Open(compact.Save(PdfSaveMode.Incremental));
        Assert.Throws<KeyNotFoundException>(()=>result.ReadAttachment("a.txt"));
        Assert.Equal(payload,result.ReadAttachment("z.bin"));
        Assert.True(result.RemoveAttachment("z.bin"));
        Assert.Empty(PdfDocument.Open(result.Save()).Attachments());
    }

    [Fact]
    public void Common_properties_update_info_and_xmp_and_preserve_unrelated_profile_metadata()
    {
        var input=PdfDocument.AccessibleText("Original","es",[[new("Body",20,740)]],Face("Regular"));
        var doc=PdfDocument.Open(input);
        var properties=new PdfProperties("Título & <PDF>","Αθήνα","A > B","uno, dos","Dnet");
        doc.SetProperties(properties);
        var bytes=doc.Save(PdfSaveMode.Incremental);
        var reopened=PdfDocument.Open(bytes);
        Assert.Equal(properties,reopened.ReadProperties());
        Assert.Empty(reopened.InspectProfile(PdfOutputProfile.Accessible1));
        string xml=Encoding.UTF8.GetString(reopened.ReadStream(reopened.ReferenceId(reopened.CatalogId,"/Metadata")!.Value));
        Assert.Contains("Título &amp; &lt;PDF&gt;",xml);
        Assert.DoesNotContain("Original",xml);
        Assert.Contains("Αθήνα",xml);
        reopened.SetProperties(properties with { Author=null,Keywords=null });
        var result=PdfDocument.Open(reopened.Save());
        Assert.Null(result.ReadProperties().Author);
        Assert.DoesNotContain("Αθήνα",Encoding.UTF8.GetString(result.Save()));
    }

    [Fact]
    public void Property_validation_is_atomic_and_info_only_is_explicit()
    {
        var doc=Sample();
        var values=new PdfProperties("Un título","Test");
        doc.SetProperties(values,false);
        var before=doc.Save();
        Assert.Null(doc.ReferenceId(doc.CatalogId,"/Metadata"));
        Assert.Throws<System.Xml.XmlException>(()=>doc.SetProperties(values with {Subject="bad\0"}));
        Assert.Equal(before,doc.Save());
        Assert.Equal(values,PdfDocument.Open(before).ReadProperties());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Marks_follow_the_displayed_crop_and_thumbnail_rotation(int rotation)
    {
        var source=new PdfDocument();
        source.AddPage(300,200);
        source.CropPage(0,new(20,30,240,120));
        source.RotatePage(0,rotation);
        var original=source.Save();
        var doc=source.WithPageMarks(new(BatesStart:7,BatesPrefix:"ID-",Digits:3));
        var preview=new PdfPreview(doc.Save());
        var page=preview.Render(0);
        bool rotated=rotation is 90 or 270;
        var thumbnail=preview.Thumbnail(0,100);
        Assert.Equal(rotated ? 50 : 100,thumbnail.Width);
        Assert.Equal(rotated ? 100 : 50,thumbnail.Height);
        int ink=0;
        for (int y=0;y<page.Height;y++)
            for (int x=0;x<page.Width;x++)
                if (page.Pixels[(y*page.Width+x)*4]<200)
                {
                    Assert.InRange(x,page.Width-54,page.Width-10);
                    Assert.InRange(y,page.Height-27,page.Height-10);
                    ink++;
                }
        Assert.True(ink>10);
        Assert.Equal(original,source.Save());
        Assert.Throws<ArgumentOutOfRangeException>(()=>preview.Thumbnail(0,1025));
    }

    [Theory]
    [InlineData(90, "415263")]
    [InlineData(180,"654321")]
    [InlineData(270,"362514")]
    public void Quarter_turns_permute_every_sample_including_edges(int degrees,string order)
    {
        var doc=new PdfDocument();
        doc.AddPage(3,2);
        doc.AddImage(0,new(0,0,3,2),3,2,[10,0,0,20,0,0,30,0,0,40,0,0,50,0,0,60,0,0]);
        doc.RotatePage(0,degrees);
        var page=new PdfPreview(doc.Save()).Render(0);
        for (int i=0;i<order.Length;i++)
        {
            Assert.Equal((order[i]-'0')*10,page.Pixels[4*i]);
            Assert.Equal(255,page.Pixels[4*i+3]);
        }
    }

    [Fact]
    public void Page_marks_obey_range_numbering_and_cancellation()
    {
        var source=Sample();
        source.AddPage(300,200);
        var copy=source.WithPageMarks(new("DRAFT",.2,99,"REF-",4),1,2);
        var raw=Encoding.Latin1.GetString(copy.Save());
        Assert.Contains("5245462D30303939",raw);
        Assert.Contains("5245462D30313030",raw);
        Assert.Equal(2,raw.Split("4452414654").Length-1);
        Assert.DoesNotContain("/Artifact",Encoding.Latin1.GetString(copy.Extract(0).Save()));
        Assert.Throws<InvalidOperationException>(()=>source.WithPageMarks(new(BatesStart:1,Margin:200)));
        Assert.Throws<OperationCanceledException>(()=>source.WithPageMarks(new("Copy"),cancellation:new(true)));
    }
}
