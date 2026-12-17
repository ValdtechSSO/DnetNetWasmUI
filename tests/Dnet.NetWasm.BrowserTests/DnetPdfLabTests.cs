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
