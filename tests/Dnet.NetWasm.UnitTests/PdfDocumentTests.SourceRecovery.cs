using System.Text;
using System.Text.Json;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Recovered_glyph_ids_preserve_embedded_bold_ink_and_edits_replace_only_the_target_word()
    {
        var regular=Face("Regular");
        var input=PdfDocument.FlowText("AVATAR Original",Face("Bold"),26,340,120,18).Save();
        var source=new PdfPreview(input);
        input.AsSpan().Clear();
        var fallback=new PdfPreview(source.RebuildLayout(regular).Save());
        var recovered=new PdfPreview(source.RebuildWithSourceFonts(regular).Save());
        var original=source.Render(0,2).Pixels;
        Assert.False(original.SequenceEqual(fallback.Render(0,2).Pixels));
        Assert.True(original.SequenceEqual(recovered.Render(0,2).Pixels));
        var words=Assert.Single(recovered.LayoutBlocks).Words;
        Assert.Equal(["AVATAR","Original"],words.Select(w=>w.Text));
        Assert.All(words,w=>Assert.Contains("Bold",w.Style!.Font));
        var updated=source.RebuildWithSourceFonts(regular,replacements:new Dictionary<(int,int),string>{{(0,1),"After"}}).Save();
        var changed=Assert.Single(new PdfPreview(updated).LayoutBlocks).Words;
        Assert.Equal(["AVATAR","After"],changed.Select(w=>w.Text));
        Assert.Contains("Bold",changed[0].Style!.Font);
        Assert.DoesNotContain("Bold",changed[1].Style!.Font);
        Assert.DoesNotContain("Original",Text(updated));
    }

    [Fact]
    public void External_script_calculations_are_opt_in_and_replay_only_frozen_values()
    {
        const string js="this.rawValue = [qty.rawValue, price.rawValue].map(Number).reduce((a,b) => a*b);";
        byte[] source=ScriptForm(js);
        Assert.Throws<NotSupportedException>(()=>PdfDocument.OpenXdpSession(source));
        var values=new Dictionary<string,string>{{"order[0].qty[0]","8"}};
        var job=PdfDocument.BeginXdpScripts(source,values);
        values.Clear();
        source.AsSpan().Clear();
        using var request=JsonDocument.Parse(job.Pending!);
        var root=request.RootElement;
        Assert.Equal(js,root.GetProperty("source").GetString());
        Assert.Equal("order[0].total[0]",root.GetProperty("target").GetString());
        Assert.Equal("8",root.GetProperty("fields").GetProperty("order[0].qty[0]").GetString());
        Assert.Throws<InvalidOperationException>(()=>job.Result);
        Assert.Throws<InvalidOperationException>(()=>job.SaveDynamic());
        Assert.Throws<ArgumentException>(()=>job.Require("order[0].qty[0]"));
        Assert.Throws<ArgumentException>(()=>job.Accept(new string('x',4097)));
        job.Accept("100");
        Assert.Null(job.Pending);
        Assert.Throws<InvalidOperationException>(()=>job.Accept("42"));
        var view=job.Result;
        var bytes=view.Document.Save();
        Assert.DoesNotContain("/XFA",Encoding.Latin1.GetString(bytes));
        var metadata=DocumentConverter.Convert(bytes,"static.pdf").Metadata;
        Assert.Equal("21",metadata["form."+view.FieldNames["order[0].vat[0]"]]);
        var reopened=PdfDocument.Open(job.SaveDynamic()).BeginXfaScripts();
        using var next=JsonDocument.Parse(reopened.Pending!);
        Assert.Equal("8",next.RootElement.GetProperty("fields").GetProperty("order[0].qty[0]").GetString());
    }

    [Fact]
    public void External_javascript_cannot_resolve_a_cycle_through_formcalc()
    {
        var job=PdfDocument.BeginXdpScripts(ScriptForm("this.rawValue = Number(vat.rawValue);"));
        Assert.Throws<ArgumentException>(()=>job.Require("order[0].total[0]"));
        Assert.Throws<NotSupportedException>(()=>job.Require("order[0].vat[0]"));
        Assert.Null(job.Pending);
        Assert.Throws<InvalidOperationException>(()=>job.Result);
    }

    [Theory]
    [InlineData("1",true)]
    [InlineData("0",false)]
    public void Script_events_run_in_order_and_failed_validation_cannot_export(string answer,bool valid)
    {
        var job=PdfDocument.BeginXdpScripts("""
            <xdp><template><subform layout="tb">
              <field name="name">
                <event activity="change"><script contentType="application/javascript">this.rawValue = this.rawValue.trim();</script></event>
                <validate><script contentType="application/javascript">return /^[A-Z]+$/.test(this.rawValue);</script></validate>
              </field>
            </subform></template><datasets><data><name>Test</name></data></datasets></xdp>
            """u8,new Dictionary<string,string>{{"name[0]"," ABC "}});
        using var first=JsonDocument.Parse(job.Pending!);
        Assert.Equal("change",first.RootElement.GetProperty("activity").GetString());
        job.Accept("ABC");
        using var second=JsonDocument.Parse(job.Pending!);
        Assert.Equal("validate",second.RootElement.GetProperty("activity").GetString());
        Assert.Equal("ABC",second.RootElement.GetProperty("fields").GetProperty("name[0]").GetString());
        if (valid)
        {
            job.Accept(answer);
            Assert.Null(job.Pending);
            Assert.NotEmpty(job.SaveDynamic());
        }
        else
        {
            Assert.Throws<NotSupportedException>(()=>job.Accept(answer));
            Assert.Throws<InvalidOperationException>(()=>job.SaveDynamic());
        }
    }
}
