using System.Text;
using System.Text.Json;
using Dnet.Pdf;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Managed_trusted_actions_require_separate_script_and_command_authorization()
    {
        var job=PdfDocument.Open(CompositionFixtures.Automation()).BeginAcrobatAutomation(PdfAcrobatEvent.Open);
        Assert.Throws<InvalidOperationException>(()=>job.Proposals);
        Assert.Throws<UnauthorizedAccessException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>false));
        PdfFormInterpreter.Step(job,(source,target,activity)=>source==CompositionFixtures.BatchScript &&
            target=="OpenAction" && activity=="Open");
        Assert.Equal([PdfAcrobatOperation.SaveAs,PdfAcrobatOperation.ExtractPages,PdfAcrobatOperation.ExportXfdf,
            PdfAcrobatOperation.Print],job.Proposals.Select(p=>p.Operation));
        Assert.Throws<UnauthorizedAccessException>(()=>job.Execute(c=>c.Operation!=PdfAcrobatOperation.Print));
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
    }

    [Fact]
    public void Managed_sequence_shares_named_functions_and_only_binds_selected_helpers()
    {
        var doc=PdfDocument.Open(CompositionFixtures.ActionSequence());
        var job=doc.BeginAcrobatSequence(Sequence(),["number"]);
        var helpers=new Dictionary<string,PdfAcrobatOperation>
            {{"exportPage",PdfAcrobatOperation.ExtractPages},{"saveCopy",PdfAcrobatOperation.SaveAs}};
        Assert.Throws<UnauthorizedAccessException>(()=>PdfFormInterpreter.Step(job,(_,_,activity)=>activity!="PageClose",helpers));
        Assert.Throws<OperationCanceledException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>true,helpers,new(true)));
        Assert.Throws<InvalidOperationException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>true));
        PdfFormInterpreter.Step(job,(_,_,_)=>true,helpers);
        Assert.Equal(["A17-1-1.pdf","A17-1-2.pdf","batch.pdf"],job.Proposals.Select(p=>p.Name));
        var approved=job.Proposals;
        var outputs=job.Execute(c=>approved.Contains(c));
        Assert.All(outputs,output=>Assert.Equal(1,PdfDocument.Open(output.Content.Span).PageCount));
        Assert.Throws<InvalidOperationException>(()=>job.Proposals);
    }

    [Theory]
    [InlineData("app.beginPriv();")]
    [InlineData("app.trustedFunction(function(){app.beginPriv();})();")]
    [InlineData("app.trustedFunction(function(){app.beginPriv();app.launchURL('https://example.invalid');})();")]
    [InlineData("this.saveAs('copy.pdf');")]
    public void Managed_document_actions_refuse_unbalanced_or_unsupported_privileges(string script)
    {
        var doc=PdfDocument.Open(CompositionFixtures.Automation(next:
            "/Next << /S /JavaScript /JS <"+Convert.ToHexString(Encoding.ASCII.GetBytes(script))+"> >>"));
        var job=doc.BeginAcrobatSequence([new(PdfAcrobatEvent.Open)]);
        Assert.Throws<InvalidOperationException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>true));
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
    }

    private const string Batch="""
        [{"operation":"saveAs","name":"copy.pdf","first":0,"last":0},
         {"operation":"extractPages","name":"pages.pdf","first":0,"last":0},
         {"operation":"exportAsXFDF","name":"values.xfdf","first":0,"last":0},
         {"operation":"print","name":"","first":0,"last":0}]
        """;

    [Fact]
    public void Document_job_authorizes_a_snapshot_and_preserves_distinct_print_and_screen_appearances()
    {
        var doc=PdfDocument.Open(CompositionFixtures.Automation());
        var job=doc.BeginAcrobatAutomation(PdfAcrobatEvent.Open);
        doc.AddPage();
        using var request=JsonDocument.Parse(job.Pending!);
        Assert.Equal(CompositionFixtures.BatchScript,request.RootElement.GetProperty("source").GetString());
        Assert.Equal(1,request.RootElement.GetProperty("pages").GetInt32());
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
        job.Accept(Batch);
        Assert.Null(job.Pending);
        var outputs=job.Execute(c=>c.Source==CompositionFixtures.BatchScript && c.Activity==PdfAcrobatEvent.Open &&
            c.Target=="OpenAction" && c.FirstPage==0 && c.LastPage==0);
        Assert.Equal(4,outputs.Count);
        string At(int i) => Encoding.Latin1.GetString(outputs[i].Content.Span);
        Assert.Equal(1,PdfDocument.Open(outputs[0].Content.Span).PageCount);
        Assert.Contains("/AcroForm",At(0));
        Assert.DoesNotContain("/JavaScript",At(0));
        Assert.DoesNotContain("/OpenAction",At(0));
        Assert.Contains("A17",At(2));
        Assert.DoesNotContain("/AcroForm",At(1));
        Assert.Contains("1 0 0 rg",At(1));
        Assert.DoesNotContain("0 0 1 rg",At(1));
        Assert.Contains("0 0 1 rg",At(3));
        Assert.DoesNotContain("1 0 0 rg",At(3));
        Assert.Contains("/OpenAction",Encoding.Latin1.GetString(doc.Save()));
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
    }

    [Fact]
    public void Document_actions_follow_name_tree_and_next_order_without_implicit_event_dispatch()
    {
        const string extra="/Names << /JavaScript << /Kids [<< /Names [(Setup) << /S /JavaScript /JS (initial) >>] >>] >> >>";
        const string next="/Next [<< /S /JavaScript /JS (second) >> << /S /JavaScript /JS (third) >>]";
        var doc=PdfDocument.Open(CompositionFixtures.Automation(extra,next));
        var job=doc.BeginAcrobatAutomation(PdfAcrobatEvent.Open);
        foreach (var (target,source) in new[]{("JavaScript/Setup","initial"),("OpenAction",CompositionFixtures.BatchScript),
            ("OpenAction","second"),("OpenAction","third")})
        {
            using var request=JsonDocument.Parse(job.Pending!);
            Assert.Equal(target,request.RootElement.GetProperty("target").GetString());
            Assert.Equal(source,request.RootElement.GetProperty("source").GetString());
            job.Accept("[]");
        }
        Assert.Empty(job.Execute(_=>false));
        var print=doc.BeginAcrobatAutomation(PdfAcrobatEvent.WillPrint);
        Assert.Contains("beforePrint",print.Pending);
        print.Accept("[]");
        Assert.Null(print.Pending);
        Assert.Null(doc.BeginAcrobatAutomation(PdfAcrobatEvent.DidSave).Pending);
        var cycle=PdfDocument.Open(CompositionFixtures.Automation(next:"/Next 5 0 R"));
        Assert.Throws<InvalidDataException>(()=>cycle.BeginAcrobatAutomation(PdfAcrobatEvent.Open));
        var launch=PdfDocument.Open(CompositionFixtures.Automation(next:"/Next << /S /Launch >>"));
        Assert.Throws<NotSupportedException>(()=>launch.BeginAcrobatAutomation(PdfAcrobatEvent.Open));
    }

    [Theory]
    [InlineData("copy.pdf","../copy.pdf")]
    [InlineData("copy.pdf","C:/copy.pdf")]
    [InlineData("copy.pdf","copy.pdf.exe")]
    [InlineData("values.xfdf","values.pdf")]
    [InlineData("saveAs","launchURL")]
    [InlineData("\"last\":0","\"last\":1")]
    [InlineData("\"first\":0","\"first\":-1")]
    [InlineData("\"first\":0","\"first\":1,\"first\":0")]
    [InlineData("\"first\":0","\"first\":0,\"silent\":true")]
    public void Invalid_worker_commands_close_the_job(string before,string after)
    {
        var job=PdfDocument.Open(CompositionFixtures.Automation()).BeginAcrobatAutomation(PdfAcrobatEvent.Open);
        Assert.Throws<InvalidDataException>(()=>job.Accept(Batch.Replace(before,after,StringComparison.Ordinal)));
        Assert.Throws<InvalidOperationException>(()=>job.Accept(Batch));
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
    }

    [Fact]
    public void A_late_denial_cancellation_or_reentry_cannot_release_an_unapproved_batch()
    {
        var doc=PdfDocument.Open(CompositionFixtures.Automation());
        var job=doc.BeginAcrobatAutomation(PdfAcrobatEvent.Open);
        job.Accept(Batch);
        int checkedCount=0;
        Assert.Throws<UnauthorizedAccessException>(()=>job.Execute(c=>
        {
            Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
            checkedCount++;
            return c.Operation!=PdfAcrobatOperation.Print;
        }));
        Assert.Equal(4,checkedCount);
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
        var canceled=doc.BeginAcrobatAutomation(PdfAcrobatEvent.Open);
        canceled.Accept(Batch);
        Assert.Throws<OperationCanceledException>(()=>canceled.Execute(_=>true,new(true)));
        Assert.Throws<InvalidOperationException>(()=>canceled.Execute(_=>true));
    }

    [Theory]
    [InlineData(0,"1 0 0 1 30 -20")]
    [InlineData(90,"0 -1 1 0 -20 220")]
    [InlineData(180,"-1 0 0 -1 270 120")]
    [InlineData(270,"0 1 -1 0 120 -20")]
    public void Artwork_sheet_centers_rotated_crop_and_reuses_the_form(int rotation,string matrix)
    {
        var source=Sample();
        source.CropPage(0,new(20,20,200,100));
        source.RotatePage(0,rotation);
        var original=source.Save();
        PdfBox area=rotation is 90 or 270 ? new(0,0,100,200) : new(0,0,300,100);
        var sheet=source.ComposeSheets([new(600,300,[new(0,area),new(0,new(300,0,300,300))])]);
        Assert.Equal(original,source.Save());
        var page=sheet.Page(0);
        string content=Encoding.ASCII.GetString(sheet.ReadStream(sheet.ReferenceId(page.ObjectId,"/Contents")!.Value));
        var lines=content.Split('\n',StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2,lines.Length);
        Assert.StartsWith($"q {matrix} cm /Art",lines[0]);
        Assert.Equal(lines[0].Split('/')[1],lines[1].Split('/')[1]);
        Assert.Equal(new PdfBox(0,0,600,300),PdfDocument.Open(sheet.Save()).Page(0).MediaBox);
    }

    [Fact]
    public void Native_copy_keeps_page_streams_editable_and_independent()
    {
        var original=PdfDocument.Open(CompositionFixtures.Curves());
        var copy=original.RebuildArtwork();
        Assert.Equal(1,copy.ReplaceText(0,"DRAFT","FINAL"));
        Assert.Contains("FINAL",Text(copy.Save()));
        Assert.Contains("DRAFT",Text(original.Save()));
    }

    [Fact]
    public void Extract_and_print_apply_inclusive_page_ranges()
    {
        var doc=PdfDocument.Open(CompositionFixtures.Automation());
        doc.AddPage(210,300);
        doc.AddPage(220,310);
        var job=doc.BeginAcrobatAutomation(PdfAcrobatEvent.WillPrint);
        job.Accept("""
            [{"operation":"print","name":"","first":1,"last":2},
             {"operation":"extractPages","name":"last.pdf","first":2,"last":2}]
            """);
        var outputs=job.Execute(c=>c.Activity==PdfAcrobatEvent.WillPrint && c.Target=="AA/WP");
        var printed=PdfDocument.Open(outputs[0].Content.Span);
        Assert.Equal(2,printed.PageCount);
        Assert.Equal(210,printed.Page(0).MediaBox.Width);
        Assert.Equal(220,printed.Page(1).MediaBox.Width);
        var extracted=PdfDocument.Open(outputs[1].Content.Span);
        Assert.Equal(1,extracted.PageCount);
        Assert.Equal(220,extracted.Page(0).MediaBox.Width);
    }

    [Fact]
    public void Native_artwork_is_independent_and_rejects_bad_selections()
    {
        var source=Sample();
        var copy=source.RebuildArtwork([1,0]);
        source.RemovePage(0);
        Assert.Equal(2,copy.PageCount);
        Assert.Equal(250,copy.Page(0).MediaBox.Width);
        Assert.Contains("Informe",Text(copy.Save()));
        Assert.Throws<ArgumentOutOfRangeException>(()=>source.RebuildArtwork([1]));
        Assert.Throws<ArgumentException>(()=>source.RebuildArtwork([0,0]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>source.ComposeSheets([new(100,50,[new(0,default)])]));
        Assert.Throws<OperationCanceledException>(()=>source.RebuildArtwork(cancellation:new(true)));
        var widget=PdfDocument.Open(CompositionFixtures.Automation());
        Assert.DoesNotContain("1 0 0 rg",Encoding.Latin1.GetString(widget.RebuildArtwork(includeAppearances:false).Save()));
    }
}
