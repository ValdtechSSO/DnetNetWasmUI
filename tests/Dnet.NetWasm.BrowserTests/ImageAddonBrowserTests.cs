using Dnet.Image;
using Dnet.Image.Typography;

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

    private static async Task CheckTypography(IPage page, string browser, string folder)
    {
        string roboto = Path.Combine(ShowcaseServer.FindRoot(), "src/Dnet.Image/Roboto-Regular.ttf");
        var paths = new List<string> { roboto };
        if (Environment.GetEnvironmentVariable("DNET_IMAGE_RTL_TTF") is { Length: > 0 } custom)
            paths.AddRange(custom.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        foreach (var path in paths)
        {
            var bytes = await File.ReadAllBytesAsync(path);
            var face = FontFace.Load(bytes);
            var style = new TextStyle(32, new Rgba(15, 23, 45, 255)) { Font = face };
            await page.EvaluateAsync("b => { window.ttf = Uint8Array.from(atob(b), c => c.charCodeAt(0)) }",
                Convert.ToBase64String(bytes));
            var samples = new List<string>();
            if (face.Supports('f')) samples.AddRange(["fi", "ffi", "office"]);
            if (face.Supports('س')) samples.AddRange(["سلام", "العربية", "مرحبا", "لا", "ببب", "مصر", "بيت", "بسم", "بَ", "بِسْم", "مريم", "باب", "كتاب", "أهلا", "تجربة", "لبنان", "مساء", "هذا", "فلسطين", "الدنيا", "سَلَام", "لَا", "لاَ", "لَأ", "بَبَب"]);
            if (face.Supports('ש')) samples.AddRange(["שלום", "שָ", "אבג"]);
            var results = new Dictionary<string, int[]>();
            foreach (string sample in samples.Append("ABC (سلام) 123").Append("שלום 42 X"))
            {
                var layout = Paragraph.Layout(sample, 1024, style);
                byte[] actual = await page.EvaluateAsync<byte[]>("s => Array.from(host.shape(ttf, s))", sample);
                Assert.Equal(layout.GlyphCount * 4, actual.Length);
                var ids = new int[layout.GlyphCount];
                for (int i = 0; i < ids.Length; i++)
                {
                    var g = layout.GetGlyph(i);
                    ids[i] = actual[4 * i] + actual[4 * i + 1] * 256;
                    Assert.Equal(g.GlyphId, ids[i]);
                    Assert.Equal(g.SourceIndex, (int)actual[4 * i + 2]);
                    Assert.Equal(g.SourceLength, (int)actual[4 * i + 3]);
                }
                if (samples.Contains(sample)) results.Add(sample, ids);
            }
            string mixed = face.Supports('س')
                ? "سَلَام (ABC) 42\nبِسْم ب\u200cب ب\u200dب\noffice · العربية 123"
                : "office (A) 42\nא ABC ב";
            var desktop = Paragraph.Render(mixed, 360, style,
                new ParagraphOptions { Alignment = TextAlignment.Start, Ellipsis = true, MaxLines = 4 });
            var pixels = await page.EvaluateAsync<byte[]>("s => Array.from(host.internationalPixels(ttf, s))", mixed);
            Assert.Equal(desktop.Pixels.ToArray(), pixels);
            string stem = Path.Combine(folder, browser + "-" + Path.GetFileNameWithoutExtension(path));
            await File.WriteAllTextAsync(stem + ".json", System.Text.Json.JsonSerializer.Serialize(results));
            if (face.Supports('س') && face.Supports('f'))
            {
                byte[] pdf = await page.EvaluateAsync<byte[]>("() => Array.from(host.internationalPdf(ttf))");
                Assert.Contains("/ActualText", System.Text.Encoding.ASCII.GetString(pdf));
                await File.WriteAllBytesAsync(stem + ".pdf", pdf);
            }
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
        await CheckTypography(page, browserName, folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, browserName + ".pdf"), pdf);
        byte[] vector = await page.EvaluateAsync<byte[]>("() => Array.from(host.vectorPdf())");
        string contents = System.Text.Encoding.ASCII.GetString(vector);
        Assert.Contains("/Count 3", contents);
        Assert.Contains("/Subtype /Type3", contents);
        Assert.Contains("/ToUnicode", contents);
        Assert.Contains("/Subtype /Link", contents);
        Assert.Contains("/ShadingType 2", contents);
        Assert.Contains("/ShadingType 3", contents);
        Assert.Contains("/SMask << /S /Luminosity", contents);
        Assert.Contains(" TJ", contents);
        await File.WriteAllBytesAsync(Path.Combine(folder, browserName + "-vector.pdf"), vector);

        await page.EvaluateAsync("""
            async gpu => {
                const svg = host.advancedSvg();
                if (svg[3] || svg[2*4] < 235 || svg[12*4+3] || !svg.slice(48*16*4).some(v => v))
                    throw Error("SVG gradient, mask, offset or text failed");
                if (svg[4*33+1] !== 255 || svg[4*(5*48+38)+3] !== 0) throw Error("Boolean fill failed");
                if (gpu && await host.shaderRecovery() !== 2) throw Error("Shader recovery corrupted the surface");
                for (const [w,h] of [[1,1],[9,17],[37,25]]) {
                    const bytes = Uint8Array.from({ length: 4*w*h }, (_, i) => (i*73 ^ i>>3) & 255);
                    for (let id=0; id<=9; id++) {
                        if (!gpu && (id===7 || id===8)) continue;
                        const expected = await host.advanced(bytes, w, 2, id);
                        const actual = await host.advanced(bytes, w, gpu ? 1 : 0, id);
                        if (!actual.length || actual.length !== expected.length) throw Error("Wrong image size " + id);
                        for (let i=0; i<actual.length; i++) {
                            if (Math.abs(actual[i]-expected[i]) > (id === 7 ? 1 : 0))
                                throw Error("Extended mismatch " + [id,w,h,i,expected[i],actual[i]]);
                        }
                    }
                }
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
