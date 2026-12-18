namespace Dnet.NetWasm.BrowserTests;

public sealed class DnetPdfLabTests
{
    private sealed class PdfLabTheoryAttribute : TheoryAttribute
    {
        public PdfLabTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_PDF_LAB") != "true")
                Skip = "Run samples/DnetPdfLab/test.sh against its AOT publish.";
        }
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
            9 0 obj << /Subtype /Widget /FT /Tx /T (private) /Ff 8192 /Rect [20 60 180 83] >> endobj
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
        await Assertions.Expect(page.Locator("#fieldLayer .field")).ToHaveCountAsync(4);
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

    private static byte[] OrphanWidgetForm()
    {
        var pdf=new System.Text.StringBuilder("%PDF-1.7\n");
        var offsets=new List<int>();
        void Add(string value)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{offsets.Count} 0 obj\n{value}\nendobj\n");
        }
        Add("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [7 0 R] >> >>");
        Add("<< /Type /Pages /Count 3 /Kids [3 0 R 4 0 R 5 0 R] >>");
        for (int i=0;i<4;i++) Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] >>");
        Add("<< /Type /Annot /Subtype /Widget /FT /Tx /T (orphan) /P 6 0 R /Rect [5 5 45 20] >>");
        int xref=pdf.Length;
        pdf.Append("xref\n0 8\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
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
        await page.ClickAsync("summary");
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
