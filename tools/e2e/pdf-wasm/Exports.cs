using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

public static partial class Exports
{
    [JSExport("medium")]
    public static string Medium(byte[] face)
    {
        var ua=PdfDocument.AccessibleText2("Report","en",[[new("Body",20,740)]],face);
        var issues=PdfDocument.Open(ua).InspectProfile(PdfOutputProfile.Accessible2);
        var doc=new PdfDocument();
        for (int i=0;i<2000;i++) doc.AddPage(100,100);
        doc.AddText(1999,"End",5,40);
        var history=new PdfHistory(doc.Save());
        var first=history.Current.Id;
        history.Commit("Rotate",d=>d.RotatePage(0,90));
        history.Restore(first);
        var virtualized=new PdfVirtualViewer(history.Save(),80000);
        var last=virtualized.Viewport(1998,2).Take(2).Last();
        virtualized.Render(last.Index);
        return $"{issues.Count} {history.CanRedo} {last.Index} {virtualized.RenderCount} {virtualized.CacheHits} {virtualized.CachedBytes}";
    }

    [JSExport("htmlFlow")]
    public static string HtmlFlow(byte[] face)
    {
        var doc=PdfDocument.FromHtml("<style>.next{break-before:page}</style><h1>Test</h1>"+
            "<div class=next style='display:flex'><div>One</div><div>Two</div></div>",[face]);
        return $"{doc.PageCount} {new PdfPreview(doc.Save()).FindWords("Two").Count()}";
    }

    [JSExport("mixedFlow")]
    public static string MixedFlow(byte[] face)
    {
        var doc=PdfDocument.FlowRichText([face],[
            new([new("Invoice")]){ Picture=new(1,1,[255,0,0],32) },
            new([]){ Table=new([["Invoice",""],["Units","Cost"],["2","42"]]){HeaderRows=2,ColumnWeights=[2,1],Spans=[(0,0,1,2)]} }
        ]);
        doc.AddInk(0,[new(20,20),new(60,40)],0xff0000);
        doc.AddImageStamp(0,new(160,20,40,40),1,1,[0,0,255],"Reviewed");
        doc.AddTextField(0,"name",new(20,50,100,20),"Invoice");
        byte[] bytes=doc.SaveLinearized();
        return $"{PdfDocument.Open(bytes).AnnotationCount(0)} {new PdfPreview(bytes).FindWords("Units").Count()}";
    }

    [JSExport("windowed")]
    public static string Windowed(byte[] face)
    {
        using var stream=new SparsePdf();
        var doc=PdfDocument.ExtractPages(stream,[1]);
        var preview=new PdfPreview(doc.Save());
        var bytes=preview.SearchableUnicodeDocument((_,_,_)=>[new("Αθήνα",new(10,20,50,12))],face);
        return $"{stream.Position} {stream.BytesRead} {new PdfPreview(bytes).Render(0).Pixels[2]} {DocumentConverter.Convert(bytes,"test.pdf").ToPlainText().Trim()}";
    }

    [JSExport("dossier")]
    public static string Dossier()
    {
        var doc=new PdfDocument();
        doc.AddPage();
        doc.AddPage();
        doc.SetProperties(new("Título & PDF","Test"));
        doc.SetOutline([new("Start",0),new("End",1,1)]);
        doc.SetPageLabels([new(0,PdfLabelStyle.RomanLower)]);
        doc.Attach("data.bin",[7,0,9]);
        doc.Attach("drop.bin",[0]);
        doc.RemoveAttachment("drop.bin");
        var copy=PdfDocument.Open(doc.Save());
        return $"{copy.ReadProperties().Title} {copy.ReadOutline()[1].Depth} {copy.PageLabels()[1]} {copy.Attachments().Count} {copy.ReadAttachment("data.bin")[2]}";
    }

