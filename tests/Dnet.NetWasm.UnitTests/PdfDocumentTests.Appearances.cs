using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Theory]
    [InlineData("Regular")]
    [InlineData("Bold")]
    public void Clipped_form_text_remains_visible_searchable_and_editable(string font)
    {
        var input=PdfDocument.Open(CompositionFixtures.MissingAppearances()).WithFormAppearances();
        var original=input.Save();
        var form=input.WithClippedFormText(Face(font));
        Assert.Equal(original,input.Save());
        Assert.DoesNotContain("7 Tr",Encoding.Latin1.GetString(original));
        Assert.Contains("7 Tr",Encoding.Latin1.GetString(form.Save()));
        var flat=form.CopyForViewing().Save();
        Assert.Contains("Alicia Vega",Text(flat));
        Assert.Contains("Madrid",Text(flat));
        Assert.Contains("Line two",Text(flat));
        Assert.Contains("DRAFT",Text(flat));
        var page=new PdfPreview(flat).Render(0,2);
        int ink=0;
        for (int y=78;y<108;y++)
            for (int x=26;x<284;x++)
                if (page.Pixels[(y*page.Width+x)*4]<120) ink++;
        Assert.InRange(ink,80,1500);
        var edit=form.FillFields(new Dictionary<string,string>{{"customer","Berta"}});
        var updated=PdfDocument.Open(edit).WithClippedFormText(Face("Regular")).CopyForViewing().Save();
        Assert.Contains("Berta",Text(updated));
        Assert.DoesNotContain("Alicia Vega",Text(updated));
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("")]
    public void Empty_clipped_values_never_fill_the_field_rectangle(string value)
    {
        var form=PdfDocument.Open(CompositionFixtures.MissingAppearances(name:value));
        var page=new PdfPreview(form.WithClippedFormText(Face("Regular")).CopyForViewing().Save()).Render(0,2);
        for (int y=78;y<108;y++)
            for (int x=26;x<284;x++)
                Assert.True(page.Pixels[(y*page.Width+x)*4]>210);
    }

    [Fact]
    public void Missing_normal_appearances_are_repaired_once_without_changing_the_form_or_source()
    {
        var doc=PdfDocument.Open(CompositionFixtures.MissingAppearances());
        var before=doc.Save();
        var repaired=doc.WithFormAppearances();
        var bytes=repaired.Save();
        Assert.Equal(before,doc.Save());
        Assert.Equal(bytes,repaired.WithFormAppearances().Save());
        var raw=Encoding.Latin1.GetString(bytes);
        Assert.DoesNotContain("/NeedAppearances",raw);
        Assert.Contains("/AS /Accepted",raw);
        Assert.Contains("/AS /Desk",raw);
        Assert.Contains("/AS /Off",raw);
        var values=DocumentConverter.Convert(bytes,"repaired.pdf").Metadata;
        Assert.Equal("MAD",values["form.office"]);
        Assert.Equal("Accepted",values["form.paid"]);
        Assert.Equal("Alicia Vega",values["form.customer"]);
        repaired.AddPage();
        Assert.Equal(1,doc.PageCount);
    }

    [Fact]
    public void Display_flatten_and_imposition_paint_labels_and_keep_the_opt_out()
    {
        var doc=PdfDocument.Open(CompositionFixtures.MissingAppearances());
        var sheet=doc.ComposeSheets([new(300,180,[new(0,new(0,0,300,180))])]);
        foreach (var copy in new[]{doc.CopyForViewing(),doc.RebuildArtwork(),sheet})
        {
            var bytes=copy.Save();
            var content=Text(bytes);
            Assert.Contains("Madrid",content);
            Assert.DoesNotContain("Barcelona",content);
            Assert.Contains("Line one",content);
            Assert.Contains("Line two",content);
            Assert.Contains("Approve",content);
            Assert.Contains("DRAFT",content);
            Assert.DoesNotContain("/AcroForm",Encoding.Latin1.GetString(bytes));
        }
        Assert.DoesNotContain("Madrid",Text(doc.RebuildArtwork(includeAppearances:false).Save()));
    }

    [Fact]
    public void Printing_repairs_unsigned_widgets_without_running_their_actions()
    {
        var doc=PdfDocument.Open(CompositionFixtures.MissingAppearances(scripted:true));
        var job=doc.BeginAcrobatSequence([new(PdfAcrobatEvent.PageOpen)]);
        job.Accept("""[[{"operation":"print","name":"","first":0,"last":0}]]""");
        var copy=Assert.Single(job.Execute(c=>c.Operation==PdfAcrobatOperation.Print)).Content.ToArray();
        Assert.Contains("DRAFT",Text(copy));
        Assert.DoesNotContain("/JavaScript",Encoding.Latin1.GetString(copy));
        Assert.Contains("/JavaScript",Encoding.Latin1.GetString(doc.WithFormAppearances().Save()));
    }

    [Theory]
    [InlineData("/Ff 8192")]
    [InlineData("/Ff 1048576")]
    public void Generated_appearances_leave_private_text_blank(string flags)
    {
        const string secret="NeverExportMe";
        var doc=PdfDocument.Open(CompositionFixtures.MissingAppearances(flags,secret));
        var copy=doc.CopyForViewing().Save();
        Assert.DoesNotContain(secret,Text(copy));
        var raw=Encoding.Latin1.GetString(copy);
        Assert.DoesNotContain(secret,raw);
        Assert.DoesNotContain(Convert.ToHexString(Encoding.ASCII.GetBytes(secret)),raw);
        Assert.Contains("Madrid",Text(copy));
    }

    [Fact]
    public void Unicode_edits_need_a_font_and_only_selected_pages_are_repaired()
    {
        var doc=Sample();
        doc.AddTextField(1,"city",new(10,20,110,24),"Athens");
        var edited=PdfDocument.Open(doc.FillFields(new Dictionary<string,string>{{"city","Αθήνα"}}));
        Assert.Equal(1,edited.CopyForViewing([0]).PageCount);
        Assert.Throws<NotSupportedException>(()=>edited.WithFormAppearances());
        var repaired=edited.WithFormAppearances(Face("Regular"));
        Assert.Contains("Αθήνα",Text(repaired.RebuildArtwork([1]).Save()));
        Assert.Throws<OperationCanceledException>(()=>edited.WithFormAppearances(cancellation:new(true)));
        Assert.Throws<NotSupportedException>(()=>Sample().WithFormAppearances());
    }

    [Fact]
    public void Repair_adds_only_the_missing_button_state_and_preserves_rollover_and_down()
    {
        var doc=PdfDocument.Open(CompositionFixtures.PartialButton());
        var bytes=doc.WithFormAppearances().Save();
        var raw=Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Off ",raw);
        Assert.Contains("/AS /Done",raw);
        Assert.Contains("/R ",raw);
        Assert.Contains("/D ",raw);
        Assert.Contains("1 0 0 rg 2 2 16 16 re f",Encoding.Latin1.GetString(doc.CopyForViewing().Save()));
        Assert.Equal(bytes,PdfDocument.Open(bytes).WithFormAppearances().Save());
    }

    [Fact]
    public void Existing_custom_appearances_survive_unless_regeneration_is_requested()
    {
        var doc=Sample();
        doc.AddTextField(0,"name",new(10,20,110,24),"Existing");
        doc.AddCheckBox(0,"box",new(130,20,24,24),true);
        var preserved=doc.WithFormAppearances();
        Assert.Contains("/DnField 12 Tf",Encoding.Latin1.GetString(preserved.Save()));
        var replaced=preserved.WithFormAppearances(regenerate:true);
        Assert.Contains("/DnWidget",Encoding.Latin1.GetString(replaced.Save()));
        Assert.Contains("Existing",Text(replaced.CopyForViewing().Save()));
        Assert.Contains("/AS /Yes",Encoding.Latin1.GetString(replaced.Save()));
    }
}
