using System.Text;
using System.Text.Json;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    private static PdfAcrobatTrigger[] Sequence() =>
        [new(PdfAcrobatEvent.Open),new(PdfAcrobatEvent.PageOpen),
         new(PdfAcrobatEvent.MouseUp,0,0),new(PdfAcrobatEvent.MouseUp,0,0),new(PdfAcrobatEvent.PageClose)];

    [Theory]
    [InlineData(true,"Page/0/Widget/0/A")]
    [InlineData(false,"Page/0/Widget/0/U")]
    public void Sequenced_actions_share_a_single_snapshot_and_keep_ordered_origins(bool primary,string button)
    {
        var doc=PdfDocument.Open(CompositionFixtures.ActionSequence(usePrimary:primary));
        var events=Sequence();
        var job=doc.BeginAcrobatSequence(events,["number"]);
        events[2]=new(PdfAcrobatEvent.WillPrint);
        doc.AddPage();
        using var request=JsonDocument.Parse(job.Pending!);
        var root=request.RootElement;
        Assert.Equal("AcrobatSequence",root.GetProperty("model").GetString());
        Assert.Equal("A17",root.GetProperty("fields").GetProperty("number").GetString());
        Assert.DoesNotContain("not-shared",job.Pending);
        var actions=root.GetProperty("actions");
        Assert.Equal(new[]{"JavaScript/Setup","Page/0/O",button,button,"Page/0/C"},
            actions.EnumerateArray().Select(a=>a.GetProperty("target").GetString()));
        Assert.Equal("order.save",actions[2].GetProperty("field").GetString());
        job.Accept("""
            [[],[],[{"operation":"extractPages","name":"A17-1-1.pdf","first":0,"last":0}],
            [{"operation":"extractPages","name":"A17-1-2.pdf","first":0,"last":0}],
            [{"operation":"saveAs","name":"batch.pdf","first":0,"last":0}]]
            """);
        Assert.Null(job.Pending);
        var outputs=job.Execute(c=>c.Page==0 && (c.Activity==PdfAcrobatEvent.MouseUp &&
            c.Target==button && c.Source==CompositionFixtures.ButtonScript && c.Field=="order.save" ||
            c.Activity==PdfAcrobatEvent.PageClose && c.Source==CompositionFixtures.CloseScript && c.Field==null));
        Assert.Equal(new[]{"A17-1-1.pdf","A17-1-2.pdf","batch.pdf"},outputs.Select(o=>o.Command.Name));
        Assert.All(outputs,o=>Assert.Equal(1,PdfDocument.Open(o.Content.Span).PageCount));
        string saved=Encoding.Latin1.GetString(outputs[2].Content.Span);
        Assert.DoesNotContain("/JavaScript",saved);
        Assert.Contains("/AcroForm",saved);
        Assert.Contains("/JavaScript",Encoding.Latin1.GetString(doc.Save()));
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
    }

    [Theory]
    [InlineData("/Ff 8192")]
    [InlineData("/Ff 1048576")]
    public void Sequence_field_access_is_explicit_and_never_grants_password_or_file_reads(string flags)
    {
        var doc=PdfDocument.Open(CompositionFixtures.ActionSequence(flags));
        var job=doc.BeginAcrobatSequence(Sequence());
        Assert.DoesNotContain("A17",job.Pending);
        Assert.DoesNotContain("not-shared",job.Pending);
        Assert.Throws<NotSupportedException>(()=>doc.BeginAcrobatSequence(Sequence(),["number"]));
        Assert.Throws<ArgumentException>(()=>doc.BeginAcrobatSequence(Sequence(),["missing"]));
        Assert.Throws<ArgumentException>(()=>doc.BeginAcrobatSequence(Sequence(),["private","private"]));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[[],[],[],[]]")]
    [InlineData("[[],[],[],[],[],[]]")]
    [InlineData("[[],[],[],[],null]")]
    [InlineData("""[[],[],[],[],[{"operation":"print","name":"","first":0,"last":0,"source":"override"}]]""")]
    public void Sequence_requires_exactly_one_valid_command_group_per_source(string response)
    {
        var job=PdfDocument.Open(CompositionFixtures.ActionSequence()).BeginAcrobatSequence(Sequence());
        Assert.Throws<InvalidDataException>(()=>job.Accept(response));
        Assert.Throws<InvalidOperationException>(()=>job.Execute(_=>true));
    }

    [Fact]
    public void Sequence_validates_event_order_indices_and_widget_type()
    {
        var doc=PdfDocument.Open(CompositionFixtures.ActionSequence());
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.BeginAcrobatSequence([]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.BeginAcrobatSequence([new(PdfAcrobatEvent.Open),new(PdfAcrobatEvent.Open)]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.BeginAcrobatSequence([new(PdfAcrobatEvent.WillClose),new(PdfAcrobatEvent.WillSave)]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.BeginAcrobatSequence([new(PdfAcrobatEvent.PageOpen,1)]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.BeginAcrobatSequence([new(PdfAcrobatEvent.MouseUp,0,1)]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>doc.BeginAcrobatAutomation(PdfAcrobatEvent.MouseUp));
        var stamp=PdfDocument.Open(CompositionFixtures.ViewAnnotations());
        Assert.Throws<ArgumentException>(()=>stamp.BeginAcrobatSequence([new(PdfAcrobatEvent.MouseUp,0,0)]));
    }

    [Fact]
    public void Viewer_copy_keeps_native_annotation_geometry_and_flags_but_drops_actions()
    {
        var doc=PdfDocument.Open(CompositionFixtures.ViewAnnotations());
        var original=doc.Save();
        Assert.Throws<NotSupportedException>(()=>doc.RebuildArtwork());
        var copy=doc.CopyForViewing();
        var saved=Encoding.Latin1.GetString(copy.Save());
        Assert.Contains("/Stamp",saved);
        Assert.Contains("/Highlight",saved);
        Assert.Contains("/QuadPoints",saved);
        Assert.Contains("/F 28",saved);
        Assert.DoesNotContain("/JavaScript",saved);
        Assert.DoesNotContain("/AA ",saved);
        Assert.Equal(original,doc.Save());
        Assert.Throws<OperationCanceledException>(()=>doc.CopyForViewing(cancellation:new(true)));
    }

    [Fact]
    public void Imposition_decodes_chained_page_filters_without_changing_original_streams()
    {
        var source=PdfDocument.Open(CompositionFixtures.FilteredParts());
        var original=source.Save();
        var sheet=source.ComposeSheets([new(300,180,[new(0,new(0,0,300,180))])]);
        Assert.Equal(original,source.Save());
        var copy=sheet.Save();
        Assert.DoesNotContain("/RunLengthDecode",Encoding.Latin1.GetString(copy));
        var raster=new PdfPreview(copy).Render(0);
        int i=(35*raster.Width+260)*4;
        Assert.InRange(raster.Pixels[i+2],(byte)170,(byte)185);
        Assert.Equal(new PdfPreview(original).Render(0).Pixels,raster.Pixels);
    }
}
