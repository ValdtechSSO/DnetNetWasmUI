using System.Text;
using System.Xml;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Escapes_generations_and_sparse_numbers_are_resolved_without_aliasing()
    {
        const string input = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pa#67es 4 0 R >>\nendobj\n"+
            "4 0 obj\n<< /Type /Pages /Count 1 /Kids [9 2 R] >>\nendobj\n"+
            "9 2 obj\n<< /Type /Page /Parent 4 0 R /MediaBox [0 0 90 100] >>\nendobj\n"+
            "trailer\n<< /Root 1 0 R /Size 10 >>\nstartxref\n0\n%%EOF\n";
        var doc = PdfDocument.Open(Encoding.ASCII.GetBytes(input));
        Assert.Throws<NotSupportedException>(()=>doc.Save(PdfSaveMode.Incremental));
        var preserved = doc.Save(PdfSaveMode.PreserveNumbers);
        Assert.Equal(9,PdfDocument.Open(preserved).Page(0).ObjectId);
        Assert.Contains("9 0 obj",Encoding.ASCII.GetString(preserved));
        Assert.Equal(90,PdfDocument.Open(doc.Save()).Page(0).MediaBox.Width);
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(Encoding.ASCII.GetBytes(input.Replace("9 2 R","9 3 R"))));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(Encoding.ASCII.GetBytes(input.Replace("/Pa#67es","/Pages 4 0 R /Pa#67es"))));
    }

    [Fact]
    public void Field_import_only_includes_selected_widgets_and_accepts_flat_xfdf()
    {
        var doc = Sample();
        doc.AddChoiceField(0,"region",new(10,30,90,20),["West","East"]);
        doc.AddCheckBox(0,"accepted",new(10,60,15,15),true);
        doc.AddTextField(1,"private",new(10,30,90,20),"Secret");
        var selected = PdfDocument.Open(doc.Save()).Extract(0);
        var xml = selected.ExportXfdf();
        Assert.Contains("West",xml);
        Assert.Contains("accepted",xml);
        Assert.DoesNotContain("private",xml);
        Assert.DoesNotContain("Secret",Encoding.Latin1.GetString(selected.Save()));
        var filled = selected.FillXfdf(xml.Replace("West","East"));
        var model = DocumentConverter.Convert(filled,"selected.pdf");
        Assert.Equal("East",model.Metadata["form.region"]);
        Assert.Equal(2,model.PdfFields.Count);
        Assert.Throws<XmlException>(()=>selected.FillXfdf("<!DOCTYPE xfdf>"+xml));
        Assert.Throws<InvalidDataException>(()=>selected.FillXfdf(xml.Replace("accepted","region")));
    }

    [Fact]
    public void Reply_targets_survive_incremental_edits()
    {
        var doc = Sample();
        doc.AddNote(0,new(1,1,16,16),"¿Listo?","A");
        doc = PdfDocument.Open(doc.Save());
        doc.ReplyToNote(0,0,"Sí","B");
        doc = PdfDocument.Open(doc.Save(PdfSaveMode.Incremental));
        Assert.Equal([new PdfNote(0,"A","¿Listo?",null),new PdfNote(1,"B","Sí",0)],doc.Notes(0).ToArray());
        Assert.Throws<InvalidOperationException>(()=>doc.RemoveAnnotation(0,0));
        doc.RemoveAnnotation(0,1);
        doc.RemoveAnnotation(0,0);
        Assert.Empty(doc.Notes(0));
    }

    [Fact]
    public void Weighted_table_continues_one_cell_across_pages_and_paragraph_fit_is_atomic()
    {
        var report = new PdfReport("Sales",220,150,15).FlowTable(["Item","Detail"],[1,3],
            [["1",string.Concat(Enumerable.Repeat("line ",80))+"End"]]);
        var doc = report.Document;
        Assert.True(doc.PageCount>1);
        for (int i=0;i<doc.PageCount;i++) Assert.Contains("Detail",Text(doc.Extract(i).Save()));
        Assert.Contains("End",Text(doc.Extract(doc.PageCount-1).Save()));
        var bytes = doc.Save();
        Assert.Throws<ArgumentException>(()=>doc.AddParagraph(0,new(0,0,20,20),"long text"));
        Assert.Equal(bytes,doc.Save());
        Assert.Equal(2,doc.AddParagraph(0,new(10,10,60,40),"one two three",10,PdfAlignment.Justify,0x336699,true));
        Assert.Contains("Courier-Bold",Encoding.ASCII.GetString(doc.Save()));
    }

    [Fact]
    public void Appended_signature_and_timestamp_keep_previous_revisions_read_only()
    {
        static byte[] Stub(ReadOnlySpan<byte> _,ReadOnlySpan<byte> __) => [48,0];
        var first = Sample().Sign(Stub,1024);
        Assert.Throws<ArgumentException>(()=>PdfDocument.AppendSignature(first,"approval",Stub));
        var second = PdfDocument.AppendSignature(first,"second",Stub,1024);
        var stamp = PdfDocument.AppendTimestamp(second,"date",Stub,1024);
        Assert.True(second.AsSpan().StartsWith(first));
        Assert.True(stamp.AsSpan().StartsWith(second));
        Assert.Contains("/ETSI.RFC3161",Encoding.ASCII.GetString(stamp));
        Assert.Throws<NotSupportedException>(()=>PdfDocument.Open(stamp).Save());
    }

    [Fact]
    public void Replacements_are_bounded_and_do_not_rewrite_other_pages()
    {
        var doc = Sample();
        doc.AddText(0,"123 123",20,90);
        Assert.Equal(0,doc.ReplaceText(0,"123","new"));
        Assert.Equal(3,doc.ReplaceOccurrences(0,"123","new"));
        Assert.Contains("Informe new",Text(doc.Save()));
        Assert.Contains("new new",Text(doc.Save()));
        Assert.Contains("Café",Text(doc.Save()));
        var before = doc.Save();
        Assert.Throws<InvalidDataException>(()=>doc.ReplaceOccurrences(0,"new",new string('A',20000)));
        Assert.Equal(before,doc.Save());
    }

    [Fact]
    public void Compact_images_require_equal_pixels_and_decoding_parameters()
    {
        var doc = new PdfDocument();
        byte[] rgb = new byte[64*64*3];
        new Random(42).NextBytes(rgb);
        for (int i=0;i<3;i++)
        {
            doc.AddPage(64,64);
            doc.AddImage(i,new(0,0,64,64),i==2 ? 32 : 64,i==2 ? 128 : 64,rgb);
        }
        byte[] original = doc.Save(), compact = PdfDocument.Open(original).Save(PdfSaveMode.Compact);
        Assert.True(original.Length-compact.Length>12000);
        Assert.Equal(2,Encoding.ASCII.GetString(compact).Split("/Subtype /Image").Length-1);
        var expected = new PdfPreview(original);
        var actual = new PdfPreview(compact);
        for (int i=0;i<3;i++) Assert.True(expected.Render(i).Pixels.SequenceEqual(actual.Render(i).Pixels));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Review_regions_follow_text_across_rotations(int angle)
    {
        var doc = Sample();
        if (angle>0) doc.RotatePage(0,angle);
        var viewer = new PdfViewer(doc.Save());
        Assert.Equal(1,viewer.FindNextPage("CAFÉ"));
        viewer.Navigate(1);
        Assert.Equal(0,viewer.FindNextPage("informe"));
        Assert.Throws<ArgumentOutOfRangeException>(()=>viewer.Navigate(2));
        Assert.Equal(1,viewer.PageIndex);
        var match = Assert.Single(viewer.Preview.FindWords("INFORME"));
        var original = viewer.Navigate(0);
        var box = match.Bounds(original.Width,original.Height);
        var masked = new PdfPreview(viewer.Preview.MaskedDocument([match]));
        Assert.Equal(2,masked.PageCount);
        var rendered = masked.Render(0);
        int ink = 0;
        for (int y=box.Y;y<box.Y+box.Height;y++)
            for (int x=box.X;x<box.X+box.Width;x++)
            {
                int offset = 4*(y*original.Width+x);
                if (original.Pixels[offset]<120) ink++;
                Assert.Equal(0,rendered.Pixels[offset]);
            }
        Assert.True(ink>10);
        Assert.Empty(masked.FindWords("Informe"));
        Assert.True(viewer.Preview.Render(1).Pixels.SequenceEqual(masked.Render(1).Pixels));
    }

    [Fact]
    public void Recognition_preserves_page_indices_blank_results_and_cancellation()
    {
        var preview = new PdfPreview(Sample().Save());
        int calls = 0;
        var copy = preview.SearchableDocument((_,_,_)=>++calls==1 ? [] : [new("Second",new(10,20,60,10))]);
        Assert.Equal(2,calls);
        var match = Assert.Single(new PdfPreview(copy).FindWords("Second"));
        Assert.Equal(1,match.PageIndex);
        using var cancel = new CancellationTokenSource();
        calls = 0;
        Assert.Throws<OperationCanceledException>(()=>preview.SearchableDocument((_,_,_)=>
        {
            calls++;
            cancel.Cancel();
            return [];
        },cancellation:cancel.Token));
        Assert.Equal(1,calls);
        Assert.Throws<ArgumentException>(()=>preview.ArchiveCopy([1,2,3]));
    }

    [Fact]
    public void Local_templates_recognize_scaled_scan_pixels_and_reject_ambiguous_glyphs()
    {
        var ocr = new PdfTemplateRecognizer();
        byte[] zero = [0,0,0,0,255,0,0,255,0,0,255,0,0,0,0];
        byte[] one = [0,0,0,0,0];
        ocr.Learn('0',zero,3,5);
        ocr.Learn('1',one,1,5);
        byte[] scan = Enumerable.Repeat((byte)255,60*40*3).ToArray();
        for (int y=0;y<20;y++)
            for (int x=0;x<20;x++)
                if (x<4 || x>=8 && zero[y/4*3+(x-8)/4]==0)
                    scan.AsSpan(((y+6)*60+x+4)*3,3).Clear();
        var doc = new PdfDocument();
        doc.AddPage(60,40);
        doc.AddImage(0,new(0,0,60,40),60,40,scan);
        var preview = new PdfPreview(doc.Save());
        Assert.Empty(preview.FindWords("10"));
        byte[] recognized = preview.SearchableDocument(ocr.Recognize);
        Assert.Contains("10",Text(recognized));
        ocr.Learn('O',zero,3,5);
        Assert.Equal("?",Assert.Single(ocr.Recognize(zero,3,5)).Text);
        Assert.Throws<ArgumentException>(()=>ocr.Learn('X',[255],1,1));
    }

    [Fact]
    public void Classic_index_repair_requires_intact_objects_and_a_single_trailer()
    {
        var original = Sample().Save();
        int at = original.AsSpan().LastIndexOf("startxref"u8);
        var repaired = PdfDocument.RebuildIndex(original.AsSpan(0,at));
        Assert.Contains("Informe",Text(repaired));
        Assert.Equal(2,PdfDocument.Open(repaired).PageCount);
        var changed = PdfDocument.Open(original);
        changed.RotatePage(0,90);
        Assert.Throws<NotSupportedException>(()=>PdfDocument.RebuildIndex(changed.Save(PdfSaveMode.Incremental)));
        Assert.Throws<NotSupportedException>(()=>PdfDocument.RebuildIndex(original.AsSpan(0,30)));
    }

    [Fact]
    public void Flat_forms_with_compatible_resources_merge_without_cross_document_collisions()
    {
        var first = Sample();
        first.AddTextField(0,"name",new(10,10,90,20),"Old");
        var second = Sample();
        second.AddCheckBox(1,"ok",new(15,20,20,20),true);
        first.Append(PdfDocument.Open(second.Save()));
        var merged = PdfDocument.Open(first.Save());
        Assert.Equal(4,merged.PageCount);
        Assert.Contains("ok",merged.ExportXfdf());
        Assert.Contains("name",merged.ExportXfdf());
        var before = merged.Save();
        Assert.Throws<NotSupportedException>(()=>merged.Append(second));
        Assert.Equal(before,merged.Save());
    }

    [Fact]
    public void Text_array_replacement_keeps_kerning_and_other_arrays()
    {
        const string ops = "BT /F 12 Tf [(ABC) -55 <414243>] TJ [(ABC)] XX ET";
        string input = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"+
            "2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n"+
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 90 100] /Contents 4 0 R "+
            "/Resources << /Font << /F << /Type /Font /Subtype /TrueType /Encoding /WinAnsiEncoding >> >> >> >>\nendobj\n"+
            "4 0 obj\n<< /Length "+ops.Length+" >>\nstream\n"+ops+"\nendstream\nendobj\n"+
            "trailer\n<< /Root 1 0 R /Size 5 >>\nstartxref\n0\n%%EOF\n";
        var doc = PdfDocument.Open(Encoding.ASCII.GetBytes(input));
        Assert.Equal(2,doc.ReplaceOccurrences(0,"B","D"));
        Assert.Contains("[ <414443> -55 <414443>] TJ [(ABC)] XX",Encoding.ASCII.GetString(doc.Save()));
        Assert.Equal(1,doc.ReplaceOccurrences(0,"DCAD","X"));
        Assert.Contains("[ <4158> -55 <43>] TJ [(ABC)] XX",Encoding.ASCII.GetString(doc.Save()));
    }

    [Fact]
    public void Embedded_profiles_preserve_selectable_unicode_and_reject_missing_glyphs()
    {
        byte[] font = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Docling.Rendering/LiberationSansRegular.ttf"));
        PdfTextLine[][] lines = [[new("Informe",20,740,16,true),new("Café € – Αθήνα",20,700)]];
        var archive = PdfDocument.TaggedArchive("Informe","es",lines,font,Dnet.Image.ColorManagement.IccProfile.Srgb.Bytes);
        var accessible = PdfDocument.AccessibleText("Informe","es",lines,font);
        foreach (var bytes in new[]{archive,accessible})
        {
            Assert.Contains("Café € – Αθήνα",Text(bytes));
            var findings = PdfDocument.Open(bytes).Inspect().ToArray();
            Assert.DoesNotContain(findings,f=>f.Code is "missing-structure-tree" or "missing-language" or "missing-title" or "missing-xmp");
        }
        Assert.DoesNotContain(PdfDocument.Open(archive).Inspect(),f=>f.Code=="missing-output-intent");
        Assert.Throws<NotSupportedException>(()=>PdfDocument.AccessibleText("Test","en",[[new("🦉",20,600)]],font));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.AccessibleText("Test","en",lines,[0,1]));
    }

    [Fact]
    public void Existing_signature_corpus_remains_read_only()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        var paths = Directory.GetFiles(directory,"signed*.pdf");
        Assert.True(paths.Length>=10);
        var report = PdfDocument.Open(File.ReadAllBytes(Path.Combine(directory,"samples/report.pdf")));
        Assert.False(report.HasSignatures);
        Assert.Equal(report.PageCount,PdfDocument.Open(report.Save(PdfSaveMode.Compact)).PageCount);
        foreach (var path in paths)
        {
            var doc = PdfDocument.Open(File.ReadAllBytes(path));
            Assert.True(doc.HasSignatures,Path.GetFileName(path));
            Assert.Throws<NotSupportedException>(()=>doc.Save(PdfSaveMode.Incremental));
        }
    }
}
