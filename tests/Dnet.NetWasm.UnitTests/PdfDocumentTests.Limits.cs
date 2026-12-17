using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Linearized_writer_keeps_text_page_order_and_source_state()
    {
        var doc = Sample();
        doc.DuplicatePage(1);
        var original = doc.Save();
        var bytes = doc.SaveLinearized();
        Assert.Equal(original,doc.Save());
        Assert.Contains("/Linearized 1",Encoding.ASCII.GetString(bytes,0,180));
        Assert.Equal(Text(original),Text(bytes));
        var loaded = PdfDocument.Open(bytes);
        Assert.Equal(3,loaded.PageCount);
        Assert.Throws<NotSupportedException>(()=>loaded.Save(PdfSaveMode.Incremental));
        Assert.Equal(3,PdfDocument.Open(loaded.Save()).PageCount);
    }

    [Fact]
    public void Repeating_xfa_rows_recalculate_and_become_independent_widgets()
    {
        var form = PdfDocument.ImportXdp("""
            <xdp><template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
              <field name="sum"><calculate><script>Sum($form.order.row[*].qty)</script></calculate></field>
            </subform></template>
            <datasets><data><order><private>NeverCopy</private>
            <row><qty>3</qty></row><row><qty>7</qty></row></order></data></datasets></xdp>
            """u8,new Dictionary<string,string>{{"order[0].row[0].qty[0]","10"}});
        var bytes=form.Document.Save();
        var data=DocumentConverter.Convert(bytes,"static.pdf");
        Assert.Equal("17",data.Metadata["form."+form.FieldNames["order[0].sum[0]"]]);
        Assert.Equal(2,data.PdfFields.Count);
        Assert.DoesNotContain("/XFA",Encoding.ASCII.GetString(bytes));
        Assert.DoesNotContain("NeverCopy",Encoding.ASCII.GetString(bytes));
        Assert.Throws<NotSupportedException>(()=>PdfDocument.ImportXdp("""
            <xdp><template><subform><field name="x"><calculate><script contentType="application/javascript">
            arbitraryCall()</script></calculate></field></subform></template></xdp>
            """u8));
    }

    [Fact]
    public void Ocr_bridge_checks_page_order_word_confidence_and_bounds()
    {
        var session = new PdfPreview(Sample().Save()).BeginOcr(1);
        Assert.Throws<InvalidOperationException>(()=>session.Finish());
        Assert.NotEmpty(session.NextPng());
        Assert.Throws<InvalidOperationException>(()=>session.NextPng());
        Assert.Throws<ArgumentOutOfRangeException>(()=>session.AcceptTsv("5\t1\t1\t1\t1\t1\t800\t2\t20\t10\t99\tbad"));
        Assert.Equal(1,session.AcceptTsv("5\t1\t1\t1\t1\t1\t5\t5\t60\t15\t99\tFactura\n5\t1\t1\t1\t1\t2\t5\t5\t60\t15\t2\tnoise"));
        Assert.NotEmpty(session.NextPng());
        Assert.Equal(0,session.AcceptTsv(""));
        var file=session.Finish();
        Assert.Equal(2,PdfDocument.Open(file).PageCount);
        Assert.Contains("Factura",Text(file));
        Assert.DoesNotContain("noise",Text(file));
    }

    [Fact]
    public void Print_and_archive_reject_invalid_inputs_before_committing()
    {
        var pdf = Sample().Save();
        var preview = new PdfPreview(pdf);
        Assert.Throws<ArgumentException>(()=>preview.PrintCopy("Report","Proof",[1]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>preview.PrintCopy("Report","Proof",[],bleed:200));
        var trust = new PdfArchivePolicy([]);
        Assert.Throws<InvalidOperationException>(()=>PdfDocument.SealArchive(pdf,"approval","seal",new([],[],[]),
            (_,_)=>throw new InvalidOperationException("unexpected callback"),trust,out _));
        var signed = PdfDocument.AppendCadesSignature(pdf,"approval",DateTimeOffset.UtcNow,(_,_)=>[48,0]);
        Assert.True(signed.AsSpan().StartsWith(pdf));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.SealArchive(signed,"approval","seal",new([[1]],[],[]),
            (_,_)=>throw new InvalidOperationException("unexpected callback"),trust,out _));
    }

    [Fact]
    public void Nonzero_generations_survive_sparse_and_incremental_writes()
    {
        const string input="%PDF-1.7\n1 2 obj\n<< /Type /Catalog /Pages 4 0 R >>\nendobj\n"+
            "4 0 obj\n<< /Type /Pages /Count 1 /Kids [9 7 R] >>\nendobj\n"+
            "9 7 obj\n<< /Type /Page /Parent 4 0 R /MediaBox [0 0 90 100] >>\nendobj\n"+
            "trailer\n<< /Root 1 2 R /Size 10 >>\nstartxref\n0\n%%EOF\n";
        var first=PdfDocument.Open(Encoding.ASCII.GetBytes(input)).Save(PdfSaveMode.PreserveReferences);
        string file=Encoding.ASCII.GetString(first);
        Assert.Contains("9 7 obj",file);
        Assert.Contains("/Root 1 2 R",file);
        Assert.Contains(" 00007 n ",file);
        var doc=PdfDocument.Open(first);
        doc.AddText(0,"Hello",10,70);
        var second=doc.Save(PdfSaveMode.Incremental);
        Assert.True(second.AsSpan().StartsWith(first));
        Assert.Contains("Hello",Text(second));
        var loaded=PdfDocument.Open(second);
        Assert.Equal(2,loaded.RevisionCount);
        Assert.Contains("9 7 obj",Encoding.ASCII.GetString(loaded.Save(PdfSaveMode.PreserveReferences)));
        Assert.DoesNotContain("9 7 obj",Encoding.ASCII.GetString(loaded.Save()));
        var corrupted=second.ToArray();
        corrupted[corrupted.AsSpan().LastIndexOf("9 7 obj"u8)+2]=(byte)'8';
        Assert.Throws<NotSupportedException>(()=>PdfDocument.Open(corrupted));
    }

    [Fact]
    public void Review_packets_keep_reply_targets_and_ignore_unrelated_target_annotations()
    {
        var doc=Sample();
        doc.AddNote(0,new(10,20,16,16),"¿Café & té?","Alex");
        doc.ReplyToNote(0,0,"Sí","Sam");
        doc.Highlight(1,new(10,20,120,18));
        var packet=doc.ExportReviewXfdf();
        var target=Sample();
        target.AddNote(0,new(20,30,18,18),"First");
        var copy=target.WithReviewXfdf(packet);
        Assert.Equal(1,target.AnnotationCount(0));
        Assert.Equal(3,copy.AnnotationCount(0));
        Assert.Equal(1,copy.AnnotationCount(1));
        Assert.Equal(1,copy.Notes(0).Last().ReplyTo);
        Assert.Equal("¿Café & té?",copy.Notes(0).ElementAt(1).Message);
        Assert.Throws<InvalidDataException>(()=>target.WithReviewXfdf(packet.Replace("inreplyto=\"p0a0\"","inreplyto=\"p0a1\"")));
        Assert.Throws<System.Xml.XmlException>(()=>target.WithReviewXfdf("<!DOCTYPE xfdf>"+packet));
    }

    [Fact]
    public void Embedded_flow_wraps_mixed_direction_and_preserves_logical_text()
    {
        var font=File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Docling.Rendering/LiberationSansRegular.ttf"));
        var doc=PdfDocument.FlowText("שלום 123\n"+string.Concat(Enumerable.Repeat("extraordinary ",32)),
            font,14,140,110,12,PdfAlignment.Right);
        Assert.True(doc.PageCount>1);
        var bytes=doc.Save();
        Assert.Contains("שלום 123",Text(bytes));
        Assert.Contains("extraordinary",Text(bytes));
        Assert.True(new PdfPreview(bytes).Render(0).Pixels.Contains((byte)0));
    }

    [Fact]
    public void Extracted_tags_follow_selected_page_order_without_dangling_parents()
    {
        var doc=PdfDocument.TaggedText("Book","en",[
            [new("One",20,740,14,true),new("Body",20,700)],
            [new("Omitted",20,740,14,true)],
            [new("Three",20,740,14,true)]]);
        var file=PdfDocument.Open(doc.Save()).Extract(2,0).Save();
        var model=DocumentConverter.Convert(file,"part.pdf");
        Assert.Equal(2,model.Pages.Count);
        Assert.DoesNotContain("Omitted",model.ToPlainText());
        Assert.StartsWith("Three",model.ToPlainText());
        Assert.DoesNotContain(PdfDocument.Open(file).Inspect(),f=>f.Code is "missing-structure-tree" or "missing-language");
    }

    [Fact]
    public void Nested_fields_prune_unselected_siblings()
    {
        const string input="%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>\nendobj\n"+
            "2 0 obj\n<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] /MediaBox [0 0 200 200] >>\nendobj\n"+
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>\nendobj\n"+
            "4 0 obj\n<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>\nendobj\n"+
            "5 0 obj\n<< /T (order) /Kids [6 0 R 7 0 R] >>\nendobj\n"+
            "6 0 obj\n<< /Subtype /Widget /Parent 5 0 R /P 3 0 R /FT /Tx /T (id) /V (17) /Rect [1 1 50 20] >>\nendobj\n"+
            "7 0 obj\n<< /Subtype /Widget /Parent 5 0 R /P 4 0 R /FT /Tx /T (internal) /V (Secret) /Rect [1 1 50 20] >>\nendobj\n"+
            "trailer\n<< /Root 1 0 R /Size 8 >>\nstartxref\n0\n%%EOF\n";
        var selected=PdfDocument.Open(Encoding.ASCII.GetBytes(input)).Extract(0);
        Assert.Contains("order.id",selected.ExportXfdf());
        Assert.DoesNotContain("internal",selected.ExportXfdf());
        Assert.DoesNotContain("536563726574",Encoding.ASCII.GetString(selected.Save()));
    }

    [Fact]
    public void Phrase_review_keeps_word_rectangles_and_never_joins_pages()
    {
        var viewer=new PdfViewer(Sample().Save());
        var match=Assert.Single(viewer.Preview.FindPhrase("informe 123"));
        Assert.Equal(2,match.Count);
        Assert.Equal(0,viewer.FindNextPage("INFORME 123"));
        Assert.Empty(viewer.Preview.FindPhrase("123 Café"));
        Assert.Equal(2,PdfDocument.Open(viewer.Preview.MaskedDocument(match)).PageCount);
    }

    [Fact]
    public void Identical_images_with_different_flate_headers_share_one_resource()
    {
        var doc=new PdfDocument();
        doc.AddPage();
        var rgb=new byte[48*48*3];
        new Random(41).NextBytes(rgb);
        for (int i=0;i<3;i++) doc.AddImage(0,new(10+i*60,10,48,48),48,48,rgb);
        byte[] source=doc.Save();
        int at=source.AsSpan().IndexOf("stream\n"u8)+7;
        Assert.Equal(0x78,source[at]);
        source[at+1]=(byte)(source[at+1]==1 ? 0x9c : 1);
        var compact=PdfDocument.Open(source).Save(PdfSaveMode.Compact);
        Assert.Equal(1,Encoding.Latin1.GetString(compact).Split("/Subtype /Image").Length-1);
        Assert.True(new PdfPreview(source).Render(0).Pixels.SequenceEqual(new PdfPreview(compact).Render(0).Pixels));
    }
}
