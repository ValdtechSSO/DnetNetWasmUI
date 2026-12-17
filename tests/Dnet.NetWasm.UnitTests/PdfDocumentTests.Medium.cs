using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Windowed_extraction_skips_large_unselected_stream_and_restores_position()
    {
        PdfDocument selected;
        using (var stream=new SparsePdf())
        {
            Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(stream));
            selected=PdfDocument.ExtractPages(stream,[1]);
            Assert.Equal(6,stream.Position);
            Assert.InRange(stream.BytesRead,1,65536);
        }
        Assert.Equal(1,selected.PageCount);
        Assert.Equal(255,new PdfPreview(selected.Save()).Render(0).Pixels[2]);
        using var rejected=new SparsePdf();
        Assert.Throws<InvalidDataException>(()=>PdfDocument.ExtractPages(rejected,[0]));
        Assert.InRange(rejected.BytesRead,1,65536);
        Assert.Equal(6,rejected.Position);
        Assert.Throws<OperationCanceledException>(()=>PdfDocument.ExtractPages(rejected,[1],new(true)));
    }

    [Fact]
    public void Reflow_preserves_source_breaks_and_numbers_the_actual_output_pages()
    {
        var preview=new PdfPreview(Sample().Save());
        var options=new PdfFlowOptions(320,220,25,2)
        {
            Header=new("Título",Size:10),Footer=new("{page} / {pages}",Size:10),PreservePageBreaks=true
        };
        var doc=preview.ReflowLayout(Face("Regular"),options:options);
        Assert.Equal(2,doc.PageCount);
        Assert.Contains("Informe",Text(doc.Extract(0).Save()));
        Assert.Contains("Café",Text(doc.Extract(1).Save()));
        string raw=Encoding.Latin1.GetString(doc.Save());
        Assert.Equal(4,raw.Split("/Artifact BMC").Length-1);
        Assert.Contains(Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("2 / 2")),raw);
        Assert.Throws<ArgumentException>(()=>preview.ReflowLayout(Face("Regular"),options:options with {Margin=4}));
    }

    [Fact]
    public void Unicode_ocr_roundtrips_two_scripts_without_painting_text()
    {
        var preview=new PdfPreview(Sample().Save());
        var font=Face("Regular");
        var bytes=preview.SearchableUnicodeDocument((_,_,_)=>[new("Αθήνα",new(10,20,50,12))],font);
        Assert.Contains("Αθήνα",Text(bytes));
        Assert.Equal(1,Encoding.Latin1.GetString(bytes).Split("/FontFile2").Length-1);
        var raster=new PdfPreview(preview.Flatten());
        var searchable=new PdfPreview(bytes);
        for (int i=0;i<2;i++) Assert.True(raster.Render(i).Pixels.SequenceEqual(searchable.Render(i).Pixels));
        var session=preview.BeginUnicodeOcr(font);
        foreach (string word in new[]{"Αθήνα","Москва"})
        {
            session.NextPng();
            Assert.Equal(1,session.AcceptTsv($"5\t1\t1\t1\t1\t1\t10\t10\t75\t20\t87\t{word}"));
        }
        string text=Text(session.Finish());
        Assert.Contains("Αθήνα",text);
        Assert.Contains("Москва",text);
        Assert.Throws<NotSupportedException>(()=>preview.SearchableUnicodeDocument(
            (_,_,_)=>[new("漢",new(0,0,50,20))],font));
    }

    [Fact]
    public void Linearized_bookmarks_have_an_outline_hint_and_survive_reopening()
    {
        var doc=Sample();
        doc.SetBookmarks([new("End",1),new("Start",0)]);
        var bytes=doc.SaveLinearized();
        var copy=PdfDocument.Open(bytes);
        Assert.NotNull(copy.ReferenceId(copy.CatalogId,"/Outlines"));
        Assert.Contains(" /O ",Encoding.Latin1.GetString(bytes).Split(" /S ")[1]);
        Assert.Equal(Text(doc.Save()),Text(bytes));
    }

    [Fact]
    public void Replacing_xfa_rows_preserves_siblings_recalculates_and_rolls_back_invalid_batches()
    {
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform name="order" layout="tb">
              <field name="customer"/>
              <subform name="row" layout="tb"><occur min="1" max="3"/><field name="qty"/></subform>
              <field name="sum"><calculate><script>Sum($form.order.row[*].qty)</script></calculate></field>
            </subform></template>
            <datasets><data><order><customer>A</customer><row><qty>3</qty></row><sum>3</sum></order></data></datasets></xdp>
            """u8);
        static IReadOnlyDictionary<string,string> Row(string n)=>new Dictionary<string,string>{{"qty",n}};
        session.Apply(new Dictionary<string,string>{{"order[0].customer[0]","B & C"}});
        session.ReplaceRows("row",[Row("8"),Row("5"),Row("2")]);
        var old=session.Current;
        Assert.Throws<ArgumentOutOfRangeException>(()=>session.ReplaceRows("row",[]));
        Assert.Throws<ArgumentException>(()=>session.ReplaceRows("row",[new Dictionary<string,string>{{"other","1"}}]));
        Assert.Same(old,session.Current);
        var bytes=session.SaveDynamic();
        Assert.Contains("<sum>15</sum>",Encoding.UTF8.GetString(bytes));
        var reopened=PdfDocument.Open(bytes).OpenXfaSession();
        Assert.Equal(5,reopened.Current.FieldNames.Count);
        reopened.ReplaceRows("row",[Row("6")]);
        var view=reopened.Current;
        var values=DocumentConverter.Convert(view.Document.Save(),"order.pdf").Metadata;
        Assert.Equal("6",values["form."+view.FieldNames["order[0].sum[0]"]]);
        Assert.Equal("B & C",values["form."+view.FieldNames["order[0].customer[0]"]]);
        session.Reset();
        Assert.Equal(3,session.Current.FieldNames.Count);
    }

    [Theory]
    [InlineData(PdfMarkupKind.Highlight,"highlight")]
    [InlineData(PdfMarkupKind.Underline,"underline")]
    [InlineData(PdfMarkupKind.StrikeOut,"strikeout")]
    public void Text_marks_keep_geometry_color_and_opacity_after_xfdf(PdfMarkupKind kind,string tag)
    {
        var doc=Sample();
        doc.AddTextMarkup(0,kind,[new(10,20,50,12),new(10,5,35,10)],0x12abef,.62);
        string packet=PdfDocument.Open(doc.Save()).ExportReviewXfdf();
        Assert.Contains("<"+tag+" ",packet);
        Assert.Contains("color=\"#12ABEF\"",packet);
        Assert.Contains("opacity=\"0.62\"",packet);
        Assert.Contains("10,32,60,32,10,20,60,20,10,15,45,15,10,5,45,5",packet);
        var target=Sample();
        var copy=target.WithReviewXfdf(packet);
        Assert.Equal(packet,PdfDocument.Open(copy.Save()).ExportReviewXfdf());
        Assert.Contains("/Alpha gs",Encoding.Latin1.GetString(copy.Save()));
        Assert.Throws<NotSupportedException>(()=>target.WithReviewXfdf(packet.Replace("60,32","60,31")));
        Assert.Throws<InvalidDataException>(()=>target.WithReviewXfdf(packet.Replace("0.62","NaN")));
        Assert.Equal(0,target.AnnotationCount(0));
    }

    [Fact]
    public void Downsample_reduces_eligible_images_once_and_keeps_source_geometry()
    {
        var doc=new PdfDocument();
        doc.AddPage(256,128);
        var rgb=new byte[512*256*3];
        new Random(77).NextBytes(rgb);
        doc.AddImage(0,new(0,0,256,128),512,256,rgb);
        doc.AddImage(0,new(10,10,1,1),1,1,[0,0,0]);
        var before=doc.Save();
        var result=doc.OptimizeImages(128);
        Assert.Equal(1,result.Resized);
        Assert.Equal(1,result.Skipped);
        Assert.True(result.Bytes.Length<before.Length/4);
        Assert.Equal(before,doc.Save());
        var reopened=PdfDocument.Open(result.Bytes);
        Assert.Equal(doc.Page(0).MediaBox,reopened.Page(0).MediaBox);
        Assert.Contains("/Width 128",Encoding.Latin1.GetString(result.Bytes));
        Assert.Contains("/Height 64",Encoding.Latin1.GetString(result.Bytes));
        Assert.Equal(0,reopened.OptimizeImages(128).Resized);
        Assert.Throws<OperationCanceledException>(()=>doc.OptimizeImages(128,new(true)));
    }

    [Fact]
    public void Profile_checks_detect_mismatched_metadata_parent_mapping_and_unembedded_fonts()
    {
        PdfTextLine[][] lines=[[new("Title",20,740,16,true),new("Body",20,710)]];
        var face=Face("Regular");
        var icc=Dnet.Image.ColorManagement.IccProfile.Srgb.Bytes;
        var accessible=PdfDocument.AccessibleText("Report","en",lines,face);
        var tagged=PdfDocument.TaggedArchive("Report","en",lines,face,icc);
        var raster=new PdfPreview(Sample().Save()).ArchiveCopy(icc);
        Assert.Empty(PdfDocument.Open(accessible).InspectProfile(PdfOutputProfile.Accessible1));
        Assert.Empty(PdfDocument.Open(tagged).InspectProfile(PdfOutputProfile.Archive2A));
        Assert.Empty(PdfDocument.Open(raster).InspectProfile(PdfOutputProfile.Archive2B));
        var wrong=PdfDocument.Open(accessible).InspectProfile(PdfOutputProfile.Archive2A);
        Assert.Contains(new PdfFinding("profile-xmp"),wrong);
        Assert.Contains(new PdfFinding("archive-rgb-intent"),wrong);
        var mutated=Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(accessible)
            .Replace("/StructParents 0","/StructParents 8").Replace("/ToUnicode","/NoUnicode"));
        var findings=PdfDocument.Open(mutated).InspectProfile(PdfOutputProfile.Accessible1);
        Assert.Contains(new PdfFinding("profile-page-parents",0),findings);
        Assert.Contains(new PdfFinding("profile-unicode-map",0),findings);
        Assert.Contains(new PdfFinding("profile-font-embedding",0),
            PdfDocument.Open(Sample().Save()).InspectProfile(PdfOutputProfile.Accessible1));
        Assert.Throws<InvalidOperationException>(()=>Sample().InspectProfile(PdfOutputProfile.PrintX4));
    }

    [Fact]
    public void Downsample_averages_partial_edges_and_preserves_uniform_channels()
    {
        var doc=new PdfDocument();
        doc.AddPage(2,2);
        var rgb=new byte[51*51*3];
        for (int y=0;y<51;y++)
            for (int x=0;x<51;x++)
            {
                int offset=(y*51+x)*3;
                rgb[offset]=(byte)(x*4);
                rgb[offset+1]=(byte)(y*4);
                rgb[offset+2]=73;
            }
        doc.AddImage(0,new(0,0,2,2),51,51,rgb);
        var result=doc.OptimizeImages(2);
        Assert.Equal(1,result.Resized);
        var pixels=new PdfPreview(result.Bytes).Render(0).Pixels;
        Assert.Equal(new byte[]{50,50,73,255,152,50,73,255,50,152,73,255,152,152,73,255},pixels.ToArray());
    }

    [Fact]
    public void Windowed_extraction_applies_latest_revision_and_honors_requested_order()
    {
        var doc=PdfDocument.Open(Sample().Save());
        doc.AddText(1,"Revision",10,10);
        using var stream=new MemoryStream(doc.Save(PdfSaveMode.Incremental));
        var selection=PdfDocument.ExtractPages(stream,[1,0]);
        Assert.Equal(0,stream.Position);
        Assert.Contains("Revision",Text(selection.Extract(0).Save()));
        Assert.Contains("Informe",Text(selection.Extract(1).Save()));
        Assert.Throws<ArgumentException>(()=>PdfDocument.ExtractPages(stream,[1,1]));
        Assert.Equal(0,stream.Position);
    }
}
