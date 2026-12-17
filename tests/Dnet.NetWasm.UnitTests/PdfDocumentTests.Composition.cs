using System.Text;
using System.Text.Json;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void AcroForm_actions_follow_calculation_order_and_separate_display_from_storage()
    {
        var doc=PdfDocument.Open(CompositionFixtures.OrderForm());
        var edits=new Dictionary<string,string>{{"qty"," 10 "}};
        var job=doc.BeginAcroFormScripts(edits);
        edits.Clear();
        Assert.Throws<InvalidOperationException>(()=>job.Result);
        void Step(string name,string activity,string value,string? dependency=null,string? expected=null)
        {
            using var request=JsonDocument.Parse(job.Pending!);
            var action=request.RootElement;
            Assert.Equal("AcroForm",action.GetProperty("model").GetString());
            Assert.Equal(name,action.GetProperty("target").GetString());
            Assert.Equal(activity,action.GetProperty("activity").GetString());
            if (dependency!=null)
                Assert.Equal(expected,action.GetProperty("fields").GetProperty(dependency).GetString());
            job.Accept(value);
        }
        Step("qty","Keystroke","10","qty"," 10 ");
        Step("qty","Validate","10","qty","10");
        Step("net","Calculate","1255");
        Step("invoice","Calculate","1506.00","net","1255");
        Step("invoice","Format","$1,506.00","invoice","1506.00");
        Assert.Null(job.Pending);
        var bytes=job.Result.Save();
        string pdf=Encoding.Latin1.GetString(bytes);
        Assert.DoesNotContain("/JavaScript",pdf);
        Assert.DoesNotContain("/AA ",pdf);
        Assert.Contains(Convert.ToHexString("$1,506.00"u8),pdf);
        var fields=DocumentConverter.Convert(bytes,"invoice.pdf").Metadata;
        Assert.Equal("1506.00",fields["form.invoice"]);
        Assert.Equal("1255",fields["form.net"]);
        Assert.Equal("2",DocumentConverter.Convert(doc.Save(),"original.pdf").Metadata["form.qty"]);
        Assert.Throws<InvalidOperationException>(()=>job.Accept("extra"));
    }

    [Theory]
    [InlineData("/Ff 8192")]
    [InlineData("/Ff 1048576")]
    [InlineData("/AA << /C << /S /URI /URI (https://example.invalid/) >> >>")]
    [InlineData("/AA << /C << /S /JavaScript /JS (return 1) /Next 8 0 R >> >>")]
    public void Unsupported_fields_and_action_chains_fail_before_the_first_request(string attributes)
    {
        var doc=PdfDocument.Open(CompositionFixtures.OrderForm(attributes));
        Assert.Throws<NotSupportedException>(()=>doc.BeginAcroFormScripts());
    }

    [Fact]
    public void Rejected_commit_cannot_publish_or_resume_and_does_not_change_the_source()
    {
        var doc=PdfDocument.Open(CompositionFixtures.OrderForm());
        byte[] before=doc.Save();
        var job=doc.BeginAcroFormScripts(new Dictionary<string,string>{{"qty","100"}});
        job.Accept("100");
        Assert.Throws<InvalidOperationException>(()=>job.Accept("100",false));
        Assert.Null(job.Pending);
        Assert.Throws<InvalidOperationException>(()=>job.Accept("1"));
        Assert.Throws<InvalidOperationException>(()=>job.Result);
        Assert.Throws<ArgumentException>(()=>doc.BeginAcroFormScripts(new Dictionary<string,string>{{"invoice","1"}}));
        Assert.Equal(before,doc.Save());
    }

    [Fact]
    public void Native_reconstruction_keeps_interleaved_ink_masks_gradients_and_stroked_text()
    {
        var source=new PdfPreview(CompositionFixtures.Layers());
        var font=Face("Regular");
        Assert.Throws<NotSupportedException>(()=>source.RebuildWithSourceFonts(font));
        var index=source.LayoutBlocks.ToList().FindIndex(b=>b.Text.Contains("BEHIND",StringComparison.Ordinal));
        var copy=source.RebuildComposition(font,replacements:new Dictionary<(int,int),string>{{(index,0),"REVISED"}});
        var bytes=copy.Save();
        string pdf=Encoding.Latin1.GetString(bytes);
        foreach (var token in new[]{"/SMask","/Transparency","/Multiply","/ShadingType 2","/K true","2 Tr"})
            Assert.Contains(token,pdf);
        Assert.DoesNotContain("/Subtype /Image",pdf);
        var preview=new PdfPreview(bytes);
        var words=preview.LayoutBlocks.SelectMany(b=>b.Words).ToArray();
        Assert.Contains(words,w=>w.Text=="REVISED");
        Assert.DoesNotContain(words,w=>w.Text=="BEHIND");
        Assert.Contains(words,w=>w.Text=="Outline" && w.RenderingMode==2 && w.Stroke is { Opacity: .8 });
        var pixels=preview.Render(0).Pixels;
        Assert.Equal(new byte[]{255,0,0},pixels.Slice((40*300+60)*4,3).ToArray());
        Assert.Equal(new byte[]{0,0,255},pixels.Slice((150*300+20)*4,3).ToArray());
        Assert.Throws<OperationCanceledException>(()=>source.RebuildComposition(font,cancellation:new(true)));
    }

    [Fact]
    public void Vertical_edits_keep_per_code_origins_and_reject_a_different_cell_count()
    {
        var preview=new PdfPreview(CompositionFixtures.Vertical());
        var font=Face("Regular");
        var source=Assert.Single(Assert.Single(preview.LayoutBlocks).Words);
        Assert.Equal(2,source.VerticalCells.Count);
        var edits=new Dictionary<(int,int),string>{{(0,0),"XY"}};
        var bytes=preview.RebuildComposition(font,replacements:edits).Save();
        var words=new PdfPreview(bytes).LayoutBlocks.SelectMany(b=>b.Words).OrderBy(w=>w.Box.Top).ToArray();
        Assert.Equal(["X","Y"],words.Select(w=>w.Text));
        Assert.Equal(18,words[1].Box.Top-words[0].Box.Top,4);
        edits[(0,0)]="XYZ";
        Assert.Throws<NotSupportedException>(()=>preview.RebuildComposition(font,replacements:edits));
    }

    [Fact]
    public void Tile_holes_mesh_ink_and_transformed_image_opacity_survive_reopening()
    {
        var source=new PdfPreview(CompositionFixtures.Patterns());
        var rebuilt=source.RebuildComposition(Face("Regular")).Save();
        string pdf=Encoding.Latin1.GetString(rebuilt);
        Assert.Contains("/PatternType 1",pdf);
        Assert.Contains("/ShadingType 4",pdf);
        Assert.Contains("/SMask",pdf);
        var expected=source.Render(0);
        var actual=new PdfPreview(rebuilt).Render(0);
        foreach (var (x,y) in new[]{(5,5),(15,5),(102,3),(107,7),(20,100),(55,100),(245,20),(245,60)})
        {
            int at=((180-y)*300+x)*4;
            for (int c=0;c<3;c++)
                Assert.InRange(Math.Abs(expected.Pixels[at+c]-actual.Pixels[at+c]),0,2);
        }
    }
}
