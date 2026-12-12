namespace Dnet.NetWasm.BrowserTests;

public sealed class PhotonLabTests
{
    private sealed class LabTheoryAttribute : TheoryAttribute
    {
        public LabTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_PHOTON_LAB") != "true")
                Skip = "Run samples/Dnet.NetWasm.PhotonLab/test.sh against its own AOT publish.";
        }
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Compare_local_images_and_download_results_under_the_deployed_policy(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var context = await browser.NewContextAsync();
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.PhotonLab);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        page.Response += (_, response) => { if (!response.Ok) errors.Add(response.Url); };
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/photon-lab/");
        await page.GotoAsync(url + "/");

        async Task Ready()
        {
            await page.Locator("#workspace[aria-busy=false]").WaitForAsync(new() { Timeout = 60000 });
            await Assertions.Expect(page.Locator("#error")).ToBeHiddenAsync();
        }

        await Ready();
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");
        await Assertions.Expect(page.Locator("#theme")).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(page.Locator("#parity")).ToHaveTextAsync("Píxeles idénticos");
        await Assertions.Expect(page.Locator("tbody tr")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#runs")).ToHaveValueAsync("10");
        await page.SelectOptionAsync("#language", "en");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "en");
        await Assertions.Expect(page.Locator("#parity")).ToHaveTextAsync("Identical pixels");
        await Assertions.Expect(page.Locator("#op option:checked")).ToContainTextAsync("Resize");
        await Assertions.Expect(page.Locator("#sampling")).ToHaveAttributeAsync("aria-label", "Resize filter");
        await Assertions.Expect(page.Locator("#decision")).ToContainTextAsync("Per-call medians");
        await page.ClickAsync("#info");
        await Assertions.Expect(page.Locator("#method")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#method-title")).ToHaveTextAsync("Methodology");
        await Assertions.Expect(page.Locator("#method-content")).ToContainTextAsync("SIMD");
        Assert.EndsWith("?lang=en#method", page.Url);
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#method")).ToBeHiddenAsync();
        await page.SelectOptionAsync("#language", "es");
        await Assertions.Expect(page.Locator("#method-title")).ToHaveTextAsync("Metodología");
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
            return await File.ReadAllBytesAsync((await download.PathAsync())!);
        }
        var csv = System.Text.Encoding.UTF8.GetString(await Download("#csv")).Split('\n');
        Assert.Equal(297, csv.Length);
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
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/photon-lab/");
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

    private static async Task CheckIndependentSnapshots(IPage page)
    {
        await page.EvaluateAsync("""
            async () => {
                const { open } = await import("./browser/Dnet.NetWasm.PhotonLab.mjs");
                const { canvasImports, imageData, readPixels, canTransferImageData } = await import("./canvas.mjs");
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
                } finally {
                    imageData.length = 0;
                    await api.close();
                }
            }
            """);
    }
}
