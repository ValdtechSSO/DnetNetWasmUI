using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.NetWasm.BrowserTests;

public sealed class DnetPdfLabTests
{
    private sealed class PdfLabTheoryAttribute : TheoryAttribute
    {
        public PdfLabTheoryAttribute(string? fixtures=null)
        {
            if (Environment.GetEnvironmentVariable("DNET_PDF_LAB") != "true")
                Skip = "Run samples/DnetPdfLab/test.sh against its AOT publish.";
            else if (fixtures!=null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(fixtures)))
                Skip = $"Set {fixtures} for offline review of a fresh public TSA fixture.";
        }
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Dropping_a_pdf_on_the_preview_opens_it(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        page.SetDefaultTimeout(20000);
        var errors=new List<string>();
        page.PageError+=(_,message)=>errors.Add(message);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        var bytes=await Download(page,"#save");
        async Task Drop(string name,string type,byte[] content) => await page.EvaluateAsync("""
            ([name,type,base64]) => {
                const data=Uint8Array.from(atob(base64),c=>c.charCodeAt(0));
                const transfer=new DataTransfer();
                transfer.items.add(new File([data],name,{type}));
                const target=document.getElementById("page");
                for (const kind of ["dragenter","dragover","drop"])
                    target.dispatchEvent(new DragEvent(kind,{bubbles:true,cancelable:true,dataTransfer:transfer}));
            }
            """,new object[]{name,type,Convert.ToBase64String(content)});

        await Drop("notes.txt","text/plain","hola"u8.ToArray());
        await Assertions.Expect(page.Locator("#status.error")).ToHaveTextAsync("Suelta un archivo PDF o XDP.");
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("Ejemplo.pdf");
        await Drop("dropped.pdf","application/pdf",bytes);
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("dropped.pdf");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        await Assertions.Expect(page.Locator("section.dropping")).ToHaveCountAsync(0);
        Assert.Empty(errors);
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Fill_download_and_edit_live_form_again(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        page.SetDefaultTimeout(20000);
        var errors=new List<string>();
        page.PageError+=(_,message)=>errors.Add(message);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.ClickAsync("#formSample");
        var name=page.Locator("#fieldLayer [data-field=Nombre]");
        var check=page.Locator("#fieldLayer [type=checkbox]");
        var choice=page.Locator("#fieldLayer select");
        await name.FillAsync("Ángeles Pérez");
        await Assertions.Expect(page.Locator("#fieldDetail input")).ToHaveValueAsync("Ángeles Pérez");
        await check.CheckAsync();
        await choice.SelectOptionAsync("Português");
        await Assertions.Expect(page.Locator("#open")).ToBeDisabledAsync();
        await page.ClickAsync("#more");
        await Assertions.Expect(page.Locator("#zoom")).ToHaveTextAsync("125%");
        await Assertions.Expect(name).ToHaveValueAsync("Ángeles Pérez");
        await page.ClickAsync("#applyForm");
        await page.ClickAsync("#undo");
        await Assertions.Expect(name).ToHaveValueAsync("");
        await page.ClickAsync("#redo");
        await Assertions.Expect(name).ToHaveValueAsync("Ángeles Pérez");
        await page.FillAsync("#fieldDetail input","María Ω");
        var saved=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        var bytes=File.ReadAllBytes((await saved.PathAsync())!);
        var pdf=System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Contains("/AcroForm",pdf);
        Assert.Contains("/V /Yes",pdf);
        Assert.Contains("/AS /Yes",pdf);
        Assert.Contains("/Subtype /Widget",pdf);
        await page.SetInputFilesAsync("#file",new FilePayload { Name="filled.pdf",MimeType="application/pdf",Buffer=bytes });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("filled.pdf");
        await page.ClickAsync("#formMode");
        await Assertions.Expect(name).ToHaveValueAsync("María Ω");
        await Assertions.Expect(choice).ToHaveValueAsync("Português");
        await Assertions.Expect(check).ToBeCheckedAsync();
        await name.FillAsync("Nuevo");
        await page.ClickAsync("#discardForm");
        await Assertions.Expect(name).ToHaveValueAsync("María Ω");
        await page.SetViewportSizeAsync(375,750);
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
        Assert.Empty(errors);
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Form_widgets_share_drafts_by_identity_and_respect_permissions(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        page.SetDefaultTimeout(30000);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        var bytes=System.Text.Encoding.ASCII.GetBytes("""
            %PDF-1.7
            1 0 obj << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 8 0 R 9 0 R 10 0 R 11 0 R 14 0 R] >> >> endobj
            2 0 obj << /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >> endobj
            3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Annots [6 0 R 8 0 R 9 0 R 10 0 R 12 0 R 13 0 R] >> endobj
            4 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Rotate 90 /Annots [7 0 R 14 0 R] >> endobj
            5 0 obj << /FT /Tx /T (shared) /Ff 4096 /MaxLen 24 /Kids [6 0 R 7 0 R] >> endobj
            6 0 obj << /Subtype /Widget /Parent 5 0 R /Rect [20 190 260 270] >> endobj
            7 0 obj << /Subtype /Widget /Parent 5 0 R /Rect [20 190 260 270] >> endobj
            8 0 obj << /Subtype /Widget /FT /Tx /T (locked) /Ff 1 /Rect [20 30 180 53] >> endobj
            9 0 obj << /Subtype /Widget /FT /Tx /T (private) /V (PreviousSecret) /Ff 8192 /Rect [20 60 180 83] >> endobj
            10 0 obj << /Subtype /Widget /FT /Tx /T (shared) /V (Other) /Rect [20 90 180 113] >> endobj
            11 0 obj << /FT /Btn /Ff 32768 /T (group) /Kids [12 0 R 13 0 R] /V /A >> endobj
            12 0 obj << /Subtype /Widget /Parent 11 0 R /Rect [20 140 40 160] /AP << /N << /A null /Off null >> >> /AS /A >> endobj
            13 0 obj << /Subtype /Widget /Parent 11 0 R /Rect [60 140 80 160] /AP << /N << /B null /Off null >> >> /AS /Off >> endobj
            14 0 obj << /Subtype /Widget /FT /Ch /T (place) /Ff 393216 /Opt [(Old) (New)] /Rect [30 90 150 115] >> endobj
            trailer << /Root 1 0 R /Size 15 >>
            %%EOF
            """);
        await page.SetInputFilesAsync("#file",new FilePayload { Name="multi.pdf",MimeType="application/pdf",Buffer=bytes });
        await page.ClickAsync("#formMode");
        var text=page.Locator("#fieldLayer textarea");
        var radios=page.Locator("#fieldLayer [type=radio]");
        await Assertions.Expect(page.Locator("#fieldLayer .field")).ToHaveCountAsync(6);
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=locked]")).Not.ToBeEditableAsync();
        var password=page.Locator("#fieldLayer input[type=password]");
        await Assertions.Expect(password).ToHaveValueAsync("");
        await password.FillAsync("Replacement");
        await Assertions.Expect(page.Locator("#fieldDetail input[type=password]")).ToHaveValueAsync("Replacement");
        await Assertions.Expect(text).ToHaveAttributeAsync("maxlength","24");
        await text.FillAsync("First\nSecond");
        await Assertions.Expect(page.Locator("#fieldLayer input[data-field=shared]")).ToHaveValueAsync("Other");
        await radios.Last.CheckAsync();
        await page.ClickAsync("#next");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("2 / 2");
        await Assertions.Expect(text).ToHaveValueAsync("First\nSecond");
        await page.FillAsync("#fieldLayer input[data-field=place]","Custom");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
        await Assertions.Expect(page.Locator("#fieldLayer input[data-field=place]")).ToHaveValueAsync("Custom");
        await page.ClickAsync("#prev");
        await Assertions.Expect(radios.Last).ToBeCheckedAsync();
        await Assertions.Expect(password).ToHaveValueAsync("");
        var copy=System.Text.Encoding.Latin1.GetString(await Download(page,"#save"));
        Assert.DoesNotContain(Convert.ToHexString("PreviousSecret"u8),copy);
        Assert.Contains("/V <FEFF"+Convert.ToHexString(System.Text.Encoding.BigEndianUnicode.GetBytes("Replacement"))+">",copy);
        Assert.DoesNotContain("Replacement",copy);
        Assert.Contains("/Ff 8192",copy);
        await Assertions.Expect(text).ToHaveValueAsync("First\nSecond");
        await Assertions.Expect(page.Locator("#fieldLayer input[data-field=shared]")).ToHaveValueAsync("Other");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Preview_and_download_preserve_forms_with_orphan_widgets_after_editing(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        page.SetDefaultTimeout(45000);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        var bytes=Environment.GetEnvironmentVariable("DNET_PDF_FORM_FIXTURE") is { Length:>0 } path
            ? File.ReadAllBytes(path) : OrphanWidgetForm();
        await page.SetInputFilesAsync("#file",new FilePayload { Name="form.pdf",MimeType="application/pdf",Buffer=bytes });
        for (int i=1;i<=3;i++)
        {
            if (i>1) await page.ClickAsync("[data-pdf=next]");
            await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
            Assert.False(await page.Locator("#status.error").IsVisibleAsync(),await page.InnerTextAsync("#status"));
            await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("form.pdf");
            await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync($"{i} / 3");
            await page.WaitForFunctionAsync("() => document.querySelector('#page').naturalWidth > 0");
        }
        await page.ClickAsync("#thumbnails");
        await page.WaitForSelectorAsync("#previews[aria-busy=false]");
        await Assertions.Expect(page.Locator("#previews img")).ToHaveCountAsync(3);
        await page.ClickAsync("#dismiss");
        var download=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        Assert.True(File.ReadAllBytes((await download.PathAsync())!).AsSpan().SequenceEqual(bytes));
        await page.ClickAsync("[data-pdf=previous]");
        await page.ClickAsync("[data-pdf=previous]");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 3");
        var before=await page.InnerTextAsync("#geometry");
        await page.ClickAsync("[data-edit=rotate]");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.Locator("#status.error").IsVisibleAsync(),await page.InnerTextAsync("#status"));
        var rotated=await page.InnerTextAsync("#geometry");
        Assert.NotEqual(before,rotated);
        var saved=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        var edited=File.ReadAllBytes((await saved.PathAsync())!);
        Assert.False(edited.AsSpan().SequenceEqual(bytes));
        await page.SetInputFilesAsync("#file",new FilePayload { Name="edited.pdf",MimeType="application/pdf",Buffer=edited });
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("edited.pdf");
        await Assertions.Expect(page.Locator("#geometry")).ToHaveTextAsync(rotated);
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 3");
    }

    private static async Task<byte[]> Download(IPage page,string selector)
    {
        var file=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync(selector));
        return File.ReadAllBytes((await file.PathAsync())!);
    }

