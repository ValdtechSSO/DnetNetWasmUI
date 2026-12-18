using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    private static byte[] Face(string weight) => File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),
        "src/Dnet.Docling.Rendering/LiberationSans"+weight+".ttf"));

    [Fact]
    public void Live_xfa_recalculates_transactionally_and_roundtrips_bound_data()
    {
        var session = PdfDocument.OpenXdpSession("""
            <xdp><template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
              <field name="sum"><calculate><script>Sum($form.order.row[*].qty)</script></calculate></field>
            </subform></template>
            <datasets><data><order><row><qty>3</qty></row><row><qty>7</qty></row><sum>0</sum></order></data></datasets></xdp>
            """u8);
        const string first="order[0].row[0].qty[0]", second="order[0].row[1].qty[0]", total="order[0].sum[0]";
        static string Total(PdfXfaImport view) =>
            DocumentConverter.Convert(view.Document.Save(),"order.pdf").Metadata["form."+view.FieldNames[total]];
        Assert.Equal("10",Total(session.Current));
        session.Apply(new Dictionary<string,string>{{first,"11"}});
        var old = session.Current;
        Assert.Throws<ArgumentException>(()=>session.Apply(new Dictionary<string,string>{{second,"5"},{"unknown","1"}}));
        Assert.Same(old,session.Current);
        session.Apply(new Dictionary<string,string>{{second,"4"}});
        Assert.Equal("18",Total(old));
        Assert.Equal("15",Total(session.Current));
        var live=PdfDocument.Open(session.SaveDynamic()).OpenXfaSession();
        Assert.Equal("15",Total(live.Current));
        live.Apply(new Dictionary<string,string>{{first,"6"}});
        Assert.Equal("10",Total(live.Current));
        session.Reset();
        Assert.Equal("10",Total(session.Current));
    }

    [Fact]
    public void Xfa_wraps_appearance_and_preserves_choice_codes_and_alignment()
    {
        var view = PdfDocument.ImportXdp("""
            <xdp><template><subform name="main" layout="tb">
              <field name="notes" w="90pt"><ui><textEdit multiLine="1"/></ui><para hAlign="right"/>
                <value><text>First&#10;Second&#10;Third</text></value></field>
              <field name="empty"><ui><choiceList/></ui><items><text>West</text><text>East</text></items>
                <items save="1"><text>W</text><text>E</text></items></field>
            </subform></template></xdp>
            """u8);
        var bytes=view.Document.Save();
        string file=Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Q 2",file);
        foreach (string line in new[]{"First","Second","Third"})
            Assert.Contains("<"+Convert.ToHexString(Encoding.ASCII.GetBytes(line))+"> Tj",file);
        Assert.Equal(2,view.FieldNames.Count);
        Assert.Equal(2,PdfDocument.Open(bytes).AnnotationCount(0));
    }

    [Fact]
    public void Mixed_fonts_marks_and_columns_keep_lines_in_reading_order()
    {
        var doc=PdfDocument.FlowRichText([Face("Regular"),Face("Bold")],[
            new([new("Total ",1,14),new("q\u0301 שלום 17",0,10)],KeepWithNext:true),
            new([new("alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi")],
                PdfAlignment.Justify)],new(290,95,10,2,10));
        byte[] bytes=doc.Save();
        string file=Encoding.Latin1.GetString(bytes);
        Assert.Contains("/LiberationSans-Bold",file);
        Assert.Contains("/LiberationSans ",file);
        Assert.Contains("q\u0301 שלום 17",Text(bytes));
        Assert.Contains("omicron",Text(bytes));
        Assert.Equal(1,doc.PageCount);
        var page=new PdfPreview(bytes).Render(0);
        int left=0,right=0,gutter=0;
        for (int y=0;y<page.Height;y++)
            for (int x=0;x<page.Width;x++)
                if (page.Pixels[4*(y*page.Width+x)]<150)
                {
                    if (x<140) left++;
                    else if (x>=150) right++;
                    else gutter++;
                }
        Assert.True(left>50 && right>50,$"Left {left}, right {right}");
        Assert.Equal(0,gutter);
    }

    [Fact]
    public void Heading_moves_to_next_page_and_unsupported_clusters_fail_explicitly()
    {
        var font=Face("Regular");
        var doc=PdfDocument.FlowRichText([font],[
            new([new("One\nTwo\nThree")]),
            new([new("Heading")],KeepWithNext:true),
            new([new("First\nSecond")])],new(170,90,10));
        Assert.Equal(2,doc.PageCount);
        Assert.DoesNotContain("Heading",Text(doc.Extract(0).Save()));
        Assert.Contains("Heading",Text(doc.Extract(1).Save()));
        Assert.Contains("Second",Text(doc.Extract(1).Save()));
        Assert.Throws<NotSupportedException>(()=>PdfDocument.FlowRichText([font],[new([new("🪐")])]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>PdfDocument.FlowRichText([font],[new([new("x")])],new(100,100,20,3,40)));
    }

    [Fact]
    public void Press_artwork_rejects_conflicting_spot_definitions_invalid_inks_and_bad_profiles()
    {
        var press=new PdfPressDocument();
        press.AddPage(300,200);
        press.FillRectangle(0,new(12,10,50,12),new(0,.8,.2,0),"Orange",.75,overprint:true);
        Assert.Throws<ArgumentException>(()=>press.FillRectangle(0,new(0,0,20,20),new(1,0,0,0),"Orange"));
        Assert.Throws<ArgumentException>(()=>press.FillRectangle(0,new(0,0,20,20),new(),"All"));
        Assert.Throws<ArgumentOutOfRangeException>(()=>press.FillRectangle(0,new(0,0,20,20),new(1,2,0,0)));
        Assert.Throws<ArgumentOutOfRangeException>(()=>press.FillRectangle(0,new(0,0,20,20),new(),opacity:double.NaN));
        Assert.Throws<ArgumentException>(()=>press.Save("Test","CMYK",[1]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>press.Save("Test","CMYK",[],100));
        Assert.Contains(new PdfFinding("print-output-intent"),Sample().InspectPrint());
        Assert.Contains(new PdfFinding("print-boxes",0),Sample().InspectPrint());
    }

    [Fact]
    public void Press_document_keeps_text_ink_and_transparency_live_and_detects_a_damaged_profile()
    {
        var press=PdfPressDocument.FlowRichText([Face("Regular")],[new([new("Press 42")])]);
        press.FillPolygon(0,[(10,10),(40,80),(55,12)],new(0,.8,.2,0),"Orange",.75,true,.65);
        press.AddImage(0,new(10,12,10,10),1,1,[0,0,0,255]);
        // Synthetic reverse LUT for exercising the writer. Production uses an actual press profile.
        var table=new byte[1872];
        "mft1"u8.CopyTo(table);
        table[8]=3;
        table[9]=4;
        table[10]=2;
        var profile=ImagePrecision.LabProfiles.Profile(0x434D594B,(0x42324130,table));
        var bytes=press.Save("Proof & review","Test",profile,9);
        string file=Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-1.6",file);
        foreach (var token in new[]{"/Separation","/Orange","/OPM 1","/ca 0.65","/FontFile2","/DeviceCMYK"})
            Assert.Contains(token,file);
        Assert.Contains("Press 42",Text(bytes));
        Assert.Empty(PdfDocument.Open(bytes).InspectPrint());
        var damaged=bytes.ToArray();
        int rendition=damaged.AsSpan().IndexOf("xmpMM:RenditionClass="u8);
        Assert.True(rendition>0);
        damaged[rendition+6]=(byte)'Z';
        Assert.Contains(new PdfFinding("print-xmp"),PdfDocument.Open(damaged).InspectPrint());
        int offset=bytes.AsSpan().IndexOf(profile);
        Assert.True(offset>0);
        bytes[offset+36]=0;
        Assert.Contains(new PdfFinding("print-output-intent"),PdfDocument.Open(bytes).InspectPrint());
        Assert.Empty(PdfDocument.Open(press.Save("Next","Test",profile)).InspectPrint());
    }

    [Fact]
    public void Separate_xfa_packets_rebind_rows_and_apply_only_local_expressions()
    {
        var template="""
            <template xmlns="http://www.xfa.org/schema/xfa-template/3.3/"><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
              <field name="total"><calculate><script>Sum($form.order.row[*].qty)</script></calculate></field>
              <field name="gross"><calculate><script contentType="application/javascript">
                this.rawValue = Number(total.rawValue) * 2;
              </script></calculate></field>
              <field name="label"><event activity="ready"><script contentType="application/x-javascript">
                this.presence = gross.rawValue >= 10 ? 'visible' : 'hidden';
              </script></event></field>
            </subform></template>
            """u8.ToArray();
        var session=PdfDocument.OpenXdpSession(template,
            "<datasets><data><order><row><qty>2</qty></row></order></data></datasets>"u8);
        Assert.Equal(3,session.Current.FieldNames.Count);
        session.Apply(new Dictionary<string,string>{{"order[0].row[0].qty[0]","6"}});
        Assert.Equal(4,session.Current.FieldNames.Count);
        var second=PdfDocument.OpenXdpSession(template,"""
            <datasets><data><order><row><qty>1</qty></row><row><qty>6</qty></row></order></data></datasets>
            """u8);
        var view=second.Current;
        Assert.Equal(5,view.FieldNames.Count);
        var bytes=view.Document.Save();
        Assert.Equal("14",DocumentConverter.Convert(bytes,"form.pdf").Metadata["form."+view.FieldNames["order[0].gross[0]"]]);
        Assert.DoesNotContain("rawValue",Encoding.Latin1.GetString(bytes));
        Assert.Throws<NotSupportedException>(()=>PdfDocument.OpenXdpSession("""
            <xdp><template><subform layout="tb"><field name="a"/>
            <event activity="ready"><script contentType="application/javascript">this.rawValue = 2;</script></event>
            </subform></template></xdp>
            """u8));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.OpenXdpSession(template,"<!DOCTYPE datasets><datasets/>"u8));
    }

    [Fact]
    public void Long_xfa_notes_continue_across_pages_before_the_following_field()
    {
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform layout="tb"><pageSet><pageArea><medium short="200pt" long="140pt"/>
              <contentArea x="20pt" y="20pt" w="160pt" h="100pt"/></pageArea></pageSet>
              <field name="notes"><ui><textEdit multiLine="1"/></ui></field>
              <field name="end"><value><text>Finish</text></value></field>
            </subform></template></xdp>
            """u8);
        string value=string.Join("\n",Enumerable.Range(1,14).Select(i=>"Line"+i));
        session.Apply(new Dictionary<string,string>{{"notes[0]",value}});
        var view=session.Current;
        Assert.Equal(3,view.Document.PageCount);
        var pages=Enumerable.Range(0,3).Select(i=>Text(view.Document.Extract(i).Save())).ToArray();
        Assert.Contains("Line1",pages[0]);
        Assert.Contains("Line7",pages[1]);
        Assert.Contains("Line14",pages[2]);
        Assert.Equal(1,view.Document.AnnotationCount(2));
        session.Apply(new Dictionary<string,string>{{"notes[0]","Short"}});
        Assert.Equal(1,session.Current.Document.PageCount);
        Assert.Equal(2,session.Current.FieldNames.Count);
    }

    [Fact]
    public void Embedded_xfa_appearances_preserve_unicode_on_recalculation()
    {
        var font=Face("Regular");
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform layout="tb">
              <field name="notes" w="180pt"><ui><textEdit multiLine="1"/></ui>
                <caption placement="top"><value><text>Τίτλος</text></value></caption>
                <value><text>Αθήνα</text></value></field>
            </subform></template></xdp>
            """u8,new PdfXfaOptions(font));
        Array.Clear(font);
        const string text="שלום 17\nΑθήνα";
        session.Apply(new Dictionary<string,string>{{"notes[0]",text}});
        var view=session.Current;
        var bytes=view.Document.Save();
        string file=Encoding.Latin1.GetString(bytes);
        Assert.Contains("/FontFile2",file);
        Assert.Contains("/DnXfa",file);
        Assert.Contains("Τίτλος",Text(bytes));
        Assert.Equal(text,DocumentConverter.Convert(bytes,"notes.pdf").Metadata["form."+view.FieldNames["notes[0]"]]);
        Assert.Throws<NotSupportedException>(()=>session.Apply(new Dictionary<string,string>{{"notes[0]","🪐"}}));
        Assert.Same(view,session.Current);
    }

    [Fact]
    public void Pagination_avoids_a_single_last_line_and_keeps_a_short_body_with_its_heading()
    {
        var font=Face("Regular");
        var page=new PdfFlowOptions(150,90,10);
        var doc=PdfDocument.FlowRichText([font],[new([new("One\nTwo\nThree\nFour\nFive")])],page);
        Assert.Equal(2,doc.PageCount);
        Assert.DoesNotContain("Four",Text(doc.Extract(0).Save()));
        Assert.Contains("Four",Text(doc.Extract(1).Save()));
        var heading=PdfDocument.FlowRichText([font],[
            new([new("Previous")]),new([new("Heading")],KeepWithNext:true),new([new("One\nTwo\nThree")])],page);
        Assert.Equal(2,heading.PageCount);
        Assert.DoesNotContain("Heading",Text(heading.Extract(0).Save()));
        Assert.Contains("Heading",Text(heading.Extract(1).Save()));
        Assert.Contains("Three",Text(heading.Extract(1).Save()));
    }
}
