using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Dnet.NetWasm.BrowserTests;

public sealed class DoclingLabTests
{
    private sealed class LabTheoryAttribute : TheoryAttribute
    {
        public LabTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_DOCLING_LAB") != "true")
                Skip = "Run samples/Dnet.NetWasm.DoclingLab/test.sh against its AOT publish.";
        }
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Local_conversion_preview_chunks_and_downloads(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1360, Height = 880 } });
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.Strict + " docling-lab-worker");
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        bool referenceRequested = false;
        page.PageError += (_, error) => errors.Add(error);
        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/reference/", StringComparison.Ordinal)) referenceRequested = true;
            if (request.Method != "GET" || request.Url.StartsWith("http", StringComparison.Ordinal) && !new Uri(request.Url).IsLoopback)
                errors.Add(request.Url);
        };
        page.SetDefaultTimeout(10000);
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/docling-lab/");
        await page.GotoAsync(url + "/");
        await Ready();
        await Assertions.Expect(page.Locator("#paper h1")).ToHaveTextAsync("Una noche en el Teide");
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("# Una noche en el Teide");
        await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + ".png") });
        Assert.False(referenceRequested);
        await page.ClickAsync("#compare");
        await Assertions.Expect(page.Locator("#verdict")).ToHaveTextAsync("Primera diferencia en la línea 5", new() { Timeout = 20000 });
        await Assertions.Expect(page.Locator("#managed .difference")).ToContainTextAsync("teide.svg");
        await Assertions.Expect(page.Locator("#rust .difference")).ToContainTextAsync("<!-- image -->");
        await Assertions.Expect(page.Locator("#rust-title")).ToContainTextAsync("2.100.1");
        await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + "-compare.png") });
        Assert.Contains("<!-- image -->", await Download("teide.rust.md", "#rust-save"));
        using var diff = JsonDocument.Parse(await Download("teide.diff.json", "#diff-save"));
        Assert.Equal(5, diff.RootElement[0].GetProperty("line").GetInt32());
        if (diff.RootElement.GetArrayLength() > 1)
        {
            await page.ClickAsync("#next-diff");
            await Assertions.Expect(page.Locator("#diff-number")).ToContainTextAsync("2 /");
        }
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#comparison")).ToBeHiddenAsync();
        await page.ClickAsync("#more");
        await Assertions.Expect(page.Locator("#scale")).ToHaveTextAsync("110%");
        await page.ClickAsync("#theme");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "light");
        await page.SelectOptionAsync("#lang", "en");
        await Assertions.Expect(page.Locator("#pick")).ToHaveTextAsync("Open file");

        const string input = "# Sección\n\nuno dos tres cuatro cinco\n\n## Segunda\n\n<img src='bad' onerror='alert(1)'>";
        await Load("acta.md", Encoding.UTF8.GetBytes(input));
        await Assertions.Expect(page.Locator("#paper img")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#paper")).ToContainTextAsync("<img");
        Assert.Equal(input, await Download("acta.md"));
        await page.ClickAsync("[data-view=blocks]");
        await Assertions.Expect(page.Locator(".item")).ToHaveCountAsync(4);
        await page.ClickAsync("[data-view=chunks]");
        await page.FillAsync("#words", "3");
        await page.ClickAsync("#settings button");
        await Assertions.Expect(page.Locator("#error")).ToContainTextAsync("Overlap");
        await page.FillAsync("#overlap", "1");
        await page.ClickAsync("#settings button");
        await Ready();
        using var chunks = JsonDocument.Parse(await Download("acta.chunks.json"));
        Assert.Equal("tres cuatro cinco", chunks.RootElement[1].GetProperty("text").GetString());
        Assert.Equal("Sección / Segunda", chunks.RootElement[2].GetProperty("section").GetString());
        await page.SelectOptionAsync("#mode", "bytes");
        await page.FillAsync("#words", "16");
        await page.ClickAsync("#settings button");
        await Ready();
        using var tokens = JsonDocument.Parse(await Download("acta.chunks.json"));
        foreach (var item in tokens.RootElement.EnumerateArray())
        {
            Assert.NotEmpty(item.GetProperty("id").GetString()!);
            Assert.InRange(item.GetProperty("units").GetInt32(), 1, 16);
        }
        await page.SetViewportSizeAsync(375, 812);
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth && document.querySelector('#download').getBoundingClientRect().right <= innerWidth"));

        using var word = new MemoryStream();
        using (var zip = new ZipArchive(word, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                <w:body><w:p><w:r><w:t>Informe anual</w:t></w:r></w:p>
                <w:tbl>
                  <w:tr><w:tc><w:p><w:r><w:t>Sitio</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Altitud</w:t></w:r></w:p></w:tc></w:tr>
                  <w:tr><w:tc><w:p><w:r><w:t>A</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>100</w:t></w:r></w:p></w:tc></w:tr>
                </w:tbl></w:body></w:document>
                """);
        await Load("informe.docx", word.ToArray());
        await Assertions.Expect(page.Locator("#paper th")).ToHaveTextAsync(["Sitio", "Altitud"]);
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["A", "100"]);
        string table = await Download("informe.md");
        Assert.Equal("Informe anual\n\n| Sitio   |   Altitud |\n|---------|-----------|\n| A       |       100 |", table);
        await CompareEqual();
        await Load("table.md", Encoding.UTF8.GetBytes(table));
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["A", "100"]);
        await CompareEqual();
        await page.SetViewportSizeAsync(1360, 880);
        await page.SelectOptionAsync("#format", "csv:1");
        Assert.Equal("Sitio,Altitud\r\nA,100", await Download("table.csv", "#export"));
        await page.SelectOptionAsync("#format", "json");
        var json = await Download("table.json", "#export");
        string rustMarkdown = await page.EvaluateAsync<string>("""
            async value => {
                const rust = await import("./reference/docling_wasm.js");
                await rust.default();
                return rust.convert(new TextEncoder().encode(value),"table.json","md");
            }
            """, json);
        Assert.Equal(table, rustMarkdown.TrimEnd());
        await Load("result.json", Encoding.UTF8.GetBytes(json));
        Assert.Equal(table, await Download("result.md"));
        await Load("data.csv", "name,value\nlocal,42"u8.ToArray());
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["local", "42"]);
        await page.SelectOptionAsync("#format", "html");
        Assert.Contains("<td>local</td>", await Download("data.html", "#export"));
        await Load("tiny.md", "![pixel](data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=)"u8.ToArray());
        await Assertions.Expect(page.Locator("#paper img")).ToHaveAttributeAsync("alt", "pixel");
        Assert.True(await page.Locator("#paper img").EvaluateAsync<bool>("async el => { await el.decode(); return el.naturalWidth === 1; }"));
        await page.SelectOptionAsync("#format", "png:0");
        var png = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync("#export"));
        Assert.Equal("tiny-0.png", png.SuggestedFilename);
        Assert.True((await File.ReadAllBytesAsync(await png.PathAsync())).AsSpan().StartsWith(new byte[] { 137, 80, 78, 71 }));
        await page.ClickAsync("#benchmark");
        await page.SelectOptionAsync("#runs", "1");
        await page.ClickAsync("#suite");
        await Assertions.Expect(page.Locator("#bench-status")).ToHaveTextAsync("Tests completed · 7", new() { Timeout = 30000 });
        await Assertions.Expect(page.Locator("#history tbody tr")).ToHaveCountAsync(7);
        string csv = await Download("docling-benchmark.csv", "#history-csv");
        Assert.Contains("headings.md", csv);
        Assert.Equal(7, csv.Split("\"match\"", StringSplitOptions.None).Length - 1);
        await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + "-bench.png") });
        await page.ClickAsync("#clear");
        await Assertions.Expect(page.Locator("#history tbody tr")).ToHaveCountAsync(0);
        await page.ClickAsync("#bench form button");
        string longFile = string.Join("\n\n", Enumerable.Repeat("Paragraph", 305));
        await Load("long.md", Encoding.UTF8.GetBytes(longFile));
        await page.ClickAsync("[data-view=blocks]");
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Partial view");
        await Assertions.Expect(page.Locator("#download")).ToBeDisabledAsync();
        await page.ClickAsync("[data-view=markdown]");
        Assert.Equal(longFile, await Download("long.md"));
        if (browserName == "chromium")
        {
            var source = await context.NewPageAsync();
            await source.SetContentAsync("<p>Digital PDF</p>");
            await Load("paper.pdf", await source.PdfAsync());
            await Assertions.Expect(page.Locator("#paper")).ToContainTextAsync("Digital PDF");
            Assert.Equal("Digital PDF", await Download("paper.md"));
            await page.ClickAsync("#compare");
            await Assertions.Expect(page.Locator("#verdict")).ToContainTextAsync("did not detect a text layer");
            await page.ClickAsync("#comparison form button");
            Assert.Equal("Digital PDF", await Download("paper.md"));
            const string sentence = "Digital PDF with more than fifty characters in a sentence.";
            await source.SetContentAsync("<p>" + sentence + "</p>");
            await Load("sentence.pdf", await source.PdfAsync());
            Assert.Equal(sentence, await Download("sentence.md"));
            await CompareEqual();
            await page.ClickAsync("#original");
            await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 1");
            await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + "-pdf.png") });
            await page.UncheckAsync("#boxes");
            await page.ClickAsync("#pdf-view form button");
        }
        await page.SetInputFilesAsync("#file", new FilePayload { Name = "bad.pdf", MimeType = "application/pdf", Buffer = [1] });
        await Assertions.Expect(page.Locator("#error")).ToContainTextAsync("Could not read");
        await Assertions.Expect(page.Locator("#download")).ToBeDisabledAsync();
        await page.ClickAsync("#sample");
        await Ready();
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("teide.md");
        Assert.Empty(errors);
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));

        async Task Ready()
        {
            await page.Locator("#workspace[aria-busy=false]").WaitForAsync();
            await Assertions.Expect(page.Locator("#error")).ToBeHiddenAsync();
        }

        async Task Load(string name, byte[] bytes)
        {
            await page.SetInputFilesAsync("#file", new FilePayload { Name = name, MimeType = "application/octet-stream", Buffer = bytes });
            await Ready();
            await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync(name);
        }

        async Task CompareEqual()
        {
            await page.ClickAsync("#compare");
            await Assertions.Expect(page.Locator("#verdict")).ToHaveTextAsync("Match except for line endings", new() { Timeout = 20000 });
            await Assertions.Expect(page.Locator(".difference")).ToHaveCountAsync(0);
            await page.ClickAsync("#comparison form button");
        }

        async Task<string> Download(string expected, string selector = "#download")
        {
            var download = await page.RunAndWaitForDownloadAsync(() => page.ClickAsync(selector));
            Assert.Equal(expected, download.SuggestedFilename);
            return await File.ReadAllTextAsync(await download.PathAsync());
        }
    }
}
