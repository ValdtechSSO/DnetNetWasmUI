using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    private static PdfDocument Sample()
    {
        var doc = new PdfDocument();
        doc.AddPage(300,200);
        doc.AddText(0,"Informe 123",20,130);
        doc.AddPage(250,300);
        doc.AddText(1,"Café",30,90);
        return doc;
    }

    private static string Text(byte[] bytes) => DocumentConverter.Convert(bytes,"test.pdf").ToPlainText();

    [Fact]
    public void Stream_open_respects_the_origin_size_limit_and_cancellation()
    {
        var bytes = Sample().Save();
        using var source = new MemoryStream();
        source.Write("prefix"u8);
        source.Write(bytes);
        source.Position = 6;
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(source,bytes.Length-1));
        Assert.Throws<OperationCanceledException>(()=>PdfDocument.Open(source,bytes.Length,new CancellationToken(true)));
        var doc = PdfDocument.Open(source,bytes.Length);
        Assert.Equal(source.Length,source.Position);
        Assert.Equal(2,doc.PageCount);
        Assert.Equal(bytes,doc.Save(PdfSaveMode.Incremental));
    }

    [Fact]
    public void Blank_page_is_viewable_but_has_no_extractable_content()
    {
        var doc = new PdfDocument();
        doc.AddPage(130,70);
        var bytes = doc.Save();
        Assert.Throws<NotSupportedException>(()=>DocumentConverter.Convert(bytes,"empty.pdf"));
        var preview = new PdfPreview(bytes);
        Assert.Equal(130,preview.Render(0).Width);
        Assert.Equal(70,preview.Render(0).Height);
        Assert.True(preview.Render(0).Pixels.IndexOfAnyExcept((byte)255)<0);
    }

    [Fact]
    public void Full_and_incremental_saves_keep_the_source_isolated()
    {
        byte[] source = Sample().Save();
        var copy = PdfDocument.Open(source);
        var original = source.ToArray();
        Array.Clear(source);
        Assert.Equal(1,copy.RevisionCount);
        Assert.Equal(original,copy.Save(PdfSaveMode.Incremental));
        Assert.Contains("/Pages",copy.Keys(copy.CatalogId));
        Assert.NotNull(copy.ReferenceId(copy.CatalogId,"/Pages"));
        copy.SetLanguage("es-ES");
        copy.SetTitle("Prueba");
        copy.RotatePage(0,-90);
        copy.CropPage(1,new(10,20,180,210));
        copy.AddText(0,"Revised",50,60);
        var updated = copy.Save(PdfSaveMode.Incremental);
        Assert.True(updated.AsSpan().StartsWith(original));
        var reopened = PdfDocument.Open(updated);
        Assert.Equal(2,reopened.RevisionCount);
        Assert.Equal(270,reopened.Page(0).Rotation);
        Assert.Equal(180,reopened.Page(1).CropBox.Width);
        Assert.DoesNotContain(reopened.Inspect(),f=>f.Code is "missing-title" or "missing-language");
        Assert.Contains(reopened.Inspect(),f=>f.Code == "missing-structure-tree");
        Assert.Contains("Revised",Text(updated));
        using var output = new MemoryStream();
        reopened.Save(output);
        Assert.True(output.CanWrite);
        Assert.Equal(1,PdfDocument.Open(output.ToArray()).RevisionCount);
        Assert.Contains("Revised",Text(output.ToArray()));
        Assert.Throws<ArgumentException>(()=>reopened.Save(output));
    }

    [Fact]
    public void Assembly_remaps_shared_resources_and_keeps_destinations_in_range()
    {
        var source = Sample();
        source.AddPageLink(0,new(1,2,20,15),1);
        var joined = Sample();
        joined.Append(source);
        joined.MovePage(3,0);
        joined.DuplicatePage(1);
        joined.RemovePage(2);
        var result = PdfDocument.Open(joined.Save());
        Assert.Equal(4,result.PageCount);
        Assert.Equal(250,result.Page(0).MediaBox.Width);
        Assert.Equal(1,result.AnnotationCount(3));
        Assert.Throws<NotSupportedException>(()=>source.Extract(0));
        Assert.Contains("Informe",Text(source.Extract(1,0).Save()));
        Assert.DoesNotContain("Informe",Text(source.Extract(1).Save()));
        source.RemovePage(1);
        Assert.Throws<NotSupportedException>(()=>source.Save());
    }

    [Fact]
    public void Reports_wrap_paginate_and_repeat_table_headings()
    {
        var report = new PdfReport("Sales",300,220,18)
            .Paragraph(new string('a',100))
            .Table(["Name","Value"],Enumerable.Range(1,35).Select(n=>new[]{"Line",n.ToString()}));
        var doc = report.Document;
        Assert.True(doc.PageCount>2);
        var read = DocumentConverter.Convert(doc.Save(),"test.pdf");
        Assert.Equal(doc.PageCount,read.Pages.Count);
        Assert.Equal(doc.PageCount,read.Blocks.Count(b=>b.Text.Contains("Name",StringComparison.Ordinal)));
        Assert.Contains("35",read.ToPlainText());
    }

    [Fact]
    public void Annotations_and_forms_round_trip()
    {
        var doc = Sample();
        doc.AddNote(0,new(1,2,20,16),"Nota ñ","Ana");
        doc.Highlight(0,new(18,128,100,14));
        doc.AddTextField(1,"customer",new(10,20,160,20),"Old");
        var copy = PdfDocument.Open(doc.Save());
        Assert.Equal(2,copy.AnnotationCount(0));
        copy.RemoveAnnotation(0,0);
        Assert.Equal(1,copy.AnnotationCount(0));
        Assert.Throws<NotSupportedException>(()=>copy.RemoveAnnotation(1,0));
        var filled = copy.FillFields(new Dictionary<string,string>{{"customer","New"}});
        Assert.Equal("New",DocumentConverter.Convert(filled,"form.pdf").Metadata["form.customer"]);
        Assert.Equal(2,PdfDocument.Open(filled).RevisionCount);
    }

    [Fact]
    public void Compact_is_lossless_and_content_can_be_replaced()
    {
        var doc = Sample();
        doc.AddText(1,new string('X',900),5,40);
        var compact = doc.Save(PdfSaveMode.Compact);
        Assert.True(compact.Length<doc.Save().Length);
        Assert.Equal(Text(doc.Save()),Text(compact));
        var copy = PdfDocument.Open(compact);
        copy.ClearPageContent(0);
        copy.AddText(0,"Replacement",15,140);
        var output = copy.Save();
        Assert.Contains("Replacement",Text(output));
        Assert.DoesNotContain("Informe",Text(output));
    }

    [Fact]
    public void Text_replacement_is_local_even_when_compact_pages_share_a_stream()
    {
        var doc = Sample();
        doc.DuplicatePage(0);
        var compact = doc.Save(PdfSaveMode.Compact);
        Assert.True(compact.Length<doc.Save().Length);
        var edited = PdfDocument.Open(compact);
        Assert.Equal(1,edited.ReplaceText(0,"Informe 123","Revised 456"));
        Assert.Equal(0,edited.ReplaceText(0,"Informe 123","Ignored"));
        Assert.Contains("Revised 456",Text(edited.Extract(0).Save()));
        Assert.Contains("Informe 123",Text(edited.Extract(1).Save()));
        string repeated = new string('A',500);
        doc.AddText(1,repeated,1,1);
        edited = PdfDocument.Open(doc.Save(PdfSaveMode.Compact));
        Assert.Equal(1,edited.ReplaceText(1,repeated,"Short"));
        Assert.Contains("Short",Text(edited.Save()));
    }

    [Fact]
    public void Bookmarks_follow_pages_and_attachments_remain_binary()
    {
        var doc = Sample();
        doc.SetBookmarks([new("Inicio",0),new("Fin",1)]);
        doc.Attach("data.bin",[0,1,2,255]);
        Assert.Throws<ArgumentException>(()=>doc.Attach("../other",[]));
        Assert.Throws<ArgumentException>(()=>doc.Attach("data.bin",[]));
        doc.MovePage(1,0);
        var saved = doc.Save();
        Assert.True(saved.AsSpan().IndexOf(new byte[]{0,1,2,255})>=0);
        Assert.Equal(2,DocumentConverter.Convert(saved,"output.pdf").Bookmarks[0].PageNumber);
        doc.RemoveAttachmentIndex();
        Assert.DoesNotContain("/EmbeddedFiles",Encoding.Latin1.GetString(doc.Save()));
    }

    [Fact]
    public void Encryption_uses_new_randomness_and_independent_credentials()
    {
        var doc = Sample();
        doc.SetTitle("Contract");
        var encrypted = doc.SaveEncrypted("reader","owner");
        Assert.False(encrypted.AsSpan().SequenceEqual(doc.SaveEncrypted("reader","owner")));
        Assert.Throws<PdfPasswordRequiredException>(()=>PdfDocument.Open(encrypted));
        Assert.Throws<UnauthorizedAccessException>(()=>DocumentConverter.ConvertProtectedPdf(encrypted,"x.pdf","wrong"));
        foreach (var password in new[]{"reader","owner"})
            Assert.Contains("Informe",DocumentConverter.ConvertProtectedPdf(encrypted,"x.pdf",password).ToPlainText());
    }

    [Fact]
    public void Detached_signer_receives_entire_file_except_the_contents_slot()
    {
        var doc = Sample();
        byte[] prefix = [], suffix = [];
        var bytes = doc.Sign((first,last) =>
        {
            prefix = first.ToArray();
            suffix = last.ToArray();
            return [0x30,0]; // Deliberately empty DER sequence for range testing only.
        },1024);
        Assert.True(bytes.AsSpan().StartsWith(prefix));
        Assert.True(bytes.AsSpan().EndsWith(suffix));
        Assert.Equal(2050,bytes.Length-prefix.Length-suffix.Length);
        Assert.Equal((byte)'<',bytes[prefix.Length]);
        var readOnly = PdfDocument.Open(bytes);
        Assert.True(readOnly.HasSignatures);
        Assert.Throws<NotSupportedException>(()=>readOnly.RotatePage(0,90));
        Assert.Throws<NotSupportedException>(()=>readOnly.Save());
        Assert.False(doc.HasSignatures);
    }

    [Fact]
    public void Raster_export_omits_old_objects_and_search_layer_uses_provider_coordinates()
    {
        var doc = Sample();
        doc.AddNote(0,new(1,2,20,15),"secret");
        var preview = new PdfPreview(doc.Save());
        var first = preview.Render(0);
        Assert.Same(first,preview.Render(0));
        var masked = preview.MaskedCopy(0,[new(0,0,300,200)]);
        var copy = PdfDocument.Open(masked);
        Assert.Equal(1,copy.PageCount);
        Assert.Equal(0,copy.AnnotationCount(0));
        Assert.DoesNotContain("Informe",Text(masked));
        Assert.DoesNotContain("secret",Encoding.Latin1.GetString(masked));
        var image = new PdfPreview(masked).Render(0);
        Assert.Equal((byte)0,image.Pixels[(100*300+100)*4]);
        Assert.Equal((byte)255,first.Pixels[(100*300+100)*4]);
        var searchable = preview.SearchableCopy(0,(pixels,width,height)=>
        {
            Assert.Equal(60000,pixels.Length);
            Assert.Equal(300,width);
            Assert.Equal(200,height);
            return [new("Recognized",new(10,20,90,12))];
        },threshold:127);
        Assert.Contains("Recognized",Text(searchable));
        Assert.DoesNotContain("Informe",Text(searchable));
        Assert.Throws<ArgumentOutOfRangeException>(()=>preview.MaskedCopy(0,[new(-1,0,2,2)]));
    }

    [Fact]
    public void Structured_text_has_parent_links_language_and_xml_safe_metadata()
    {
        var doc = PdfDocument.TaggedText("R&D <Review>","es-ES",
            [[new("Resumen",30,220,16,true),new("Texto",30,120)], [new("Fin",30,100)]]);
        var bytes = doc.Save();
        var read = DocumentConverter.Convert(bytes,"tagged.pdf");
        Assert.Contains(read.Structure,n=>n.Role=="H1" && n.Parent?.Role=="Document");
        Assert.Equal(2,read.Structure.Count(n=>n.Role=="P"));
        var opened = PdfDocument.Open(bytes);
        Assert.DoesNotContain(opened.Inspect(),f=>f.Code is "missing-structure-tree" or "missing-xmp" or "missing-language");
        int metadata = opened.ReferenceId(opened.CatalogId,"/Metadata")!.Value;
        var xml = System.Xml.Linq.XDocument.Parse(Encoding.UTF8.GetString(opened.ReadStream(metadata)));
        Assert.Contains("R&D <Review>",xml.Root!.Value);
        Assert.Throws<NotSupportedException>(()=>opened.MovePage(1,0));
    }

    [Fact]
    public void Flatten_removes_form_objects_keeps_all_pages_and_honors_cancellation()
    {
        var doc = Sample();
        doc.AddTextField(0,"name",new(10,20,110,24),"Test");
        doc.RotatePage(1,90);
        var source = new PdfPreview(doc.Save());
        var copy = PdfDocument.Open(source.Flatten());
        Assert.Equal(2,copy.PageCount);
        Assert.Equal(300,copy.Page(1).MediaBox.Width);
        Assert.DoesNotContain("/AcroForm",copy.Keys(copy.CatalogId));
        Assert.Equal(0,copy.AnnotationCount(0));
        Assert.Throws<OperationCanceledException>(()=>source.Flatten(cancellation:new CancellationToken(true)));
    }

    [Fact]
    public void Reads_an_independently_generated_file_and_rejects_bad_inputs()
    {
        var input = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling/fixtures/annotated.pdf"));
        var doc = PdfDocument.Open(input);
        Assert.Equal(Text(input),Text(doc.Save()));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open("garbage"u8));
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.RotatePage(0,45));
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.CropPage(0,new(0,0,-1,100)));
        Assert.Throws<InvalidOperationException>(()=>new PdfDocument().Save());
        Assert.Throws<NotSupportedException>(()=>Sample().Save(PdfSaveMode.Incremental));
    }
}
