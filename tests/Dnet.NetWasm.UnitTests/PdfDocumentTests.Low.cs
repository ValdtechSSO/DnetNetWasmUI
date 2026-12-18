using System.Text;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Pro31_streamed_search_returns_rotated_boxes_and_releases_the_stream_early()
    {
        var doc=Sample();
        doc.RotatePage(1,90);
        doc.AddText(1,"Café au lait",30,60);
        var bytes=doc.Save();
        using var stream=new MemoryStream([0,1,..bytes]){Position=2};
        var expected=new PdfPreview(bytes).FindPhrase("café au lait").Single();
        Assert.Equal(expected,PdfPreview.SearchPages(stream,"café au lait",1,1).First());
        Assert.Equal(2,stream.Position);
        var viewer=new PdfVirtualViewer(bytes);
        Assert.Equal(2,viewer.Search("caf",1).Count());
        Assert.Empty(viewer.Search("123 Café"));
        Assert.Empty(viewer.Search("caf",0,1));
        Assert.Equal(0,viewer.RenderCount);
        using var cancel=new CancellationTokenSource();
        using var results=viewer.Search("caf",cancellation:cancel.Token).GetEnumerator();
        Assert.True(results.MoveNext());
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(()=>results.MoveNext());
    }

    [Fact]
    public void Pro32_alignment_isolates_insertions_removals_and_changed_pages()
    {
        static PdfPreview Preview(params string[] labels)
        {
            var doc=new PdfDocument();
            foreach (var text in labels)
            {
                doc.AddPage(160,120);
                doc.AddText(doc.PageCount-1,text,10,75);
            }
            return new(doc.Save());
        }
        var a=Preview("One","Two","Old","Three","Delete","Four");
        var b=Preview("Cover","One","Two","New","Three","Four");
        var rows=a.CompareAlignedPages(b,includeMap:true).ToArray();
        Assert.Equal(7,rows.Length);
        Assert.Null(rows[0].BeforeIndex);
        Assert.Equal(0,rows[0].AfterIndex);
        Assert.Equal(2,rows[3].BeforeIndex);
        Assert.Equal(3,rows[3].AfterIndex);
        Assert.Equal("New",rows[3].Difference.AfterText);
        Assert.Null(rows[5].AfterIndex);
        Assert.Equal([0,3,5],rows.Where(x=>x.Difference.Changed).Select(x=>x.Difference.PageIndex));
        Assert.NotNull(rows[3].Difference.DifferencePng);
        Assert.True(a.ComparePages(b).First().Changed);
        Assert.Throws<OperationCanceledException>(()=>a.CompareAlignedPages(b,cancellation:new(true)).ToList());
    }

    [Fact]
    public void Pro33_history_checkpoint_retains_selection_redo_eviction_and_branch_ids()
    {
        var history=new PdfHistory(Sample().Save(),maxVersions:3);
        for (int i=0;i<3;i++) history.Commit("Giro "+i,doc=>doc.RotatePage(0,90));
        history.Undo();
        var checkpoint=history.ExportCheckpoint();
        var resumed=PdfHistory.FromCheckpoint(checkpoint,maxVersions:3);
        Assert.Equal(history.Versions,resumed.Versions);
        Assert.Equal(history.Save(),resumed.Save());
        Assert.Equal(4,resumed.Redo().Id);
        resumed.Undo();
        Assert.Equal(5,resumed.Commit("Nuevo",doc=>doc.RotatePage(1,90)).Id);
        Assert.False(resumed.CanRedo);
        Assert.Throws<InvalidDataException>(()=>PdfHistory.FromCheckpoint(checkpoint,maxVersions:2));
        Assert.Throws<InvalidDataException>(()=>PdfHistory.FromCheckpoint(checkpoint,maxBytes:history.RetainedBytes-1));
        Assert.Throws<InvalidDataException>(()=>PdfHistory.FromCheckpoint(checkpoint[..^1]));
        checkpoint[30]^=1;
        Assert.Throws<InvalidDataException>(()=>PdfHistory.FromCheckpoint(checkpoint));
        Assert.Equal(5,resumed.Current.Id);
    }

    [Fact]
    public void Pro34_review_checkpoint_restores_threads_but_never_connections_or_permissions()
    {
        var source=Sample();
        source.AddNote(0,new(12,12,16,16),"Earlier");
        var room=new PdfCollaboration(source.Save());
        using var old=room.Connect("José",PdfReviewRole.Editor);
        old.Commit(0,"one",new(PdfReviewAction.Comment,0,"Check",Area:new(24,25,12,12)));
        old.Commit(1,"two",new(PdfReviewAction.Rotate,1));
        old.Commit(2,"three",new(PdfReviewAction.Resolve,0,Thread:1));
        var data=room.ExportCheckpoint();
        var resumed=PdfCollaboration.FromCheckpoint(data);
        using var reader=resumed.Connect("José",PdfReviewRole.Viewer);
        var snapshot=reader.Read();
        Assert.Equal(old.Read().Revisions,snapshot.Revisions);
        Assert.Equal(old.Read().Bytes,snapshot.Bytes);
        Assert.Throws<UnauthorizedAccessException>(()=>reader.Commit(3,"one",new(PdfReviewAction.Rotate,0)));
        using var writer=resumed.Connect("Ana",PdfReviewRole.Editor);
        Assert.Throws<InvalidOperationException>(()=>writer.Commit(3,"one",new(PdfReviewAction.Reply,0,"Late",1)));
        writer.Commit(3,"one",new(PdfReviewAction.Reopen,0,Thread:1));
        writer.Commit(4,"two",new(PdfReviewAction.Reply,0,"Done",1));
        Assert.Equal(1,PdfDocument.Open(reader.Read().Bytes).Notes(0).Last().ReplyTo);
        Assert.Equal(3,old.Read().Revision);
        Assert.Throws<InvalidDataException>(()=>PdfCollaboration.FromCheckpoint(data,maxChanges:2));
        Assert.Throws<InvalidDataException>(()=>PdfHistory.FromCheckpoint(data));
        data[^2]^=1;
        Assert.Throws<InvalidDataException>(()=>PdfCollaboration.FromCheckpoint(data));
    }

    [Fact]
    public void Pro35_spanish_letter_templates_keep_rounding_and_paginate_fields_by_height()
    {
        var templates=new PdfBusinessTemplates("Compañía",[Face("Regular")])
        {
            Style=PdfBusinessStyle.Spanish with { Width=612,Height=792 }
        };
        var invoice=templates.Invoice("A1","Cliente",[new("Línea",1,1.005m),new("Dos",1,1.005m)],"USD",.25m);
        var text=Text(invoice.Save());
        Assert.Contains("Factura A1",text);
        Assert.Contains("2,53",text);
        Assert.Contains("Impuesto",text);
        Assert.Equal("Factura A1",invoice.ReadProperties().Title);
        Assert.Equal(new PdfBox(0,0,612,792),invoice.Page(0).MediaBox);
        Assert.Contains("Firma",Text(templates.Contract("Acuerdo",["Texto"],new Dictionary<string,string>()).Save()));
        var form=templates.Form("Datos",Enumerable.Range(1,14).Select(i=>new PdfFormItem("F"+i,"Dato "+i)).ToList(),
            new Dictionary<string,string>{{"F14","Final"}});
        Assert.Equal(2,form.PageCount);
        var second=form.Extract(1);
        Assert.Contains("Dato 14",Text(second.Save()));
        Assert.Contains("Final",second.ExportXfdf());
        Assert.DoesNotContain("Final",form.Extract(0).ExportXfdf());
    }

    [Fact]
    public void Pro37_multilingual_metadata_preserves_profiles_and_author_order()
    {
        var doc=PdfDocument.Open(PdfDocument.AccessibleText2("Report","en",[[new("Body",15,50)]],Face("Regular")));
        doc.SetProperties(new("First","Ana",Keywords:"demo",Creator:"Editor"));
        doc.SetLocalizedProperties(new(
            new Dictionary<string,string>{{"es","Informe & <datos>"},{"x-default","Report"}},
            new Dictionary<string,string>{{"x-default","Sales"},{"el","Πωλήσεις"}},["Ana","José"]));
        var bytes=doc.Save(PdfSaveMode.Incremental);
        var reopened=PdfDocument.Open(bytes);
        var localized=reopened.ReadLocalizedProperties();
        Assert.Equal("Informe & <datos>",localized.Titles["ES"]);
        Assert.Equal("Πωλήσεις",localized.Subjects["el"]);
        Assert.Equal(["Ana","José"],localized.Authors);
        Assert.Equal(new PdfProperties("Report","Ana","Sales","demo","Editor"),reopened.ReadProperties());
        Assert.Empty(reopened.InspectProfile(PdfOutputProfile.Accessible2));
        var before=reopened.Save();
        Assert.Throws<ArgumentException>(()=>reopened.SetLocalizedProperties(localized with
        { Titles=new Dictionary<string,string>{{"x-default","A"},{"en","B"},{"EN","C"}} }));
        Assert.Throws<ArgumentException>(()=>reopened.SetLocalizedProperties(localized with
        { Subjects=new Dictionary<string,string>{{"es","Datos"}} }));
        Assert.Equal(before,reopened.Save());
    }

    [Fact]
    public void Pro38_unicode_marks_embed_one_face_and_leave_the_source_unchanged()
    {
        var doc=Sample();
        doc.RotatePage(1,270);
        var original=doc.Save();
        var font=Face("Regular");
        var marks=new PdfPageMarks("ΔΟΚΙΜΗ",BatesStart:7,BatesPrefix:"Лист-",Digits:3);
        var output=doc.WithUnicodePageMarks(marks,font).Save();
        Assert.Equal(1,Encoding.Latin1.GetString(output).Split("/FontFile2").Length-1);
        Assert.Equal(2,PdfDocument.Open(output).PageCount);
        Assert.Throws<NotSupportedException>(()=>doc.WithUnicodePageMarks(new("😀"),font));
        Assert.Throws<InvalidOperationException>(()=>doc.WithUnicodePageMarks(marks with { NumberSize=140 },font));
        Assert.Equal(original,doc.Save());
    }

    [Fact]
    public void Pro34_mismatched_review_log_is_rejected_even_with_a_recomputed_digest()
    {
        var room=new PdfCollaboration(Sample().Save());
        using var reviewer=room.Connect("Reviewer",PdfReviewRole.Reviewer);
        reviewer.Commit(0,"test",new(PdfReviewAction.Comment,0,"Only in log"));
        var exported=room.ExportCheckpoint();
        var body=exported.AsSpan(..^32);
        int start=body.LastIndexOf("Only in log"u8);
        Assert.True(start>0);
        body[start]=(byte)'X';
        System.Security.Cryptography.SHA256.HashData(body,exported.AsSpan(^32..));
        Assert.Throws<InvalidDataException>(()=>PdfCollaboration.FromCheckpoint(exported));
    }

    [Fact]
    public void Pro32_repeated_pages_fall_back_to_order_and_still_compare_pixels()
    {
        var doc=new PdfDocument();
        for (int i=0;i<3;i++)
        {
            doc.AddPage(200,150);
            doc.AddText(i,"Duplicate",10,70);
        }
        var original=new PdfPreview(doc.Save());
        doc.AddImage(1,new(10,10,20,20),1,1,[0,0,0]);
        var delta=original.CompareAlignedPages(new PdfPreview(doc.Save())).ToArray();
        Assert.Equal(3,delta.Length);
        Assert.Equal(1,Assert.Single(delta,d=>d.Difference.Changed).BeforeIndex);
        Assert.True(delta[1].Difference.ChangedPixels>0);
    }
}