    private static async Task OpenForm(IPage page,byte[] bytes,string name="fields.pdf")
    {
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await page.SetInputFilesAsync("#file",new FilePayload { Name=name,MimeType="application/pdf",Buffer=bytes });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync(name);
        await page.ClickAsync("#formMode");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Calculations_are_explicit_ordered_and_atomic(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        byte[] Invoice(string formula) => Fixture(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 5 0 R 6 0 R] /CO [6 0 R 5 0 R] >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Annots [4 0 R 5 0 R 6 0 R] >>",
            "<< /Subtype /Widget /FT /Tx /T (qty) /V (1) /Rect [20 200 200 230] >>",
            $"<< /Subtype /Widget /FT /Tx /T (total) /Ff 1 /V (0) /Rect [20 160 200 190] /AA << /C << /S /JavaScript /JS ({formula}) >> >> >>",
            "<< /Subtype /Widget /FT /Tx /T (price) /V (0) /Rect [20 120 200 150] /AA << /C << /S /JavaScript /JS (function price(q,p){return q * p;} event.value = price(Number(this.getField('qty').value),4);) >> >> >>");
        await OpenForm(page,Invoice("AFSimple_Calculate('SUM',new Array('qty','price'));"));
        var total=page.Locator("#fieldLayer [data-field=total]");
        await Assertions.Expect(total).Not.ToBeEditableAsync();
        await Assertions.Expect(total).ToHaveValueAsync("0");
        await page.FillAsync("#fieldLayer [data-field=qty]","3");
        await page.CheckAsync("#calculate");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
        await Assertions.Expect(total).ToHaveValueAsync("15");
        await OpenForm(page,await Download(page,"#save"),"reopened.pdf");
        await Assertions.Expect(total).ToHaveValueAsync("15");
        await Assertions.Expect(page.Locator("#calculate")).Not.ToBeCheckedAsync();
        await OpenForm(page,Invoice("event.value = app.alert('blocked');"),"blocked.pdf");
        await page.FillAsync("#fieldLayer [data-field=qty]","7");
        await page.CheckAsync("#calculate");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#status.error");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=qty]")).ToHaveValueAsync("7");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=price]")).ToHaveValueAsync("0");
        await Assertions.Expect(page.Locator("#undo")).ToBeDisabledAsync();
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Dynamic_xfa_retains_bindings_and_calculated_fields(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        const string packet="<xdp><template><subform name='order' layout='tb'><field name='qty'/>"+
            "<field name='sum'><calculate><script>qty * 5</script></calculate></field></subform></template>"+
            "<datasets><data><order><qty>2</qty><sum>10</sum></order></data></datasets></xdp>";
        var pdf=Fixture(
            "<< /Type /Catalog /Pages 2 0 R /NeedsRendering true /AcroForm << /Fields [] /XFA 4 0 R >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] >>",
            $"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream");
        await OpenForm(page,pdf);
        await Assertions.Expect(page.Locator("#direct")).ToBeDisabledAsync();
        var inputs=page.Locator("#fieldLayer input");
        await Assertions.Expect(inputs.Last).Not.ToBeEditableAsync();
        await inputs.First.FillAsync("7");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
        await Assertions.Expect(inputs.Last).ToHaveValueAsync("35");
        var saved=await Download(page,"#save");
        Assert.True(saved.AsSpan().StartsWith(pdf));
        await OpenForm(page,saved,"roundtrip.pdf");
        await Assertions.Expect(inputs.First).ToHaveValueAsync("7");
        await Assertions.Expect(inputs.Last).ToHaveValueAsync("35");
        var hybrid=Fixture(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] /XFA 4 0 R >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Annots [5 0 R] >>",
            $"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream",
            "<< /Subtype /Widget /FT /Tx /T (qty) /Rect [20 200 200 230] >>");
        await page.SetInputFilesAsync("#file",new FilePayload { Name="hybrid.pdf",MimeType="application/pdf",Buffer=hybrid });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("hybrid.pdf");
        await Assertions.Expect(page.Locator("#protection")).ToContainTextAsync("Solo lectura");
        await Assertions.Expect(page.Locator("#formMode")).ToBeHiddenAsync();
        Assert.Equal(hybrid,await Download(page,"#save"));
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Oversized_intact_xfa_grows_only_its_page_and_retains_editable_controls(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await OpenForm(page,"""
            <xdp><template><subform name="form" layout="tb">
              <pageSet><pageArea><medium short="240pt" long="140pt"/>
                <contentArea x="20pt" y="20pt" w="200pt" h="100pt"/></pageArea></pageSet>
              <subform name="group" layout="tb"><keep intact="pageArea"/>
                <field name="id" h="60pt"/><field name="info" h="90pt"/>
              </subform>
              <field name="after"/>
            </subform></template>
            <datasets><data><form><group><id>11</id><info>first</info></group><after>next</after></form></data></datasets></xdp>
            """u8.ToArray(),"kept.xdp");
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("240 × 190 pt");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        await page.FillAsync("#fieldLayer [data-field=xfa_2]","new value");
        var saved=await Download(page,"#save");
        await OpenForm(page,saved,"reopened.pdf");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=xfa_2]")).ToHaveValueAsync("new value");
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("240 × 190 pt");
        await page.ClickAsync("[data-pdf=next]");
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("240 × 140 pt");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=xfa_3]")).ToHaveValueAsync("next");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Xdp_import_recalculates_indexed_references_without_flattening(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        var packet="""
            <xdp><template><subform name="order" layout="tb">
              <field name="qty"/>
              <field name="sum"><calculate><script contentType="application/javascript">
                const q = xfa.resolveNode("order[0].qty[0]").rawValue;
                this.rawValue = Number(q) * 2;
              </script></calculate></field>
            </subform></template>
            <datasets><data><order><qty>3</qty><sum>6</sum></order></data></datasets></xdp>
            """u8.ToArray();
        await OpenForm(page,packet,"source.xdp");
        await page.FillAsync("#fieldLayer [data-field=xfa_1]","8");
        var pdf=await Download(page,"#save");
        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));
        Assert.Contains("/XFA",System.Text.Encoding.Latin1.GetString(pdf));
        await OpenForm(page,pdf,"live.pdf");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=xfa_2]")).ToHaveValueAsync("16");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Hybrid_form_updates_both_representations_and_preserves_static_pages(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        const string packet="<xdp><template><subform name='order' layout='tb'><field name='qty'/>"+
            "<field name='sum'><calculate><script>qty * 5</script></calculate></field></subform></template>"+
            "<datasets><data><order><qty>2</qty><sum>10</sum></order></data></datasets></xdp>";
        var pdf=Fixture(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R] /XFA 4 0 R >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> /Annots [5 0 R 6 0 R] >>",
            $"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream",
            "<< /Subtype /Widget /FT /Tx /T (order.qty) /V (2) /Rect [20 200 200 230] >>",
            "<< /Subtype /Widget /FT /Tx /T (order.sum) /Ff 1 /V (10) /Rect [20 160 200 190] >>");
        await OpenForm(page,pdf);
        await Assertions.Expect(page.Locator("#protection")).ToContainTextAsync("híbrido");
        var fields=page.Locator("#fieldLayer input");
        await Assertions.Expect(fields.Last).Not.ToBeEditableAsync();
        await fields.First.FillAsync("9");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
        var saved=await Download(page,"#save");
        string text=System.Text.Encoding.Latin1.GetString(saved);
        Assert.Contains("<qty>9</qty><sum>45</sum>",text);
        Assert.Contains("/V <FEFF00340035>",text);
        await OpenForm(page,saved,"reopened.pdf");
        await Assertions.Expect(fields.Last).ToHaveValueAsync("45");
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("300 × 300");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Hybrid_data_aliases_recalculate_xml_only_results_and_reject_collisions(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        const string packet="<xdp><template><subform name='order' layout='tb'>"+
            "<field name='qty'><bind ref='$record.invoice.units'/></field>"+
            "<field name='sum'><bind ref='$record.invoice.amount'/><calculate><script>qty * 5</script></calculate></field>"+
            "<field name='tax'><bind ref='$record.invoice.tax'/><calculate><script>sum * 0.1</script></calculate></field>"+
            "</subform></template><datasets><data><invoice><units>2</units><amount>10</amount><tax>1</tax></invoice>"+
            "</data></datasets></xdp>";
        byte[] Invoice(string second)=>Fixture(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R] /XFA 4 0 R >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> /Annots [5 0 R 6 0 R] >>",
            $"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream",
            "<< /Subtype /Widget /FT /Tx /T (invoice[0].units) /V (2) /Rect [20 200 200 230] >>",
            $"<< /Subtype /Widget /FT /Tx /T ({second}) /Ff 1 /Rect [20 160 200 190] >>");
        await OpenForm(page,Invoice("invoice.amount"));
        var fields=page.Locator("#fieldLayer input");
        await fields.First.FillAsync("9");
        var saved=await Download(page,"#save");
        Assert.Contains("<units>9</units><amount>45</amount><tax>4.5</tax>",System.Text.Encoding.Latin1.GetString(saved));
        await OpenForm(page,saved,"edited.pdf");
        await Assertions.Expect(fields.Last).ToHaveValueAsync("45");
        var collision=Invoice("order.qty");
        await page.SetInputFilesAsync("#file",new FilePayload { Name="collision.pdf",MimeType="application/pdf",Buffer=collision });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("collision.pdf");
        await Assertions.Expect(page.Locator("#formMode")).ToBeHiddenAsync();
        Assert.Equal(collision,await Download(page,"#save"));
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Managed_validation_and_formatting_preserve_the_numeric_value(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await OpenForm(page,Fixture(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 5 0 R] >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> /Annots [4 0 R 5 0 R] >>",
            "<< /Subtype /Widget /FT /Tx /T (amount) /Rect [20 200 200 230] /AA << /V << /S /JavaScript /JS (AFRange_Validate(true,0,true,5000);) >> /F << /S /JavaScript /JS (AFNumber_Format(2,0,0,0,'$',true);) >> >> >>",
            "<< /Subtype /Widget /FT /Tx /T (rate) /Rect [20 160 200 190] /AA << /V << /S /JavaScript /JS (event.rc = Number(event.value) >= 0 && Number(event.value) <= 1;) >> /F << /S /JavaScript /JS (AFPercent_Format(1,0);) >> >> >>"));
        var fields=page.Locator("#fieldLayer input");
        await fields.First.FillAsync("6000");
        await fields.Last.FillAsync("1.2");
        await page.CheckAsync("#calculate");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#status.error");
        await fields.First.FillAsync("1234.5");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await Assertions.Expect(page.Locator("#status.error")).ToBeVisibleAsync();
        await fields.Last.FillAsync("0.25");
        await page.ClickAsync("#applyForm");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
        var saved=await Download(page,"#save");
        string text=System.Text.Encoding.Latin1.GetString(saved);
        Assert.Contains(Convert.ToHexString("$1,234.50"u8),text);
        Assert.Contains(Convert.ToHexString("25.0%"u8),text);
        await OpenForm(page,saved,"reopened.pdf");
        await Assertions.Expect(fields.First).ToHaveValueAsync("1234.5");
        await Assertions.Expect(fields.Last).ToHaveValueAsync("0.25");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Encrypted_download_and_owner_unlock_keep_restrictions_and_fields(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.ClickAsync("#formSample");
        await page.ClickAsync("#protect");
        await page.FillAsync("#userPassword","reader");
        await page.FillAsync("#ownerPassword","reader");
        await page.ClickAsync("#encrypt");
        await Assertions.Expect(page.Locator("#encryptError")).ToContainTextAsync("distintas");
        await page.FillAsync("#ownerPassword","owner");
        var encrypted=await Download(page,"#encrypt");
        Assert.Contains("/Encrypt ",System.Text.Encoding.Latin1.GetString(encrypted));
        await page.SetInputFilesAsync("#file",new FilePayload { Name="locked.pdf",MimeType="application/pdf",Buffer=encrypted });
        await page.FillAsync("#openPassword","wrong");
        await page.ClickAsync("#unlock");
        await Assertions.Expect(page.Locator("#unlockError")).ToContainTextAsync("incorrecta");
        await page.ClickAsync("#cancelUnlock");
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("Formulario.pdf");
        await page.SetInputFilesAsync("#file",new FilePayload { Name="locked.pdf",MimeType="application/pdf",Buffer=encrypted });
        await page.FillAsync("#openPassword","reader");
        await page.ClickAsync("#unlock");
        await Assertions.Expect(page.Locator("#unlockError")).ToContainTextAsync("permisos");
        await Assertions.Expect(page.Locator("#openPassword")).ToHaveValueAsync("");
        await page.FillAsync("#openPassword","owner");
        await page.ClickAsync("#unlock");
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("locked.pdf");
        await page.ClickAsync("#formMode");
        await page.FillAsync("#fieldLayer [data-field=Nombre]","Updated");
        await page.ClickAsync("#save");
        await page.FillAsync("#userPassword","new-reader");
        await page.FillAsync("#ownerPassword","new-owner");
        await page.CheckAsync("input[name=rights][value='3388']");
        var revised=await Download(page,"#encrypt");
        Assert.NotEqual(encrypted,revised);
        await page.SetInputFilesAsync("#file",new FilePayload { Name="revised.pdf",MimeType="application/pdf",Buffer=revised });
        await page.FillAsync("#openPassword","new-reader");
        await page.ClickAsync("#unlock");
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("revised.pdf");
        await page.ClickAsync("#formMode");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=Nombre]")).ToHaveValueAsync("Updated");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Document_automation_reviews_code_then_outputs_and_never_opens_a_printer(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        int downloads=0;
        page.Download+=(_,_)=>downloads++;
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        const string script="const save=app.trustedFunction(function(doc){app.beginPriv();try{doc.saveAs('copy.pdf');}finally{app.endPriv();}});save(this);";
        const string print="app.trustedFunction(function(doc){app.beginPriv();try{doc.print();}finally{app.endPriv();}})(this);";
        var pdf=Fixture(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction 4 0 R /AA << /WP 5 0 R >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> >>",
            $"<< /S /JavaScript /JS ({script}) >>",$"<< /S /JavaScript /JS ({print}) >>");
        await page.ClickAsync("#reviewScripts");
        await page.SetInputFilesAsync("#scriptFile",new FilePayload { Name="batch.pdf",MimeType="application/pdf",Buffer=pdf });
        await page.CheckAsync("#automate");
        await page.CheckAsync("#simulatePrint");
        await page.ClickAsync("#scriptStart");
        await Assertions.Expect(page.Locator("#scriptCode")).ToContainTextAsync("WillPrint",new() { Timeout=20000 });
        await page.ClickAsync("#scriptApprove");
        await Assertions.Expect(page.Locator("#scriptCode")).ToContainTextAsync("print.pdf");
        await Assertions.Expect(page.Locator("#scriptCode")).ToContainTextAsync("copy.pdf");
        Assert.Equal(0,downloads);
        var bytes=await Download(page,"#scriptApprove");
        using var zip=new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
        Assert.Equal(["01-copy.pdf","02-print.pdf"],zip.Entries.Select(e=>e.FullName));
        foreach (var entry in zip.Entries)
        {
            using var reader=new StreamReader(entry.Open(),System.Text.Encoding.Latin1);
            var contents=await reader.ReadToEndAsync();
            Assert.StartsWith("%PDF-",contents);
            Assert.DoesNotContain("/JavaScript",contents);
        }
        Assert.Equal(1,downloads);
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Managed_worker_supports_iterators_collections_JSON_and_standard_math(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.EvaluateAsync<bool>("performance.getEntriesByType('resource').some(r => r.name.includes('/scripts/'))"));
        await page.ClickAsync("#reviewScripts");
        await page.SetInputFilesAsync("#scriptFile",new FilePayload
        {
            Name="example.xdp",MimeType="application/xml",Buffer="""
            <xdp><template><subform name="order" layout="tb">
              <field name="total"><calculate><script contentType="application/javascript"><![CDATA[
                if (typeof System !== "undefined" || typeof fetch !== "undefined") throw Error("Unexpected host");
                const entries = new Map(JSON.parse('[["first",3],["last",4]]'));
                const unique = new Set([...entries.values(), 3]);
                let amount = 0;
                for (const n of unique) amount += n;
                this.rawValue = JSON.stringify([amount,Math.hypot(...unique),Math.log2(8)]);
              ]]></script></calculate></field>
              <field name="label"><event activity="ready"><script contentType="application/javascript">
                this.presence = JSON.parse(total.rawValue)[0] === 7 ? "visible" : "hidden";
              </script></event></field>
            </subform></template><datasets><data><order><total>0</total></order></data></datasets></xdp>
            """u8.ToArray()
        });
        await page.CheckAsync("#keepXfa");
        await page.ClickAsync("#scriptStart");
        await Assertions.Expect(page.Locator("#scriptCode")).ToContainTextAsync("new Map",new() { Timeout=20000 });
        await page.ClickAsync("#scriptApprove");
        await Assertions.Expect(page.Locator("#scriptCode")).ToContainTextAsync("this.presence");
        var result=await Download(page,"#scriptApprove");
        Assert.Contains("<total>[7,5,3]</total>",System.Text.Encoding.Latin1.GetString(result));
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Reviewed_script_worker_processes_separate_XFA_packets_and_AcroForm_copies(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.ClickAsync("#reviewScripts");
        static FilePayload Xml(string name,string text)=>new()
        {
            Name=name+".xml",MimeType="application/xml",Buffer=System.Text.Encoding.UTF8.GetBytes(text)
        };
        await page.SetInputFilesAsync("#scriptFile",Xml("template","""
            <template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
              <field name="total"><calculate><script contentType="application/javascript"><![CDATA[
                const rows=xfa.resolveNodes('order.row[*].qty');
                this.rawValue=rows.map(node=>Number(node.rawValue)).reduce((a,b)=>a+b,0);
              ]]></script></calculate></field>
            </subform></template>
            """));
        await page.SetInputFilesAsync("#scriptData",Xml("datasets","""
            <datasets><data><order><row><qty>2</qty></row><row><qty>3</qty></row><total>0</total></order></data></datasets>
            """));
        await page.FillAsync("#scriptValues","""{"order[0].row[1].qty[0]":"7"}""");
        await page.CheckAsync("#keepXfa");
        await page.ClickAsync("#scriptStart");
        await Assertions.Expect(page.Locator("#scriptCode")).ToContainTextAsync("reduce",new() { Timeout=20000 });
        var result=await Download(page,"#scriptApprove");
        string xml=System.Text.Encoding.Latin1.GetString(result);
        Assert.Contains("<total>9</total>",xml);
        Assert.Contains("<qty>7</qty>",xml);
        Assert.Contains("resolveNodes",xml);
        await page.ClickAsync("#scriptCancel");
        await page.ClickAsync("#reviewScripts");
        var form=Fixture(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 5 0 R] >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << >> /MediaBox [0 0 300 300] /Annots [4 0 R 5 0 R] >>",
            "<< /Subtype /Widget /FT /Tx /T (qty) /V (3) /Rect [20 200 200 230] >>",
            "<< /Subtype /Widget /FT /Tx /T (total) /V (0) /Rect [20 160 200 190] /AA << /C << /S /JavaScript /JS (event.value = [1,2,3].map(n=>n*this.getField('qty').value).reduce((a,b)=>a+b,0);) >> >> >>");
        await page.SetInputFilesAsync("#scriptFile",new FilePayload { Name="a.pdf",MimeType="application/pdf",Buffer=form });
        await page.ClickAsync("#scriptStart");
        await page.WaitForSelectorAsync("#scriptApprove");
        var calculated=await Download(page,"#scriptApprove");
        Assert.DoesNotContain("/JavaScript",System.Text.Encoding.Latin1.GetString(calculated));
        await page.ClickAsync("#scriptCancel");
        await OpenForm(page,calculated);
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=total]")).ToHaveValueAsync("18");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Recipient_encryption_requires_matching_credentials_and_unrestricted_permissions(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.ClickAsync("#formSample");
        static FilePayload Der(string name,byte[] bytes)=>new() { Name=name+".der",MimeType="application/octet-stream",Buffer=bytes };
        static FilePayload Certificate(string name,RSA key)
        {
            var req=new CertificateRequest("CN="+name,key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyEncipherment,true));
            using var cert=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(1));
            return Der(name,cert.RawData);
        }
        using var first=RSA.Create(2048);
        using var second=RSA.Create(2048);
        var a=Certificate("one",first);
        var b=Certificate("two",second);
        using var leaf=X509CertificateLoader.LoadCertificate(b.Buffer);
        using var keyed=leaf.CopyWithPrivateKey(second);
        var pfx=keyed.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256,"temporary");
        async Task<byte[]> Encrypt(bool full)
        {
            await page.ClickAsync("#protect");
            await page.CheckAsync("#byCertificate");
            await page.SetInputFilesAsync("#recipients",new[]{a,b});
            if (full) await page.CheckAsync("input[name=rights][value='3388']");
            return await Download(page,"#encrypt");
        }
        async Task Unlock(RSA key)
        {
            await page.WaitForSelectorAsync("#recipientKeys");
            await page.SetInputFilesAsync("#recipient",b);
            await page.SetInputFilesAsync("#recipientKey",Der("private",key.ExportPkcs8PrivateKey()));
            await page.ClickAsync("#unlock");
        }
        var limited=await Encrypt(false);
        await page.SetInputFilesAsync("#file",new FilePayload { Name="limited.pdf",MimeType="application/pdf",Buffer=limited });
        await Unlock(second);
        await Assertions.Expect(page.Locator("#unlockError")).ToContainTextAsync("permisos");
        await page.ClickAsync("#cancelUnlock");
        var encrypted=await Encrypt(true);
        Assert.Contains("/Adobe.PubSec",System.Text.Encoding.Latin1.GetString(encrypted));
        await page.SetInputFilesAsync("#file",new FilePayload { Name="group.pdf",MimeType="application/pdf",Buffer=encrypted });
        await Unlock(first);
        await Assertions.Expect(page.Locator("#unlockError")).ToContainTextAsync("incorrectos");
        await Assertions.Expect(page.Locator("#recipientKey")).ToHaveValueAsync("");
        await Unlock(second);
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("group.pdf");
        await page.ClickAsync("#formMode");
        await page.FillAsync("#fieldLayer [data-field=Nombre]","Updated");
        await page.ClickAsync("#save");
        await page.WaitForSelectorAsync("#encryptDialog");
        await page.CheckAsync("#byCertificate");
        await page.SetInputFilesAsync("#recipients",b);
        await page.CheckAsync("input[name=rights][value='3388']");
        var revised=await Download(page,"#encrypt");
        await page.SetInputFilesAsync("#file",new FilePayload { Name="revised.pdf",MimeType="application/pdf",Buffer=revised });
        await page.CheckAsync("#usePfx");
        async Task UnlockBundle(string password)
        {
            await page.SetInputFilesAsync("#recipientPfx",new FilePayload { Name="two.pfx",MimeType="application/x-pkcs12",Buffer=pfx });
            await page.FillAsync("#pfxPassword",password);
            await page.ClickAsync("#unlock");
        }
        await UnlockBundle("incorrect");
        await Assertions.Expect(page.Locator("#unlockError")).ToContainTextAsync("incorrectos");
        await Assertions.Expect(page.Locator("#pfxPassword")).ToHaveValueAsync("");
        await UnlockBundle("temporary");
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("revised.pdf");
        await page.ClickAsync("#formMode");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=Nombre]")).ToHaveValueAsync("Updated");
    }

    [PdfLabTheory("DNET_DIGICERT_FIXTURES")]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public Task Public_timestamp_chain_is_reviewed_offline_with_separate_trust_roles(string engine) =>
        ReviewAuthority(engine,"digicert","g4.der","DNET_DIGICERT_FIXTURES");

    [PdfLabTheory("DNET_SECTIGO_FIXTURES")]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public Task Sectigo_archive_binds_both_intermediates(string engine) =>
        ReviewAuthority(engine,"sectigo","usertrust.der","DNET_SECTIGO_FIXTURES");

    [PdfLabTheory("DNET_GLOBALSIGN_FIXTURES")]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public Task GlobalSign_archive_verifies_cross_signed_timestamp_path(string engine) =>
        ReviewAuthority(engine,"globalsign","r6.der","DNET_GLOBALSIGN_FIXTURES");

    [PdfLabTheory("DNET_PDF_LTA_REPORTS")]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Strict_archival_check_pins_independent_xml_and_rejects_modified_evidence(string engine)
    {
        var path=Path.Combine(Environment.GetEnvironmentVariable("DNET_PDF_LTA_REPORTS")!,"digicert");
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await page.SetInputFilesAsync("#file",Path.Combine(path,"renewed.pdf"));
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("renewed.pdf");
        await page.FillAsync("#archiveField","approval");
        await page.SetInputFilesAsync("#trustRoot",Path.Combine(path,"root.der"));
        await page.SetInputFilesAsync("#tsaRoot",Path.Combine(path,"g4.der"));
        await page.ClickAsync("#trustTools summary:has-text('Validación estricta')");
        var status=page.Locator("#trustReport");
        async Task Check(string name,bool pin,string expected)
        {
            var xml=Path.Combine(path,name+".xml");
            await page.SetInputFilesAsync("#ltaXml",xml);
            await page.FillAsync("#ltaPin",pin ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(xml))) : new string('0',64));
            await page.ClickAsync("#validateLta");
            await Assertions.Expect(status).ToContainTextAsync(expected,new(){Timeout=20000});
        }
        await Check("etsi",false,"huella del informe no coincide");
        await Check("etsi",true,"Comprobación técnica superada · 3 sellos");
        await Assertions.Expect(status).ToContainTextAsync(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(path,"renewed.pdf")))));
        await Check("missing-root",true,"Sin validar");
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Editing_middle_xfa_fragment_preserves_surrounding_data(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await OpenForm(page,"""
            <xdp><template><subform name="form" layout="tb">
              <pageSet><pageArea><medium short="200pt" long="120pt"/>
                <contentArea x="20pt" y="20pt" w="160pt" h="80pt"/></pageArea></pageSet>
              <field name="note"><ui><textEdit multiLine="1"/></ui></field>
            </subform></template><datasets><data><form><note>One&#10;Two&#10;Three&#10;Four&#10;Five&#10;Six&#10;Seven&#10;Eight&#10;Nine&#10;Ten&#10;End</note></form></data></datasets></xdp>
            """u8.ToArray(),"fragments.xdp");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 3");
        await page.ClickAsync("[data-pdf=next]");
        await page.FillAsync("#fieldLayer [data-field=xfa_2]","Edited");
        var saved=await Download(page,"#save");
        Assert.Contains("Five\nEdited\nEnd",System.Text.Encoding.UTF8.GetString(saved).ReplaceLineEndings("\n"));
        await OpenForm(page,saved,"edited.pdf");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        await page.ClickAsync("[data-pdf=next]");
        await Assertions.Expect(page.Locator("#fieldLayer [data-field=xfa_2]")).ToHaveValueAsync("Edited\nEnd");
    }

    private static async Task ReviewAuthority(string engine,string name,string anchor,string variable)
    {
        string FilePath(string file)=>Path.GetFullPath(Path.Combine(
            Environment.GetEnvironmentVariable(variable)!,name+"-"+file));
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await page.SetInputFilesAsync("#file",FilePath("renewed.pdf"));
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync(name+"-renewed.pdf");
        await page.FillAsync("#archiveField","approval");
        await page.SetInputFilesAsync("#trustRoot",FilePath("root.der"));
        await page.ClickAsync("#validateTrust");
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync("Resultado indeterminado");
        await page.SetInputFilesAsync("#tsaRoot",FilePath(anchor));
        await page.ClickAsync("#validateTrust");
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync("Cadena de evidencias verificada",new() { Timeout=20000 });
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync("Sellos de documento verificados · 2");
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync("Sello de firma verificado");
    }

    [PdfLabTheory]
    [InlineData("chromium",false)]
    [InlineData("webkit",false)]
    [InlineData("chromium",true)]
    [InlineData("webkit",true)]
    public async Task Detached_signature_is_bound_to_the_revision_and_freezes_the_result(string engine,bool cades)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await OpenForm(page,Fixture(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> /Annots [4 0 R] >>",
            "<< /Subtype /Widget /FT /Sig /T (Approval) /Rect [20 200 200 230] >>"));
        if (cades) await page.CheckAsync("#cades");
        var payload=await Download(page,"#prepare");
        var (cms,root,good,revoked,matching,unrelated)=SignForTest(payload,cades);
        Task Attach(byte[] bytes) => page.SetInputFilesAsync("#cms",new FilePayload {
            Name="signature.p7s",MimeType="application/pkcs7-signature",Buffer=bytes });
        if (cades)
        {
            Assert.Contains("/ETSI.CAdES.detached",System.Text.Encoding.Latin1.GetString(payload));
            await page.ClickAsync("#stampTools summary");
            await page.SetInputFilesAsync("#stampCms",new FilePayload {
                Name="approval.p7s",MimeType="application/pkcs7-signature",Buffer=cms });
            var request=new AsnReader(await Download(page,"#stampRequest"),AsnEncodingRules.DER);
            var query=request.ReadSequence();
            request.ThrowIfNotEmpty();
            Assert.Equal(1,(int)query.ReadInteger());
            var imprint=query.ReadSequence();
            var hash=imprint.ReadSequence();
            Assert.Equal("2.16.840.1.101.3.4.2.1",hash.ReadObjectIdentifier());
            hash.ReadNull();
            hash.ThrowIfNotEmpty();
            // The test signer puts the RSA-2048 signature at the end of SignerInfo.
            Assert.Equal(SHA256.HashData(cms[^256..]),imprint.ReadOctetString());
            imprint.ThrowIfNotEmpty();
            Assert.True(query.ReadBoolean());
            query.ThrowIfNotEmpty();
            await page.SetInputFilesAsync("#stampToken",new FilePayload {
                Name="invalid.tst",MimeType="application/octet-stream",Buffer=[0x30,0x00] });
            await page.ClickAsync("#applyStamp");
            await page.WaitForSelectorAsync("#status.error");
            await Attach(SignForTest(payload).Cms);
            await page.WaitForSelectorAsync("#status.error");
        }
        var wrong=SignForTest([..payload,1],cades);
        await Attach(wrong.Cms);
        await page.WaitForSelectorAsync("#status.error");
        await Attach(cms);
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
        await Assertions.Expect(page.Locator("#protection")).ToContainTextAsync("integridad verificada · archivo completo");
        await Assertions.Expect(page.Locator("#direct")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("[data-edit=rotate]")).ToBeDisabledAsync();
        var saved=await Download(page,"#save");
        await page.SetInputFilesAsync("#file",new FilePayload { Name="signed.pdf",MimeType="application/pdf",Buffer=saved });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("signed.pdf");
        Assert.Equal(saved,await Download(page,"#save"));
        async Task Verify(byte[] anchor,byte[]? evidence,string expected)
        {
            await page.SetInputFilesAsync("#trustRoot",new FilePayload { Name="ca.der",MimeType="application/octet-stream",Buffer=anchor });
            if (evidence!=null)
                await page.SetInputFilesAsync("#evidence",new FilePayload { Name="list.crl",MimeType="application/octet-stream",Buffer=evidence });
            await page.ClickAsync("#validateTrust");
            await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
            Assert.False(await page.IsVisibleAsync("#status.error"),await page.InnerTextAsync("#status"));
            await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync(expected);
        }
        // A separate TSA anchor must not grant signer trust.
        await page.SetInputFilesAsync("#tsaRoot",new FilePayload { Name="tsa.der",MimeType="application/octet-stream",Buffer=root });
        await Verify(wrong.Root,null,"Sin ruta");
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync("Raíz de sellado SHA-256");
        await page.SetInputFilesAsync("#tsaRoot",Array.Empty<FilePayload>());
        await page.FillAsync("#archiveField","Approval");
        await Verify(root,null,"revocación desconocida");
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync(
            cades ? "missing-document-timestamp" : "unsupported-signature-profile");
        var pem=System.Text.Encoding.ASCII.GetBytes(PemEncoding.WriteString("CERTIFICATE",root));
        await Verify(root,unrelated,"revocación desconocida");
        await Verify(root,matching,"Cadena verificada");
        await Verify(pem,good,"Cadena verificada");
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync(Convert.ToHexString(SHA256.HashData(root)));
        await Verify(root,revoked,"Certificado revocado");
        await page.SetInputFilesAsync("#evidence",new[] { good,revoked }.Select((bytes,i)=>new FilePayload {
            Name=i+".crl",MimeType="application/octet-stream",Buffer=bytes }).ToArray());
        await page.ClickAsync("#validateTrust");
        await Assertions.Expect(page.Locator("#trustReport")).ToContainTextAsync("Certificado revocado");
        // A syntactically valid edit outside the CMS slot must invalidate the digest.
        saved[7]=(byte)(saved[7]=='7' ? '6' : '7');
        await page.SetInputFilesAsync("#file",new FilePayload { Name="altered.pdf",MimeType="application/pdf",Buffer=saved });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("altered.pdf");
        await Assertions.Expect(page.Locator("#protection")).ToContainTextAsync("firma inválida");
        await Assertions.Expect(page.Locator("#direct")).ToBeDisabledAsync();
    }

    // Minimal detached CMS with an ephemeral, untrusted test certificate.
    private static (byte[] Cms,byte[] Root,byte[] Good,byte[] Revoked,byte[] Matching,byte[] Unrelated) SignForTest(byte[] payload,bool cades=false)
    {
        using var rsa=RSA.Create(2048);
        var req=new CertificateRequest("CN=Lab",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        const string scope="https://example.invalid/issuer.crl";
        req.CertificateExtensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([scope]));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,true));
        using var key=RSA.Create(2048);
        var ca=new CertificateRequest("CN=Local CA",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        ca.CertificateExtensions.Add(new X509BasicConstraintsExtension(true,false,0,true));
        ca.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign|X509KeyUsageFlags.CrlSign,true));
        ca.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(ca.PublicKey,false));
        var now=DateTimeOffset.UtcNow;
        using var root=ca.CreateSelfSigned(now.AddDays(-2),now.AddDays(2));
        using var cert=req.Create(root,now.AddDays(-1),now.AddDays(1),[1,2,3]);
        var crl=new CertificateRevocationListBuilder();
        byte[] List(int index)=>crl.Build(root,index,now.AddDays(1),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1,now.AddMinutes(-2));
        var good=List(1);
        crl.AddEntry(cert,now.AddHours(-1));
        var der=new AsnWriter(AsnEncodingRules.DER);
        var context=new Asn1Tag(TagClass.ContextSpecific,0,true);
        const string sha256="2.16.840.1.101.3.4.2.1";
        void Algorithm(string oid)
        {
            using (der.PushSequence()) { der.WriteObjectIdentifier(oid); der.WriteNull(); }
        }
        using (der.PushSequence())
        {
            der.WriteObjectIdentifier("1.2.840.113549.1.7.2");
            using var wrapper=der.PushSequence(context);
            using var signed=der.PushSequence();
            der.WriteInteger(1);
            using (der.PushSetOf()) Algorithm(sha256);
            using (der.PushSequence()) der.WriteObjectIdentifier("1.2.840.113549.1.7.1");
            using (der.PushSetOf(context)) der.WriteEncodedValue(cert.RawData);
            using var signers=der.PushSetOf();
            using var signer=der.PushSequence();
            der.WriteInteger(1);
            using (der.PushSequence())
            {
                der.WriteEncodedValue(cert.IssuerName.RawData);
                der.WriteIntegerUnsigned(cert.SerialNumberBytes.Span);
            }
            Algorithm(sha256);
            if (cades)
            {
                var attrs=new AsnWriter(AsnEncodingRules.DER);
                void Attribute(string id,Action value)
                {
                    using var attribute=attrs.PushSequence();
                    attrs.WriteObjectIdentifier(id);
                    using var values=attrs.PushSetOf();
                    value();
                }
                using (attrs.PushSetOf())
                {
                    Attribute("1.2.840.113549.1.9.3",()=>attrs.WriteObjectIdentifier("1.2.840.113549.1.7.1"));
                    Attribute("1.2.840.113549.1.9.4",()=>attrs.WriteOctetString(SHA256.HashData(payload)));
                    Attribute("1.2.840.113549.1.9.16.2.47",()=>
                    {
                        using var binding=attrs.PushSequence();
                        using var certificates=attrs.PushSequence();
                        using var identifier=attrs.PushSequence();
                        attrs.WriteOctetString(SHA256.HashData(cert.RawData));
                    });
                }
                payload=attrs.Encode();
                byte[] tagged=[..payload];
                tagged[0]=0xa0;
                der.WriteEncodedValue(tagged);
            }
            Algorithm("1.2.840.113549.1.1.1");
            der.WriteOctetString(rsa.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        }
        byte[] Scoped(string uri)
        {
            // Sign two otherwise identical all-reasons CRLs with different distribution point names.
            var point=new AsnReader(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([uri]).RawData,
                AsnEncodingRules.DER).ReadSequence().ReadEncodedValue();
            var tbs=new AsnWriter(AsnEncodingRules.DER);
            void Sha256Rsa(AsnWriter writer)
            {
                using var alg=writer.PushSequence();
                writer.WriteObjectIdentifier("1.2.840.113549.1.1.11");
                writer.WriteNull();
            }
            using (tbs.PushSequence())
            {
                tbs.WriteInteger(1);
                Sha256Rsa(tbs);
                tbs.WriteEncodedValue(root.SubjectName.RawData);
                tbs.WriteUtcTime(now.AddMinutes(-1));
                tbs.WriteUtcTime(now.AddDays(1));
                using var wrapper=tbs.PushSequence(context);
                using var extensions=tbs.PushSequence();
                using var idp=tbs.PushSequence();
                tbs.WriteObjectIdentifier("2.5.29.28");
                tbs.WriteBoolean(true);
                tbs.WriteOctetString(point.Span);
            }
            var result=new AsnWriter(AsnEncodingRules.DER);
            using (result.PushSequence())
            {
                var content=tbs.Encode();
                result.WriteEncodedValue(content);
                Sha256Rsa(result);
                result.WriteBitString(key.SignData(content,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
            }
            return result.Encode();
        }
        return (der.Encode(),root.RawData,good,List(2),Scoped(scope),Scoped("https://example.invalid/different.crl"));
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Partial_preview_preserves_the_original_and_recovers_navigation(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        var errors=new List<string>();
        page.PageError+=(_,message)=>errors.Add(message);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        static string Stream(string content)=>$"<< /Length {content.Length} >>\nstream\n{content}\nendstream";
        var data=Fixture("<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 3 /Kids [3 0 R 4 0 R 5 0 R] /MediaBox [0 0 100 120] >>",
            "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Annots [90 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Contents 7 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Contents 8 0 R >>",
            Stream("1 0 0 rg 10 10 70 70 re f"),Stream("(broken"),Stream("0 1 0 rg 5 5 70 70 re f"));
        await page.SetInputFilesAsync("#file",new FilePayload { Name="damaged.pdf",MimeType="application/pdf",Buffer=data });
        await Assertions.Expect(page.Locator("#protection")).ToContainTextAsync("objeto 90");
        await Assertions.Expect(page.Locator("#page")).ToBeVisibleAsync();
        foreach (var selector in new[]{"[data-edit=rotate]","#direct","#merge","#find","#png","[data-office=docx]"})
            await Assertions.Expect(page.Locator(selector)).ToBeDisabledAsync();
        await page.ClickAsync("#next");
        await Assertions.Expect(page.Locator("#unavailable")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#page")).ToBeHiddenAsync();
        await page.ClickAsync("#next");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("3 / 3");
        await Assertions.Expect(page.Locator("#page")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#save")).ToHaveTextAsync("Descargar original");
        Assert.Equal(data,await Download(page,"#save"));
        await page.ClickAsync("#thumbnails");
        await Assertions.Expect(page.Locator("#previews button")).ToHaveCountAsync(3);
        await Assertions.Expect(page.Locator("#previews img")).ToHaveCountAsync(2);
        await page.ClickAsync("#dismiss");
        var classic=Fixture("<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 90 90] /Contents 4 0 R >>",
            Stream("0 0 1 rg 0 0 80 80 re f"));
        var truncated=classic[..classic.AsSpan().IndexOf("xref"u8)];
        await page.SetInputFilesAsync("#file",new FilePayload { Name="truncated.pdf",MimeType="application/pdf",Buffer=truncated });
        await Assertions.Expect(page.Locator("#protection")).ToContainTextAsync("structure.rebuilt");
        Assert.Equal(truncated,await Download(page,"#save"));
        await page.ClickAsync("#sample");
        await Assertions.Expect(page.Locator("#protection")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("[data-edit=rotate]")).ToBeEnabledAsync();
        Assert.Empty(errors);
    }

    private static byte[] OrphanWidgetForm()
    {
        return Fixture([
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [7 0 R] >> >>",
            "<< /Type /Pages /Count 3 /Kids [3 0 R 4 0 R 5 0 R] >>",
            ..Enumerable.Repeat("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] >>",4),
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (orphan) /P 6 0 R /Rect [5 5 45 20] >>"]);
    }

    private static byte[] Fixture(params string[] objects)
    {
        var pdf=new System.Text.StringBuilder("%PDF-1.7\n");
        var offsets=new List<int>();
        void Add(string value)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{offsets.Count} 0 obj\n{value}\nendobj\n");
        }
        foreach (var item in objects) Add(item);
        int xref=pdf.Length;
        pdf.Append($"xref\n0 {objects.Length+1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return System.Text.Encoding.ASCII.GetBytes(pdf.ToString());
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Compare_versions_and_stream_the_first_page(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        page.SetDefaultTimeout(15000);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        var original=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        await page.ClickAsync("[data-edit=rotate]");
        await page.ClickAsync("[data-edit=duplicate]");
        await page.ClickAsync("#versions");
        await Assertions.Expect(page.Locator("#snapshots button")).ToHaveCountAsync(3);
        await page.Locator("#snapshots button").First.ClickAsync();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        await Assertions.Expect(page.Locator("#redo")).ToBeEnabledAsync();
        await page.ClickAsync("#versions");
        await page.Locator("#snapshots button").Last.ClickAsync();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("2 / 3");
        var chooser=await page.RunAndWaitForFileChooserAsync(()=>page.ClickAsync("#compare"));
        await chooser.SetFilesAsync(new FilePayload { Name="original.pdf",MimeType="application/pdf",
            Buffer=File.ReadAllBytes((await original.PathAsync())!) });
        await page.WaitForSelectorAsync("#comparison[open]");
        await Assertions.Expect(page.Locator("#diffSummary")).ToContainTextAsync("de 3 páginas");
        await Assertions.Expect(page.Locator("#diffRows img").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#diffRows")).ToContainTextAsync("Página ausente");
        await page.ClickAsync("#closeComparison");
        await page.ClickAsync("[data-edit=linear]");
        var linear=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        await page.EvaluateAsync("""
            () => {
                window.earlyPage=false;
                const image=document.getElementById("early");
                new MutationObserver(()=>{ window.earlyPage=true; }).observe(image,{attributes:true,attributeFilter:["src"]});
            }
            """);
        await page.SetInputFilesAsync("#file",new FilePayload { Name="web.pdf",MimeType="application/pdf",
            Buffer=File.ReadAllBytes((await linear.PathAsync())!) });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("web.pdf");
        Assert.True(await page.EvaluateAsync<bool>("window.earlyPage"));
        await Assertions.Expect(page.Locator("#early")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#undo")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 3");
        await page.ClickAsync("#thumbnails");
        await Assertions.Expect(page.Locator("#goPage")).ToBeEnabledAsync();
        await page.FillAsync("#jumpPage","4");
        await page.ClickAsync("#goPage");
        await Assertions.Expect(page.Locator("#overview")).ToBeVisibleAsync();
        await page.FillAsync("#jumpPage","3");
        await page.PressAsync("#jumpPage","Enter");
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("3 / 3");
        if (Environment.GetEnvironmentVariable("DNET_PDF_OCR")=="true")
        {
            await page.UncheckAsync("#spa");
            await page.UncheckAsync("#eng");
            await page.ClickAsync("[data-edit=ocr]");
            await Assertions.Expect(page.Locator("#status")).ToContainTextAsync("al menos un idioma");
            await page.ClickAsync("#sample");
            await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
            var path=Path.Combine(Environment.GetEnvironmentVariable("DNET_NETWASM_PUBLISH_DIR")!,"ocr","spa.traineddata.gz");
            using var compressed=new System.IO.Compression.GZipStream(File.OpenRead(path),System.IO.Compression.CompressionMode.Decompress);
            using var model=new MemoryStream();
            compressed.CopyTo(model);
            await page.SetInputFilesAsync("#ocrModel",new FilePayload { Name="spa.traineddata",
                MimeType="application/octet-stream",Buffer=model.ToArray() });
            await page.ClickAsync("[data-edit=ocr]");
            await page.WaitForSelectorAsync("#canvas[aria-busy=false]",new(){Timeout=45000});
            await Assertions.Expect(page.Locator("#status")).ToContainTextAsync("palabras reconocidas");
            var searchable=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
            Assert.Contains("/FontFile2",System.Text.Encoding.Latin1.GetString(File.ReadAllBytes((await searchable.PathAsync())!)));
        }
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Edit_objects_on_the_page(string engine)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[engine].LaunchAsync();
        var page = await browser.NewPageAsync();
        page.SetDefaultTimeout(12000);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await page.ClickAsync("#direct");
        var title=page.Locator("#objects [aria-label='Editar Registro de observaciones']");
        var edited=page.Locator("#objects [aria-label='Editar Informe visual']");
        await title.ClickAsync();
        await page.FillAsync("#line","Informe visual");
        await page.ClickAsync("#proof");
        await Assertions.Expect(page.Locator("#status")).ToContainTextAsync("Vista previa");
        await page.ClickAsync("#cancelVisual");
        await title.ClickAsync();
        await Assertions.Expect(page.Locator("#line")).ToHaveValueAsync("Registro de observaciones");
        await page.FillAsync("#line","Informe visual");
        await page.ClickAsync("#commitVisual");
        await edited.WaitForAsync();
        await page.ClickAsync("#newBox");
        await page.Keyboard.PressAsync("ArrowRight");
        await page.ClickAsync("#commitVisual");
        var rectangle=page.Locator("#objects [aria-label='Rectángulo']");
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await page.WaitForSelectorAsync("#objects [aria-label='Rectángulo'][aria-pressed=false]");
        await rectangle.ClickAsync();
        await page.ClickAsync("#removeVisual");
        await Assertions.Expect(rectangle).ToHaveCountAsync(0);
        await Assertions.Expect(edited).ToBeVisibleAsync();
        byte[] image=await page.Locator("#page").ScreenshotAsync();
        await page.SetInputFilesAsync("#picture",new FilePayload { Name="report.png",MimeType="image/png",Buffer=image });
        await page.WaitForSelectorAsync("#objects [aria-label='Imagen'][aria-pressed=true]");
        await page.FillAsync("#itemWidth","45");
        await page.FillAsync("#itemHeight","60");
        await page.ClickAsync("#commitVisual");
        var picture=page.Locator("#objects [aria-label='Imagen'][aria-pressed=false]");
        await picture.WaitForAsync();
        await picture.ClickAsync();
        await Assertions.Expect(page.Locator("#itemWidth")).ToHaveValueAsync("45");
        await Assertions.Expect(page.Locator("#itemHeight")).ToHaveValueAsync("60");
        var saved=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        await page.SetInputFilesAsync("#file",new FilePayload { Name="edit.pdf",MimeType="application/pdf",
            Buffer=File.ReadAllBytes((await saved.PathAsync())!) });
        await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
        await page.ClickAsync("#direct");
        await picture.WaitForAsync();
        await Assertions.Expect(edited).ToBeVisibleAsync();
        foreach (var format in new[]{"docx","xlsx","pptx"})
        {
            var file=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync($"[data-office={format}]"),new(){Timeout=15000});
            Assert.Equal("documento."+format,file.SuggestedFilename);
            using var archive=System.IO.Compression.ZipFile.OpenRead((await file.PathAsync())!);
            Assert.Contains(archive.Entries,e=>e.FullName=="[Content_Types].xml");
            Assert.Contains(archive.Entries,e=>
            {
                if (!e.FullName.EndsWith(".xml",StringComparison.Ordinal)) return false;
                using var reader=new StreamReader(e.Open());
                return reader.ReadToEnd().Contains("Informe visual",StringComparison.Ordinal);
            });
        }
    }

    [PdfLabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Edit_download_reopen_and_recover(string engine)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[engine].LaunchAsync();
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_,error)=>errors.Add(error);
        page.Console += (_,line)=>{ if (line.Type=="error") errors.Add(line.Text); };
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-pdf-lab/")+"/");
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        await page.ClickAsync("#thumbnails");
        await Assertions.Expect(page.Locator("#previews button")).ToHaveCountAsync(2);
        await Assertions.Expect(page.Locator("#previews [aria-current=page]")).ToHaveTextAsync("Página 1");
        await page.Locator("#previews button").Nth(1).ClickAsync();
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("2 / 2");
        var png=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#png"));
        Assert.Equal("pagina-2.png",png.SuggestedFilename);
        Assert.Equal(new byte[]{137,80,78,71,13,10,26,10},File.ReadAllBytes((await png.PathAsync())!)[..8]);
        await page.ClickAsync("#prev");
        await Ready();
        await page.ClickAsync("[data-edit=watermark]");
        await Ready();
        await page.FillAsync("#text","DOC-");
        await page.ClickAsync("[data-edit=bates]");
        await Ready();
        var marked=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        string raw=System.Text.Encoding.Latin1.GetString(File.ReadAllBytes((await marked.PathAsync())!));
        Assert.Contains("444F432D303030303032",raw);
        Assert.Contains("/ca 0.18",raw);
        await page.ClickAsync("#undo");
        await Ready();
        await page.ClickAsync("#undo");
        await Ready();
        await page.FillAsync("#text","Revisado");
        await page.ClickAsync("#more");
        await Ready();
        await Assertions.Expect(page.Locator("#zoom")).ToHaveTextAsync("125%");
        await page.ClickAsync("#zoom");
        await Ready();
        await page.ClickAsync("[data-edit=linear]");
        await Ready();
        var linear = await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        Assert.Contains("/Linearized 1",System.Text.Encoding.ASCII.GetString(File.ReadAllBytes((await linear.PathAsync())!),0,180));
        if (Environment.GetEnvironmentVariable("DNET_PDF_OCR")=="true")
        {
            await page.ClickAsync("[data-edit=ocr]");
            await Ready();
            await Assertions.Expect(page.Locator("#status")).ToContainTextAsync("palabras reconocidas");
            var recognized = await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
            var recognizedFile = File.ReadAllBytes((await recognized.PathAsync())!);
            Assert.Contains("/Subtype /Image",System.Text.Encoding.Latin1.GetString(recognizedFile));
            Assert.Contains("3 Tr",System.Text.Encoding.Latin1.GetString(recognizedFile));
            await page.ClickAsync("#undo");
            await Ready();
        }
        await page.Locator("summary").Filter(new() { HasText="Buscar y reemplazar" }).ClickAsync();
        await page.FillAsync("#before","Estrella");
        await page.ClickAsync("#find");
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("2 / 2");
        await page.ClickAsync("#find");
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        await page.FillAsync("#before","observaciones");
        await page.ClickAsync("[data-edit=replace]");
        await Ready();
        await page.ClickAsync("#find");
        await Ready();
        await Assertions.Expect(page.Locator("#status")).ToContainTextAsync("No se encontró");
        await page.ClickAsync("[data-edit=compact]");
        await Ready();
        await Assertions.Expect(page.Locator("#status")).ToContainTextAsync("→");
        await page.ClickAsync("[data-edit=rotate]");
        await Ready();
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("90°");
        await page.ClickAsync("[data-edit=duplicate]");
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("2 / 3");
        await page.ClickAsync("#undo");
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("1 / 2");
        await page.ClickAsync("#undo");
        await Ready();
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("pt · 0°");
        await page.ClickAsync("#redo");
        await Ready();
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("90°");
        await page.Keyboard.PressAsync("Control+Shift+z");
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("2 / 3");
        await page.ClickAsync("#undo");
        await Ready();
        await page.ClickAsync("[data-edit=note]");
        await Ready();
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("Anotaciones 1");
        await Assertions.Expect(page.Locator("#redo")).ToBeDisabledAsync();
        var download = await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#save"));
        string path = (await download.PathAsync())!;
        Assert.StartsWith("%PDF-",System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path),0,5));
        await page.SetInputFilesAsync("#file",new FilePayload { Name="roundtrip.pdf",MimeType="application/pdf",Buffer=File.ReadAllBytes(path) });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("roundtrip.pdf");
        await Ready();
        await Assertions.Expect(page.Locator("#geometry")).ToContainTextAsync("90°");
        await page.SetInputFilesAsync("#file",new FilePayload { Name="bad.pdf",MimeType="application/pdf",Buffer=[1,2,3] });
        await Assertions.Expect(page.Locator("#status")).ToContainTextAsync("Se conserva");
        await page.ClickAsync("#next");
        await Ready();
        await Assertions.Expect(page.Locator("#counter")).ToHaveTextAsync("2 / 2");
        for (int i=0;i<5;i++)
        {
            await page.ClickAsync("[data-edit=duplicate]");
            await Ready();
        }
        await page.SetViewportSizeAsync(375,750);
        await page.ClickAsync("#thumbnails");
        await Assertions.Expect(page.Locator("#previews button")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#interval")).ToHaveTextAsync("7–7 de 7");
        await page.ClickAsync("#earlier");
        await Assertions.Expect(page.Locator("#previews button")).ToHaveCountAsync(6);
        await Assertions.Expect(page.Locator("#earlier")).ToBeDisabledAsync();
        Assert.True(await page.EvaluateAsync<bool>("document.querySelector('#overview').scrollWidth <= document.querySelector('#overview').clientWidth"));
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#overview")).ToBeHiddenAsync();
        await page.ClickAsync("#docs");
        await Assertions.Expect(page.Locator("#help")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
        Assert.Empty(errors);

        async Task Ready()
        {
            await page.WaitForSelectorAsync("#canvas[aria-busy=false]");
            Assert.True(await page.IsVisibleAsync("#page") && !await page.IsVisibleAsync("#status.error"),
                await page.InnerTextAsync("#status")+string.Join(" ",errors));
            await page.Locator("#page").EvaluateAsync("img=>img.decode()");
        }
    }
}
