using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dnet.Docling;
using Dnet.Pdf;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Theory]
    [InlineData("renewal")]
    [InlineData("pss")]
    public void Pades_strict_check_withholds_noncanonical_legacy_evidence_before_external_review(string name)
    {
        var prefix=Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus","signed-"+name);
        var pdf=File.ReadAllBytes(prefix+".pdf");
        var root=File.ReadAllBytes(prefix+"-root.der");
        using var ca=X509CertificateLoader.LoadCertificate(root);
        var policy=new PdfArchivePolicy([new(root,DateTimeOffset.MinValue,DateTimeOffset.MaxValue)]);
        var check=PdfDocument.ValidatePadesLta(pdf,"approval",policy,_=>throw new InvalidOperationException(),
            new DateTimeOffset(ca.NotBefore).AddDays(1));
        Assert.Equal("evidence-verified",check.Archive.Status);
        Assert.False(check.Passed);
        Assert.Equal("timestamp-certificate-order",check.Issue);
        Assert.Null(check.ReportSha256);
    }

    [Theory]
    [InlineData("")]
    [InlineData("columnWidths='-1 75pt'")]
    public void Xfa_auto_grid_measures_edited_instances_and_grows_adjacent_cells(string widths)
    {
        var session=PdfDocument.OpenXdpSession(System.Text.Encoding.UTF8.GetBytes($"""
            <xdp><template><subform name="items" layout="table" {widths}>
              <subform name="row" layout="row"><occur min="0" max="-1"/>
                <field name="name"/><field name="note" w="75pt"><ui><textEdit multiLine="1"/></ui></field>
              </subform>
            </subform></template>
            <datasets><data><items><row><name>A</name><note>One</note></row>
              <row><name>B</name><note>Two</note></row></items></data></datasets></xdp>
            """));
        static string Raw(PdfXfaImport view)=>System.Text.Encoding.Latin1.GetString(view.Document.Save());
        Assert.Contains("/Rect [24 746 40 768 ]",Raw(session.Current));
        session.Apply(new Dictionary<string,string>
        {
            ["items[0].row[1].name[0]"]="A much wider value",
            ["items[0].row[0].note[0]"]="One\nTwo\nThree"
        });
        var pdf=Raw(session.Current);
        Assert.DoesNotContain("/Rect [24 746 40 768 ]",pdf);
        var boxes=System.Text.RegularExpressions.Regex.Matches(pdf,@"/Rect \[24 (\d+) ([0-9.]+) (\d+) \]");
        Assert.Equal(2,boxes.Count);
        Assert.Equal("719",boxes[0].Groups[1].Value);
        Assert.Equal("719",boxes[1].Groups[3].Value);
        Assert.Equal(boxes[0].Groups[2].Value,boxes[1].Groups[2].Value);
        Assert.True(double.Parse(boxes[0].Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture)>90);
    }

    [Fact]
    public void Xfa_table_flows_long_parallel_cells_and_preserves_the_next_row()
    {
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform name="table" layout="table" columnWidths="30pt 80pt 80pt">
              <pageSet><pageArea><medium short="240pt" long="140pt"/>
                <contentArea x="20pt" y="20pt" w="200pt" h="100pt"/></pageArea></pageSet>
              <subform name="row" layout="row">
                <field name="id"/><field name="a"><ui><textEdit multiLine="1"/></ui></field>
                <field name="b"><ui><textEdit multiLine="1"/></ui></field>
              </subform>
              <subform name="last" layout="row"><field name="end" colSpan="-1"><value><text>Finish</text></value></field></subform>
            </subform></template><datasets><data><table><row><id>42</id><a>A</a><b>B</b></row></table></data></datasets></xdp>
            """u8);
        static string Lines(string prefix,int count)=>string.Join("\n",Enumerable.Range(1,count).Select(i=>prefix+i));
        session.Apply(new Dictionary<string,string>
            {{"table[0].row[0].a[0]",Lines("Left",14)},{"table[0].row[0].b[0]",Lines("Right",8)}});
        var doc=session.Current.Document;
        Assert.Equal(3,doc.PageCount);
        var pages=Enumerable.Range(0,3).Select(i=>Text(doc.Extract(i).Save())).ToArray();
        Assert.Contains("Left6",pages[0]);
        Assert.Contains("Right7",pages[1]);
        Assert.Contains("Left14",pages[2]);
        Assert.DoesNotContain("Right",pages[2]);
        // Page extraction reads static fragments. The following field remains an interactive widget.
        string end=session.Current.FieldNames["table[0].last[0].end[0]"];
        Assert.Equal("Finish",DocumentConverter.Convert(doc.Save(),"table.pdf").Metadata["form."+end]);
        Assert.Contains("/Rect [20 64 210 86 ]",System.Text.Encoding.Latin1.GetString(doc.Save()));
        Assert.Equal(1,doc.AnnotationCount(0));
        Assert.Equal(1,doc.AnnotationCount(2));
        Assert.Contains("Left14",System.Text.Encoding.Latin1.GetString(session.SaveDynamic()));
        session.Apply(new Dictionary<string,string>{{"table[0].row[0].a[0]","A"},{"table[0].row[0].b[0]","B"}});
        Assert.Equal(1,session.Current.Document.PageCount);
        Assert.Equal(4,session.Current.FieldNames.Count);
    }

    [Theory]
    [InlineData("row",20,110)]
    [InlineData("rl-row",120,20)]
    public void Xfa_parallel_nested_subforms_paginate_repeats_and_reflow_edits(string direction,int left,int right)
    {
        var session=PdfDocument.OpenXdpSession(System.Text.Encoding.UTF8.GetBytes($"""
            <xdp><template><subform name="book" layout="table" columnWidths="90pt 100pt">
              <pageSet><pageArea><medium short="240pt" long="140pt"/>
                <contentArea x="20pt" y="20pt" w="190pt" h="100pt"/></pageArea></pageSet>
              <subform name="header" layout="row"><field name="title" colSpan="-1" h="30pt"/></subform>
              <subform name="row" layout="{direction}">
                <subform name="items" layout="tb">
                  <subform name="line" layout="tb"><occur min="0" max="-1"/><field name="id" h="30pt"/></subform>
                </subform>
                <subform name="detail" layout="tb">
                  <field name="note"><ui><textEdit multiLine="1"/></ui></field>
                  <field name="ref" h="18pt"/>
                </subform>
              </subform>
              <subform name="last" layout="row"><field name="end" colSpan="-1" h="22pt"/></subform>
            </subform></template><datasets><data><book><row><items>
              <line><id>1</id></line><line><id>2</id></line><line><id>3</id></line><line><id>4</id></line>
            </items><detail><note>Initial</note><ref>keep</ref></detail></row></book></data></datasets></xdp>
            """));
        var doc=session.Current.Document;
        Assert.Equal(3,doc.PageCount);
        Assert.Equal(1,doc.AnnotationCount(0));
        Assert.Equal(5,doc.AnnotationCount(1));
        Assert.Equal(2,doc.AnnotationCount(2));
        string raw=System.Text.Encoding.Latin1.GetString(doc.Save());
        Assert.Contains($"/Rect [{left} 90 {left+90} 120 ]",raw);
        Assert.Contains($"/Rect [{right} 98 {right+100} 120 ]",raw);
        Assert.Contains("/Rect [20 68 210 90 ]",raw);
        const string note="book[0].row[0].detail[0].note[0]";
        const string id="book[0].row[0].items[0].line[3].id[0]";
        session.Apply(new Dictionary<string,string>{{note,string.Join("\n",Enumerable.Range(1,14).Select(i=>"Part"+i))},{id,"edited"}});
        doc=session.Current.Document;
        Assert.Equal(4,doc.PageCount);
        Assert.Contains("Part14",Text(doc.Extract(3).Save()));
        Assert.Equal(2,doc.AnnotationCount(3));
        Assert.Contains("/Rect [20 46 210 68 ]",System.Text.Encoding.Latin1.GetString(doc.Save()));
        var reopened=PdfDocument.Open(session.SaveDynamic()).ConvertXfa();
        Assert.Equal(4,reopened.Document.PageCount);
        Assert.Equal("edited",DocumentConverter.Convert(reopened.Document.Save(),"nested.pdf").Metadata["form."+reopened.FieldNames[id]]);
        session.Apply(new Dictionary<string,string>{{note,"short"}});
        Assert.Equal(3,session.Current.Document.PageCount);
        Assert.Equal(8,session.Current.FieldNames.Count);
    }

    [Fact]
    public void Xfa_automatic_nested_columns_keep_each_repeated_group_together()
    {
        var view=PdfDocument.ImportXdp("""
            <xdp><template><subform name="form" layout="table">
              <pageSet><pageArea><medium short="200pt" long="120pt"/>
                <contentArea x="20pt" y="20pt" w="160pt" h="80pt"/></pageArea></pageSet>
              <subform name="row" layout="row">
                <subform name="group" layout="tb"><occur min="2" max="2"/><keep intact="contentArea"/>
                  <field name="id" h="30pt"/><field name="info" h="30pt"/>
                </subform>
                <subform name="right" layout="tb"><field name="ref"/></subform>
              </subform>
            </subform></template><datasets><data/></datasets></xdp>
            """u8);
        Assert.Equal(2,view.Document.PageCount);
        Assert.Equal(3,view.Document.AnnotationCount(0));
        Assert.Equal(2,view.Document.AnnotationCount(1));
        string raw=System.Text.Encoding.Latin1.GetString(view.Document.Save());
        Assert.Contains("/Rect [100 78 180 100 ]",raw);
        Assert.Equal(2,raw.Split("/Rect [20 40 100 70 ]").Length-1);
        Assert.Contains("form[0].row[0].group[1].info[0]",view.FieldNames.Keys);
    }

    [Fact]
    public void Xfa_nested_table_moves_as_one_row_and_respects_intact_constraints()
    {
        static PdfXfaImport Import(string keep)=>PdfDocument.ImportXdp(System.Text.Encoding.UTF8.GetBytes($"""
            <xdp><template><subform name="sheet" layout="table" columnWidths="100pt 60pt">
              <pageSet><pageArea><medium short="200pt" long="120pt"/>
                <contentArea x="20pt" y="20pt" w="160pt" h="80pt"/></pageArea></pageSet>
              <subform layout="row"><field name="head" h="45pt" colSpan="-1"/></subform>
              <subform name="line" layout="row">{keep}
                <subform name="sub" layout="table" columnWidths="50pt 50pt">
                  <subform name="item" layout="row"><occur min="0" max="-1"/>
                    <field name="qty" h="25pt"/><field name="rate" h="25pt"/>
                  </subform>
                </subform>
                <field name="total"/>
              </subform>
              <subform layout="row"><field name="tail" colSpan="-1"/></subform>
            </subform></template><datasets><data><sheet><line><sub>
              <item><qty>1</qty></item><item><qty>2</qty></item>{(keep.Length==0 ? "" : "<item><qty>3</qty></item><item><qty>4</qty></item>")}
            </sub></line></sheet></data></datasets></xdp>
            """));
        var view=Import("");
        Assert.Equal(2,view.Document.PageCount);
        Assert.Equal(1,view.Document.AnnotationCount(0));
        Assert.Equal(6,view.Document.AnnotationCount(1));
        var raw=System.Text.Encoding.Latin1.GetString(view.Document.Save());
        Assert.Contains("/Rect [120 50 180 100 ]",raw);
        Assert.Contains("/Rect [20 28 180 50 ]",raw);
        // The extra two inner rows need 100 points, plus the 20-point margins.
        var large=Import("<keep intact='pageArea'/>");
        Assert.Equal(3,large.Document.PageCount);
        Assert.Equal(120,large.Document.Page(0).MediaBox.Height);
        Assert.Equal(140,large.Document.Page(1).MediaBox.Height);
        Assert.Equal(120,large.Document.Page(2).MediaBox.Height);
        Assert.Equal(9,large.Document.AnnotationCount(1));
        Assert.Equal(1,large.Document.AnnotationCount(2));
        var enlarged=System.Text.Encoding.Latin1.GetString(large.Document.Save());
        Assert.Contains("/Rect [120 20 180 120 ]",enlarged);
        Assert.Contains("/Rect [20 20 70 45 ]",enlarged);
        Assert.Contains("/Rect [20 78 180 100 ]",enlarged);
    }

    [Theory]
    [InlineData("pageArea")]
    [InlineData("contentArea")]
    public void Xfa_oversized_kept_group_retains_one_editable_value_and_restores_paper_size(string intact)
    {
        var session=PdfDocument.OpenXdpSession(System.Text.Encoding.UTF8.GetBytes($"""
            <xdp><template><subform name="form" layout="tb">
              <pageSet><pageArea><medium short="200pt" long="140pt"/>
                <contentArea x="20pt" y="15pt" w="160pt" h="100pt"/></pageArea></pageSet>
              <field name="before" h="20pt"/>
              <subform name="group" layout="tb"><keep intact="{intact}"/>
                <field name="note"><ui><textEdit multiLine="1"/></ui></field>
                <field name="id" h="24pt"/>
              </subform>
              <field name="after" h="20pt"/>
            </subform></template><datasets><data><form><group><note>A</note><id>11</id></group></form></data></datasets></xdp>
            """));
        const string key="form[0].group[0].note[0]";
        var text=string.Join("\n",Enumerable.Range(1,11).Select(i=>"Text "+i));
        Assert.Equal(1,session.Current.Document.PageCount);
        session.Apply(new Dictionary<string,string>{{key,text}});
        var view=session.Current;
        Assert.Equal(4,view.FieldNames.Count);
        Assert.Equal(3,view.Document.PageCount);
        Assert.Equal(2,view.Document.AnnotationCount(1));
        Assert.Equal(new PdfBox(0,0,200,233),view.Document.Page(1).MediaBox);
        Assert.Equal(140,view.Document.Page(2).MediaBox.Height);
        var pdf=view.Document.Save();
        var raw=System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Rect [20 49 180 218 ]",raw);
        Assert.Contains("/Rect [20 25 180 49 ]",raw);
        Assert.Equal(text,DocumentConverter.Convert(pdf,"kept.pdf").Metadata["form."+view.FieldNames[key]].ReplaceLineEndings("\n"));
        Assert.Equal(233,PdfDocument.Open(session.SaveDynamic()).ConvertXfa().Document.Page(1).MediaBox.Height);
        session.Apply(new Dictionary<string,string>{{key,"short"}});
        Assert.Equal(1,session.Current.Document.PageCount);
        Assert.Equal(140,session.Current.Document.Page(0).MediaBox.Height);
    }

    [Fact]
    public void Xfa_intact_repeats_expand_only_their_own_parallel_pages()
    {
        var view=PdfDocument.ImportXdp("""
            <xdp><template><subform name="form" layout="table" columnWidths="100pt 60pt">
              <pageSet><pageArea><medium short="200pt" long="120pt"/>
                <contentArea x="20pt" y="20pt" w="160pt" h="80pt"/></pageArea></pageSet>
              <subform name="row" layout="row">
                <subform name="group" layout="tb"><occur min="2" max="2"/><keep intact="contentArea"/>
                  <field name="id" h="50pt"/><field name="info" h="60pt"/>
                </subform>
                <field name="ref"/>
              </subform>
              <subform layout="row"><field name="tail" colSpan="-1"/></subform>
            </subform></template><datasets><data/></datasets></xdp>
            """u8);
        var pdf=PdfDocument.Open(view.Document.Save());
        Assert.Equal(3,pdf.PageCount);
        Assert.Equal(150,pdf.Page(0).MediaBox.Height);
        Assert.Equal(150,pdf.Page(1).MediaBox.Height);
        Assert.Equal(120,pdf.Page(2).MediaBox.Height);
        Assert.Equal(3,pdf.AnnotationCount(0));
        Assert.Equal(2,pdf.AnnotationCount(1));
        Assert.Equal(1,pdf.AnnotationCount(2));
        Assert.Contains("/Rect [120 20 180 130 ]",System.Text.Encoding.Latin1.GetString(view.Document.Save()));
    }

    [Theory]
    [InlineData("<field name='b' h='15000pt'/>")]
    [InlineData("<subform layout='tb'><breakBefore targetType='pageArea'/><field name='b'/></subform>")]
    public void Xfa_impossible_keeps_refuse_clipping_and_conflicting_page_breaks(string extra)
    {
        Assert.Throws<NotSupportedException>(()=>PdfDocument.ImportXdp(System.Text.Encoding.UTF8.GetBytes($"""
            <xdp><template><subform layout="tb"><keep intact="pageArea"/>
              <field name="a"/>{extra}
            </subform></template><datasets><data/></datasets></xdp>
            """)));
    }

    [Fact]
    public void Xfa_grid_aligns_spans_and_keeps_repeated_rows_together_across_pages()
    {
        var view=PdfDocument.ImportXdp("""
            <xdp><template><subform name="items" layout="table" columnWidths="40pt -1 60pt">
              <pageSet><pageArea><medium short="200pt" long="120pt"/>
                <contentArea x="20pt" y="20pt" w="160pt" h="80pt"/></pageArea></pageSet>
              <subform name="head" layout="row">
                <field name="id"/><field name="label" w="60pt"/><field name="amount"/>
              </subform>
              <subform name="row" layout="rl-row"><occur min="0" max="-1"/>
                <field name="qty" h="20pt"/><field name="price" colSpan="-1" h="35pt"/>
              </subform>
            </subform></template>
            <datasets><data><items><row><qty>2</qty><price>30</price></row>
              <row><qty>3</qty><price>45</price></row></items></data></datasets></xdp>
            """u8);
        Assert.Equal(2,view.Document.PageCount);
        Assert.Equal(5,view.Document.AnnotationCount(0));
        Assert.Equal(2,view.Document.AnnotationCount(1));
        var raw=System.Text.Encoding.Latin1.GetString(view.Document.Save());
        Assert.Contains("/Rect [60 78 120 100 ]",raw);
        Assert.Contains("/Rect [140 43 180 78 ]",raw);
        Assert.Contains("/Rect [20 43 140 78 ]",raw);
        Assert.Contains("/Rect [140 65 180 100 ]",raw);
        Assert.Contains("/Rect [20 65 140 100 ]",raw);
    }

    [Fact]
    public void Xfa_rejects_a_span_beyond_the_declared_grid()
    {
        Assert.Throws<NotSupportedException>(()=>PdfDocument.ImportXdp("""
            <xdp><template><subform layout="table" columnWidths="20pt 30pt">
            <subform layout="row"><field name="a" colSpan="3"/></subform>
            </subform></template></xdp>
            """u8));
    }

    [Fact]
    public void Managed_Xfa_events_reflow_subforms_and_enforce_access_and_required_fields()
    {
        var packet="""
            <xdp><template><subform name="order" layout="tb">
              <field name="kind"/>
              <subform name="details" layout="rl-tb">
                <event activity="ready"><script contentType="application/javascript">
                  this.presence = ["retail", "other"].includes(kind.rawValue) ? "visible" : "hidden";
                </script></event>
                <field name="note" w="100pt"/>
              </subform>
              <field name="number"><event activity="ready"><script contentType="application/javascript">
                this.access = kind.rawValue.toLowerCase() === "retail" ? "readOnly" : "open";
              </script></event></field>
              <field name="region"><event activity="ready"><script contentType="application/javascript">
                this.mandatory = kind.rawValue.startsWith("ret") ? "error" : "disabled";
              </script></event></field>
            </subform></template><datasets><data><order><kind>retail</kind><number>54</number><region>IL</region>
            </order></data></datasets></xdp>
            """u8.ToArray();
        PdfXfaImport Run(string field,string value)
        {
            var job=PdfDocument.BeginXdpScripts(packet,new Dictionary<string,string>{{"order[0]."+field+"[0]",value}});
            while (job.Pending!=null) PdfFormInterpreter.Step(job,(_,_,activity)=>activity is "presence" or "access" or "mandatory");
            return job.Result;
        }
        var view=Run("kind","retail");
        Assert.Contains("order[0].details[0].note[0]",view.FieldNames.Keys);
        var raw=System.Text.Encoding.Latin1.GetString(view.Document.Save());
        Assert.Contains("/Rect [488 724 588 746 ]",raw);
        Assert.Contains("/Ff 1 ",raw);
        Assert.Contains("/Ff 2 ",raw);
        Assert.DoesNotContain("order[0].details[0].note[0]",Run("kind","wholesale").FieldNames.Keys);
        Assert.Throws<ArgumentException>(()=>Run("number","55"));
        Assert.Throws<NotSupportedException>(()=>Run("region",""));
    }

    [Fact]
    public void Managed_engine_runs_authorized_AcroForm_events_and_rejects_bad_inputs()
    {
        var document=PdfDocument.Open(CompositionFixtures.OrderForm());
        var job=document.BeginAcroFormScripts(new Dictionary<string,string>{{"qty"," 10 "}});
        string? pending=job.Pending;
        Assert.Throws<UnauthorizedAccessException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>false));
        Assert.Equal(pending,job.Pending);
        Assert.Throws<OperationCanceledException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>true,new(true)));
        var events=new List<string>();
        while (job.Pending!=null)
            PdfFormInterpreter.Step(job,(source,target,activity)=>
            {
                events.Add(target+"."+activity);
                return source.Length>0;
            });
        Assert.Equal(["qty.Keystroke","qty.Validate","net.Calculate","invoice.Calculate","invoice.Format"],events);
        var data=job.Result.Save();
        Assert.Equal("1506.00",DocumentConverter.Convert(data,"result.pdf").Metadata["form.invoice"]);
        Assert.Contains(Convert.ToHexString("$1,506.00"u8),System.Text.Encoding.Latin1.GetString(data));
        var invalid=document.BeginAcroFormScripts(new Dictionary<string,string>{{"qty","100"}});
        PdfFormInterpreter.Step(invalid,(_,_,_)=>true);
        Assert.Throws<InvalidOperationException>(()=>PdfFormInterpreter.Step(invalid,(_,_,_)=>true));
        Assert.Throws<InvalidOperationException>(()=>invalid.Result);
    }

    [Fact]
    public void Managed_engine_runs_XFA_array_operations_and_preserves_dynamic_data()
    {
        var job=PdfDocument.BeginXdpScripts(ScriptForm("""
            const rates = [1,2,3].map(x=>x*Number(qty.rawValue));
            this.rawValue = rates.reduce((a,b)=>a+b);
            """),new Dictionary<string,string>{{"order[0].qty[0]","6"}});
        PdfFormInterpreter.Step(job,(_,target,activity)=>target=="order[0].total[0]" && activity=="calculate");
        Assert.Null(job.Pending);
        Assert.Contains("<total>36</total>",System.Text.Encoding.Latin1.GetString(job.SaveDynamic()));
        var fields=DocumentConverter.Convert(job.Result.Document.Save(),"xfa.pdf").Metadata;
        Assert.Equal("36",fields["form."+job.Result.FieldNames["order[0].total[0]"]]);
    }

    [Fact]
    public void Script_replay_requires_approval_of_each_forward_reference_and_preserves_indexed_instances()
    {
        const string template="""
            <template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
              <field name="total"><calculate><script contentType="application/javascript">
                this.rawValue = Number(net.rawValue) + 1;
              </script></calculate></field>
              <field name="net"><calculate><script contentType="application/javascript">
                this.rawValue = xfa.resolveNodes("order.row[*].qty").map(x=>Number(x.rawValue)).reduce((a,b)=>a+b,0);
              </script></calculate></field>
            </subform></template>
            """;
        var job=PdfDocument.BeginXfaPacketScripts(System.Text.Encoding.UTF8.GetBytes(template),"""
            <datasets><data><order><row><qty>2</qty></row><row><qty>4</qty></row><total>0</total><net>0</net></order></data></datasets>
            """u8,new Dictionary<string,string>{{"order[0].row[1].qty[0]","7"}});
        var calls=new List<string>();
        while (job.Pending!=null) PdfFormInterpreter.Step(job,(_,target,_)=>{calls.Add(target);return true;});
        Assert.Equal(["order[0].total[0]","order[0].net[0]","order[0].total[0]"],calls);
        Assert.Contains("<total>10</total><net>9</net>",System.Text.Encoding.Latin1.GetString(job.SaveDynamic()));
    }

    [Theory]
    [InlineData("30053003020102")] // rejection
    [InlineData("30053003020100")] // granted without a token
    [InlineData("3009300702010003020080")] // inconsistent failure flags
    [InlineData("300730030201003000")] // missing ContentInfo
    [InlineData("3005300302010100")] // trailing bytes
    public void Archive_rejects_unsuccessful_or_incomplete_tsa_replies(string hex)
    {
        var doc=new PdfDocument();
        doc.AddPage();
        var original=PdfDocument.AppendSignature(doc.Save(),"approval",(_,_)=>[0x30,0x00]);
        var failure=Assert.Throws<InvalidDataException>(()=>PdfDocument.SealArchive(original,"approval","archive",
            new([],[],[]),(_,_)=>Convert.FromHexString(hex),new PdfArchivePolicy([]),out _));
        Assert.DoesNotContain("Archive evidence",failure.Message);
    }

    [Fact]
    public void Archive_requests_bind_evidence_order_and_the_new_field_to_a_stable_imprint()
    {
        var doc=new PdfDocument();
        doc.AddPage();
        var original=PdfDocument.AppendSignature(doc.Save(),"approval",(_,_)=>[0x30,0x00]);
        var evidence=new PdfDssEvidence([[0x30,0x00]],[],[]);
        var request=PdfDocument.CreateArchiveTimestampRequest(original,"seal1",evidence);
        Assert.Equal(request,PdfDocument.CreateArchiveTimestampRequest(original,"seal1",evidence));
        Assert.Equal(request,PdfDocument.CreateArchiveTimestampRequest(original,"seal1",
            new([[0x30,0x00],[0x30,0x00]],[],[])));
        Assert.NotEqual(request,PdfDocument.CreateArchiveTimestampRequest(original,"seal2",evidence));
        Assert.NotEqual(request,PdfDocument.CreateArchiveTimestampRequest(original,"seal1",new([],[],[])));
        Assert.Throws<ArgumentException>(()=>PdfDocument.CreateArchiveTimestampRequest(original,"approval",evidence));
        Assert.Throws<InvalidOperationException>(()=>PdfDocument.CreateArchiveTimestampRequest(doc.Save(),"seal",evidence));
    }

    [Theory]
    [InlineData("this.rawValue = typeof System === 'undefined' ? eval('1') : 3;")]
    [InlineData("this.rawValue = fetch('https://example.invalid');")]
    [InlineData("this.rawValue = new Function('return 42')();")]
    public void Managed_engine_has_no_CLR_network_or_runtime_code_generation(string source)
    {
        var job=PdfDocument.BeginXdpScripts(ScriptForm(source));
        Assert.Throws<InvalidOperationException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>true));
        Assert.Throws<InvalidOperationException>(()=>job.Result);
    }

    [Fact]
    public void Pfx_and_nonexportable_provider_keys_open_only_their_own_unrestricted_copy()
    {
        using var key=RSA.Create(2048);
        var request=new CertificateRequest("CN=Test",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyEncipherment,true));
        using var certificate=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(1));
        using var publicOnly=X509CertificateLoader.LoadCertificate(certificate.RawData);
        var doc=new PdfDocument();
        doc.AddPage();
        doc.AddText(0,"Private copy",10,50);
        var bytes=doc.SaveForCertificates([publicOnly]);
        var pfx=certificate.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256,"temporary");
        Assert.ThrowsAny<CryptographicException>(()=>PdfDocument.OpenWithRecipientPfx(bytes,pfx,"wrong"));
        var opened=PdfDocument.OpenWithRecipientPfx(bytes,pfx,"temporary");
        Assert.Contains("Private copy",DocumentConverter.Convert(opened.Save(),"opened.pdf").ToMarkdown());
        using var card=new ProviderRsa(key);
        Assert.Equal(1,PdfDocument.OpenWithRecipientKey(bytes,publicOnly,card).PageCount);
        Assert.Equal(1,card.Decryptions);
        var restricted=doc.SaveForCertificates([publicOnly],PdfPermissions.Fill);
        Assert.Throws<System.Security.SecurityException>(()=>PdfDocument.OpenWithRecipientKey(restricted,publicOnly,card));
        using var wrong=RSA.Create(2048);
        Assert.ThrowsAny<CryptographicException>(()=>PdfDocument.OpenWithRecipientKey(bytes,publicOnly,wrong));
        CryptographicOperations.ZeroMemory(pfx);
    }

    // Only the provider has access to private parameters.
    private sealed class ProviderRsa(RSA inner) : RSA
    {
        public int Decryptions { get; private set; }
        public override int KeySize { get=>inner.KeySize; set=>throw new NotSupportedException(); }
        public override RSAParameters ExportParameters(bool includePrivateParameters) =>
            includePrivateParameters ? throw new NotSupportedException() : inner.ExportParameters(false);
        public override void ImportParameters(RSAParameters parameters)=>throw new NotSupportedException();
        public override byte[] Decrypt(byte[] data,RSAEncryptionPadding padding)
        {
            Assert.Equal(RSAEncryptionPadding.OaepSHA256,padding);
            Decryptions++;
            return inner.Decrypt(data,padding);
        }
    }
}
