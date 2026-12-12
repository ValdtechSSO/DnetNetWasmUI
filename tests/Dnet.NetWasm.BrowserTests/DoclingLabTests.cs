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