    [JSExport("profiles")]
    public static string Profiles(byte[] face)
    {
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="1" max="4"/><field name="qty"/></subform>
              <field name="sum"><calculate><script>Sum($form.order.row[*].qty)</script></calculate></field>
            </subform></template>
            <datasets><data><order><row><qty>1</qty></row><sum>1</sum></order></data></datasets></xdp>
            """u8);
        session.ReplaceRows("row",[new Dictionary<string,string>{{"qty","4"}},new Dictionary<string,string>{{"qty","8"}}]);
        var form=PdfDocument.Open(session.SaveDynamic()).OpenXfaSession().Current;
        var total=DocumentConverter.Convert(form.Document.Save(),"test.pdf").Metadata["form."+form.FieldNames["order[0].sum[0]"]];
        var ua=PdfDocument.AccessibleText("Report","en",[[new("Body",20,740)]],face);
        var issues=PdfDocument.Open(ua).InspectProfile(PdfOutputProfile.Accessible1);
        var doc=PdfDocument.FlowRichText([face],[new([new("Body")])],new(){ Footer=new("{page} / {pages}") });
        doc.SetBookmarks([new("Start",0)]);
        doc.AddTextMarkup(0,PdfMarkupKind.Underline,[new(20,40,50,10),new(20,20,30,10)],0xff0000);
        var pixels=new byte[128*128*3];
        new Random(7).NextBytes(pixels);
        doc.AddImage(0,new(50,50,32,32),128,128,pixels);
        var optimized=doc.OptimizeImages(32);
        var web=PdfDocument.Open(PdfDocument.Open(optimized.Bytes).SaveLinearized());
        return $"{total} {issues.Count} {optimized.Resized} {web.AnnotationCount(0)}";
    }

    [JSExport("xfa")]
    public static string Xfa(byte[] face)
    {
        var session=PdfDocument.OpenXdpSession("""
            <template><subform layout="tb">
              <field name="name"/><field name="qty"/>
              <field name="total"><calculate><script>qty * 3</script></calculate></field>
            </subform></template>
            """u8,"<datasets><data><name>Test</name><qty>2</qty><total>6</total></data></datasets>"u8,
            new PdfXfaOptions(face));
        session.Apply(new Dictionary<string,string>{{"qty[0]","7"},{"name[0]","Αθήνα"}});
        var result=PdfDocument.Open(session.SaveDynamic()).OpenXfaSession(new PdfXfaOptions(face)).Current;
        var values=DocumentConverter.Convert(result.Document.Save(),"test.pdf").Metadata;
        return values["form."+result.FieldNames["name[0]"]]+" "+values["form."+result.FieldNames["total[0]"]];
    }

    [JSImport("clientRate","trustedXfa")]
    private static extern string ClientRate(string input);

    [JSExport("calculations")]
    public static string Calculations()
    {
        const string script="this.rawValue = clientRate(discounted.rawValue);";
        var options=new PdfXfaOptions
        {
            Calculations=new Dictionary<string,System.Func<string,System.Func<string,string>,string>>
            {
                [script]=(_,read)=>ClientRate(read("discounted[0]"))
            }
        };
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform layout="tb">
              <field name="qty"><value><integer>2</integer></value></field>
              <field name="discounted"><calculate><script contentType="application/javascript"><![CDATA[
                const n = Number(qty.rawValue); let amount = n * 10;
                if (n >= 5) { amount -= 3; } this.rawValue = amount.toFixed(2);
              ]]></script></calculate></field>
              <field name="rate"><calculate><script contentType="application/javascript">this.rawValue = clientRate(discounted.rawValue);</script></calculate></field>
            </subform></template></xdp>
            """u8,options);
        session.Apply(new Dictionary<string,string>{{"qty[0]","7"}});
        var current=session.Current;
        var metadata=DocumentConverter.Convert(current.Document.Save(),"test.pdf").Metadata;
        return metadata["form."+current.FieldNames["discounted[0]"]]+" "+metadata["form."+current.FieldNames["rate[0]"]];
    }

    private static PdfXfaScriptJob? job;

    [JSExport("scriptStep")]
    public static string ScriptStep(string action,string value)
    {
        if (action=="start")
        {
            job=PdfDocument.BeginXdpScripts("""
                <xdp><template><subform name="order" layout="tb">
                  <field name="qty">
                    <event activity="change"><script contentType="application/javascript">
                      this.rawValue = xfa.event.name === "change" ? this.rawValue.trim() : "0";
                    </script></event>
                    <validate><script contentType="application/javascript">return /^\d+$/.test(this.rawValue);</script></validate>
                  </field>
                  <field name="total"><calculate><script contentType="application/javascript"><![CDATA[
                    const rows = xfa.resolveNodes("order.row[*].amount");
                    const amounts = Array.from(rows, ({rawValue}) => Number(rawValue));
                    this.rawValue = (amounts.reduce((sum,n) => sum + n, 0) * Number(rate.rawValue)).toFixed(2);
                  ]]></script></calculate></field>
                  <field name="rate"><calculate><script contentType="application/javascript"><![CDATA[
                    class Rate { static get(n) { return /^[0-9]+$/.test(n) ? Number(n)/2 : 0; } }
                    this.rawValue = Rate.get(this.parent.qty.rawValue);
                  ]]></script></calculate></field>
                  <subform name="row" layout="tb"><occur min="1" max="5"/><field name="amount"/></subform>
                </subform></template><datasets><data><order><qty>2</qty><total>0</total><rate>0</rate>
                <row><amount>3</amount></row><row><amount>8</amount></row></order></data></datasets></xdp>
                """u8,new Dictionary<string,string>{{"order[0].qty[0]",value}});
        }
        else if (action=="require") job!.Require(value);
        else if (action=="accept") job!.Accept(value);
        if (job!.Pending is { } pending) return pending;
        var view=job.Result;
        var fields=DocumentConverter.Convert(view.Document.Save(),"test.pdf").Metadata;
        return fields["form."+view.FieldNames["order[0].total[0]"]];
    }

    private static PdfAcrobatJob? sequence;

    [JSExport("sequenceStep")]
    public static string SequenceStep(byte[] input,string response)
    {
        if (input.Length>0)
        {
            sequence=PdfDocument.Open(input).BeginAcrobatSequence([
                new(PdfAcrobatEvent.Open),new(PdfAcrobatEvent.PageOpen),
                new(PdfAcrobatEvent.MouseUp,0,0),new(PdfAcrobatEvent.MouseUp,0,0),
                new(PdfAcrobatEvent.PageClose)],["number"]);
            return sequence.Pending!;
        }
        sequence!.Accept(response);
        var outputs=sequence.Execute(c=>c.FirstPage==0 && c.LastPage==0 && c.Page==0 &&
            (c.Activity==PdfAcrobatEvent.MouseUp && c.Field=="order.save" &&
                c.Operation==PdfAcrobatOperation.ExtractPages && c.Name is "A17-1-1.pdf" or "A17-1-2.pdf" ||
             c.Activity==PdfAcrobatEvent.PageClose && c.Operation==PdfAcrobatOperation.SaveAs && c.Name=="batch.pdf"));
        sequence=null;
        string result="";
        foreach (var output in outputs)
        {
            if (PdfDocument.Open(output.Content.Span).PageCount!=1) return "invalid";
            result+=output.Command.Name+" ";
        }
        return result.Trim();
    }

    [JSExport("editRegions")]
    public static string EditRegions(byte[] input,byte[] font)
    {
        var preview=new PdfPreview(input);
        var selected=new List<int>();
        for (int i=0;i<preview.LayoutBlocks.Count;i++)
            foreach (var word in preview.LayoutBlocks[i].Words)
                if (word.Box.Top<70) { selected.Add(i); break; }
        var rebuilt=preview.RewriteParagraph(selected,new(18,16,220,110),"Revisión de Αθήνα completa",font);
        var clean=preview.RedactWords(preview.FindWords("SECRET"),font);
        var copy=PdfDocument.Open(clean.Content);
        var merged=rebuilt.MergeWith(copy);
        var text=DocumentConverter.Convert(merged.Save(),"joined.pdf").ToPlainText();
        return text.Contains("Αθήνα") && text.Contains("KEEP") && !text.Contains("SECRET") &&
            merged.PageCount==2 && clean.RasterizedPages.Count==0 ? "edited" : "failed";
    }

    [JSExport("repairForm")]
    public static string RepairForm(byte[] input,byte[] font)
    {
        var doc=PdfDocument.Open(input);
        var repaired=doc.WithFormAppearances();
        var report=DocumentConverter.Convert(repaired.Save(),"interactive.pdf").Metadata;
        var direct=doc.CopyForViewing().Save();
        var page=new PdfPreview(direct).Render(0,2);
        var check=new PdfPreview(repaired.RebuildArtwork().Save()).Render(0,2);
        if (!page.Pixels.SequenceEqual(check.Pixels)) return "different";
        string text=DocumentConverter.Convert(direct,"flat.pdf").ToPlainText();
        if (!text.Contains("Madrid") || !text.Contains("Alicia")) return "missing";
        var edited=PdfDocument.Open(repaired.FillFields(new Dictionary<string,string>{{"customer","Αθήνα"}}));
        var unicode=edited.WithFormAppearances(font).RebuildArtwork().Save();
        var clipped=edited.WithClippedFormText(font).CopyForViewing().Save();
        var raster=new PdfPreview(clipped).Render(0,2);
        int ink=0;
        for (int y=78;y<108;y++)
            for (int x=26;x<284;x++)
                if (raster.Pixels[(y*raster.Width+x)*4]<120) ink++;
        if (ink<80 || ink>1500 || !DocumentConverter.Convert(clipped,"clip.pdf").ToPlainText().Contains("Αθήνα"))
            return "invalid clipped text";
        return report["form.office"]+" "+report["form.paid"]+" "+
            (DocumentConverter.Convert(unicode,"unicode.pdf").ToPlainText().Contains("Αθήνα") ? "unicode" : "missing");
    }

    [JSExport("filteredArtwork")]
    public static string FilteredArtwork(byte[] input)
    {
        var doc=PdfDocument.Open(input);
        var sheet=doc.ComposeSheets([new(300,180,[new(0,new(0,0,300,180))])]);
        var preview=new PdfPreview(sheet.Save()).Render(0);
        int at=(35*preview.Width+260)*4;
        return preview.Pixels[at+2]>150 && preview.Pixels[at]<60 ? "blue" : "missing";
    }

    private static PdfAcrobatJob? automation;

    [JSExport("automationStep")]
    public static string AutomationStep(byte[] input,string response)
    {
        if (input.Length>0)
            automation=PdfDocument.Open(input).BeginAcrobatAutomation(PdfAcrobatEvent.Open);
        else automation!.Accept(response);
        if (automation!.Pending is string pending) return pending;
        var outputs=automation.Execute(c=>c.Target=="OpenAction" && c.FirstPage==0 && c.LastPage==0 &&
            c.Operation switch
            {
                PdfAcrobatOperation.SaveAs=>c.Name=="copy.pdf",
                PdfAcrobatOperation.ExtractPages=>c.Name=="pages.pdf",
                PdfAcrobatOperation.Print=>c.Name=="",
                PdfAcrobatOperation.ExportXfdf=>c.Name=="values.xfdf",
                _=>false
            });
        string result="";
        foreach (var output in outputs)
        {
            if (output.Command.Operation==PdfAcrobatOperation.ExportXfdf)
                result+=System.Text.Encoding.UTF8.GetString(output.Content.Span).Contains("A17") ? "xfdf" : "missing";
            else result+=PdfDocument.Open(output.Content.Span).PageCount;
        }
        automation=null;
        return result;
    }

    private static PdfAcroFormScriptJob? acro;

    [JSExport("acroStep")]
    public static string AcroStep(byte[] input,string value,bool accepted)
    {
        if (input.Length>0)
            acro=PdfDocument.Open(input).BeginAcroFormScripts(new Dictionary<string,string>{{"qty",value}});
        else acro!.Accept(value,accepted);
        return acro!.Pending ?? DocumentConverter.Convert(acro.Result.Save(),"invoice.pdf").Metadata["form.invoice"];
    }

    [JSExport("composition")]
    public static string Composition(byte[] input,byte[] font)
    {
        var scene=new PdfPreview(input).RebuildComposition(font);
        var saved=scene.Save();
        var page=new PdfPreview(saved).Render(0);
        int at=(40*page.Width+60)*4;
        if (page.Pixels[at]!=255 || page.Pixels[at+1]!=0) return "lost-overlay";
        return DocumentConverter.Convert(saved,"composition.pdf").ToPlainText();
    }

    [JSExport("rebuild")]
    public static string Rebuild(byte[] face)
    {
        var doc=new PdfDocument();
        doc.AddPage(240,160);
        doc.AddText(0,"Original 42",25,105);
        doc.AddImage(0,new(12,12,60,30),1,1,[0,128,255]);
        var preview=new PdfPreview(doc.Save());
        int index=0;
        while (preview.LayoutBlocks[index].Text!="Original 42") index++;
        var copy=preview.RebuildLayout(face,replacements:new Dictionary<(int,int),string>{{(index,1),"97"}});
        var flow=preview.ReflowLayout(face,options:new(160,150,15));
        return DocumentConverter.Convert(copy.Save(),"copy.pdf").ToPlainText().Trim()+" | "+
            DocumentConverter.Convert(flow.Save(),"flow.pdf").ToPlainText().Trim();
    }

    [JSExport("sourceGlyphs")]
    public static string SourceGlyphs(byte[] face)
    {
        var source=new PdfPreview(PdfDocument.FlowText("Recovered",face,22,280,130,16).Save());
        var recovered=new PdfPreview(source.RebuildWithSourceFonts(face).Save());
        if (!System.MemoryExtensions.SequenceEqual(source.Render(0).Pixels,recovered.Render(0).Pixels))
            return "ink-changed";
        return recovered.LayoutBlocks[0].Text;
    }

    [JSExport("press")]
    public static string Press(byte[] face,byte[] profile)
    {
        var press=PdfPressDocument.FlowRichText([face],[new([new("Invoice ",0,14),new("42")])],
            new(280,160,12,2,10));
        press.FillRectangle(0,new(12,12,45,20),new(0,.8,.2,0),"Orange",.75,true,.65);
        var bytes=press.Save("Proof","Synthetic test",profile,6);
        if (PdfDocument.Open(bytes).InspectPrint().Count!=0) return "print-check-failed";
        return DocumentConverter.Convert(bytes,"print.pdf").ToPlainText().Trim();
    }
}
