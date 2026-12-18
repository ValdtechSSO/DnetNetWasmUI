using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Shared_review_pins_authors_and_tracks_threads_across_edits()
    {
        var doc=Sample();
        doc.AddNote(0,new(12,12,16,16),"Existing");
        var room=new PdfCollaboration(doc.Save());
        using var ana=room.Connect("Ana",PdfReviewRole.Reviewer);
        using var ben=room.Connect("Ben",PdfReviewRole.Editor);
        var comment=new PdfReviewChange(PdfReviewAction.Comment,0,"Check",Area:new(24,25,12,12));
        var receipt=ana.Commit(0,"1",comment);
        ben.Commit(1,"1",new(PdfReviewAction.ReplaceText,0,"456",Before:"123"));
        Assert.Same(receipt,ana.Commit(0,"1",comment));
        Assert.Throws<InvalidOperationException>(()=>ana.Commit(0,"1",comment with { Text="Other" }));
        Assert.Throws<InvalidOperationException>(()=>ana.Commit(2,"2",new(PdfReviewAction.Reply,1,"Yes",1)));
        ben.Commit(2,"2",new(PdfReviewAction.Resolve,0,Thread:1));
        var reply=new PdfReviewChange(PdfReviewAction.Reply,0,"Thanks",1);
        Assert.Throws<InvalidOperationException>(()=>ana.Commit(3,"2",reply));
        ben.Commit(3,"3",new(PdfReviewAction.Reopen,0,Thread:1));
        ana.Commit(4,"2",reply);
        var snapshot=ben.Read();
        Assert.Equal(5,snapshot.Revision);
        Assert.Equal("Ana",snapshot.Revisions[4].Author);
        Assert.Contains("456",Text(snapshot.Bytes));
        var notes=PdfDocument.Open(snapshot.Bytes).Notes(0).ToArray();
        Assert.Equal(5,notes.Length);
        Assert.All(notes.Skip(2),n=>Assert.Equal(1,n.ReplyTo));
        Assert.Equal("Ben",notes[2].Author);
        Assert.Equal("Thanks",notes[4].Message);
    }

    [Fact]
    public async Task Shared_review_serializes_competing_changes_and_rejects_stale_writes()
    {
        var room=new PdfCollaboration(Sample().Save());
        using var viewer=room.Connect("Reader",PdfReviewRole.Viewer);
        var results=await Task.WhenAll(Enumerable.Range(0,8).Select(i=>Task.Run(()=>
        {
            using var editor=room.Connect("Editor "+i,PdfReviewRole.Editor);
            try { return editor.Commit(0,"rotate",new(PdfReviewAction.Rotate,0)).Number; }
            catch (InvalidOperationException ex) when (ex.Message=="Revision conflict.") { return 0; }
        })));
        Assert.Equal(1,results.Sum());
        var read=viewer.Read();
        Assert.Equal(90,PdfDocument.Open(read.Bytes).Page(0).Rotation);
        read.Bytes[0]=0;
        Assert.Equal((byte)'%',viewer.Read().Bytes[0]);
    }

    [Fact]
    public void Shared_review_denies_writes_and_revokes_disposed_connections()
    {
        var room=new PdfCollaboration(Sample().Save(),maxChanges:1);
        using var viewer=room.Connect("V",PdfReviewRole.Viewer);
        using var reviewer=room.Connect("R",PdfReviewRole.Reviewer);
        using var editor=room.Connect("E",PdfReviewRole.Editor);
        var note=new PdfReviewChange(PdfReviewAction.Comment,0,"Hello");
        Assert.Throws<UnauthorizedAccessException>(()=>viewer.Commit(0,"n",note));
        Assert.Throws<UnauthorizedAccessException>(()=>reviewer.Commit(0,"r",new(PdfReviewAction.Rotate,0)));
        Assert.Throws<ArgumentException>(()=>editor.Commit(0,"p",note with { Area=new(-4,0,12,12) }));
        editor.Commit(0,"edit",new(PdfReviewAction.AddText,1,"Approved"));
        Assert.Throws<InvalidOperationException>(()=>reviewer.Commit(1,"n",note));
        Assert.Contains("Approved",Text(viewer.Read().Bytes));
        reviewer.Dispose();
        Assert.Throws<ObjectDisposedException>(()=>reviewer.Read());
        Assert.Throws<ObjectDisposedException>(()=>reviewer.Commit(1,"n",note));
    }

    [Fact]
    public void Failed_review_does_not_publish_a_revision_or_reserve_a_request()
    {
        var bytes=Sample().Save();
        var room=new PdfCollaboration(bytes,maxBytes:bytes.Length);
        using var editor=room.Connect("E",PdfReviewRole.Editor);
        Assert.Throws<InvalidOperationException>(()=>editor.Commit(0,"a",new(PdfReviewAction.Comment,0,new string('X',1024))));
        Assert.Equal(bytes,editor.Read().Bytes);
        Assert.Empty(editor.Read().Revisions);
        Assert.Throws<ArgumentOutOfRangeException>(()=>editor.Commit(0,"a",new(PdfReviewAction.Rotate,7)));
    }

    [Fact]
    public void Invoice_rounds_each_line_then_tax()
    {
        var templates=new PdfBusinessTemplates("Company",[Face("Regular")]);
        var file=templates.Invoice("A1","Client",[new("One",1,1.005m),new("Two",1,1.005m)],"USD",0.25m);
        var text=Text(file.Save());
        Assert.Contains("2.02",text);
        Assert.Contains("0.51",text);
        Assert.Contains("2.53",text);
        Assert.Throws<ArgumentException>(()=>templates.Invoice("A1","Client",[new("One",0,1)]));
    }

    [Fact]
    public void Contract_expansion_is_single_pass_and_strict()
    {
        var templates=new PdfBusinessTemplates("Company",[Face("Regular")]);
        var fields=new Dictionary<string,string>{{"name","{{other}}"},{"other","Hidden"}};
        string[] clauses=["Welcome {{ name }}"];
        Assert.Contains("{{other}}",Text(templates.Contract("Terms",clauses,fields).Save()));
        fields["name"]="Andrea";
        Assert.Contains("Andrea",Text(templates.Contract("Terms",clauses,fields).Save()));
        Assert.Throws<FormatException>(()=>templates.Contract("Terms",["{{unknown}}"],fields));
        Assert.Throws<FormatException>(()=>templates.Contract("Terms",["{{name"],fields));
    }

    [Fact]
    public void Report_repeats_headings_and_keeps_last_row()
    {
        var templates=new PdfBusinessTemplates("Company",[Face("Regular")]);
        var rows=Enumerable.Range(1,120).Select(i=>(IReadOnlyList<string>)new[]{"Product"+i,"12"}).ToArray();
        var file=templates.Report("Stock","Spring",["Item","Quantity"],rows,[3,1]);
        var preview=new PdfPreview(file.Save());
        Assert.True(file.PageCount>1);
        Assert.Equal(file.PageCount,preview.FindWords("Quantity").Count());
        Assert.Single(preview.FindWords("Product120"));
        Assert.Throws<ArgumentException>(()=>templates.Report("Bad","",["Only"],rows));
    }

    [Fact]
    public void Form_schema_reuses_fields_across_pages_without_leaking_values()
    {
        var templates=new PdfBusinessTemplates("Company",[Face("Regular")]);
        PdfFormItem[] fields=[new("person","Person"),new("ok","Accept",true),new("city","City",Choices:["Paris","Madrid"]),
            ..Enumerable.Range(1,12).Select(i=>new PdfFormItem("line"+i,"Line "+i))];
        var values=new Dictionary<string,string>{{"person","Ada"},{"ok","true"},{"city","Madrid"},{"line12","Last"}};
        var first=templates.Form("Join",fields,values);
        Assert.Equal(2,first.PageCount);
        string form=first.ExportXfdf();
        Assert.Contains("Last",form);
        Assert.Contains("Madrid",form);
        Assert.Contains("Ada",form);
        Assert.DoesNotContain("Ada",templates.Form("Join",fields,new Dictionary<string,string>()).ExportXfdf());
        values["city"]="Unknown";
        Assert.Throws<FormatException>(()=>templates.Form("Join",fields,values));
        Assert.Throws<ArgumentException>(()=>templates.Form("Join",[fields[0],fields[0]],values));
    }
}
