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
        var variable = GraphicsFontFixture.Create(await File.ReadAllBytesAsync(roboto));
        var instance = FontFace.Load(variable,new Dictionary<string,float>{{"wght",900}},1);
        var expected = Paragraph.Layout("😀",96,new TextStyle(72,new Rgba(0,0,255,255)){Font=instance}).Render();
        var colour = await page.EvaluateAsync<byte[]>("b => Array.from(host.variableColour(Uint8Array.from(atob(b), c => c.charCodeAt(0))))",
            Convert.ToBase64String(variable));
        Assert.Equal(expected.Pixels.ToArray(),colour);
        var gradient = GraphicsFontFixture.Create(await File.ReadAllBytesAsync(roboto), gradient:true);
        var font = FontFace.Load(gradient,new Dictionary<string,float>{{"wght",900}},1);
        var reference = Paragraph.Layout("😀",96,new TextStyle(72,new Rgba(0,0,255,255)){ Font=font }).Render();
        foreach (bool woff2 in new[] { false, true })
        {
            var bytes = WebFontFixture.Wrap(gradient,woff2);
            var result = await page.EvaluateAsync<byte[]>("b => Array.from(host.variableColour(Uint8Array.from(atob(b), c => c.charCodeAt(0))))",
                Convert.ToBase64String(bytes));
            Assert.Equal(reference.Pixels.ToArray(),result);
        }
        // Optional real web fonts (including transformed glyf/loca) stay outside the repository.
        if (Environment.GetEnvironmentVariable("DNET_IMAGE_WEBFONT") is { Length: > 0 } stemPath)
        {
            var ttf = FontFace.Load(await File.ReadAllBytesAsync(stemPath+".ttf"));
            string sample = string.Concat(Enumerable.Range(0x20,0xffdf).Where(ttf.Supports).Take(12).Select(char.ConvertFromUtf32));
            Assert.NotEmpty(sample);
            var baseline = Paragraph.Render(sample,360,new TextStyle(32,new Rgba(15,23,45,255)) { Font=ttf },
                new ParagraphOptions { Alignment = TextAlignment.Start, Ellipsis = true, MaxLines = 4 });
            foreach (string ext in new[] { ".woff", ".woff2" })
            {
                string packed = Convert.ToBase64String(await File.ReadAllBytesAsync(stemPath+ext));
                var pixels = await page.EvaluateAsync<byte[]>(
                    "([b,s]) => Array.from(host.internationalPixels(Uint8Array.from(atob(b),c=>c.charCodeAt(0)),s))",
                    new[] { packed,sample });
                Assert.Equal(baseline.Pixels.ToArray(),pixels);
            }
        }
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
        var animation = await page.EvaluateAsync<byte[]>("() => Array.from(host.animation())");
        Assert.Equal(255, animation[4 * (4 * 32 + 14)]);
        Assert.Equal(0, animation[4 * (4 * 32 + 4) + 3]);
        const string clip = """
            {"w":64,"h":24,"fr":10,"op":12,"layers":[{"ty":0,"refId":"sub","masksProperties":[
            {"mode":"a","pt":{"k":{"v":[[0,0],[40,0],[40,24],[0,24]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]],"c":true}}}]}],
            "assets":[{"id":"sub","layers":[{"ty":5,"ks":{"p":{"k":[4,18]}},"t":{"d":{"k":[{"t":0,"s":{"t":"Hi","s":18,"fc":[1,1,1]}}]}}},
            {"ty":4,"shapes":[{"ty":"rc","s":{"k":[64,24]},"p":{"k":[32,12]}},
            {"ty":"gf","s":{"k":[0,0]},"e":{"k":[64,0]},"g":{"p":2,"k":{"k":[0,1,0,0,1,0,0,1]}}}]}]}]}
            """;
        byte[] frame = await page.EvaluateAsync<byte[]>("s => Array.from(host.lottieFrame(s,5))",clip);
        Assert.True(frame[0] > 240);
        Assert.Equal(0,frame[4*46+3]);
        Assert.True(frame.Where((_,i) => i%4 == 1).Max() > 180); // white text over a red-blue gradient
        byte[] dots = await page.EvaluateAsync<byte[]>("s => Array.from(host.dashed(s))",
            """<svg viewBox="0 0 32 8"><path d="M0 4H32" stroke="red" stroke-width="4" stroke-dasharray="4 4"/></svg>""");
        Assert.Equal(255,dots[(32*4+1)*4]);
        Assert.Equal(0,dots[(32*4+6)*4+3]);
        var profile = Dnet.Image.ColorManagement.IccProfile.Srgb.Bytes.ToArray();
        byte[] outlined = await page.EvaluateAsync<byte[]>("s => Array.from(host.profiledPdf(Uint8Array.from(atob(s),c=>c.charCodeAt(0))))",
            Convert.ToBase64String(profile));
        Assert.Contains("/Outlines",System.Text.Encoding.ASCII.GetString(outlined));
        Assert.True(outlined.AsSpan().IndexOf(profile) > 0);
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
        await File.WriteAllBytesAsync(Path.Combine(folder,browserName+"-profiled.pdf"),outlined);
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
                const layered = host.layeredSvg();
                if (layered[0] !== 255 || layered[6*4+3] || layered[24*4+3] || layered[46*4+2] !== 255)
                    throw Error("SVG pattern, mask or filter graph failed");
                if (!layered.slice(96*12*4).some((v,i,a) => i%4===2 && v===255 && a[i-1]===0))
                    throw Error("SVG span colour missing");
                const svg = host.advancedSvg();
                if (svg[3] || svg[2*4] < 235 || svg[12*4+3] || !svg.slice(48*16*4).some(v => v))
                    throw Error("SVG gradient, mask, offset or text failed");
                if (svg[4*33+1] !== 255 || svg[4*(5*48+38)+3] !== 0) throw Error("Boolean fill failed");
                if (gpu && await host.shaderRecovery() !== 2) throw Error("Shader recovery corrupted the surface");
                for (const [w,h] of [[1,1],[9,17],[37,25]]) {
                    const bytes = Uint8Array.from({ length: 4*w*h }, (_, i) => (i*73 ^ i>>3) & 255);
                    for (let id=0; id<=25; id++) {
                        if (!gpu && (id===7 || id===8 || id===22)) continue;
                        const expected = await host.advanced(bytes, w, 2, id);
                        const actual = await host.advanced(bytes, w, gpu ? 1 : 0, id);
                        if (!actual.length || actual.length !== expected.length) throw Error("Wrong image size " + id);
                        for (let i=0; i<actual.length; i++) {
                            if (Math.abs(actual[i]-expected[i]) > (id === 7 ? 1 : 0))
                                throw Error("Extended mismatch " + [id,w,h,i,expected[i],actual[i]]);
                        }
                    }
                }
                // Independent checks catch errors shared by C# and WGSL.
                const pair = new Uint8Array([5,160,20,99, 210,70,20,159]);
                for (const [id, values] of [[23,[5,70,20,99,5,70,20,159]], [24,[210,160,20,99,210,160,20,159]],
                    [25,[250,80,20,99,45,35,20,159]]]) {
                    const actual = await host.advanced(pair,2,gpu ? 1 : 0,id);
                    if (!values.every((v,k) => actual[k] === v)) throw Error("Bad GPU pixel mapping " + id);
                }
                const solid = new Uint8Array([31,112,251,79]);
                const flat = await host.advanced(solid,1,gpu ? 1 : 0,10);
                if (flat.length !== 16*23*4 || !flat.every((v,i) => v === solid[i%4]))
                    throw Error("Bicubic changed a solid colour");
                for (let id=15;id<=21;id++) {
                    const transparent = await host.advanced(new Uint8Array([87,2,224,0]),1,gpu ? 1 : 0,id);
                    if (![27,128,20,128].every((v,i) => v === transparent[i]))
                        throw Error("Blend over transparent backdrop failed: " + id);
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
