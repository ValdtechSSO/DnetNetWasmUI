namespace Dnet.NetWasm.BrowserTests;

public sealed class ImageAddonBrowserTests
{
    private sealed class AddonTheoryAttribute : TheoryAttribute
    {
        public AddonTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_IMAGE_ADDONS") != "true")
                Skip = "Run tools/e2e/image-addons/run.sh with an AOT publish.";
        }
    }

    [AddonTheory]
    [InlineData("chromium", true)]
    [InlineData("webkit", false)]
    public async Task Roundtrip_SVG_and_export_transparent_PDF_then_compare_filters(string browserName, bool gpu)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync(new()
        {
            Args = !gpu ? [] : OperatingSystem.IsLinux()
                ? ["--enable-unsafe-webgpu", "--use-angle=swiftshader", "--enable-features=Vulkan", "--use-vulkan=swiftshader"]
                : ["--enable-unsafe-webgpu", "--use-angle=swiftshader"]
        });
        var page = await browser.NewPageAsync();
        if (!gpu) await page.AddInitScriptAsync("Object.defineProperty(navigator, 'gpu', {value: undefined})");
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
        await page.EvaluateAsync("async () => { window.host = await (await import('./browser/ImageAddons.mjs')).open(); }");
        byte[] rgba = await page.EvaluateAsync<byte[]>("() => Array.from(host.svg())");
        Assert.Equal(32 * 16 * 4, rgba.Length);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, rgba[..4]);
        Assert.Equal(new byte[] { 255, 136, 0, 255 }, rgba[(4 * 32 * 4 + 24)..(4 * 32 * 4 + 28)]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, rgba[(8 * 32 * 4 + 64)..(8 * 32 * 4 + 68)]);
        byte[] pdf = await page.EvaluateAsync<byte[]>("() => Array.from(host.pdf())");
        string text = System.Text.Encoding.ASCII.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("/SMask", text);
        Assert.Contains("/Count 2", text);
        Assert.EndsWith("%%EOF\n", text);
        string folder = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/image-addons");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, browserName + ".pdf"), pdf);

        await page.EvaluateAsync("""
            async gpu => {
                const sample = new Uint8Array([0,60,120,0, 255,180,60,128]);
                const expected = [
                    [255,195,135,0, 0,75,195,128], [60,60,60,0, 165,165,165,128],
                    [0,29,89,0, 224,149,29,128], [0,0,0,0, 255,255,255,128],
                    [64,90,105,0, 191,150,75,128], [0,0,180,0, 255,255,0,128]
                ];
                for (let i=0; i<expected.length; i++) {
                    const actual = await host.filter(sample, 2, i+1, 0);
                    if (!expected[i].every((v,k) => actual[k] === v))
                        throw Error("Unexpected filter output " + [i+1,actual]);
                }
                for (const [w,h] of [[1,1],[1,17],[19,1],[37,25]]) {
                    const bytes = Uint8Array.from({ length: 4*w*h }, (_, i) => (i*73 ^ i>>3) & 255);
                    for (let op = 0; op <= 6; op++) {
                        const cpu = await host.filter(bytes, w, op, 2);
                        const result = await host.filter(bytes, w, op, gpu ? 1 : 0);
                        if (result.at(-1) !== (gpu ? 1 : 2) || cpu.at(-1) !== 2)
                            throw Error("Unexpected backend");
                        for (let i=0; i<bytes.length; i++) {
                            if (cpu[i] !== result[i] || (i%4 === 3 && result[i] !== bytes[i]))
                                throw Error("Pixel mismatch " + [w,h,op,i,cpu[i],result[i]]);
                            if (op === 1 && i%4 !== 3 && result[i] !== 255-bytes[i])
                                throw Error("Bad inversion");
                        }
                    }
                }
                if (gpu) {
                    const auto = await host.filter(new Uint8Array(4), 1, 1, 0);
                    if (auto.at(-1) !== 1) throw Error("Unexpected fallback");
                } else {
                    let rejected = false;
                    try { await host.filter(new Uint8Array(4), 1, 1, 1); }
                    catch { rejected = true; }
                    if (!rejected) throw Error("Required WebGPU must not silently fall back");
                }
            }
            """, gpu);
    }
}
