namespace Dnet.NetWasm.BrowserTests;

public sealed class DnetImageLabTests
{
    private sealed class LabTheoryAttribute : TheoryAttribute
    {
        public LabTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_IMAGE_LAB") != "true")
                Skip = "Run samples/DnetImageLab/test.sh against its own AOT publish.";
        }
    }

    [LabTheory]
    [InlineData("chromium", true)]
    [InlineData("webkit", false)]
    public async Task Graphics_loads_on_demand_and_renders_all_four_demos(string browserName, bool gpu)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync(new()
        {
            Args = !gpu ? [] : OperatingSystem.IsLinux()
                ? ["--enable-unsafe-webgpu", "--use-angle=swiftshader", "--enable-features=Vulkan", "--use-vulkan=swiftshader"]
                : ["--enable-unsafe-webgpu", "--use-angle=swiftshader"]
        });
        var context = await browser.NewContextAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.DnetImageLab);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        var requests = new List<string>();
        context.Request += (_, request) => requests.Add(request.Url);
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-image-lab/");
        await page.GotoAsync(url + "/?lang=en");
        await page.Locator("#workspace[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
        Assert.DoesNotContain(requests, r => r.Contains("/graphics", StringComparison.OrdinalIgnoreCase));
        await page.ClickAsync("#graphics");

        async Task<string> Pixels()
        {
            await page.Locator("#studio[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
            await Assertions.Expect(page.Locator("#error")).ToBeHiddenAsync();
            return await page.EvaluateAsync<string>("""
                () => {
                    const canvas = document.getElementById("result");
                    const bytes = canvas.getContext("2d").getImageData(0,0,canvas.width,canvas.height).data;
                    let hash = 2166136261;
                    for (const byte of bytes) hash = Math.imul(hash ^ byte, 16777619);
                    return hash.toString(16);
                }
                """);
        }

        string vector = await Pixels();
        await Assertions.Expect(page.Locator("#caption")).ToHaveTextAsync("Vector landscape");
        await page.ClickAsync("[name=palette][value='2']");
        Assert.NotEqual(vector, await Pixels());
        await page.ClickAsync("#forest");
        var svg = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync("#svg"));
        var source = await File.ReadAllTextAsync((await svg.PathAsync())!);
        Assert.Contains("<linearGradient", source);
        Assert.Contains("#100e3c", source);
        await page.ClickAsync("#reset");
        Assert.Equal(vector, await Pixels());
        await page.ClickAsync("#doc");
        await Assertions.Expect(page.Locator(".doc-action")).ToHaveCountAsync(4);
        await page.Locator(".doc-action").Nth(1).ClickAsync();
        string first = await Pixels();
        await Assertions.Expect(page.Locator("#play")).ToHaveTextAsync("Play");
        await page.Locator("#time").PressAsync("End");
        Assert.Equal(first, await Pixels());
        await page.ClickAsync("#play");
        await Assertions.Expect(page.Locator("#animation .value")).ToHaveTextAsync(
            new System.Text.RegularExpressions.Regex(@"^(0\.[1-9]|[1-7])"));
        await page.ClickAsync("#play");
        Assert.NotEqual(first, await Pixels());
        await page.ClickAsync("[data-demo=typography]");
        string poster = await Pixels();
        await page.FillAsync("#copy", "Árboles y ríos");
        Assert.NotEqual(poster, await Pixels());
        var roboto = Path.Combine(ShowcaseServer.FindRoot(), "src/Dnet.Image/Roboto-Regular.ttf");
        await page.SetInputFilesAsync("#font", new FilePayload
        {
            Name = "variable.ttf", MimeType = "font/ttf",
            Buffer = GraphicsFontFixture.Create(await File.ReadAllBytesAsync(roboto))
        });
        await Assertions.Expect(page.Locator("#axes")).ToContainTextAsync("wght");
        await page.FillAsync("#copy", "😀");
        string regular = await Pixels();
        await page.Locator("#axes input").PressAsync("End");
        Assert.NotEqual(regular, await Pixels());
        await Assertions.Expect(page.Locator("#font")).ToHaveAttributeAsync("accept",".ttf,.woff,.woff2");
        var shaded = GraphicsFontFixture.Create(await File.ReadAllBytesAsync(roboto),gradient:true);
        string? preview = null;
        foreach (bool woff2 in new[] { false, true })
        {
            await page.SetInputFilesAsync("#font",new FilePayload
            {
                Name = woff2 ? "shaded.woff2" : "shaded.woff", MimeType = woff2 ? "font/woff2" : "font/woff",
                Buffer = WebFontFixture.Wrap(shaded,woff2)
            });
            await Assertions.Expect(page.Locator("#axes")).ToContainTextAsync("wght");
            string rendered = await Pixels();
            Assert.NotEqual(regular,rendered);
            if (preview != null) Assert.Equal(preview,rendered);
            preview = rendered;
        }
        await page.ClickAsync("#reset");
        Assert.Equal(poster, await Pixels());
        await page.SetViewportSizeAsync(375, 812);
        await page.SelectOptionAsync("#language", "es");
        await page.ClickAsync("[data-demo=gpu]");
        string automatic = await Pixels();
        await Assertions.Expect(page.Locator("#backend")).ToHaveTextAsync(gpu ? "WebGPU" : "CPU · NetWasm");
        Assert.Equal(!gpu, await page.IsVisibleAsync("#fallback"));
        await page.Locator("#divider").PressAsync("End");
        await page.SelectOptionAsync("#engine", "cpu");
        Assert.Equal(automatic, await Pixels());
        await Assertions.Expect(page.Locator("#backend")).ToHaveTextAsync("CPU · NetWasm");
        await Assertions.Expect(page.Locator("#fallback")).ToBeHiddenAsync();
        await page.Locator("#sepia").PressAsync("Home");
        Assert.NotEqual(automatic, await Pixels());
        var png = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync("#png"));
        var bytes = await File.ReadAllBytesAsync((await png.PathAsync())!);
        Assert.Equal(960, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)));
        Assert.Equal(540, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
        await Assertions.Expect(page.Locator("#caption")).ToHaveTextAsync("Filtros de imagen");
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        Assert.Empty(errors);
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Documentation_covers_both_labs_and_the_generated_image_API(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var context = await browser.NewContextAsync();
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.DnetImageLab);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-image-lab/");
        await page.GotoAsync(url + "/");
        await page.Locator("#workspace[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
        Assert.False(await page.EvaluateAsync<bool>("performance.getEntriesByType('resource').some(r => r.name.includes('/api/'))"));
        await page.ClickAsync("#doc");
        await Assertions.Expect(page.Locator("#doc-title")).ToHaveTextAsync("Documentación");
        await Assertions.Expect(page.Locator("#docs input")).ToBeFocusedAsync();
        await Assertions.Expect(page.Locator(".doc-operation")).ToHaveCountAsync(151);
        await page.ClickAsync("[data-section=precision]");
        await Assertions.Expect(page.Locator(".doc-operation")).ToHaveCountAsync(29);
        await Assertions.Expect(page.Locator(".doc-action").First).ToHaveAttributeAsync("href", "precision.html?lang=es&op=pq-reinhard");
        await page.ClickAsync("[data-section=licenses]");
        await Assertions.Expect(page.Locator(".doc-content h3")).ToHaveTextAsync("Licencias");
        var notices = page.Locator(".doc-licence");
        await Assertions.Expect(notices).ToHaveCountAsync(10);
        foreach (var notice in await notices.AllAsync())
        {
            var href = await notice.Locator("a").GetAttributeAsync("href");
            Assert.NotNull(href);
            Assert.StartsWith(url + "/", href);
            var relative = href[(url.Length + 1)..];
            var path = relative.StartsWith("reference/", StringComparison.Ordinal)
                ? "tools/e2e/image/" + relative
                : relative.Replace("precision/notices/", "src/", StringComparison.Ordinal)
                    .Replace("LICENSE-image-MIT.txt", "LICENSE-image-MIT", StringComparison.Ordinal)
                    .Replace("Dnet.Image/NETWASM-NOTICES.txt", "Dnet.Image.Worker/NETWASM-NOTICES.txt", StringComparison.Ordinal);
            await notice.Locator("summary").ClickAsync();
            var source = await File.ReadAllTextAsync(Path.Combine(ShowcaseServer.FindRoot(), path));
            await Assertions.Expect(notice.Locator("pre")).ToHaveTextAsync(source);
            await notice.Locator("summary").ClickAsync();
        }

        var root = Path.Combine(ShowcaseServer.FindRoot(), "docs", "api");
        foreach (var file in Directory.EnumerateFiles(root, "Dnet.Image*.md", SearchOption.AllDirectories))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var key = name == "Dnet.Image" ? name : name["Dnet.Image.".Length..];
            await page.ClickAsync($"[data-section='{key}']");
            var lines = await File.ReadAllLinesAsync(file);
            await Assertions.Expect(page.Locator("#docs details")).ToHaveCountAsync(lines.Count(l => l.StartsWith("## ", StringComparison.Ordinal)));
            var signatures = lines.Where(l => l.StartsWith("- `", StringComparison.Ordinal)).Select(l => l.Split('`')[1]);
            Assert.Equal(signatures, await page.Locator(".doc-member code").AllTextContentsAsync());
        }
        await page.FillAsync("#docs input", "BilateralFilter");
        await Assertions.Expect(page.Locator(".doc-member")).ToHaveCountAsync(2);
        await Assertions.Expect(page.Locator(".doc-member").First).ToBeVisibleAsync();
        await page.FillAsync("#docs input", "xyz987");
        await Assertions.Expect(page.Locator(".doc-notice")).ToHaveTextAsync("Sin resultados");
        await page.ClickAsync("#docs .icon");
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(1);
        await page.SelectOptionAsync("#language", "en");
        await page.SetViewportSizeAsync(375, 750);
        await page.ClickAsync("#licenses");
        await Assertions.Expect(page.Locator(".doc-content h3")).ToHaveTextAsync("Licenses");
        await Assertions.Expect(page.Locator(".doc-content")).ToContainTextAsync("Independent JPEG Group");
        await page.Keyboard.PressAsync("Escape");
        await page.ClickAsync("#doc");
        await Assertions.Expect(page.Locator("#doc-title")).ToHaveTextAsync("Documentation");
        await page.FillAsync("#docs input", "redimensionar");
        await Assertions.Expect(page.Locator(".doc-operation").First).ToContainTextAsync("Lanczos3");
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
        await page.FillAsync("#docs input", "gaussian_blur");
        await page.ClickAsync("button.doc-action");
        await page.Locator("#workspace[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
        await Assertions.Expect(page.Locator("#op")).ToHaveValueAsync("gaussian_blur");
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(2);
        await page.GotoAsync(url + "/precision.html?lang=en&op=clahe");
        await page.Locator("main[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
        await Assertions.Expect(page.Locator("#group")).ToHaveValueAsync("advanced");
        await Assertions.Expect(page.Locator("#after")).ToContainTextAsync("CLAHE");
        await page.ClickAsync("#licenses");
        await Assertions.Expect(page.Locator(".doc-licence")).ToHaveCountAsync(10);
        await page.ClickAsync("#docs .icon");
        await page.ClickAsync("#doc");
        await Assertions.Expect(page.Locator(".doc-operation")).ToHaveCountAsync(29);
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#docs")).ToBeHiddenAsync();
        await page.ClickAsync("#doc");
        await page.FillAsync("#docs input", "pq-aces");
        await page.ClickAsync("button.doc-action");
        await page.Locator("main[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
        await Assertions.Expect(page.Locator("#group")).ToHaveValueAsync("precision");
        await Assertions.Expect(page.Locator("#after")).ToContainTextAsync("PQ · ACES");
        Assert.Empty(errors);
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Compare_local_images_and_download_results_under_the_deployed_policy(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var context = await browser.NewContextAsync();
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.DnetImageLab);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        page.Response += (_, response) => { if (!response.Ok) errors.Add(response.Url); };
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-image-lab/");
        await page.GotoAsync(url + "/");

        async Task Ready()
        {
            await page.Locator("#workspace[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
            await Assertions.Expect(page.Locator("#error")).ToBeHiddenAsync();
        }

        await Ready();
        await Assertions.Expect(page.Locator("h1")).ToHaveTextAsync("DnetImageLab");
        await Assertions.Expect(page).ToHaveTitleAsync("DnetImageLab · Rust y NetWasm");
        await Assertions.Expect(page.Locator(".net h3")).ToHaveTextAsync("Dnet.Image");
        await Assertions.Expect(page.Locator(".rust h3")).ToHaveTextAsync("Photon");
        await Assertions.Expect(page.Locator(".rust .tag")).ToHaveTextAsync("Rust · SIMD128");
        await Assertions.Expect(page.Locator(".net .tag")).ToContainTextAsync("SIMD");
        var binary = await page.APIRequest.GetAsync(url + "/reference/photon_rs_bg.wasm");
        Assert.True(binary.Ok);
        Assert.Equal("4767fe3c2c8ab802cc228b49b80f39eb35a97d5ad30fbe10b2fe2e8ca8aa18fd",
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(await binary.BodyAsync())));
        await Assertions.Expect(page.Locator("#net")).ToHaveAttributeAsync("aria-label", "Resultado de Dnet.Image en NetWasm");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");
        await Assertions.Expect(page.Locator("#theme")).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(page.Locator("#parity")).ToHaveTextAsync("Píxeles idénticos");
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#runs")).ToHaveValueAsync("10");
        await page.SelectOptionAsync("#language", "en");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "en");
        await Assertions.Expect(page).ToHaveTitleAsync("DnetImageLab · Rust and NetWasm");
        await Assertions.Expect(page.Locator("#net")).ToHaveAttributeAsync("aria-label", "Dnet.Image output in NetWasm");
        await Assertions.Expect(page.Locator("#parity")).ToHaveTextAsync("Identical pixels");
        await Assertions.Expect(page.Locator("#op option:checked")).ToContainTextAsync("Resize");
        await Assertions.Expect(page.Locator("#sampling")).ToHaveAttributeAsync("aria-label", "Resize filter");
        await Assertions.Expect(page.Locator("#decision")).ToContainTextAsync("Per-call medians");
        await Assertions.Expect(page.Locator(".linear-memory")).ToHaveCountAsync(2);
        await Assertions.Expect(page.Locator(".linear-memory").First).ToContainTextAsync("Wasm linear memory");
        await page.ClickAsync("#info");
        await Assertions.Expect(page.Locator("#method")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#method-title")).ToHaveTextAsync("Methodology");
        await Assertions.Expect(page.Locator("#method-content")).ToContainTextAsync("+simd128");
        await Assertions.Expect(page.Locator("#method-content")).ToContainTextAsync("Both builds use SIMD");
        await Assertions.Expect(page.Locator("#method-content a[href$='SIMD.md']")).ToHaveCountAsync(1);
        Assert.EndsWith("?lang=en#method", page.Url);
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#method")).ToBeHiddenAsync();
        await page.SelectOptionAsync("#language", "es");
        await Assertions.Expect(page.Locator("#method-title")).ToHaveTextAsync("Metodología");
        await Assertions.Expect(page.Locator("#method-content")).ToContainTextAsync("Ambas compilaciones usan SIMD");
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(1);
        Assert.True(await page.EvaluateAsync<bool>("""
            () => {
                const [a, b] = ["rust", "net"].map(id => document.getElementById(id));
                return a.width === Math.round(document.querySelector("#thumbnail").naturalWidth / 2)
                    && a.width === b.width && a.height === b.height && a.toDataURL() === b.toDataURL();
            }
            """));
        await page.ClickAsync("button[data-mode=split]");
        await page.Locator("#divider").PressAsync("ArrowRight");
        await Assertions.Expect(page.Locator("#divider")).ToHaveValueAsync("51");
        await page.ClickAsync("button[data-mode=diff]");
        await Assertions.Expect(page.Locator("#diff-summary")).ToContainTextAsync("Δ máx. 0/255");
        await page.ClickAsync("button[data-mode=side]");
        await page.SelectOptionAsync("#metric", "kernel");
        await page.SelectOptionAsync("#runs", "1");
        await Ready();

        var file = Path.Combine(ShowcaseServer.FindRoot(), "samples/Dnet.NetWasm.Showcase/wwwroot/img/blazor-logo.png");
        await page.SetInputFilesAsync("#file", file);
        await Ready();
        await Assertions.Expect(page.Locator("#filename")).ToHaveTextAsync("blazor-logo.png");
        await page.ClickAsync("#clear");
        await page.ClickAsync("#batch");
        await Ready();
        var rows = page.Locator("tbody tr");
        await Assertions.Expect(rows).ToHaveCountAsync(148);
        var exports = await page.EvaluateAsync<string[]>("""
            async () => {
                const rust = await import("./reference/photon_rs.js");
                return Object.keys(rust).filter(n => /^[a-z]/.test(n) && typeof rust[n] === "function"
                    && n !== "default" && n !== "initSync").sort();
            }
            """);
        var results = await rows.EvaluateAllAsync<string[][]>("""
            rows => rows.map(row => [row.cells[1].textContent, row.dataset.status, row.title])
            """);
        Assert.Equal(exports, results.Select(r => r[0]).Order(StringComparer.Ordinal).ToArray());
        Assert.All(results, row =>
        {
            var valid = row[0] switch
            {
                "oil" => row[1] is "ties" or "exact",
                "selective_greyscale" => row[1] == "reference",
                "add_noise_rand" or "pink_noise" => row[1] is "trap" or "random",
                _ => row[1] == "exact"
            };
            Assert.True(valid, string.Join(" ", row));
        });
        await Assertions.Expect(page.Locator("#summary")).ToContainTextAsync("0 diferencias · 0 errores");

        await Assertions.Expect(page.Locator("#summary")).ToContainTextAsync("Solo operación");
        await page.SelectOptionAsync("#metric", "total");
        await Assertions.Expect(page.Locator("#summary")).ToContainTextAsync("Con transferencias");

        async Task<byte[]> Download(string selector)
        {
            var download = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync(selector));
            if (selector == "#csv") Assert.Equal("DnetImageLab.csv", download.SuggestedFilename);
            return await File.ReadAllBytesAsync((await download.PathAsync())!);
        }
        var csv = System.Text.Encoding.UTF8.GetString(await Download("#csv")).ReplaceLineEndings("\n").Split('\n');
        Assert.Equal(297, csv.Length);
        Assert.Contains("Photon build", csv[0]);
        Assert.All(csv.Skip(1), row => Assert.EndsWith("\"Photon 0.3.3 +simd128\"", row));
        Assert.Contains("Wasm after block (bytes)", csv[0]);
        Assert.Contains("Wasm before warmup (bytes)", csv[0]);
        Assert.Contains("Round checks", csv[0]);
        Assert.Contains("Total block (ns)", csv[0]);
        Assert.Contains("Total verdict", csv[0]);
        Assert.Contains(csv, row => row.Contains("\"to_image_data\"") && row.Contains("\"scope\""));
        Assert.Contains(csv, row => row.Contains("\"selective_greyscale\"") && row.Contains("\"parity\""));
        var summary = await page.Locator("#summary").GetAttributeAsync("data-scores");
        Assert.NotNull(summary);
        await page.SelectOptionAsync("#language", "en");
        await Assertions.Expect(page.Locator("#summary")).ToContainTextAsync("148 functions");
        await Assertions.Expect(page.Locator("#summary")).ToHaveAttributeAsync("data-scores", summary);
        await Assertions.Expect(rows).ToHaveCountAsync(148);
        await Assertions.Expect(page.Locator("#filename")).ToHaveTextAsync("blazor-logo.png");
        await Assertions.Expect(page.Locator("#op")).ToHaveValueAsync("base64_to_vec");
        await page.SelectOptionAsync("#language", "es");
        Assert.Equal(148, csv.Count(line => line.Contains("\"NetWasm\"")));
        Assert.Equal(148, csv.Count(line => line.Contains("\"Rust\"")));

        async Task Select(string name)
        {
            await page.SelectOptionAsync("#op", name);
            await Ready();
        }
        await Select("selective_greyscale");
        await Assertions.Expect(page.Locator(".rust .download")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("button[data-mode=diff]")).ToBeDisabledAsync();
        await Select("run");
        await Assertions.Expect(page.Locator("#parity")).ToHaveTextAsync("Texto idéntico");
        async Task CheckOptions(string name, string selector, int expectedCount)
        {
            await Select(name);
            var options = await page.Locator(selector + " option").AllTextContentsAsync();
            Assert.Equal(expectedCount, options.Count);
            foreach (var option in options)
            {
                await page.SelectOptionAsync(selector, new SelectOptionValue { Label = option });
                await Ready();
                await Assertions.Expect(page.Locator("#test-name")).ToContainTextAsync(option);
                if (name == "base64_to_image" && option == "jpeg")
                {
                    // jpeg-decoder 0.3.1 switches IDCT and colour conversion with +simd128.
                    // Pin the observed difference for this fixture. It must never score as exact.
                    await Assertions.Expect(page.Locator("#parity")).ToHaveTextAsync("Diferencias");
                    await page.ClickAsync("button[data-mode=diff]");
                    await Assertions.Expect(page.Locator("#diff-summary")).ToHaveTextAsync(
                        "1101 de 34.596 píxeles distintos · Δ máx. 3/255");
                    await page.ClickAsync("button[data-mode=side]");
                    continue;
                }
                await Assertions.Expect(page.Locator("#parity")).ToHaveTextAsync("Píxeles idénticos");
            }
        }
        await CheckOptions("resize", "#sampling", 5);
        await CheckOptions("filter", "#value", 22);
        await CheckOptions("blend", "#value", 15);
        await CheckOptions("base64_to_image", "#value", 3);
        await CheckOptions("to_image_data", "#value", 2);
        await Assertions.Expect(page.Locator("#note")).ToContainTextAsync("memoria nueva");
        await CheckIndependentSnapshots(page);
        foreach (var format in new[] { "png", "jpeg", "webp" })
        {
            await Select(format);
            var original = await Download(".rust .download");
            if (format == "webp") Assert.Equal("WEBP", System.Text.Encoding.ASCII.GetString(original, 8, 4));
            Assert.Equal(original, await Download(".net .download"));
        }

        await page.SetViewportSizeAsync(390, 844);
        await page.ClickAsync("#theme");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "light");
        await Assertions.Expect(page.Locator("#theme")).ToHaveAttributeAsync("aria-pressed", "false");
        await page.ClickAsync("#theme");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"));
        await page.ClickAsync("#restore");
        await Ready();
        await Assertions.Expect(page.Locator("#filename")).ToHaveTextAsync("Dolomitas.jpg");
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        await page.GotoAsync(url + "/?lang=en#method");
        await Assertions.Expect(page.Locator("#method")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#method-title")).ToHaveTextAsync("Methodology");
        await page.ClickAsync("#method button");
        await Ready();
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        Assert.Empty(errors);
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Earlier_mismatches_survive_later_successful_calls(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var page = await browser.NewPageAsync();
        // One bad byte on the first measured Rust call after warm-up.
        // This route exists only in this test's private browser context.
        await page.RouteAsync("**/measure.mjs", route => route.FulfillAsync(new()
        {
            ContentType = "text/javascript",
            Body = """
                import { measureImage as real } from "./measure.mjs?actual";
                export { measureHelper } from "./measure.mjs?actual";
                let calls = 0;
                export function measureImage(rust, engine, name, ...args) {
                    const result = real(rust, engine, name, ...args);
                    if (rust === engine && name === "invert" && ++calls === 2) result.pixels[0] ^= 1;
                    return result;
                }
                """
        }));
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-image-lab/");
        await page.GotoAsync(url + "/");
        await page.Locator("#workspace[aria-busy=false]").WaitForAsync();
        Assert.True(await page.EvaluateAsync<bool>("""
            async () => {
                const { compare } = await import("./compare.mjs");
                const { verdict } = await import("./benchmark.mjs");
                const request = { id: "invert", pixels: new Uint8Array(64), width: 4, height: 4, runs: 3 };
                const result = await compare(request, () => {});
                const score = verdict({ ...request, ...result }, "total");
                return result.status === "mismatch" && score.outcome === "parity"
                    && result.failure.round === 1 && result.failure.call === 1
                    && result.checks[0].mismatch === 1 && result.checks[2].exact === result.calls
                    && result.results[0].pixels[0] !== result.results[1].pixels[0];
            }
            """));
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Duotone_matches_integer_luma_for_every_RGB_triple_and_preserves_alpha(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var page = await browser.NewPageAsync();
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-image-lab/");
        await page.GotoAsync(url + "/");
        await page.Locator("#workspace[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
        var checkedPixels = await page.EvaluateAsync<int>("""
            async () => {
                const { open } = await import("./browser/DnetImageLab.mjs");
                const { canvasImports, loadPixels, readPixels } = await import("./canvas.mjs");
                const api = await open({ modules: { canvas: canvasImports } });
                try {
                    // One plane per red byte plus three scalar tail pixels.
                    const count = 65536 + 3;
                    const src = new Uint8Array(count * 4);
                    for (let r = 0; r < 256; r++) {
                        for (let p = 0; p < count; p++) {
                            src[p * 4] = r;
                            src[p * 4 + 1] = p >> 8;
                            src[p * 4 + 2] = p;
                            src[p * 4 + 3] = p ^ r;
                        }
                        loadPixels(api, src, count, 1);
                        api.duotone(255, 0, 173, 0, 255, 11);
                        const result = readPixels(api);
                        for (let i = 0; i < src.length; i += 4) {
                            const t = Math.floor((2126 * r + 7152 * src[i+1] + 722 * src[i+2]) / 10000);
                            const u = 256 - t;
                            if (result[i] !== Math.floor(255 * u / 256) ||
                                result[i+1] !== Math.floor(255 * t / 256) ||
                                result[i+2] !== Math.floor((173 * u + 11 * t) / 256) ||
                                result[i+3] !== src[i+3])
                                throw Error("Duotone mismatch at " + [r, src[i+1], src[i+2]]);
                        }
                    }
                    return 256 * count;
                } finally { await api.close(); }
            }
            """);
        Assert.Equal(256 * (65536 + 3), checkedPixels);
    }

    private static async Task CheckIndependentSnapshots(IPage page)
    {
        await page.EvaluateAsync("""
            async () => {
                const { open } = await import("./browser/DnetImageLab.mjs");
                const { canvasImports, imageData, readPixels, loadPixels, canTransferImageData } = await import("./canvas.mjs");
                const api = await open({ modules: { canvas: canvasImports } });
                function check(actual, expected, label) {
                    if (actual.length !== expected.length || actual.some((v, i) => v !== expected[i]))
                        throw Error(label + " changed");
                }
                try {
                    const bytes = new Uint8ClampedArray([10, 25, 30, 0, 100, 107, 40, 125]);
                    const original = bytes.slice();
                    const input = imageData.push(new ImageData(bytes, 2, 1)) - 1;
                    api.load_image_data(input);
                    const live = imageData[api.to_image_data()];
                    const retired = api.to_image_data();
                    const oldView = imageData[retired].data;
                    bytes.fill(0);
                    oldView.fill(0);
                    check(live.data, original, "other snapshot");
                    check(readPixels(api), original, "managed pixels");
                    api.invert();
                    const inverted = readPixels(api);
                    const current = imageData[api.to_image_data(retired + 1)];
                    check(current.data, inverted, "reclaimed storage");
                    if (canTransferImageData && oldView.byteLength !== 0) throw Error("released view still attached");
                    if (live.data.buffer === current.data.buffer) throw Error("live buffers alias");
                    current.data.fill(42);
                    check(readPixels(api), inverted, "managed pixels after output write");
                    check(live.data, original, "live snapshot after output write");
                    // Input handles and differently sized buffers cannot be reclaimed.
                    const copy = imageData[api.to_image_data(input + 1)];
                    check(bytes, new Uint8Array(8), "source storage");
                    check(copy.data, inverted, "copy with foreign handle");
                    api.load(new Uint8Array([9, 8, 7, 6]), 1, 1);
                    const small = imageData[api.to_image_data(imageData.indexOf(current) + 1)];
                    check(small.data, [9, 8, 7, 6], "size fallback");
                    check(live.data, original, "live snapshot after resize");
                    check(copy.data, inverted, "second snapshot after resize");
                    const handles = imageData.length;
                    const padded = new Uint8Array([99, 1, 2, 3, 0, 4, 5, 6, 255, 88]);
                    const view = padded.subarray(1, 9);
                    loadPixels(api, view, 2, 1);
                    const first = readPixels(api);
                    view.fill(12);
                    check(readPixels(api), [1, 2, 3, 0, 4, 5, 6, 255], "source independence");
                    loadPixels(api, view, 2, 1);
                    api.invert();
                    check(first, [1, 2, 3, 0, 4, 5, 6, 255], "prior result after reuse");
                    check(view, new Uint8Array(8).fill(12), "input after in-place filter");
                    loadPixels(api, view, 1, 2);
                    check(readPixels(api), view, "same length with different dimensions");
                    if (api.imageWidth() !== 1 || api.imageHeight() !== 2) throw Error("stale size");
                    if (imageData.length !== handles) throw Error("retained upload handles");
                } finally {
                    imageData.length = 0;
                    await api.close();
                }
            }
            """);
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Precision_module_preserves_RGBA16_in_the_worker_and_export(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var context = await browser.NewContextAsync();
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.DnetImageLab);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        var requests = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        page.Request += (_, request) => requests.Add(request.Url);
        page.Console += (_, message) => { if (message.Type is "warning" or "error") errors.Add(message.Text); };
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-image-lab/");
        await page.GotoAsync(url + "/?lang=en");
        await page.Locator("#workspace[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
        Assert.DoesNotContain(requests, r => r.Contains("precision", StringComparison.OrdinalIgnoreCase));
        await page.ClickAsync("#precision");
        await Assertions.Expect(page).ToHaveTitleAsync("DnetImageLab · RGBA16");
        await Assertions.Expect(page.Locator("h1")).ToHaveTextAsync("DnetImageLab");
        async Task Ready()
        {
            await page.Locator("main[aria-busy=false]").WaitForAsync(new() { Timeout = 120000 });
            Assert.True(await page.Locator("#error").IsHiddenAsync(), string.Join("\n", errors));
        }
        await Ready();
        await Assertions.Expect(page.Locator("#action")).ToHaveTextAsync("Function");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");
        await page.SelectOptionAsync("#runs", "9");
        await page.ClickAsync("#batch");
        await Ready();
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(ImagePrecision.PrecisionScene.Count);
        var file = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync("#save"));
        Assert.Equal("DnetImageLab-rgba16.json", file.SuggestedFilename);
        var json = await File.ReadAllTextAsync((await file.PathAsync())!);
        var folder = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/image/medium");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, browserName + ".json"), json);
        using var report = System.Text.Json.JsonDocument.Parse(json);
        var rows = report.RootElement.GetProperty("results");
        var scene = new ImagePrecision.PrecisionScene();
        await page.EvaluateAsync("""
            async () => {
                const host = await (await import("./precision/browser/ImagePrecision.mjs")).open();
                host.prepare(new Uint8Array());
                window.precisionHost = host;
            }
            """);
        for (int id = 0; id < ImagePrecision.PrecisionScene.Count; id++)
        {
            var bytes = Convert.FromBase64String(await page.EvaluateAsync<string>("""
                id => {
                    const host = window.precisionHost;
                    host.run(id);
                    const bytes = host.pixels();
                    let raw = "";
                    for (let i = 0; i < bytes.length; i += 16384)
                        raw += String.fromCharCode(...bytes.subarray(i, i + 16384));
                    return btoa(raw);
                }
                """, id));
            var expected = scene.Run(id);
            var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(bytes.AsSpan()).ToArray();
            Assert.Equal(expected[0].Pixels.Length, samples.Length);
            int max = 0, differences = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                int delta = Math.Abs(samples[i] - expected[0].Pixels[i]);
                max = Math.Max(max, delta);
                if (delta != 0) differences++;
            }
            Assert.True(max == 0, $"{browserName} case {id}, {differences} differences, maximum {max}");
            uint hash = 2166136261;
            foreach (byte value in bytes) hash = unchecked((hash ^ value) * 16777619);
            Assert.Equal(hash.ToString("x8"), rows[id].GetProperty("digest").GetString());
            Assert.Equal(9, rows[id].GetProperty("ms").GetArrayLength());
        }
        await page.EvaluateAsync("() => window.precisionHost.close()");
        var png = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync("#png"));
        var export = Dnet.Image.ModernFormats.ImageDocument16.Load(await File.ReadAllBytesAsync((await png.PathAsync())!));
        Assert.Equal(16, export.BitDepth);
        Assert.True(scene.Image[0].Pixels.SequenceEqual(export[0].Pixels));
        await Ready();
        await page.SelectOptionAsync("#language", "es");
        await page.SetViewportSizeAsync(375, 812);
        await Assertions.Expect(page.Locator("#action")).ToHaveTextAsync("Función");
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"));
        await page.SetInputFilesAsync("#file", (await png.PathAsync())!);
        await Ready();
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("tbody tr td:last-child")).ToHaveTextAsync(rows[15].GetProperty("digest").GetString()!);
        await page.ClickAsync("#reset");
        await Ready();
        await Assertions.Expect(page.Locator("#before")).ToHaveTextAsync("Rampa original");
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        await page.SetInputFilesAsync("#file", new FilePayload
        {
            Name = "broken.png", MimeType = "image/png", Buffer = [137, 80, 78, 71]
        });
        await Assertions.Expect(page.Locator("#error")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#png")).ToBeDisabledAsync();
        await page.ClickAsync("#reset");
        await Ready();
        await Assertions.Expect(page.Locator("#png")).ToBeEnabledAsync();

        await page.GotoAsync(url + "/precision.html?lang=es&group=advanced");
        await Ready();
        await Assertions.Expect(page.Locator("#before")).ToHaveTextAsync("Documento inclinado");
        await Assertions.Expect(page.Locator("#analysis")).ToContainTextAsync("Inclinación");
        await page.SelectOptionAsync("#runs", "3");
        await page.ClickAsync("#batch");
        await Ready();
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(ImagePrecision.PrecisionScene.AdvancedCount);
        await Assertions.Expect(page.Locator("#analysis")).ToContainTextAsync("PSNR");
        var scanFile = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync("#save"));
        var scanJson = await File.ReadAllTextAsync((await scanFile.PathAsync())!);
        var scanFolder = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/image/perf");
        Directory.CreateDirectory(scanFolder);
        await File.WriteAllTextAsync(Path.Combine(scanFolder, "lab-advanced-" + browserName + ".json"), scanJson);
        using var scanReport = System.Text.Json.JsonDocument.Parse(scanJson);
        var scanRows = scanReport.RootElement.GetProperty("results");
        var scan = new ImagePrecision.PrecisionScene(chart: true);
        for (int i = 0; i < ImagePrecision.PrecisionScene.AdvancedCount; i++)
        {
            int id = ImagePrecision.PrecisionScene.Count + i;
            var expected = scan.Run(id);
            uint hash = 2166136261;
            foreach (ushort value in expected[0].Pixels.ToArray())
            {
                hash = unchecked((hash ^ (byte)value) * 16777619);
                hash = unchecked((hash ^ ((uint)value >> 8)) * 16777619);
            }
            Assert.Equal(id, scanRows[i].GetProperty("id").GetInt32());
            Assert.Equal(hash.ToString("x8"), scanRows[i].GetProperty("digest").GetString());
            if (id == 21)
                Assert.InRange(scanRows[i].GetProperty("analysis").GetProperty("skewDegrees").GetDouble(), 4, 7);
            if (id == 22 || id == 23)
                Assert.True(scanRows[i].GetProperty("analysis").GetProperty(id == 22 ? "lines" : "corners").GetInt32() > 0);
            if (id == 28)
            {
                var metrics = scanRows[i].GetProperty("analysis");
                Assert.Equal(scan.Detail, metrics.GetProperty("psnrDb").GetDouble(), 8);
                Assert.Equal(scan.Similarity, metrics.GetProperty("ssim").GetDouble(), 8);
            }
        }
        await page.SelectOptionAsync("#language", "en");
        await Assertions.Expect(page.Locator("#before")).ToHaveTextAsync("Tilted scan");
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"));
        await page.SelectOptionAsync("#group", "precision");
        await Ready();
        await page.SelectOptionAsync("#op", "7");
        await page.ClickAsync("#run");
        await Ready();
        var proof = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync("#png"));
        var proofBytes = await File.ReadAllBytesAsync((await proof.PathAsync())!);
        var proofDoc = Dnet.Image.ModernFormats.ImageDocument16.Load(proofBytes);
        Assert.True(scene.Run(7)[0].Pixels.SequenceEqual(proofDoc[0].Pixels));
        await Ready();
        await page.SetInputFilesAsync("#file", new FilePayload
        {
            Name = "proof.png", MimeType = "image/png", Buffer = proofBytes
        });
        await Ready();
        await page.SelectOptionAsync("#group", "advanced");
        await Ready();
        await Assertions.Expect(page.Locator("#before")).ToHaveTextAsync("proof.png");
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
    }
}
