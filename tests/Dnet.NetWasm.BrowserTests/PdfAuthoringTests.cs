namespace Dnet.NetWasm.BrowserTests;

public sealed class PdfAuthoringTests
{
    private sealed class AuthoringTheoryAttribute : TheoryAttribute
    {
        public AuthoringTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_PDF_AUTHORING_TESTS")!="true")
                Skip="Run tools/e2e/pdf-wasm/run.sh against the AOT authoring module.";
        }
    }

    [AuthoringTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Recalculate_xfa_and_reopen_native_print_output(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
        var font=File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"src/Dnet.Docling.Rendering/LiberationSansRegular.ttf"));
        var table=new byte[1872];
        "mft1"u8.CopyTo(table);
        table[8]=3;
        table[9]=4;
        table[10]=2;
        var profile=ImagePrecision.LabProfiles.Profile(0x434D594B,(0x42324130,table));
        await page.EvaluateAsync("""
            async () => {
                const trustedXfa = { clientRate: amount => (Number(amount) * 1.25).toFixed(2) };
                window.pdf = await (await import('./browser/PdfAuthoring.mjs')).open({ modules: { trustedXfa } });
            }
            """);
        await page.EvaluateAsync("data => { window.face = Uint8Array.from(atob(data), c => c.charCodeAt(0)); }",
            Convert.ToBase64String(font));
        Assert.Equal("Αθήνα 21",await page.EvaluateAsync<string>("() => pdf.xfa(face)"));
        Assert.Equal("67.00 83.75",await page.EvaluateAsync<string>("() => pdf.calculations()"));
        Assert.Equal("Original 97 | Original 42",await page.EvaluateAsync<string>("() => pdf.rebuild(face)"));
        Assert.Equal("Invoice 42",await page.EvaluateAsync<string>(
            "data => pdf.press(face,Uint8Array.from(atob(data), c => c.charCodeAt(0)))",Convert.ToBase64String(profile)));
        await page.EvaluateAsync("() => pdf.close()");
    }
}
