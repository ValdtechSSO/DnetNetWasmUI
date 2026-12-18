using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    private static byte[] ScriptForm(string calculation) => Encoding.UTF8.GetBytes($"""
        <xdp><template><subform name="order" layout="tb">
          <field name="qty"/><field name="price"/><field name="discount"/>
          <field name="total"><calculate><script contentType="application/javascript"><![CDATA[{calculation}]]></script></calculate></field>
          <field name="vat"><calculate><script>total * 0.21</script></calculate></field>
        </subform></template><datasets><data><order><qty>4</qty><price>12.50</price><discount>5</discount>
        <total>0</total><vat>0</vat></order></data></datasets></xdp>
        """);

    private static string Field(PdfXfaSession session,string name)
    {
        var view=session.Current;
        var key=view.FieldNames["order[0]."+name+"[0]"];
        return DocumentConverter.Convert(view.Document.Save(),"order.pdf").Metadata["form."+key];
    }

    [Fact]
    public void Javascript_locals_branches_and_currency_formatting_recalculate_on_dataset_update()
    {
        var session=PdfDocument.OpenXdpSession(ScriptForm("""
            const n = Number(this.parent.qty.rawValue);
            let amount = n * Number(price.rawValue);
            if (n >= 5 && amount > 50) {
                amount -= Number(discount.rawValue);
            } else { amount = Math.max(0, amount); }
            this.rawValue = amount.toFixed(2);
            """));
        Assert.Equal("50.00",Field(session,"total"));
        session.Apply(new Dictionary<string,string>{{"order[0].qty[0]","6"}});
        Assert.Equal("70.00",Field(session,"total"));
        Assert.Equal("14.7",Field(session,"vat"));
        var live=PdfDocument.Open(session.SaveDynamic()).OpenXfaSession();
        Assert.Equal("70.00",Field(live,"total"));
        Assert.Equal("14.7",Field(live,"vat"));
    }

    [Fact]
    public void Javascript_helpers_use_isolated_parameters_and_shared_field_values()
    {
        var session=PdfDocument.OpenXdpSession(ScriptForm("""
            function decimal(s) { return Number(s.replace(',', '.')); }
            function amount(n,p) { return n * decimal(p); }
            const n = 1;
            this.rawValue = (amount(Number(qty.rawValue), price.rawValue) + amount(n,'1,50')).toFixed(2);
            """));
        Assert.Equal("51.50",Field(session,"total"));
        session.Apply(new Dictionary<string,string>{{"order[0].qty[0]","6"}});
        Assert.Equal("76.50",Field(PdfDocument.Open(session.SaveDynamic()).OpenXfaSession(),"total"));
    }

    [Theory]
    [InlineData("2.5",0,"3")]
    [InlineData("-2.5",0,"-3")]
    [InlineData("1.125",2,"1.13")]
    [InlineData("2.55",1,"2.5")]
    public void Javascript_fixed_precision_uses_the_binary_input_and_rounds_exact_ties_up(string value,int digits,string expected)
    {
        var session=PdfDocument.OpenXdpSession(ScriptForm($"let x = {value}; this.rawValue = x.toFixed({digits});"));
        Assert.Equal(expected,Field(session,"total"));
    }

    [Fact]
    public void Javascript_sums_indexed_rows_with_bounded_iteration()
    {
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
              <field name="total"><calculate><script contentType="application/javascript"><![CDATA[
                const rows = xfa.resolveNodes("order.row[*].qty");
                var total = 0;
                for (let i = 0; i < rows.length; i++) { total += Number(rows.item(i).rawValue); }
                this.rawValue = Math.round(total * 100) / 100;
              ]]></script></calculate></field>
            </subform></template><datasets><data><order><row><qty>3</qty></row><row><qty>7</qty></row>
            </order></data></datasets></xdp>
            """u8);
        Assert.Equal("10",Field(session,"total"));
        session.Apply(new Dictionary<string,string>{{"order[0].row[1].qty[0]","15"}});
        Assert.Equal("18",Field(session,"total"));
    }

    [Fact]
    public void Javascript_resolves_a_single_indexed_node_and_recalculates_string_expressions()
    {
        var session=PdfDocument.OpenXdpSession(ScriptForm("""
            const raw = xfa.resolveNode("order[0].price[0]").rawValue;
            const qty = xfa.resolveNode("qty").rawValue;
            const fraction = raw.slice(-2);
            if (raw.includes(".") && fraction.startsWith("5") && fraction.endsWith("0")) {
                this.rawValue = Number(qty) * Number(raw.substring(0,raw.indexOf(".")));
            } else { this.rawValue = Math.trunc(Math.sqrt(17)); }
            """));
        Assert.Equal("48",Field(session,"total"));
        session.Apply(new Dictionary<string,string>{{"order[0].price[0]","13.00"}});
        Assert.Equal("4",Field(PdfDocument.Open(session.SaveDynamic()).OpenXfaSession(),"total"));
    }

    [Theory]
    [InlineData("this.rawValue = xfa.resolveNode('order[*].qty').rawValue;")]
    [InlineData("this.rawValue = xfa.resolveNode('order[0].total').rawValue;")]
    [InlineData("function loop(x){return loop(x);} this.rawValue=loop(1);")]
    [InlineData("function bad(x){return app.alert(x);} this.rawValue=1;")]
    [InlineData("function f(x,x){return x;} this.rawValue=f(1,2);")]
    [InlineData("function f(x){return x;} this.rawValue=f(1,2);")]
    [InlineData("function f(x){return x; this.rawValue=0;} this.rawValue=f(1);")]
    [InlineData("while(true) {}")]
    [InlineData("this.rawValue = 2; app.alert(1);")]
    [InlineData("const x = globalThis; this.rawValue = x;")]
    [InlineData("for (let i=0;i<1000000000;i++) { this.rawValue = i; }")]
    [InlineData("let x = 'xx'; for (let i=0;i<50;i++) { x += x; } this.rawValue=x;")]
    [InlineData("const a = 1; a = 3; this.rawValue = a;")]
    [InlineData("this.rawValue = xfa.resolveNodes('order.total').item(0).rawValue;")]
    public void Unregistered_unsafe_cyclic_and_excessive_javascript_is_rejected(string script) =>
        Assert.Throws<NotSupportedException>(()=>PdfDocument.OpenXdpSession(ScriptForm(script)));

    [Fact]
    public void Application_handlers_require_matching_source_and_survive_dynamic_save()
    {
        const string script="this.rawValue = clientRate(qty.rawValue);";
        Assert.Throws<NotSupportedException>(()=>PdfDocument.OpenXdpSession(ScriptForm(script)));
        var handlers=new Dictionary<string,Func<string,Func<string,string>,string>>
        {
            [script]=(key,read)=>key=="order[0].total[0]" ? read("order[0].qty[0]")+"0" : throw new InvalidOperationException()
        };
        var options=new PdfXfaOptions { Calculations=handlers };
        var session=PdfDocument.OpenXdpSession(ScriptForm(script),options);
        Assert.Throws<NotSupportedException>(()=>PdfDocument.OpenXdpSession(ScriptForm(script+" app.alert(1);"),options));
        handlers.Clear();
        Assert.Equal("40",Field(session,"total"));
        session.Apply(new Dictionary<string,string>{{"order[0].qty[0]","3"}});
        Assert.Equal("30",Field(session,"total"));
        Assert.Contains("<total>30</total>",Encoding.UTF8.GetString(session.SaveDynamic()));
    }

    [Fact]
    public void Rebuild_keeps_word_positions_graphics_rotation_and_source_state()
    {
        var doc=Sample();
        doc.AddImage(0,new(145,20,80,40),1,1,[255,0,0]);
        doc.RotatePage(1,90);
        var original=doc.Save();
        var preview=new PdfPreview(original);
        int index=preview.LayoutBlocks.ToList().FindIndex(b=>b.Text.Contains("Informe"));
        Assert.True(index>=0);
        var word=preview.LayoutBlocks[index].Words[1];
        Assert.Equal("123",word.Text);
        var edits=new Dictionary<(int Block,int Word),string>{{(index,1),"456"}};
        var bytes=preview.RebuildLayout(Face("Regular"),replacements:edits).Save();
        Assert.Equal(original,doc.Save());
        Assert.Contains("123",Text(original));
        Assert.DoesNotContain("123",Text(bytes));
        Assert.Contains("Café",Text(bytes));
        var rebuilt=new PdfPreview(bytes);
        Assert.Equal(90,PdfDocument.Open(bytes).Page(1).Rotation);
        var old=Assert.Single(preview.FindWords("123"));
        var changed=Assert.Single(rebuilt.FindWords("456"));
        Assert.Equal(old.Top,changed.Top,4);
        Assert.Equal(old.Left,changed.Left,4);
        Assert.Equal(old.Right,changed.Right,4);
        var raster=rebuilt.Render(0);
        Assert.Equal(new byte[]{255,0,0},raster.Pixels.Slice(4*(160*raster.Width+160),3).ToArray());
        Assert.Throws<ArgumentException>(()=>preview.RebuildLayout(Face("Regular"),
            replacements:new Dictionary<(int,int),string>{{(index,20),"missing"}}));
    }

    [Fact]
    public void Recovered_table_geometry_remains_selectable_and_reflows_in_reading_order()
    {
        var doc=new PdfDocument();
        doc.AddPage(350,240);
        doc.AddText(0,"Quarter",15,205,20);
        for (int i=0;i<3;i++)
        {
            doc.AddText(0,new[]{"Item","Apples","Oranges"}[i],15,170-20*i);
            doc.AddText(0,new[]{"Total","42","13"}[i],190,170-20*i);
        }
        var preview=new PdfPreview(doc.Save());
        var table=Assert.Single(preview.LayoutBlocks,b=>b.Kind==BlockKind.Table);
        Assert.Equal("13",table.Rows[2][1]);
        var rebuilt=preview.RebuildLayout(Face("Regular"),Face("Bold")).Save();
        Assert.Equal("42",Assert.Single(new PdfPreview(rebuilt).LayoutBlocks,b=>b.Kind==BlockKind.Table).Rows[1][1]);
        Assert.Contains("/LiberationSans-Bold",Encoding.Latin1.GetString(rebuilt));
        var reflow=preview.ReflowLayout(Face("Regular"),Face("Bold"),new(130,100,10));
        string text=Text(reflow.Save());
        Assert.True(text.IndexOf("Apples",StringComparison.Ordinal)<text.IndexOf("Oranges",StringComparison.Ordinal));
        Assert.Contains("13",text);
        Assert.Contains("42",text);
        Assert.True(reflow.PageCount>1);
    }

    [Fact]
    public void Reflow_handles_new_text_in_existing_paragraphs_and_rejects_graphics_only_input()
    {
        var preview=new PdfPreview(Sample().Save());
        var copy=preview.ReflowLayout(Face("Regular"),options:new(125,115,10),
            replacements:new Dictionary<int,string>{{0,string.Concat(Enumerable.Repeat("Expanded paragraph ",12))}});
        Assert.True(copy.PageCount>2);
        Assert.Contains("Expanded",Text(copy.Save()));
        Assert.DoesNotContain("Informe",Text(copy.Save()));
        var blank=new PdfDocument();
        blank.AddPage(100,100);
        var graphic=new PdfPreview(blank.Save());
        Assert.Throws<NotSupportedException>(()=>graphic.ReflowLayout(Face("Regular")));
        Assert.Equal(1,graphic.RebuildLayout(Face("Regular")).PageCount);
    }

    [Fact]
    public void Recovery_traces_missing_symbols_and_preserves_their_original_unicode()
    {
        var font=Face("Regular");
        var original=PdfDocument.FlowText("X",font).Save();
        var mapped=Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(original)
            .Replace("<0058>","<A78F>").Replace("<FEFF0058>","<FEFFA78F>"));
        var preview=new PdfPreview(mapped);
        Assert.Equal("\uA78F",Assert.Single(preview.LayoutBlocks).Text);
        var fixedPage=preview.RebuildLayout(font).Save();
        var flowing=preview.ReflowLayout(font).Save();
        foreach (var bytes in new[]{fixedPage,flowing})
        {
            Assert.Contains("/Type3",Encoding.Latin1.GetString(bytes));
            Assert.Contains("\uA78F",Text(bytes));
            Assert.True(new PdfPreview(bytes).Render(0).Pixels.IndexOfAnyInRange((byte)0,(byte)140)>=0);
        }
    }
}
