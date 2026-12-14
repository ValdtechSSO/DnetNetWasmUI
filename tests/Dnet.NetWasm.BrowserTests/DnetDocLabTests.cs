using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Dnet.NetWasm.BrowserTests;

public sealed class DnetDocLabTests
{
    private sealed class LabTheoryAttribute : TheoryAttribute
    {
        public LabTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_DOC_LAB") != "true")
                Skip = "Run samples/DnetDocLab/test.sh against its AOT publish.";
        }
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Documentation_links_to_lab_features_and_both_generated_assemblies(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var context = await browser.NewContextAsync();
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.DnetDocLab);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-doc-lab/");
        await page.GotoAsync(url + "/");
        await Assertions.Expect(page.Locator("#paper h1")).ToHaveTextAsync("Una noche en el Teide");
        Assert.False(await page.EvaluateAsync<bool>("performance.getEntriesByType('resource').some(r => r.name.includes('/api/') || r.name.endsWith('/docs.mjs'))"));
        var doc = page.Locator("#doc");
        var search = page.Locator("#doc-search");
        await Assertions.Expect(doc).ToHaveAccessibleNameAsync("Documentación");
        await doc.PressAsync("Enter");
        await Assertions.Expect(search).ToBeFocusedAsync();
        await Assertions.Expect(page.Locator("#doc-title")).ToHaveTextAsync("Documentación");
        foreach (var (section, count) in new[] {
            ("files",7), ("pdf",7), ("comparison",5), ("blocks",6), ("chunks",4), ("forms",5), ("export",6), ("bench",6) })
        {
            await page.ClickAsync($"#docs [data-section='{section}']");
            await Assertions.Expect(page.Locator(".doc-operation")).ToHaveCountAsync(count);
        }
        foreach (var (key,assembly) in new[] { ("Dnet.Docling","Dnet.Docling"), ("Rendering","Dnet.Docling.Rendering") })
        {
            await page.ClickAsync($"#docs [data-section='{key}']");
            var source = Path.Combine(ShowcaseServer.FindRoot(),"docs","api",assembly,"Dnet.Docling.md");
            var lines = await File.ReadAllLinesAsync(source);
            await Assertions.Expect(page.Locator("#docs details")).ToHaveCountAsync(lines.Count(line => line.StartsWith("## ",StringComparison.Ordinal)));
            var members = lines.Where(line => line.StartsWith("- `",StringComparison.Ordinal)).Select(line => line.Split('`')[1]);
            Assert.Equal(members,await page.Locator(".doc-member code").AllTextContentsAsync());
        }
        await search.FillAsync("ConvertProtectedPdfAsync");
        await Assertions.Expect(page.Locator(".doc-member code", new() { HasText = "ConvertProtectedPdfAsync(" })).ToBeVisibleAsync();
        await search.FillAsync("no-such-method-123");
        await Assertions.Expect(page.Locator(".doc-notice")).ToHaveTextAsync("Sin resultados");
        await search.FillAsync("mapa de diferencias por pixel");
        await Assertions.Expect(page.Locator(".doc-operation")).ToContainTextAsync("umbral");
        await search.FillAsync("");
        await search.PressAsync("Escape");
        await Assertions.Expect(doc).ToBeFocusedAsync();
        await doc.ClickAsync();
        await page.ClickAsync("#docs [data-section='pdf']");
        await Assertions.Expect(page.Locator(".doc-action")).ToHaveCountAsync(0);
        await search.FillAsync("Informe de conversión");
        await page.ClickAsync(".doc-action");
        await Assertions.Expect(page.Locator("#report")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.ClickAsync("#lang [role=combobox]");
        await page.ClickAsync(".lab-option[data-value=en]");
        await page.SetViewportSizeAsync(375,750);
        await page.ClickAsync("[data-layout=preview]");
        await doc.ClickAsync();
        await Assertions.Expect(page.Locator("#doc-title")).ToHaveTextAsync("Documentation");
        await search.FillAsync("PageRenderCache");
        await Assertions.Expect(page.Locator("#docs details[open]")).ToBeVisibleAsync();
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth && document.querySelector('#docs').scrollWidth <= document.querySelector('#docs').clientWidth"));
        await search.FillAsync("tamaño y solapamiento");
        await Assertions.Expect(page.Locator(".doc-operation")).ToContainTextAsync("Size and overlap");
        await page.ClickAsync(".doc-action");
        await Assertions.Expect(page.Locator("#docs")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#settings")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("teide.md");
        await doc.ClickAsync();
        await Assertions.Expect(search).ToHaveValueAsync("");
        await page.ClickAsync("#docs .icon");
        await Assertions.Expect(page.Locator("[data-view=chunks]")).ToHaveAttributeAsync("aria-pressed","true");
        Assert.Empty(errors);
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
    }

    [LabTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Local_conversion_preview_chunks_and_downloads(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1360, Height = 880 } });
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.DnetDocLab);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        var recentDownloads = new Queue<long>();
        bool referenceRequested = false, mapsRequested = false;
        page.PageError += (_, error) => errors.Add(error);
        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/viewer/", StringComparison.Ordinal)) errors.Add(request.Url);
            if (request.Url.EndsWith("/docling-cmaps.bin",StringComparison.Ordinal)) mapsRequested = true;
            if (request.Url.Contains("/reference/", StringComparison.Ordinal)) referenceRequested = true;
            if (request.Method != "GET" || request.Url.StartsWith("http", StringComparison.Ordinal) && !new Uri(request.Url).IsLoopback)
                errors.Add(request.Url);
        };
        page.SetDefaultTimeout(10000);
        var url = await ShowcaseServer.BaseUrlAsync("/netwasm/dnet-doc-lab/");
        await page.GotoAsync(url + "/");
        await Ready();
        await Assertions.Expect(page).ToHaveTitleAsync("DnetDocLab · Dnet.Docling");
        await Assertions.Expect(page.Locator("h1").First).ToHaveTextAsync("DnetDocLab");
        await Assertions.Expect(page.Locator("#paper h1")).ToHaveTextAsync("Una noche en el Teide");
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("# Una noche en el Teide");
        await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + ".png") });
        await page.FocusAsync("#layout [data-layout=output]");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator("#preview")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#layout [data-layout=output]")).ToHaveAttributeAsync("aria-pressed","true");
        await page.ClickAsync("#layout [data-layout=preview]");
        await Assertions.Expect(page.Locator("#preview")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#output-pane")).ToBeHiddenAsync();
        await page.ClickAsync("#layout [data-layout=both]");
        await Assertions.Expect(page.Locator("#output-pane")).ToBeVisibleAsync();
        await page.ClickAsync("#show-report");
        await Assertions.Expect(page.Locator("#report-title")).ToHaveTextAsync("Informe de conversión");
        await Assertions.Expect(page.Locator("#metrics dd")).ToHaveCountAsync(9);
        await Assertions.Expect(page.Locator("#phase-monitor tbody th")).ToHaveTextAsync(["Conversión","Metadatos y Markdown","Vistas previas","Fragmentos"]);
        await Assertions.Expect(page.Locator("#time")).ToContainTextAsync("MiB");
        await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + "-report.png") });
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#report")).ToBeHiddenAsync();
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
        await Assertions.Expect(page.Locator("select")).ToHaveCountAsync(0);
        var language = page.Locator("#lang [role=combobox]");
        await language.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(language).ToHaveAttributeAsync("aria-expanded","true");
        await page.Keyboard.PressAsync("ArrowDown");
        var activeOption = page.Locator(".lab-select-panel [role=option][data-active=true]");
        await Assertions.Expect(activeOption).ToHaveAttributeAsync("aria-posinset","2");
        await Assertions.Expect(language).ToHaveAttributeAsync("aria-activedescendant",(await activeOption.GetAttributeAsync("id"))!);
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(language).ToHaveTextAsync("EN");
        await Assertions.Expect(page.Locator("#pick")).ToHaveTextAsync("Open file");

        const string input = "# Sección\n\nuno dos tres cuatro cinco\n\n## Segunda\n\n<img src='bad' onerror='alert(1)'>";
        await Load("acta.md", Encoding.UTF8.GetBytes(input));
        await Assertions.Expect(page.Locator("#paper img")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#paper")).ToContainTextAsync("<img");
        Assert.Equal(input, await Download("acta.md"));
        await page.FocusAsync("#outline [role=combobox]");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator(".lab-option small").First).ToHaveTextAsync("Headings");
        await page.ClickAsync(".lab-option[data-value='headings-0']");
        await Assertions.Expect(page.Locator("#outline [role=combobox]")).ToContainTextAsync("Sección");
        await Choose("#outline", "headings-1");
        await Assertions.Expect(page.Locator("#paper .current")).ToHaveTextAsync("Segunda");
        await Assertions.Expect(page.Locator("#result .selected pre")).ToHaveTextAsync("Segunda");
        await page.ClickAsync("[data-view=blocks]");
        await Assertions.Expect(page.Locator(".item")).ToHaveCountAsync(4);
        await page.ClickAsync(".item[data-block='1'] .edit");
        await Choose("#edit-role","0");
        await Assertions.Expect(page.Locator("#edit-role [role=combobox]")).ToHaveTextAsync("Paragraph");
        await page.FillAsync("#edit-text", "Updated <b>safe</b>");
        await page.ClickAsync("#apply-edit");
        await Ready();
        await Assertions.Expect(page.Locator("#paper")).ToContainTextAsync("Updated <b>safe</b>");
        await Assertions.Expect(page.Locator("#paper b")).ToHaveCountAsync(0);
        await page.ClickAsync(".item[data-block='1'] .edit");
        await page.ClickAsync("#down-block");
        await Ready();
        await Assertions.Expect(page.Locator(".item[data-block='2'] pre")).ToContainTextAsync("Updated");
        await page.ClickAsync("#undo");
        await Ready();
        await Assertions.Expect(page.Locator(".item[data-block='1'] pre")).ToContainTextAsync("Updated");
        await Load("acta.md", Encoding.UTF8.GetBytes(input));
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
        await Choose("#mode", "bytes");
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

        await page.ClickAsync("#show-report");
        await Assertions.Expect(page.Locator("#report-title")).ToHaveTextAsync("Conversion report");
        Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('#report').scrollWidth <= document.querySelector('#report').clientWidth"));
        using (var report = JsonDocument.Parse(await Download("docling.report.json","#save-report")))
        {
            var metrics = report.RootElement;
            Assert.Equal(Encoding.UTF8.GetByteCount(input),metrics.GetProperty("inputBytes").GetInt32());
            Assert.True(metrics.GetProperty("managedBytes").GetDouble() > 0);
            Assert.Equal(tokens.RootElement.GetArrayLength(),metrics.GetProperty("chunks").GetInt32());
            Assert.Equal("bytes",metrics.GetProperty("chunking").GetProperty("mode").GetString());
            var phases = metrics.GetProperty("phases").EnumerateArray().ToArray();
            Assert.Equal(["convertModel","markdownPhase","prepareViews","chunks"],phases.Select(p => p.GetProperty("phase").GetString()));
            Assert.All(phases,p => {
                Assert.True(p.GetProperty("elapsedMs").GetDouble() >= 0);
                Assert.True(p.GetProperty("managedBytes").GetDouble() > 0);
            });
            Assert.Equal(metrics.GetProperty("elapsedMs").GetDouble(),phases.Take(2).Sum(p => p.GetProperty("elapsedMs").GetDouble()),5);
            Assert.DoesNotContain("acta.md",metrics.GetRawText());
            Assert.DoesNotContain("cuatro",metrics.GetRawText());
        }
        await page.Keyboard.PressAsync("Escape");
        using var word = new MemoryStream();
        using (var zip = new ZipArchive(word, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                <w:body><w:p><w:r><w:t>Informe anual</w:t></w:r></w:p>
                <w:tbl>
                  <w:tr><w:tc><w:p><w:r><w:t>Sitio</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Altitud</w:t></w:r></w:p></w:tc></w:tr>
                  <w:tr><w:tc><w:p><w:r><w:t>A</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>100</w:t></w:r></w:p></w:tc></w:tr>
                </w:tbl><w:sectPr><w:pgSz w:w="12240" w:h="15840"/></w:sectPr></w:body></w:document>
                """);
        await Load("informe.docx", word.ToArray());
        await Assertions.Expect(page.Locator("#paper th")).ToHaveTextAsync(["Sitio", "Altitud"]);
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["A", "100"]);
        string table = await Download("informe.md");
        Assert.Equal("Informe anual\n\n| Sitio   |   Altitud |\n|---------|-----------|\n| A       |       100 |", table);
        await CompareEqual();
        await Choose("#format","page:1");
        await page.ClickAsync("#compare-office");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#side-by-side")).ToHaveAttributeAsync("aria-pressed","true");
        await page.ClickAsync("#pixel-diff");
        var differences = page.Locator("#pixel-summary");
        await Assertions.Expect(differences).ToHaveAttributeAsync("data-changed","0");
        await page.SetInputFilesAsync("#reference-file",new FilePayload { Name="invalid.png",MimeType="image/png",Buffer=[1,2,3] });
        await Assertions.Expect(page.Locator("#reference-status")).ToContainTextAsync("valid static PNG");
        // Alter one known pixel in an independent PNG, then check the exact threshold boundary.
        var reference = await page.Locator("#native-page").EvaluateAsync<string>("""
            img => {
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d");
                g.drawImage(img,0,0);
                const pixel=g.getImageData(0,0,1,1);
                pixel.data[0]+=pixel.data[0]<128 ? 17 : -17;
                g.putImageData(pixel,0,0);
                return c.toDataURL().split(",")[1];
            }
            """);
        await page.SetInputFilesAsync("#reference-file", new FilePayload {
            Name="reference.png",MimeType="image/png",Buffer=Convert.FromBase64String(reference) });
        await Assertions.Expect(differences).ToHaveAttributeAsync("data-changed","1");
        await Assertions.Expect(differences).ToContainTextAsync("Δmax 17");
        var heatmap = await DownloadAfter(() => page.ClickAsync("#save-map"));
        Assert.Equal("informe-1-diff.png",heatmap.SuggestedFilename);
        Assert.True((await File.ReadAllBytesAsync(await heatmap.PathAsync())).AsSpan().StartsWith(new byte[] {137,80,78,71}));
        await page.Locator("#pixel-threshold").FillAsync("17");
        await Assertions.Expect(differences).ToHaveAttributeAsync("data-changed","0");
        await page.PressAsync("#pixel-threshold","ArrowLeft");
        await Assertions.Expect(differences).ToHaveAttributeAsync("data-changed","1");
        await page.ClickAsync("#reset-reference");
        await Assertions.Expect(differences).ToHaveAttributeAsync("data-changed","0");
        await page.ClickAsync("#side-by-side");
        await Assertions.Expect(page.Locator("#source-page")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        var office = await DownloadAfter(() => page.ClickAsync("#export"));
        Assert.Equal("informe-page-1.png",office.SuggestedFilename);
        Assert.True((await File.ReadAllBytesAsync(await office.PathAsync())).AsSpan().StartsWith(new byte[] {137,80,78,71}));
        // A footnote on the last line must move with its reference.
        using var notes = new MemoryStream();
        using (var zip = new ZipArchive(notes,ZipArchiveMode.Create,true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
                writer.Write("""
                    <document><body><p><r><t>A</t><br/><t>B</t><br/><t>C</t><br/><t>D</t><footnoteReference id="4"/>
                    <footnoteReference id="9" customMarkFollows="1"/><t>†</t></r></p>
                    <sectPr><footnoteColumns val="2"/><pgSz w="5000" h="2000"/><pgMar top="400" bottom="400" left="400" right="400"/></sectPr></body></document>
                    """);
            using var footnotes = new StreamWriter(zip.CreateEntry("word/footnotes.xml").Open());
            footnotes.Write("<footnotes><footnote id='4'><p><r><t>Source</t></r></p></footnote>"+
                "<footnote id='9'><p><r><t>† Copy</t></r></p></footnote></footnotes>");
        }
        await Load("notes.docx",notes.ToArray());
        await Choose("#format","extended");
        using var noteJson = JsonDocument.Parse(await Download("notes.dnet.json","#export"));
        var notePages = noteJson.RootElement.GetProperty("pages");
        Assert.False(notePages.GetProperty("1").TryGetProperty("dnet_artifact_words",out _));
        var noteLine = notePages.GetProperty("2").GetProperty("dnet_artifact_words")[0];
        Assert.Equal("4 Source",noteLine[0].GetString());
        Assert.Equal(80,noteLine[4].GetDouble());
        var customLine = notePages.GetProperty("2").GetProperty("dnet_artifact_words")[1];
        Assert.Equal("† Copy",customLine[0].GetString());
        Assert.Equal(80,customLine[4].GetDouble());
        Assert.True(customLine[1].GetDouble() > noteLine[3].GetDouble());
        await Choose("#format","page:2");
        var notePng = await DownloadAfter(() => page.ClickAsync("#export"));
        Assert.Equal("notes-page-2.png",notePng.SuggestedFilename);
        // Measure the exact same local font independently with the browser's
        // text engine. A large em reduces platform-specific pixel rounding.
        using var measured = new MemoryStream();
        using (var zip = new ZipArchive(measured,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <document><body><p><r><rPr><rFonts ascii="Roboto"/><sz val="32"/></rPr><t>W i</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """);
        await Load("missing-font.docx",measured.ToArray());
        await Assertions.Expect(page.Locator("#compatibility")).ToContainTextAsync("Substitute font metrics");
        var roboto = File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"src/Dnet.Image/Roboto-Regular.ttf"));
        await page.SetInputFilesAsync("#file",new[]
        {
            new FilePayload { Name = "measured.docx",MimeType = "application/octet-stream",Buffer = measured.ToArray() },
            new FilePayload { Name = "Roboto.ttf",MimeType = "font/ttf",Buffer = roboto }
        });
        await Ready();
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("measured.docx");
        await Assertions.Expect(page.Locator("#compatibility")).ToBeHiddenAsync();
        var referenceWidths = await page.EvaluateAsync<double[]>("""
            async base64 => {
                const face = new FontFace("LayoutReference",Uint8Array.from(atob(base64),c=>c.charCodeAt(0)));
                document.fonts.add(await face.load());
                const ctx = document.createElement("canvas").getContext("2d");
                ctx.font = "512px LayoutReference";
                const widths = ["W","i"].map(c=>ctx.measureText(c).width/32);
                document.fonts.delete(face);
                return widths;
            }
            """,Convert.ToBase64String(roboto));
        await Choose("#format","extended");
        using var measuredJson = JsonDocument.Parse(await Download("measured.dnet.json","#export"));
        var measuredWords = measuredJson.RootElement.GetProperty("texts")[0].GetProperty("dnet").GetProperty("words");
        Assert.Equal(2,measuredWords.GetArrayLength());
        for (int i = 0; i < 2; i++)
            Assert.InRange(Math.Abs(measuredWords[i][3].GetDouble()-measuredWords[i][1].GetDouble()-referenceWidths[i]),0,.04);
        // Collection offsets are relative to the file, including the header.
        byte[] collection = [.. "ttcf"u8,0,1,0,0,0,0,0,1,0,0,0,16,..roboto];
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(roboto.AsSpan(4));
        for (int i = 0; i < tableCount; i++)
        {
            int at = 16+12+16*i+8;
            BinaryPrimitives.WriteInt32BigEndian(collection.AsSpan(at),BinaryPrimitives.ReadInt32BigEndian(collection.AsSpan(at))+16);
        }
        await page.SetInputFilesAsync("#file",new[]
        {
            new FilePayload { Name = "collection.docx",MimeType = "application/octet-stream",Buffer = measured.ToArray() },
            new FilePayload { Name = "Roboto.ttc",MimeType = "font/collection",Buffer = collection }
        });
        await Ready();
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("collection.docx");
        await Assertions.Expect(page.Locator("#compatibility")).ToBeHiddenAsync();
        await Choose("#format","extended");
        using var collectionJson = JsonDocument.Parse(await Download("collection.dnet.json","#export"));
        var collectionWords = collectionJson.RootElement.GetProperty("texts")[0].GetProperty("dnet").GetProperty("words");
        Assert.Equal(measuredWords.GetRawText(),collectionWords.GetRawText());
        await Load("table.md", Encoding.UTF8.GetBytes(table));
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["A", "100"]);
        await CompareEqual();
        await page.SetViewportSizeAsync(1360, 880);
        await Choose("#format", "csv:1");
        Assert.Equal("Sitio,Altitud\r\nA,100", await Download("table.csv", "#export"));
        await Choose("#format", "json");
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
        await Load("expressions.csv", "name,value\nlocal,=1+1\nsigned,-42.5\nquoted,\"@a,\"\"b\"\"\"\nwide, ＋2\nother,a;=2"u8.ToArray());
        await Choose("#format","csv:0");
        Assert.Equal("name,value\r\nlocal,\"'=1+1\"\r\nsigned,-42.5\r\nquoted,\"'@a,\"\"b\"\"\"\r\nwide,\"' ＋2\"\r\nother,\"a;=2\"",
            await Download("expressions.csv","#export"));
        await Load("data.csv", "name,value\nlocal,42"u8.ToArray());
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["local", "42"]);
        await page.ClickAsync("[data-view=blocks]");
        await page.FillAsync("#find-blocks", "local");
        await Assertions.Expect(page.Locator("#result mark")).ToHaveTextAsync("local");
        using var matchedTable = JsonDocument.Parse(await Download("data.blocks.json"));
        Assert.Equal("42", matchedTable.RootElement[0].GetProperty("cells")[1][1].GetString());
        await page.ClickAsync(".item .edit");
        await Assertions.Expect(page.Locator("#table-shape")).ToHaveTextAsync("Rows 2 · Columns 2");
        await page.Locator("#edit-grid textarea").Last.FocusAsync();
        await Assertions.Expect(page.Locator("#cell-info")).ToHaveTextAsync("Cell 2, 2");
        await page.Locator("#edit-grid textarea").Last.FillAsync("99");
        await page.ClickAsync("#apply-edit");
        await Ready();
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["local", "99"]);
        await page.ClickAsync("#undo");
        await Ready();
        await Choose("#format", "html");
        Assert.Contains("<td>local</td>", await Download("data.html", "#export"));
        await Load("spans.html","<table><tr><th rowspan='2'>A</th><th colspan='2'>B</th></tr><tr><td>C</td><td>D</td></tr></table>"u8.ToArray());
        await page.ClickAsync("[data-view=blocks]");
        await page.ClickAsync(".item .edit");
        await page.Locator("#edit-grid textarea").Nth(2).FocusAsync();
        await Assertions.Expect(page.Locator("#cell-info")).ToHaveTextAsync("Cell 1, 3 · Anchor 1, 2 · 1 × 2");
        await page.Keyboard.PressAsync("Escape");
        using var workbook = new MemoryStream();
        using (var zip = new ZipArchive(workbook,ZipArchiveMode.Create,true))
        {
            using (var book = new StreamWriter(zip.CreateEntry("xl/workbook.xml").Open()))
                book.Write("<book><sheet name='Data'/><definedName name='Rate'>3</definedName>"+
                    "<definedName localSheetId='0' name='_xlnm.Print_Area'>OFFSET(Data!$B$1,0,0,COUNTA(Data!$B:$B),1)</definedName></book>");
            // The archive directory and workbook live in different read windows.
            using (var unused = zip.CreateEntry("xl/media/unused.bin",CompressionLevel.NoCompression).Open())
                unused.Write(new byte[192*1024]);
            // The same chart spans both printed pages. The exported table
            // must still contain the original cells exactly once.
            void Part(string path,string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(xml);
            }
            Part("xl/worksheets/_rels/sheet1.xml.rels","<Relationships><Relationship Id='d' Target='../drawings/d.xml'/></Relationships>");
            Part("xl/drawings/d.xml","""
                <wsDr><twoCellAnchor><from><col>0</col><row>1</row></from><to><col>2</col><row>3</row></to>
                <graphicFrame><chart id="a"/></graphicFrame></twoCellAnchor></wsDr>
                """);
            Part("xl/drawings/_rels/d.xml.rels","<Relationships><Relationship Id='a' Target='../charts/c.xml'/></Relationships>");
            Part("xl/charts/c.xml","<chart><pieChart><ser><val><pt idx='0'><v>1</v></pt></val></ser></pieChart></chart>");
            using var sheet = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            sheet.Write("""
                <sheet><row><c><v>4</v></c><c><f t="shared" si="1">IF(A1&gt;0,Rate*A1,0)</f></c></row>
                <row><c><v>5</v></c><c><f t="shared" si="1"/></c></row>
                <row><c><f>MEDIAN(A1:B2)</f></c><c><f>_xlfn.VAR.P(A1:A2)</f></c></row>
                <conditionalFormatting sqref="A1:B3"><cfRule type="colorScale" priority="1">
                <colorScale><cfvo type="min"/><cfvo type="percentile" val="50"/><cfvo type="max"/>
                <color rgb="FFFF00"/><color rgb="FFFFFF"/><color rgb="00FF00"/></colorScale>
                </cfRule></conditionalFormatting>
                <rowBreaks><brk id="2" man="1"/></rowBreaks>
                <pageMargins left="1" top="1"/><pageSetup paperSize="1" scale="75"/><drawing id="d"/></sheet>
                """);
        }
        var damaged = workbook.ToArray();
        int directory = damaged.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        Assert.True(directory > 0);
        damaged[directory + 16] ^= 1;
        await page.SetInputFilesAsync("#file",new FilePayload { Name = "damaged.xlsx",MimeType = "application/zip",Buffer = damaged });
        await Assertions.Expect(page.Locator("#error")).ToContainTextAsync("Could not read");
        await Assertions.Expect(page.Locator("#export")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#paper")).ToBeEmptyAsync();
        await Load("rates.xlsx",workbook.ToArray());
        await Choose("#format","page:1");
        var gridPng = await DownloadAfter(() => page.ClickAsync("#export"));
        Assert.Equal("rates-page-1.png",gridPng.SuggestedFilename);
        Assert.True((await File.ReadAllBytesAsync(await gridPng.PathAsync())).AsSpan().StartsWith(new byte[] { 137,80,78,71 }));
        await Choose("#format","page:2");
        var continuation = await DownloadAfter(() => page.ClickAsync("#export"));
        Assert.Equal("rates-page-2.png",continuation.SuggestedFilename);
        Assert.NotEqual(await File.ReadAllBytesAsync(await gridPng.PathAsync()),await File.ReadAllBytesAsync(await continuation.PathAsync()));
        await Choose("#format","extended");
        using var chartJson = JsonDocument.Parse(await Download("rates.dnet.json","#export"));
        var printed = chartJson.RootElement.GetProperty("pages").EnumerateObject().ToArray();
        Assert.Equal(2,printed.Length);
        Assert.All(printed,p=>Assert.Equal(1,p.Value.GetProperty("dnet_clips").GetArrayLength()));
        var lastSheetWords = printed[1].Value.GetProperty("dnet_artifact_words");
        Assert.Equal(1,lastSheetWords.GetArrayLength());
        Assert.Equal("0.25",lastSheetWords[0][0].GetString());
        await Choose("#format","csv:1");
        Assert.Equal("4,12\r\n5,15\r\n8.5,0.25",await Download("rates.csv","#export"));
        await Choose("#format","docling");
        string doclingMarkdown = await Download("rates.docling.md","#export");
        Assert.DoesNotContain("# Data",doclingMarkdown);
        Assert.Contains("15",doclingMarkdown);
        await Load("filters.pdf",TwoPagePdf(filtered:true));
        Assert.Contains("Filtered",await Download("filters.md"));
        await Load("gfm.md", "- [x] **Done** &eacute;\n  - [docs][ref]\n\n[ref]: /mañana\n\n<script>run()</script>\n\n![photo](https://example.org/photo.png)"u8.ToArray());
        await Choose("#format", "html");
        string safeHtml = await Download("gfm.html", "#export");
        Assert.Contains("disabled checked",safeHtml);
        Assert.Contains("<strong>Done</strong> é",safeHtml);
        Assert.Contains("href=\"/ma%C3%B1ana\"",safeHtml);
        Assert.Contains("&lt;script&gt;",safeHtml);
        Assert.DoesNotContain("<img",safeHtml);
        await Load("tiny.md", "![pixel](data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=)"u8.ToArray());
        await Assertions.Expect(page.Locator("#paper img")).ToHaveAttributeAsync("alt", "pixel");
        Assert.True(await page.Locator("#paper img").EvaluateAsync<bool>("async el => { await el.decode(); return el.naturalWidth === 1; }"));
        await Choose("#format", "png:0");
        var png = await DownloadAfter(() => page.ClickAsync("#export"));
        Assert.Equal("tiny-0.png", png.SuggestedFilename);
        Assert.True((await File.ReadAllBytesAsync(await png.PathAsync())).AsSpan().StartsWith(new byte[] { 137, 80, 78, 71 }));
        await Choose("#format", "zip");
        var imageZip = await DownloadAfter(() => page.ClickAsync("#export"));
        using (var images = ZipFile.OpenRead(await imageZip.PathAsync()))
            Assert.Equal("image-0001.png", Assert.Single(images.Entries).FullName);
        await page.ClickAsync("#benchmark");
        var zipFiles = new[] { "one", "two" }.Select(s => new FilePayload { Name = s + ".txt",
            MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes(s) }).ToArray();
        const string notesMd = "# Edición 🌍\n\n- café\n- mañana";
        zipFiles[0] = new FilePayload { Name = "notes.md",MimeType = "text/markdown",Buffer = Encoding.UTF8.GetBytes(notesMd) };
        // Cancel after the first result, before queued messages can trigger the download.
        await page.EvaluateAsync("""
            () => {
                const meter=document.querySelector("#batch-meter");
                const observer=new MutationObserver(() => {
                    if (meter.value!==1) return;
                    observer.disconnect();
                    document.querySelector("#stop").click();
                });
                observer.observe(meter,{attributes:true,attributeFilter:["value"]});
            }
            """);
        await page.SetInputFilesAsync("#zip-files",zipFiles);
        await Assertions.Expect(page.Locator("#bench-status")).ToHaveTextAsync("Stopped");
        await Assertions.Expect(page.Locator("#batch-count")).ToHaveTextAsync("1 / 2 · 50%");
        await Assertions.Expect(page.Locator("#batch-zip")).ToBeEnabledAsync();
        var chooser = await page.RunAndWaitForFileChooserAsync(()=>page.ClickAsync("#batch-zip"));
        await chooser.SetFilesAsync([zipFiles[0], new FilePayload { Name = "bad.docx", MimeType = "application/zip", Buffer = [1] }]);
        await Assertions.Expect(page.Locator("#bench-status")).ToContainTextAsync("bad.docx");
        await Assertions.Expect(page.Locator("#batch-summary")).ToContainTextAsync("Succeeded 1 · Failed 1");
        await Assertions.Expect(page.Locator("#batch-zip")).ToBeEnabledAsync();
        chooser = await page.RunAndWaitForFileChooserAsync(()=>page.ClickAsync("#batch-zip"));
        var batchZip = await DownloadAfter(() => chooser.SetFilesAsync(zipFiles));
        await Assertions.Expect(page.Locator("#batch-count")).ToHaveTextAsync("2 / 2 · 100%");
        await Assertions.Expect(page.Locator("#batch-summary")).ToContainTextAsync("Succeeded 2 · Failed 0");
        await Assertions.Expect(page.Locator("#batch-summary")).ToContainTextAsync("MiB");
        using (var archive = ZipFile.OpenRead(await batchZip.PathAsync()))
        {
            Assert.Equal(["0001-notes.md","0002-two.md"],archive.Entries.Select(e=>e.FullName));
            using var body = new MemoryStream();
            await using (var first = archive.Entries[0].Open()) await first.CopyToAsync(body);
            Assert.Equal(Encoding.UTF8.GetBytes(notesMd),body.ToArray());
            using var reader = new StreamReader(archive.Entries[1].Open());
            Assert.Equal("two", await reader.ReadToEndAsync());
        }
        await page.ClickAsync("#runs [role=combobox]");
        await Assertions.Expect(page.Locator("#bench [role=listbox]")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#bench [role=listbox]")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#bench")).ToBeVisibleAsync();
        await Choose("#runs", "1");
        await page.SetInputFilesAsync("#zip-files",Path.Combine(ShowcaseServer.FindRoot(),"tools/e2e/docling/fixtures/aes128.pdf"));
        await Assertions.Expect(page.Locator("#bench-status")).ToContainTextAsync("Open this PDF separately");
        await page.ClickAsync("#suite");
        await Assertions.Expect(page.Locator("#bench-status")).ToHaveTextAsync("Tests completed · 7", new() { Timeout = 30000 });
        await Assertions.Expect(page.Locator("#history tbody tr")).ToHaveCountAsync(7);
        await Assertions.Expect(page.Locator("#batch-count")).ToHaveTextAsync("7 / 7 · 100%");
        string csv = await Download("docling-benchmark.csv", "#history-csv");
        Assert.Contains("headings.md", csv);
        Assert.Equal(7, csv.Split("\"match\"", StringSplitOptions.None).Length - 1);
        await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + "-bench.png") });
        await page.ClickAsync("#clear");
        await Assertions.Expect(page.Locator("#history tbody tr")).ToHaveCountAsync(0);
        await page.ClickAsync("#bench form button");
        string longFile = string.Join("\n\n", Enumerable.Repeat("Paragraph", 304)) + "\n\n# Last paragraph <b>literal</b>";
        await Load("long.md", Encoding.UTF8.GetBytes(longFile));
        await Choose("#format","extended");
        using var streamed = JsonDocument.Parse(await Download("long.dnet.json","#export"));
        Assert.Equal(305,streamed.RootElement.GetProperty("texts").GetArrayLength());
        await page.ClickAsync("[data-view=blocks]");
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Partial view");
        await Assertions.Expect(page.Locator("#download")).ToBeDisabledAsync();
        await page.ClickAsync("#later");
        await Assertions.Expect(page.Locator(".item")).ToHaveCountAsync(5);
        await Assertions.Expect(page.Locator("#found-count")).ToHaveTextAsync("301–305 / 305");
        await page.ClickAsync("#earlier");
        await Assertions.Expect(page.Locator(".item")).ToHaveCountAsync(300);
        await page.FillAsync("#find-blocks", "LAST paragraph");
        await Assertions.Expect(page.Locator("#result mark")).ToHaveTextAsync("Last paragraph");
        await Assertions.Expect(page.Locator("#result b")).ToHaveCountAsync(0);
        using var filtered = JsonDocument.Parse(await Download("long.blocks.json"));
        Assert.Equal(304, filtered.RootElement[0].GetProperty("index").GetInt32());
        await page.FillAsync("#find-blocks", "absent");
        await Assertions.Expect(page.Locator("#result")).ToHaveTextAsync("No matching blocks.");
        await page.FillAsync("#find-blocks", "");
        await Assertions.Expect(page.Locator(".item")).ToHaveCountAsync(300);
        await Choose("#outline", "headings-0");
        await Assertions.Expect(page.Locator("#result .selected pre")).ToHaveTextAsync("Last paragraph <b>literal</b>");
        await Assertions.Expect(page.Locator("#outline b")).ToHaveCountAsync(0);
        await page.ClickAsync("[data-view=markdown]");
        Assert.Equal(longFile, await Download("long.md"));
        // A surrogate pair on a page boundary must stay together, even within a single long line.
        string wide = new string('a',119999)+"🌍done";
        await Load("wide.txt",Encoding.UTF8.GetBytes(wide));
        Assert.Equal(119999,await page.Locator("#result .line").EvaluateAsync<int>("el => el.textContent.length"));
        await page.ClickAsync("#next-output");
        await Assertions.Expect(page.Locator("#result .line")).ToHaveTextAsync("🌍done");
        await Assertions.Expect(page.Locator("#result .line")).ToHaveAttributeAsync("data-line","1");
        await page.ClickAsync("[data-view=chunks]");
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Chunk shortened");
        using (var uncut = JsonDocument.Parse(await Download("wide.chunks.json")))
            Assert.Equal(wide,uncut.RootElement[0].GetProperty("text").GetString());
        string headings = string.Join("\n\n",Enumerable.Range(1,350).Select(i => "# Heading "+i));
        await Load("outline.md",Encoding.UTF8.GetBytes(headings));
        await page.FocusAsync("#outline [role=combobox]");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator(".lab-option").First).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("End");
        await Assertions.Expect(activeOption).ToHaveAttributeAsync("aria-posinset","350");
        await Assertions.Expect(activeOption).ToHaveAttributeAsync("aria-setsize","350");
        await Assertions.Expect(activeOption).ToBeInViewportAsync();
        await Assertions.Expect(page.Locator("#outline [role=combobox]")).ToHaveAttributeAsync("aria-activedescendant",(await activeOption.GetAttributeAsync("id"))!);
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator("#result .selected pre")).ToHaveTextAsync("Heading 350");
        string paged = string.Join("\n\n",Enumerable.Range(1,1502).Select(i => "Line "+i));
        await Load("pages.md",Encoding.UTF8.GetBytes(paged));
        await Assertions.Expect(page.Locator("#result .line")).ToHaveCountAsync(3000);
        await page.ClickAsync("#next-output");
        await Assertions.Expect(page.Locator("#result .line").First).ToHaveAttributeAsync("data-line","3001");
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Line 1502");
        await Assertions.Expect(page.Locator("#next-output")).ToBeDisabledAsync();
        Assert.Equal(paged,await Download("pages.md"));
        await page.ClickAsync("#back-output");
        await Assertions.Expect(page.Locator("#result .line").First).ToHaveAttributeAsync("data-line","1");

        string words = string.Join(' ',Enumerable.Range(1,605).Select(i => "token"+i));
        await Load("many.txt",Encoding.UTF8.GetBytes(words));
        await Assertions.Expect(page.Locator("#output-pages")).ToBeHiddenAsync();
        await page.ClickAsync("[data-view=chunks]");
        await page.FillAsync("#overlap","0");
        await page.FillAsync("#words","1");
        await page.ClickAsync("#settings button");
        await Ready();
        await Assertions.Expect(page.Locator("#output-range")).ToHaveTextAsync("Chunks 1–300 / 605");
        await page.ClickAsync("#next-output");
        await Assertions.Expect(page.Locator("#output-range")).ToHaveTextAsync("Chunks 301–600 / 605");
        await page.ClickAsync("#next-output");
        await Assertions.Expect(page.Locator("#result .item")).ToHaveCountAsync(5);
        await Assertions.Expect(page.Locator("#result .item-head").First).ToContainTextAsync("601");
        await Assertions.Expect(page.Locator("#result pre").Last).ToHaveTextAsync("token605");
        await Assertions.Expect(page.Locator("#copy")).ToBeDisabledAsync();
        using (var all = JsonDocument.Parse(await Download("many.chunks.json")))
            Assert.Equal(words,string.Join(" ",all.RootElement.EnumerateArray().Select(row => row.GetProperty("text").GetString())));
        await page.ClickAsync("#back-output");
        await Assertions.Expect(page.Locator("#result pre").First).ToHaveTextAsync("token301");
        await page.FillAsync("#words","64");
        await page.ClickAsync("#settings button");
        await Ready();
        await Assertions.Expect(page.Locator("#output-pages")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#copy")).ToBeEnabledAsync();
        await Load("wavelet.pdf",TwoPagePdf(jpx:true));
        await Choose("#format","png:0");
        var wavelet = await DownloadAfter(() => page.ClickAsync("#export"));
        Assert.Equal("wavelet-0.png",wavelet.SuggestedFilename);
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const g = document.createElement("canvas").getContext("2d");
                g.drawImage(img, 0, 0, 300, 150);
                // Probe all four tiles, including the last pixel of the odd-sized image.
                return [[0,0],[6,0],[0,4],[6,4]].every(([x,y]) => {
                    const i = y*7+x, expected = (17*i+5*Math.floor(i/11)+23)%256;
                    const [r,gc,b] = g.getImageData(Math.floor((x+.5)*300/7),y*30+15,1,1).data;
                    return Math.abs(r-expected) <= 1 && r === gc && r === b;
                });
            }
            """));
        await page.Keyboard.PressAsync("Escape");
        await CheckGlyph("glyph.pdf",
            "000000010001010000001700010000000100000001e1d7f3802efd286e002002004000000002072001010000002d"+
            "000000080000000400000000000000000000110000000000010100000000000000000000000000000000000004",[0x3c,0x3c,0x78,0x1c]);
        await CheckGlyph("refined.pdf",
            "000000010001010000001700010000000100000001e1d7f3802efd286e0020020040000000020020010100000017"+
            "10030000000100000001e1d420e04fe9d7d590ffacfc2100000003072002010000002d0000000800000004000000"+
            "00000000000000110000000000010100000000000000000000000000000000000004",[0x40,0x24,0x2a,0x4e]);

        async Task CheckGlyph(string name,string encoded,int[] rows)
        {
            await Load(name,TwoPagePdf(jbig:encoded));
            await page.ClickAsync("#native");
            await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
            Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
                async (img,rows) => {
                    await img.decode();
                    const g = document.createElement("canvas").getContext("2d");
                    g.drawImage(img, 0, 0, 80, 40);
                    return rows.every((row,y) => {
                        for (let x=0; x<8; x++) {
                            const pixel = g.getImageData(10*x+5,10*y+5,1,1).data;
                            if (Math.abs(pixel[0]-((row & (128>>x)) ? 0 : 255)) > 2) return false;
                        }
                        return true;
                    });
                }
                """,rows));
            await page.Keyboard.PressAsync("Escape");
        }

        await Load("tagged.pdf",TwoPagePdf(tagged:true));
        Assert.Equal("# Title\n\nRight first\n\nLeft last",await Download("tagged.md"));
        await page.ClickAsync("#outline [role=combobox]");
        await Assertions.Expect(page.Locator(".lab-option small",new() { HasText="PDF structure" })).ToHaveCountAsync(5);
        await page.Keyboard.PressAsync("Escape");
        await Choose("#outline","structure-3");
        await Assertions.Expect(page.Locator("#overlay button[aria-pressed=true]")).ToHaveAttributeAsync("data-index","1");
        Assert.True(await page.Locator("#overlay button[aria-pressed=true]").EvaluateAsync<bool>("el => parseFloat(el.style.left)>50"));
        await page.ClickAsync("#select-text");
        await Assertions.Expect(page.Locator("#text-layer")).ToHaveTextAsync("Title Right first Left last");
        Assert.True(await page.Locator("#canvas").EvaluateAsync<bool>("""
            canvas => {
                const g=canvas.getContext("2d");
                return g.getImageData(20,canvas.height-20,1,1).data.join()==="255,0,0,255"
                    && g.getImageData(30,10,140,75).data.some((v,i)=>i%4===0 && v<100);
            }
            """));
        await page.ClickAsync("[data-view=blocks]");
        await page.ClickAsync(".item[data-block='1'] .edit");
        await Assertions.Expect(page.Locator("#properties")).ToContainTextAsync("Document (en) › Sect › P");
        await Assertions.Expect(page.Locator("#page-locator span")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#coordinates dt")).ToHaveTextAsync(["X","Y","Width","Height"]);
        await Assertions.Expect(page.Locator("#coordinates dd").First).ToContainTextAsync("pt");
        await page.Keyboard.PressAsync("Escape");
        await Choose("#format","extended");
        using var taggedJson = JsonDocument.Parse(await Download("tagged.dnet.json","#export"));
        Assert.Equal("Intro",taggedJson.RootElement.GetProperty("dnet").GetProperty("structure")[1].GetProperty("title").GetString());
        Assert.False(mapsRequested);
        await Load("type.pdf",TwoPagePdf(fonts:true));
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("日本");
        Assert.True(mapsRequested);
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const canvas = document.createElement("canvas");
                canvas.width = 300;
                canvas.height = 400;
                const g = canvas.getContext("2d");
                g.drawImage(img,0,0,300,400);
                const rgb = (x,y) => Array.from(g.getImageData(x,399-y,1,1).data).slice(0,3).join();
                return rgb(25,105) === "0,255,0" && rgb(40,120) === "255,0,0" &&
                    rgb(70,140) === "0,255,0" && rgb(70,150) === "0,0,255";
            }
            """));
        await page.Keyboard.PressAsync("Escape");
        await Load("rotated-label.pdf",TwoPagePdf(oriented:true));
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d",{willReadFrequently:true});
                g.drawImage(img,0,0);
                const flat=g.getImageData(150,189,120,60).data;
                const turned=g.getImageData(549,780,60,120).data;
                const cropped=g.getImageData(0,489,60,60).data;
                let dark=0, mismatch=0;
                for(let y=0;y<60;y++) for(let x=0;x<120;x++){
                    const sample=flat[4*(120*y+x)];
                    if(sample<128) dark++;
                    if(Math.abs(sample-turned[4*(60*(119-x)+y)])>1) mismatch++;
                    if(x>=60 && Math.abs(sample-cropped[4*(60*y+x-60)])>1) mismatch++;
                }
                return dark>100 && mismatch<5;
            }
            """));
        await page.Keyboard.PressAsync("Escape");
        await page.SetInputFilesAsync("#file",new[]
        {
            new FilePayload { Name = "fallback.pdf",MimeType = "application/pdf",Buffer = TwoPagePdf() },
            new FilePayload { Name = "Arial.ttf",MimeType = "font/ttf",
                Buffer = File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"src/Dnet.Image/Roboto-Regular.ttf")) }
        });
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("fallback.pdf");
        await Assertions.Expect(page.Locator("#workspace")).ToHaveAttributeAsync("aria-busy","false");
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-status")).ToContainTextAsync("1/1");
        await page.Keyboard.PressAsync("Escape");
        foreach (var filename in new[] { "signed384.pdf","signed512.pdf" })
        {
            await Load(filename,File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"tools/e2e/docling-corpus",filename)));
            await Assertions.Expect(page.Locator("#signatures")).ToContainTextAsync("Integrity verified");
        }
        foreach (var filename in new[] { "signed-timestamp.pdf","signed-stamped.pdf" })
        {
            await Load(filename,File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"tools/e2e/docling-corpus",filename)));
            await Assertions.Expect(page.Locator("#signatures")).ToContainTextAsync("Timestamp integrity verified");
        }
        string corpus = Path.Combine(ShowcaseServer.FindRoot(),"tools/e2e/docling-corpus");
        foreach (string variant in new[] { "signed-renewal.pdf","signed-renewal-edited.pdf","signed-pss.pdf" })
        {
            string archiveRoot = Path.Combine(corpus,variant == "signed-pss.pdf" ? "signed-pss-root.der" : "signed-renewal-root.der");
            using var ca = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificateFromFile(archiveRoot);
            await Load(variant,File.ReadAllBytes(Path.Combine(corpus,variant)));
            await page.ClickAsync("#archive summary");
            await Choose("#archive-name","approval");
            await page.SetInputFilesAsync("#archive-root",archiveRoot);
            await page.FillAsync("#archive-time",ca.NotBefore.ToUniversalTime().AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss",
                System.Globalization.CultureInfo.InvariantCulture));
            await page.ClickAsync("#archive-run");
            await Assertions.Expect(page.Locator("#archive-result")).ToContainTextAsync(variant != "signed-renewal-edited.pdf"
                ? "Document timestamps 2 · Verified proofs 4" : "document-changed-after-signing");
            await page.SetInputFilesAsync("#archive-root",Path.Combine(corpus,"signed-archive-root.der"));
            await Assertions.Expect(page.Locator("#archive-result")).ToHaveTextAsync("");
            await page.ClickAsync("#archive-run");
            await Assertions.Expect(page.Locator("#archive-result")).ToContainTextAsync("Indeterminate");
        }
        byte[] receipt = File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"tools/e2e/docling-corpus/signed.pdf"));
        await Load("receipt.pdf",receipt);
        await Assertions.Expect(page.Locator("#signatures")).ToContainTextAsync("Integrity verified");
        await Assertions.Expect(page.Locator("#signatures")).ToContainTextAsync("identity has not been verified");
        await page.ClickAsync("#certificate-check summary");
        var fingerprint = (await page.Locator("#fingerprints").InnerTextAsync()).Split(" ")[^1];
        Assert.Matches("^[0-9a-f]{64}$",fingerprint);
        var pin = page.Locator("#certificate-pin");
        await pin.FillAsync("01:02");
        await Assertions.Expect(page.Locator("#pin-match")).ToContainTextAsync("64 hexadecimal digits");
        await pin.FillAsync(new string('0',64));
        await Assertions.Expect(page.Locator("#pin-match")).ToContainTextAsync("No signing certificate matches");
        await pin.FillAsync(BitConverter.ToString(Convert.FromHexString(fingerprint)).Replace('-',':'));
        await Assertions.Expect(page.Locator("#pin-match")).ToContainTextAsync("Fingerprint matches signature 1");
        await Assertions.Expect(page.Locator("#signatures")).ToContainTextAsync("identity has not been verified");
        receipt[receipt.AsSpan().IndexOf("Receipt 100"u8)+8] = (byte)'9';
        await Load("changed.pdf",receipt);
        await Assertions.Expect(page.Locator("#signatures")).ToContainTextAsync("Invalid signature");
        await Assertions.Expect(page.Locator("#certificate-check")).ToBeHiddenAsync();
        await Assertions.Expect(pin).ToHaveValueAsync("");
        await Load("fields.pdf",TwoPagePdf(fields:true));
        await Assertions.Expect(page.Locator("#signatures")).ToBeHiddenAsync();
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Task<int[]> FieldPixels() => page.Locator("#native-page").EvaluateAsync<int[]>("""
            async img => {
                await img.decode();
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d",{willReadFrequently:true});
                g.drawImage(img,0,0);
                const pixels=g.getImageData(360,540,360,120).data;
                let red=0,green=0,leak=0;
                for(let i=0;i<pixels.length;i+=4) {
                    if(pixels[i]>200 && pixels[i+1]<50) {
                        if((i/4)%360<180) leak++;
                        else red++;
                    }
                    if(pixels[i]<50 && pixels[i+1]>200) green++;
                }
                return [red,green,leak,g.getImageData(780,600,1,1).data[0]];
            }
            """);
        var fieldPixels = await FieldPixels();
        Assert.True(fieldPixels[0]>100);
        Assert.True(fieldPixels[1]>30000);
        Assert.Equal(0,fieldPixels[2]);
        Assert.Equal(0,fieldPixels[3]);
        await page.Keyboard.PressAsync("Escape");
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list input")).ToHaveValueAsync("OK");
        await page.FillAsync("#field-list input","Changed");
        await page.ClickAsync("#field-apply");
        await Assertions.Expect(page.Locator("#pdf-fields")).ToBeEnabledAsync();
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list input")).ToHaveValueAsync("Changed");
        await page.ClickAsync("#field-cancel");
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        var changedPixels = await FieldPixels();
        Assert.True(changedPixels[2] > 100); // The longer label now reaches the left half.
        Assert.True(changedPixels[1] < fieldPixels[1]);
        await page.ClickAsync("#pixel-diff");
        await Assertions.Expect(page.Locator("#save-map")).ToBeEnabledAsync();
        Assert.True(int.Parse((await differences.GetAttributeAsync("data-changed"))!) > 0);
        await page.Keyboard.PressAsync("Escape");
        await page.ClickAsync("#pdf-fields");
        await page.FillAsync("#field-list input","María");
        var filled = await DownloadAfter(() => page.ClickAsync("#field-save"));
        Assert.Equal("fields-form.pdf",filled.SuggestedFilename);
        byte[] filledBytes = await File.ReadAllBytesAsync(await filled.PathAsync());
        Assert.True(filledBytes.AsSpan().StartsWith(TwoPagePdf(fields:true)));
        await Load("saved.pdf",filledBytes);
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list input")).ToHaveValueAsync("María");
        await page.ClickAsync("#field-cancel");
        await Load("template.pdf",TwoPagePdf(xfa:true));
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-save")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#field-list .lab-select [role=combobox]")).ToHaveTextAsync("Madrid");
        await Assertions.Expect(page.Locator("#field-list output")).ToHaveTextAsync("2.5");
        await page.FillAsync("#field-list input","-1");
        await page.ClickAsync("#field-apply");
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list .lab-select")).ToHaveCountAsync(0);
        await page.FillAsync("#field-list input","0");
        await page.ClickAsync("#field-apply");
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list output")).ToHaveTextAsync("0");
        await Assertions.Expect(page.Locator("#field-list .lab-select")).ToHaveCountAsync(0);
        await page.FillAsync("#field-list input","3");
        await page.ClickAsync("#field-apply");
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list .lab-select [role=combobox]")).ToHaveTextAsync("Madrid");
        await Choose("#field-list .lab-select","Toledo");
        await page.ClickAsync("#field-apply");
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list .lab-select [role=combobox]")).ToHaveTextAsync("Toledo");
        await Assertions.Expect(page.Locator("#field-list output")).ToHaveTextAsync("3.75");
        await page.FillAsync("#field-list input","invalid");
        await page.ClickAsync("#field-apply");
        await Assertions.Expect(page.Locator("#xfa-warning")).ToContainTextAsync("Could not calculate");
        await page.ClickAsync("#pdf-fields");
        await page.FillAsync("#field-list input","4");
        await page.ClickAsync("#field-apply");
        await Assertions.Expect(page.Locator("#xfa-warning")).ToBeHiddenAsync();
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list output")).ToHaveTextAsync("5");
        var savedXfa = await DownloadAfter(() => page.ClickAsync("#field-save"));
        await Load("saved-xfa.pdf",await File.ReadAllBytesAsync(await savedXfa.PathAsync()));
        await page.ClickAsync("#pdf-fields");
        await Assertions.Expect(page.Locator("#field-list input")).ToHaveValueAsync("4");
        await Assertions.Expect(page.Locator("#field-list .lab-select [role=combobox]")).ToHaveTextAsync("Toledo");
        await Assertions.Expect(page.Locator("#field-list output")).ToHaveTextAsync("5");
        await page.ClickAsync("#field-cancel");
        await Load("masks.pdf",TwoPagePdf(masks:true));
        await Assertions.Expect(page.Locator("#pdf-fields")).ToBeHiddenAsync();
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        var maskPixels = await page.Locator("#native-page").EvaluateAsync<string[]>("""
            async img => {
                await img.decode();
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d",{willReadFrequently:true});
                g.drawImage(img,0,0);
                return [35,65,125,155,222,244].map(x =>
                    g.getImageData(x*3,600,1,1).data.slice(0,3).join());
            }
            """);
        Assert.Equal(["0,0,255","255,0,0","255,0,0","0,0,255","128,0,127","128,128,128"],maskPixels);
        await page.Keyboard.PressAsync("Escape");
        await Load("strokes.pdf",TwoPagePdf(strokes:true));
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        string[] samples = await page.Locator("#native-page").EvaluateAsync<string[]>("""
            async img => {
                await img.decode();
                const canvas = document.createElement("canvas");
                canvas.width = img.naturalWidth;
                canvas.height = img.naturalHeight;
                const g = canvas.getContext("2d",{willReadFrequently:true});
                g.drawImage(img,0,0);
                return [[26,365],[26,330],[24,335],[24,300],[170,383],[235,375],[170,285],[235,285],
                        [25,260],[60,170],[30,130],[42,130],[53,130],[210,175],[180,136],[35,75],[50,75],[240,40],[240,41],[250,30],[251,30]]
                    .map(([x,y])=>g.getImageData(x*3,1200-y*3,1,1).data.slice(0,3).join());
            }
            """);
        const string ink = "0,0,0", paper = "255,255,255", blueDot = "0,0,255";
        Assert.Equal([paper,ink,paper,ink,ink,ink,paper,paper,ink,paper,blueDot,paper,blueDot,
            "127,127,127","127,127,127","255,0,0",paper,ink,paper,ink,paper],samples);
        await page.Keyboard.PressAsync("Escape");
        await Load("mesh.pdf",TwoPagePdf(mesh:true));
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const canvas = document.createElement("canvas");
                canvas.width = 300;
                canvas.height = 400;
                const g = canvas.getContext("2d");
                g.drawImage(img,0,0,300,400);
                const rgb = (x,y) => Array.from(g.getImageData(x,399-y,1,1).data).slice(0,3);
                const white = (x,y) => rgb(x,y).every(c => c > 248);
                const [r,green,b] = rgb(48,110);
                return rgb(48,60).every(c => Math.abs(c-128) < 6) &&
                    r < 40 && green > 95 && b > 95 && white(2,110) &&
                    [125,165,205].every(x => rgb(x,5).join() === "255,0,255" && white(x+25,30));
            }
            """));
        await page.Keyboard.PressAsync("Escape");
        await Load("plot.pdf", TwoPagePdf(vectors: true));
        await Assertions.Expect(page.Locator("#stats")).ToContainTextAsync("0 blocks");
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const g = document.createElement("canvas").getContext("2d");
                g.drawImage(img, 0, 0, 300, 120);
                return g.getImageData(50,60,1,1).data.join() === "255,0,0,255";
            }
            """));
        await page.Keyboard.PressAsync("Escape");
        await Load("lettering.pdf", TwoPagePdf(painted:true, lettering:true));
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        var lettering = await page.Locator("#native-page").EvaluateAsync<string[]>("""
            async img => {
                await img.decode();
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d");
                g.drawImage(img,0,0);
                const rgb=(x,y)=>g.getImageData(x*3,(400-y)*3,1,1).data.slice(0,3).join();
                return [rgb(40,300),rgb(40,280),rgb(140,300),rgb(140,280),rgb(240,300),
                    rgb(40,200),rgb(140,200),rgb(95,200),rgb(240,200),rgb(40,140)];
            }
            """);
        Assert.Equal(["255,255,255","0,0,255","255,0,0","0,0,255","255,255,255",
            "0,255,0","0,255,0","255,255,255","255,255,255","255,0,0"],lettering);
        var imageSamples = await page.Locator("#native-page").EvaluateAsync<string[]>("""
            async img => {
                await img.decode();
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d");
                g.drawImage(img,0,0);
                const rgb=(x,y)=>g.getImageData(x*3,(400-y)*3,1,1).data.slice(0,3).join();
                return [rgb(40,20),rgb(40,75),rgb(90,20),rgb(140,20),rgb(173,78),
                    rgb(210,60),rgb(240,15),rgb(50,110),rgb(280,110),
                    rgb(45,370),rgb(220,370),rgb(260,370),rgb(108,370),rgb(115,370),
                    rgb(125,135),rgb(145,135),rgb(135,105),rgb(165,105)];
            }
            """);
        Assert.Equal(["255,0,0","0,0,255","0,0,255","255,0,0","255,255,255",
            "0,255,0","255,255,255","126,0,129","0,0,255",
            "127,0,128","0,255,0","255,255,255","255,0,0","255,255,255",
            "255,255,255","0,0,0","255,255,255","0,0,0"],imageSamples);
        await page.CheckAsync("#native-hd");
        await Assertions.Expect(page.Locator("#save-native")).ToBeEnabledAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('#native-page').naturalHeight === 2400");
        await page.Keyboard.PressAsync("Escape");
        await Load("outlines.pdf", TwoPagePdf(painted: true));
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#native-status")).ToContainTextAsync("3/3");
        // Compare centers away from antialiased edges. WebKit's canvas soft-light
        // differs for dark backdrops, so check that swatch exactly against the W3C
        // formula for both browsers (Compositing and Blending Level 1, §10.1.10).
        var blendErrors = await page.Locator("#native-page").EvaluateAsync<int[]>("""
            async img => {
                await img.decode();
                // Independent canvas reference, using the two RGB operands from the PDF.
                const original=document.createElement("canvas");
                original.width=16;
                original.height=1;
                const ref=original.getContext("2d");
                ref.fillStyle="#3399cc";
                ref.fillRect(0,0,16,1);
                ref.fillStyle="#cc6633";
                const modes=["source-over","multiply","screen","overlay","darken","lighten","color-dodge","color-burn",
                    "hard-light","soft-light","difference","exclusion","hue","saturation","color","luminosity"];
                modes.forEach((mode,i)=>{ref.globalCompositeOperation=mode;ref.fillRect(i,0,1,1);});
                const canvas=document.createElement("canvas");
                canvas.width=img.naturalWidth;
                canvas.height=img.naturalHeight;
                const g=canvas.getContext("2d",{willReadFrequently:true});
                function samples(source) {
                    g.drawImage(source,0,0,canvas.width,canvas.height);
                    return Array.from({length:16},(_,i)=>g.getImageData((18+i*17)*3,300,1,1).data);
                }
                const expected=modes.map((_,i)=>ref.getImageData(i,0,1,1).data), actual=samples(img);
                if (actual[9].join()!=="89,141,180,255") throw Error("SoftLight RGB "+actual[9]);
                expected[9]=[89,141,180,255];
                return expected.map((a,i)=>Math.max(...a.map((v,c)=>Math.abs(v-actual[i][c]))));
            }
            """);
        Assert.True(blendErrors.All(e => e <= 4), "Blend RGB differences " + string.Join(", ",blendErrors));
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d");
                g.drawImage(img,0,0);
                const pixel=(x,y)=>g.getImageData(x*3,(400-y)*3,1,1).data.slice(0,3).join();
                const white="255,255,255";
                // A blue frame, a green clipped image and the left stroke and counter of the O.
                return pixel(20,50)==="0,0,255" && pixel(50,50)===white &&
                    pixel(150,50)==="0,255,0" && pixel(112,88)===white &&
                    pixel(150,65)==="128,127,0" && pixel(218,40)==="255,0,0" &&
                    pixel(22,140)==="0,0,255" && pixel(78,140)==="255,0,0" &&
                    pixel(130,140)==="0,0,0" && pixel(170,140)==="0,0,255" &&
                    pixel(30,220)==="255,127,127" && pixel(55,220)==="127,127,255" &&
                    pixel(80,220)==="127,127,255" && pixel(95,220)===white &&
                    pixel(135,220)==="0,0,0" && pixel(225,220)==="255,0,0" &&
                    pixel(230,130)==="255,0,255" && pixel(211,148)===white &&
                    pixel(250,355)==="0,255,255" && pixel(231,375)===white &&
                    pixel(15,355)==="0,255,0" && pixel(35,355)==="255,127,127" &&
                    pixel(55,355)==="255,127,127" && pixel(25,355)===white &&
                    pixel(85,355)===white && pixel(105,355)==="127,127,255" &&
                    pixel(125,355)==="0,0,255" && pixel(145,355)==="178,178,255" &&
                    pixel(165,355)==="127,255,127" && pixel(185,355)===white &&
                    pixel(165,375)==="191,255,191" && pixel(185,375)===white &&
                    pixel(197,355)==="188,188,188" && pixel(217,355)==="188,188,188" &&
                    pixel(30,265)==="118,118,118" && pixel(70,265)==="118,118,118" &&
                    pixel(120,265)==="0,0,0" && pixel(160,265)===white && pixel(200,265)==="0,0,0" &&
                    pixel(218,50)==="0,0,0" && pixel(237,50)===white;
            }
            """));
        var axis = page.Locator("#font-axes input[type=range]");
        await Assertions.Expect(page.Locator("#font-axes legend")).ToHaveTextAsync("Example");
        await Assertions.Expect(axis).ToHaveAccessibleNameAsync("Width · wdth");
        await page.SetViewportSizeAsync(375,812);
        Assert.True(await page.Locator("#rebuild").EvaluateAsync<bool>("el => el.scrollWidth <= el.clientWidth + 1"));
        await Assertions.Expect(axis).ToHaveValueAsync("100");
        await CheckWidth(false);
        await axis.PressAsync("End");
        await Assertions.Expect(axis).ToHaveValueAsync("200");
        await page.ClickAsync("#apply-axes");
        await CheckWidth(true);
        await page.ClickAsync("#reset-axes");
        await CheckWidth(false);
        await Assertions.Expect(axis).ToHaveValueAsync("100");
        await page.SetViewportSizeAsync(1360,880);
        await page.ClickAsync("#wipe");
        await Assertions.Expect(page.Locator("#reveal")).ToBeFocusedAsync();
        await page.PressAsync("#reveal", "Home");
        await Assertions.Expect(page.Locator("#reveal")).ToHaveValueAsync("0");
        await page.PressAsync("#reveal", "End");
        await Assertions.Expect(page.Locator("#reveal")).ToHaveValueAsync("100");
        await page.Locator("#page-images").ClickAsync(new() { Position = new() { X = 100, Y = 40 } });
        Assert.InRange(int.Parse(await page.InputValueAsync("#reveal")), 1, 99);
        Assert.True(await page.EvaluateAsync<bool>("""
            () => {
                const rect = id => document.getElementById(id).getBoundingClientRect();
                const a=rect("source-page"), b=rect("native-page");
                return a.left===b.left && a.top===b.top && a.width===b.width && a.height===b.height;
            }
            """));
        await page.Keyboard.PressAsync("Escape");
        byte[] layout = TwoPagePdf();
        await Load("layout.pdf", layout);
        await Assertions.Expect(page.Locator("#show-pdf")).ToHaveTextAsync("PDF · C#");
        await Assertions.Expect(page.Locator("#open-source")).ToHaveAttributeAsync("rel","noopener noreferrer");
        // Download the local link in the test to check its bytes without invoking a browser PDF plugin.
        var originalDownload = await DownloadAfter(() => page.Locator("#open-source").EvaluateAsync(
            "link => { const a=link.cloneNode(); a.download='layout.pdf'; a.removeAttribute('target'); a.click(); }"));
        Assert.Equal(layout, await File.ReadAllBytesAsync(await originalDownload.PathAsync()));
        await Assertions.Expect(page.Locator("#font-axes")).ToBeHiddenAsync();
        await page.ClickAsync("#thumbs");
        await Assertions.Expect(page.Locator("#gallery-pages canvas")).ToHaveCountAsync(2);
        Assert.Equal(300, await page.Locator("#gallery-pages button[value='2'] canvas").EvaluateAsync<int>("el=>el.height"));
        await page.ClickAsync("#gallery-pages button[value='2']");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("2 / 2");
        await page.ClickAsync("#continuous");
        // A continuous page changes from a placeholder to its actual aspect
        // ratio on raster arrival. Scroll it into the observer before clicking.
        var firstPage = page.Locator("#gallery-pages.continuous button[value='1']");
        await firstPage.ScrollIntoViewIfNeededAsync();
        await Assertions.Expect(firstPage.Locator("canvas")).ToBeVisibleAsync();
        await firstPage.ClickAsync();
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 2");
        await page.ClickAsync("#select-text");
        await Assertions.Expect(page.Locator("#text-layer.selectable")).ToHaveTextAsync("First");
        await page.ClickAsync("#select-text");
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#native-status")).ToContainTextAsync("0/1");
        await Assertions.Expect(page.Locator("#reveal")).ToBeHiddenAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const c=document.createElement("canvas");
                c.width=img.naturalWidth;
                c.height=img.naturalHeight;
                const g=c.getContext("2d");
                g.drawImage(img,0,0);
                const [r,green,b]=g.getImageData(5,5,1,1).data;
                const text=g.getImageData(390,260,110,60).data;
                return r===255 && green===0 && b===0 && text.some((v,i)=>i%4===0 && v<100);
            }
            """));
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#outline-bar")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#paper")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 2");
        await page.ClickAsync("#page-num");
        await page.FillAsync("#page-jump", "3");
        await page.PressAsync("#page-jump", "Enter");
        await Assertions.Expect(page.Locator("#page-jump")).ToHaveAttributeAsync("aria-invalid", "true");
        await page.PressAsync("#page-jump", "Escape");
        await Assertions.Expect(page.Locator("#page-num")).ToBeFocusedAsync();
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 2");
        await page.ClickAsync("#page-num");
        await page.FillAsync("#page-jump", "2");
        await page.PressAsync("#page-jump", "Enter");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("2 / 2");
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        Assert.Equal("0,0,255", await Pixel());
        await page.ClickAsync("#prev");
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#boxes")).Not.ToBeCheckedAsync();
        await Assertions.Expect(page.Locator("#overlay")).ToBeHiddenAsync();
        Assert.Equal("255,0,0", await Pixel());
        float width = (await page.Locator("#canvas").BoundingBoxAsync())!.Width;
        await page.ClickAsync("#fit");
        await Assertions.Expect(page.Locator("#scale")).ToHaveTextAsync("Auto");
        Assert.True(await page.EvaluateAsync<bool>("() => { const bed = document.querySelector('#canvas-bed'); return bed.scrollHeight <= bed.clientHeight+1 && bed.scrollWidth <= bed.clientWidth+1; }"));
        await page.ClickAsync("#more");
        Assert.True((await page.Locator("#canvas").BoundingBoxAsync())!.Width > width);
        await page.ClickAsync("#scale");
        await page.CheckAsync("#boxes");
        await Assertions.Expect(page.Locator("#overlay")).ToBeVisibleAsync();
        await page.ClickAsync("#overlay [data-index='0']");
        await Assertions.Expect(page.Locator("[data-view=blocks]")).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(page.Locator(".item.selected pre")).ToHaveTextAsync("First");
        await page.ClickAsync(".item[data-block='1'] .locate");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("2 / 2");
        await Assertions.Expect(page.Locator("#overlay button[aria-pressed=true]")).ToHaveAttributeAsync("data-index", "1");
        Assert.Equal("0,0,255", await Pixel());
        await page.FillAsync("#find-blocks", "first");
        await Assertions.Expect(page.Locator("#text-layer .match")).ToHaveTextAsync("First");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 2");
        await Assertions.Expect(page.Locator("#overlay button[aria-pressed=true]")).ToHaveAttributeAsync("data-index", "0");
        await page.FillAsync("#find-blocks", "");
        await page.ClickAsync("[data-view=chunks]");
        await Choose("#mode", "hybrid");
        await page.ClickAsync("#settings button");
        await Ready();
        await Choose("#format", "jsonl");
        var rag = (await Download("layout.jsonl", "#export")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, rag.Length);
        using var entry = JsonDocument.Parse(rag[1]);
        Assert.Equal(2, entry.RootElement.GetProperty("page").GetInt32());
        Assert.True(entry.RootElement.TryGetProperty("box", out _));
        await page.ClickAsync(".item[data-block='0'] .locate");
        await Assertions.Expect(page.Locator("#overlay button[aria-pressed=true]")).ToHaveCountAsync(1);
        await page.ClickAsync("[data-view=markdown]");
        await page.ClickAsync("#show-text");
        await Assertions.Expect(page.Locator("#paper")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#paper")).ToContainTextAsync("Second");
        await page.ClickAsync("#show-pdf");
        await page.ClickAsync("#next");
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("2 / 2");
        Assert.Equal("0,0,255", await Pixel());
        await page.ClickAsync("#original");
        await Assertions.Expect(page.Locator("#pdf-view #canvas")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#workspace #canvas")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("2 / 2");
        await page.ClickAsync("#prev");
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        Assert.Equal("255,0,0", await Pixel());
        // Keep the source raster stable across edits, even when a queued jump is superseded.
        var initial = await page.Locator("#canvas").EvaluateAsync<string>("el=>el.toDataURL()");
        await page.ClickAsync("[data-view=blocks]");
        await page.ClickAsync(".item[data-block='0'] .edit");
        await page.FillAsync("#edit-text", "Changed");
        await page.ClickAsync("#apply-edit");
        await Ready();
        await Assertions.Expect(page.Locator(".item[data-block='0'] pre")).ToHaveTextAsync("Changed");
        await page.EvaluateAsync("""
            () => {
                for (const id of ["next","prev","next","prev"]) document.getElementById(id).click();
            }
            """);
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        Assert.Equal(initial, await page.Locator("#canvas").EvaluateAsync<string>("el=>el.toDataURL()"));
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("""
            async img => {
                await img.decode();
                const original = document.querySelector("#source-page").getContext("2d");
                const edited = document.createElement("canvas").getContext("2d");
                edited.drawImage(img,-390,-250);
                const a=original.getImageData(390,250,120,70).data, b=edited.getImageData(0,0,120,70).data;
                return b.some((v,i)=>i%4===0 && v<100) && a.some((v,i)=>Math.abs(v-b[i])>100);
            }
            """));
        await page.ClickAsync("#pixel-diff");
        await Assertions.Expect(page.Locator("#save-map")).ToBeEnabledAsync();
        Assert.True(int.Parse((await differences.GetAttributeAsync("data-changed"))!) > 0);
        await page.Keyboard.PressAsync("Escape");
        await page.SetViewportSizeAsync(375, 812);
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth && document.querySelector('#original').getBoundingClientRect().right <= innerWidth"));
        await Load("index.pdf", TwoPagePdf(outline: true));
        await page.ClickAsync("#outline [role=combobox]");
        await Assertions.Expect(page.Locator(".lab-option small",new() { HasText="Bookmarks" })).ToHaveCountAsync(2);
        await Assertions.Expect(page.Locator(".lab-option[data-value='bookmarks-1']")).ToContainTextAsync("Chapter <b>two</b> · Page 2");
        await page.Keyboard.PressAsync("Escape");
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"));
        await page.SetViewportSizeAsync(1360, 880);
        await page.ClickAsync("#show-text");
        await Choose("#outline", "bookmarks-1");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("2 / 2");
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        Assert.Equal("0,0,255", await Pixel());
        Assert.True(await page.Locator("#canvas-bed").EvaluateAsync<bool>("el => el.scrollTop > 80"));
        await Choose("#outline", "headings-0");
        await Assertions.Expect(page.Locator("#overlay button[aria-pressed=true]")).ToHaveAttributeAsync("data-index", "1");
        await page.ClickAsync("#original");
        await Choose("#pdf-view #outline", "bookmarks-0");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 2");
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        Assert.Equal("255,0,0", await Pixel());
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#workspace #canvas")).ToBeVisibleAsync();
        await Load("crop.pdf", TwoPagePdf(crop: true));
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        Assert.True(await page.Locator("#native-page").EvaluateAsync<bool>("async el=>{await el.decode();return el.naturalWidth===900 && el.naturalHeight===600;}"));
        await page.ClickAsync("#pixel-diff");
        await Assertions.Expect(differences).ToHaveAttributeAsync("data-changed","0");
        await page.CheckAsync("#native-hd");
        await Assertions.Expect(page.Locator("#pixel-map")).ToHaveAttributeAsync("width","1800");
        await Assertions.Expect(differences).ToHaveAttributeAsync("data-changed","0");
        await page.ClickAsync("#pixel-zoom");
        Assert.True(await page.Locator("#pixel-map").EvaluateAsync<bool>("el => el.clientWidth === el.width"));
        await page.Keyboard.PressAsync("Escape");
        await page.CheckAsync("#boxes");
        await Assertions.Expect(page.Locator("#overlay button")).ToHaveCountAsync(1);
        // The text origin (130,300) becomes (250,80) on a rotated 200 by 300 crop.
        Assert.True(await page.Locator("#overlay button").EvaluateAsync<bool>("""
            el => {
                const area = el.getBoundingClientRect(), page = el.parentElement.getBoundingClientRect();
                return Math.abs((area.top-page.top)/page.height - 80/200) < 0.01 &&
                    area.left < page.left + page.width * 250/300 && area.right > page.left + page.width * 250/300;
            }
            """));
        await page.Locator("#overlay button").PressAsync("Enter");
        await Assertions.Expect(page.Locator(".item.selected pre")).ToHaveTextAsync("First");
        foreach (int angle in new[] {180,270})
        {
            await Load($"turn-{angle}.pdf", TwoPagePdf(crop:true,angle:angle));
            await page.CheckAsync("#boxes");
            await page.ClickAsync("#select-text");
            await Assertions.Expect(page.Locator("#text-layer span")).ToHaveTextAsync("First");
            Assert.True(await page.Locator("#canvas").EvaluateAsync<bool>("""
                (canvas,angle) => {
                    const page=canvas.getBoundingClientRect();
                    const [x,y]=angle===180 ? [120/200,250/300] : [50/300,120/200];
                    const box=document.querySelector("#overlay button").getBoundingClientRect();
                    const text=document.querySelector("#text-layer span").getBoundingClientRect();
                    return canvas.width===(angle===180 ? 600 : 900) && canvas.height===(angle===180 ? 900 : 600)
                        && Math.abs(box.left-text.left)<1 && Math.abs(box.top-text.top)<1
                        && (angle===180
                            ? Math.abs((box.right-page.left)/page.width-x)<0.01
                                && box.top<=page.top+page.height*y && page.top+page.height*y<=box.bottom
                            : Math.abs((box.bottom-page.top)/page.height-y)<0.01
                                && box.left<=page.left+page.width*x && page.left+page.width*x<=box.right);
                }
                """, angle));
        }
        await Load("many.pdf", TwoPagePdf(many: true));
        await page.ClickAsync("#next");
        await page.CheckAsync("#boxes");
        await page.ClickAsync("#overlay button");
        await Assertions.Expect(page.Locator(".item.selected pre")).ToHaveTextAsync("Second");
        await Assertions.Expect(page.Locator("#earlier")).ToBeEnabledAsync();
        Assert.Equal("0,0,255", await Pixel());
        await page.ClickAsync("#earlier");
        await Assertions.Expect(page.Locator(".item pre").Last).ToHaveTextAsync("Line 301");
        await page.ClickAsync("#later");
        await Assertions.Expect(page.Locator(".item.selected pre")).ToHaveTextAsync("Second");
        await page.FillAsync("#find-blocks", "Line 301");
        await Assertions.Expect(page.Locator(".item.selected mark")).ToHaveTextAsync("Line 301");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 2");
        await Assertions.Expect(page.Locator("#overlay button[aria-pressed=true]")).ToHaveCountAsync(1);
        var highlight = page.Locator("#overlay button[aria-pressed=true]");
        double lineWidth = await highlight.EvaluateAsync<double>("el => parseFloat(el.style.width)");
        await page.FillAsync("#find-blocks", "301");
        await Assertions.Expect(page.Locator(".item.selected mark")).ToHaveTextAsync("301");
        double wordWidth = await highlight.EvaluateAsync<double>("el => parseFloat(el.style.width)");
        Assert.Equal(1668d / 3836, wordWidth / lineWidth, 4); // Helvetica advances for 301 and Line 301
        await page.FillAsync("#find-blocks", "");
        Assert.Equal(lineWidth, await highlight.EvaluateAsync<double>("el => parseFloat(el.style.width)"), 4);
        await page.FillAsync("#find-blocks", "absent");
        await Assertions.Expect(page.Locator("#result")).ToHaveTextAsync("No matching blocks.");
        await Assertions.Expect(page.Locator("#overlay button[aria-pressed=true]")).ToHaveCountAsync(0);
        await Load("after.txt", "Plain text"u8.ToArray());
        await Assertions.Expect(page.Locator("#pdf-tabs")).ToBeHiddenAsync();
        Assert.Null(await page.Locator("#open-source").GetAttributeAsync("href"));
        await Assertions.Expect(page.Locator("#canvas")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#paper")).ToBeVisibleAsync();
        await Load("ranked.txt", "abc"u8.ToArray());
        await page.ClickAsync("[data-view=chunks]");
        await Choose("#mode","bpe");
        await page.SetInputFilesAsync("#ranks", new FilePayload { Name = "mini.tiktoken", MimeType = "text/plain", Buffer = "YWI= 256\nYWJj 257\n"u8.ToArray() });
        await page.ClickAsync("#settings button");
        await Ready();
        await Choose("#format", "jsonl");
        using var ranked = JsonDocument.Parse(await Download("ranked.jsonl", "#export"));
        Assert.Equal(1, ranked.RootElement.GetProperty("units").GetInt32());
        await Load("groups.txt","1234"u8.ToArray());
        await page.ClickAsync("[data-view=chunks]");
        await Choose("#mode","cl100k");
        await page.SetInputFilesAsync("#ranks",new FilePayload { Name = "numbers.tiktoken", MimeType = "text/plain",
            Buffer = "MTI= 256\nMTIz 257\nMTIzNA== 258\n"u8.ToArray() });
        await page.ClickAsync("#settings button");
        await Ready();
        await Choose("#format","jsonl");
        using var groups = JsonDocument.Parse(await Download("groups.jsonl","#export"));
        Assert.Equal(2,groups.RootElement.GetProperty("units").GetInt32());
        await Choose("#mode","o200k");
        await page.ClickAsync("#settings button");
        await Ready();
        await Choose("#format","jsonl");
        using var modern = JsonDocument.Parse(await Download("groups.jsonl","#export"));
        Assert.Equal(2,modern.RootElement.GetProperty("units").GetInt32());
        using var slides = new MemoryStream();
        using (var zip = new ZipArchive(slides,ZipArchiveMode.Create,true))
        {
            void Part(string path,string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(xml);
            }
            Part("ppt/presentation.xml","<presentation><sldId/></presentation>");
            Part("ppt/slides/slide1.xml","<sld><graphicFrame><chart id='ch'/></graphicFrame></sld>");
            Part("ppt/slides/_rels/slide1.xml.rels","<Relationships><Relationship Id='ch' Target='../charts/chart1.xml'/></Relationships>");
            Part("ppt/charts/chart1.xml","""
                <chartSpace><chart><plotArea><barChart><ser>
                    <cat><pt idx="0"><v>North</v></pt></cat><val><pt idx="0"><v>45</v></pt></val>
                </ser></barChart></plotArea></chart></chartSpace>
                """);
        }
        await Load("chart.pptx",slides.ToArray());
        await Assertions.Expect(page.Locator("#paper .chart-preview")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#paper td")).ToHaveTextAsync(["North","45"]);
        if (browserName == "chromium")
        {
            var source = await context.NewPageAsync();
            await source.SetContentAsync("""
                <main><h1>Reading order</h1>
                <p style="position:absolute;top:380px">Read this first</p>
                <p style="position:absolute;top:110px">Read this last</p></main>
                """);
            await Load("reading.pdf",await source.PdfAsync(new() { Tagged = true }));
            Assert.Equal("# Reading order\n\nRead this first\n\nRead this last",await Download("reading.md"));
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
            await page.ClickAsync("#native");
            await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator("#native-status")).ToContainTextAsync("10/10");
            await page.Keyboard.PressAsync("Escape");
            await page.ScreenshotAsync(new() { Path = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/docling", browserName + "-pdf.png") });
            await Assertions.Expect(page.Locator("#boxes")).Not.ToBeCheckedAsync();
            await page.ClickAsync("#pdf-view form button");
        }
        var fixture = Path.Combine(ShowcaseServer.FindRoot(),"tools/e2e/docling/fixtures");
        var password = page.Locator("#pdf-password");
        await page.SetInputFilesAsync("#file",Path.Combine(fixture,"aes256.pdf"));
        await Assertions.Expect(password).ToBeFocusedAsync();
        await password.FillAsync("incorrect");
        await password.PressAsync("Enter");
        await Assertions.Expect(page.Locator("#password-error")).ToBeVisibleAsync();
        await Assertions.Expect(password).ToHaveValueAsync("");
        await Assertions.Expect(page.Locator("#export")).ToBeDisabledAsync();
        await password.FillAsync("café");
        await password.PressAsync("Enter");
        await Ready();
        await Assertions.Expect(password).ToBeHiddenAsync();
        await Assertions.Expect(password).ToHaveValueAsync("");
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 1");
        await Assertions.Expect(page.Locator("#compare")).ToBeDisabledAsync();
        await page.ClickAsync("#benchmark");
        await Assertions.Expect(page.Locator("#measure")).ToBeDisabledAsync();
        await page.Keyboard.PressAsync("Escape");
        Assert.Equal("Our quarterly report includes the total sales of each region.",await Download("aes256.md"));
        await Choose("#format","extended");
        string protectedExport = await Download("aes256.dnet.json","#export");
        Assert.Contains("April report",protectedExport);
        Assert.DoesNotContain("café",protectedExport);
        await page.ClickAsync("#native");
        await Assertions.Expect(page.Locator("#native-page")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.SetInputFilesAsync("#file",Path.Combine(fixture,"aes128.pdf"));
        await Assertions.Expect(password).ToBeFocusedAsync();
        await password.FillAsync("cancel me");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(password).ToHaveValueAsync("");
        await page.ClickAsync("#retry-password");
        await password.FillAsync("report");
        await page.ClickAsync("#open-protected");
        await Ready();
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 1");
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Our quarterly report");
        await page.SetInputFilesAsync("#file",Path.Combine(fixture,"latin.pdf"));
        await password.FillAsync("año€");
        await password.PressAsync("Enter");
        await Ready();
        await Assertions.Expect(page.Locator("#page-num")).ToHaveTextAsync("1 / 1");
        await Assertions.Expect(page.Locator("#canvas")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Our quarterly report");
        await page.SetInputFilesAsync("#file",Path.Combine(fixture,"restricted.pdf"));
        await password.FillAsync("report");
        await password.PressAsync("Enter");
        await Assertions.Expect(page.Locator("#error")).ToContainTextAsync("does not allow extraction");
        await Assertions.Expect(page.Locator("#state")).ToHaveTextAsync("View only");
        await Assertions.Expect(page.Locator("#download")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#canvas")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#open-source")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#open-source")).ToHaveAttributeAsync("target","_blank");
        await Assertions.Expect(page.Locator("#select-text")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#native")).ToBeDisabledAsync();
        await page.ClickAsync("#retry-password");
        await password.FillAsync("manager");
        await password.PressAsync("Enter");
        await Ready();
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Our quarterly report");
        // Cancel synchronously in the change event so the worker cannot win a timing race.
        await page.EvaluateAsync("""
            () => document.querySelector("#file").addEventListener("change", () => {
                const button = document.querySelector("#stop-load");
                if (!button.hidden) button.click();
            }, {once:true})
            """);
        await page.SetInputFilesAsync("#file",new FilePayload { Name = "cancel.md",MimeType = "text/plain",Buffer = [65] });
        await Assertions.Expect(page.Locator("#error")).ToHaveTextAsync("Stopped");
        await Assertions.Expect(page.Locator("#show-report")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#export")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#paper")).ToBeEmptyAsync();
        await Load("recovered.md","Recovered"u8.ToArray());
        await Assertions.Expect(page.Locator("#result")).ToContainTextAsync("Recovered");
        await page.SetInputFilesAsync("#file", new FilePayload { Name = "bad.pdf", MimeType = "application/pdf", Buffer = [1] });
        await Assertions.Expect(page.Locator("#error")).ToContainTextAsync("Could not read");
        await Assertions.Expect(page.Locator("#download")).ToBeDisabledAsync();
        await page.ClickAsync("#sample");
        await Ready();
        await Assertions.Expect(page.Locator("#name")).ToHaveTextAsync("teide.md");
        await Assertions.Expect(page.Locator("#compare")).ToBeEnabledAsync();
        await Assertions.Expect(page.Locator("#retry-password")).ToBeHiddenAsync();
        Assert.Empty(errors);
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));

        Task<string> Pixel() => page.Locator("#canvas").EvaluateAsync<string>(
            "el => Array.from(el.getContext('2d').getImageData(20,20,1,1).data).slice(0,3).join(',')");

        async Task CheckWidth(bool expanded)
        {
            await Assertions.Expect(page.Locator("#save-native")).ToBeEnabledAsync();
            var sample = await page.Locator("#native-page").EvaluateAsync<string>("""
                async img => {
                    await img.decode();
                    const g = document.createElement("canvas").getContext("2d");
                    g.drawImage(img,-266*3,-45*3);
                    return g.getImageData(0,0,1,1).data.join();
                }
                """);
            Assert.Equal(expanded ? "0,255,255,255" : "255,255,255,255", sample);
        }

        async Task Choose(string host, string value)
        {
            await page.ClickAsync(host+" .dnet-plain-select[role=combobox]");
            await page.ClickAsync(".cdk-overlay-pane[role=listbox] .lab-option[data-value='"+value+"']");
            await Assertions.Expect(page.Locator(".cdk-overlay-pane[role=listbox]")).ToHaveCountAsync(0);
        }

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

        // Avoid Chromium throttling a burst of automated downloads. Pace only
        // this test driver and keep the normal timeout for every download.
        async Task<IDownload> DownloadAfter(Func<Task> action)
        {
            if (browserName == "chromium" && recentDownloads.Count == 8)
            {
                long remaining = recentDownloads.Dequeue()+1050-Environment.TickCount64;
                if (remaining > 0) await Task.Delay((int)remaining);
            }
            var result = await page.RunAndWaitForDownloadAsync(action);
            if (browserName == "chromium") recentDownloads.Enqueue(Environment.TickCount64);
            return result;
        }

        async Task<string> Download(string expected, string selector = "#download")
        {
            var download = await DownloadAfter(() => page.ClickAsync(selector));
            Assert.Equal(expected, download.SuggestedFilename);
            return await File.ReadAllTextAsync(await download.PathAsync());
        }
    }

    // Colored vector backgrounds are absent from the extracted text. Check the
    // rendered pixels to distinguish the original PDF from a reflowed preview.
    private static byte[] TwoPagePdf(bool crop = false, bool many = false, bool outline = false, bool painted = false,
        bool vectors = false, bool lettering = false, bool jpx = false, string? jbig = null, bool mesh = false,
        bool fonts = false, int angle = 90, bool tagged = false, bool filtered = false, bool strokes = false, bool masks = false, bool oriented = false, bool xfa = false, bool fields = false)
    {
        static string Stream(string color, string text)
        {
            string content = $"{color} rg 0 0 100 400 re f";
            if (text.Length != 0) content += $" 0 0 0 rg BT /F1 14 Tf 1 0 0 1 130 300 Tm ({text}) Tj ET";
            return $"<< /Length {content.Length} >>\nstream\n{content}\nendstream";
        }
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] /MediaBox [0 0 300 400] /Resources << /Font << /F1 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Contents 7 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            Stream("1 0 0", vectors ? "" : "First"), Stream("0 0 1", vectors ? "" : "Second")
        ];
        if (xfa)
        {
            const string template = """
                <xdp><template><subform layout="position">
                <field name="city" x="30pt" y="90pt" w="180pt"><ui><choiceList/></ui>
                  <event activity="ready"><script>$.presence = If(units eq 0, "hidden", "visible")</script></event>
                  <event activity="docReady"><script contentType="application/x-javascript">this.presence = units.rawValue &lt;= 0 ? "hidden" : "visible";</script></event>
                  <value><text>Madrid</text></value><items><text>Madrid</text><text>Toledo</text></items>
                </field>
                <field name="units" x="30pt" y="130pt" w="180pt"><value><integer>2</integer></value></field>
                <field name="total" x="30pt" y="160pt" w="180pt"><calculate><script>func price() do var p = 0 for i = 1 upto 5 do p = p + 0.25 endfor p endfunc if (units gt 0) then Round(units * price(), 2) else 0 endif</script></calculate></field>
                </subform></template><datasets><data><units>2</units><city>Madrid</city></data></datasets></xdp>
                """;
            objects[0] = "<< /Type /Catalog /Pages 2 0 R /NeedsRendering true /AcroForm << /XFA 8 0 R >> >>";
            objects = [..objects,$"<< /Length {template.Length} >>\nstream\n{template}\nendstream"];
        }
        if (fields)
        {
            objects[0] = """
                << /Type /Catalog /Pages 2 0 R /AcroForm << /DA (/F1 20 Tf 1 0 0 rg)
                   /DR << /Font << /F1 5 0 R >> >> /Q 2 /NeedAppearances true /Fields [8 0 R] >> >>
                """;
            objects[2] = """
                << /Type /Page /Parent 2 0 R /Contents 6 0 R /Annots [
                    << /Subtype /Widget /Rect [120 180 240 220] /MK << /BG [0 1 0] >> /Parent 8 0 R >>
                    << /Subtype /Widget /Rect [250 190 270 210] /FT /Btn /Ff 32768 /AS /Yes >>] >>
                """;
            objects = [..objects,"<< /FT /Tx /T (Display) /V (OK) /MaxLen 8 >>"];
        }
        if (oriented)
        {
            // Fixed 40-unit comparison cells independent of Base 14 metrics.
            objects[4] = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /FirstChar 70 /LastChar 82 /Widths [500 500 500 500 500 500 500 500 500 500 500 500 500] >>";
            const string text = """
                BT /F1 20 Tf 1 0 0 1 50 320 Tm (FORM) Tj ET
                BT /F1 20 Tf 0 1 -1 0 200 100 Tm (FORM) Tj ET
                BT /F1 20 Tf 1 0 0 1 -20 220 Tm (FORM) Tj ET
                """;
            objects[5] = $"<< /Length {text.Length} >>\nstream\n{text}\nendstream";
        }
        if (masks)
        {
            const string paint = """
                0 0 1 rg 0 0 300 400 re f
                q 60 0 0 60 20 170 cm /Key Do Q
                q 60 0 0 60 110 170 cm /Cut Do Q
                q 30 0 0 60 200 170 cm /Soft Do Q
                q 8 0 0 60 240 170 cm /Stripe Do Q
                """;
            static string Image(int width,string options,string data) =>
                $"<< /Type /XObject /Subtype /Image /Width {width} /Height 1 {options} /Length {data.Length} >>\nstream\n{data}\nendstream";
            const string rgb = "/BitsPerComponent 8 /ColorSpace /DeviceRGB";
            objects[2] = "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /XObject << /Key 8 0 R /Cut 9 0 R /Soft 11 0 R /Stripe 13 0 R >> >> >>";
            objects[5] = $"<< /Length {paint.Length} >>\nstream\n{paint}\nendstream";
            objects = [..objects,
                Image(2,rgb+" /Mask [0 0 255 255 0 0]","\0ÿ\0ÿ\0\0"),
                Image(2,rgb+" /Mask 10 0 R","ÿ\0\0ÿ\0\0"),
                Image(2,"/ImageMask true /BitsPerComponent 1","@"),
                Image(1,rgb+" /SMask 12 0 R","ÿ\u007f\u007f"),
                Image(1,"/BitsPerComponent 8 /ColorSpace /DeviceGray /Matte [1 1 1]","\u0080"),
                Image(96,"/BitsPerComponent 8 /ColorSpace /DeviceGray",string.Concat(Enumerable.Repeat("\0ÿ",48)))];
        }
        if (strokes)
        {
            const string paint = """
                14 w
                0 J 30 365 m 110 365 l S
                1 J 30 330 m 110 330 l S
                2 J 30 295 m 110 295 l S
                0 J 0 j 145 315 m 170 370 l 195 315 l S
                1 j 210 315 m 235 370 l 260 315 l S
                2 j 145 225 m 170 280 l 195 225 l S
                0 j 1 M 210 225 m 235 280 l 260 225 l S
                10 M 30 205 70 50 re S
                q 1 0 0 .4 0 0 cm 30 415 m 110 415 l S Q
                q 0 0 1 RG 1 J [0 23] 0 d 30 130 m 120 130 l S Q
                q /Transparent gs 160 110 m 210 175 l 260 110 l S Q
                q 1 0 0 RG 2 J [20 24] 8 d 30 75 m 200 75 l S Q
                q 1 .3 .2 1 0 0 cm 30 20 m 170 20 l S Q
                .06 w 220 39.833333 m 275 39.833333 l 250.166667 20 m 250.166667 60 l S
                """;
            objects[2] = "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /ExtGState << /Transparent << /CA .5 >> >> >> >>";
            objects[5] = $"<< /Length {paint.Length} >>\nstream\n{paint}\nendstream";
        }
        if (filtered)
        {
            byte[] data = "BT /F1 14 Tf 50 100 Td (Filtered) Tj ET"u8.ToArray();
            string encoded = Convert.ToHexString(new byte[] { (byte)(data.Length-1) })+Convert.ToHexString(data)+"80>";
            objects[2] = "<< /Type /Page /Parent 2 0 R /UserUnit 2 /Contents 6 0 R >>";
            objects[5] = $"<< /Filter [/ASCIIHexDecode /RunLengthDecode] /Length {encoded.Length} >>\nstream\n{encoded}\nendstream";
        }
        if (tagged)
        {
            const string paint = """
                /Artifact BMC BT /F1 14 Tf 10 380 Td (Draft) Tj ET
                q 30 0 0 30 0 0 cm BI /W 1 /H 1 /BPC 8 /CS /RGB /F /AHx ID ff0000> EI Q EMC
                /Span << /MCID 0 >> BDC BT /F1 14 Tf 10 270 Td (Left last) Tj ET EMC
                /Span << /MCID 1 >> BDC BT /F1 14 Tf 170 270 Td (Right first) Tj ET EMC
                /Span << /MCID 2 >> BDC BT /F1 14 Tf 10 120 Td (Title) Tj ET EMC
                """;
            objects[0] = """
                << /Type /Catalog /Pages 2 0 R /StructTreeRoot << /K << /S /Document /Lang (en)
                /K << /S /Sect /T (Intro) /Pg 3 0 R /K [<< /S /H1 /K 2 >> << /S /P /K 1 >> << /S /P /K 0 >>] >> >> >> >>
                """;
            objects[5] = $"<< /Length {paint.Length} >>\nstream\n{paint}\nendstream";
            objects[6] = Stream("0 0 1","");
        }
        if (fonts)
        {
            const string glyph = "1000 0 d0 0 0 1000 1000 re f 1 0 0 rg 100 100 800 800 re 300 300 400 400 re f* 0 0 1 RG 40 w 0 500 m 1000 500 l S";
            const string paint = "0 1 0 rg BT /Icon 100 Tf 20 100 Td (A) Tj ET 0 g BT /CJK 16 Tf 20 300 Td <93fa967b> Tj ET";
            objects[2] = "<< /Type /Page /Parent 2 0 R /Resources << /Font << /Icon 8 0 R /CJK 10 0 R >> >> /Contents 6 0 R >>";
            objects[5] = $"<< /Length {paint.Length} >>\nstream\n{paint}\nendstream";
            objects = [.. objects,
                """
                << /Type /Font /Subtype /Type3 /FirstChar 65 /LastChar 65 /Widths [1000] /FontBBox [0 0 1000 1000]
                /FontMatrix [.001 0 0 .001 0 0] /Encoding << /Differences [65 /A] >> /CharProcs << /A 9 0 R >> >>
                """,
                $"<< /Length {glyph.Length} >>\nstream\n{glyph}\nendstream",
                """
                << /Type /Font /Subtype /Type0 /BaseFont /HeiseiMin-W3-90ms-RKSJ-H /Encoding /90ms-RKSJ-H
                /DescendantFonts [<< /Type /Font /Subtype /CIDFontType0 /BaseFont /HeiseiMin-W3
                /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 2 >> >>] >>
                """];
        }
        if (mesh)
        {
            byte[] patch = [0, 0,0, 0,32, 0,64, 0,96, 32,128, 64,128, 96,96, 96,64, 96,32, 96,0, 64,0, 32,0,
                255,0,0, 0,255,0, 0,0,255, 255,255,255];
            const string tile = "1 0 1 rg 0 0 m 40 0 l 0 40 l h f";
            const string paint = "/Net sh /Pattern cs /P scn 120 0 120 120 re f";
            objects[2] = "<< /Type /Page /Parent 2 0 R /Resources << /Shading << /Net 8 0 R >> /Pattern << /P 9 0 R >> >> /Contents 6 0 R >>";
            objects[5] = $"<< /Length {paint.Length} >>\nstream\n{paint}\nendstream";
            objects = [.. objects,
                $"<< /ShadingType 6 /ColorSpace /DeviceRGB /BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 255 0 255 0 1 0 1 0 1] /Length {patch.Length} >>\nstream\n{Encoding.Latin1.GetString(patch)}\nendstream",
                $"<< /PatternType 1 /PaintType 1 /TilingType 1 /XStep 40 /YStep 40 /BBox [0 0 40 40] /Length {tile.Length} >>\nstream\n{tile}\nendstream"];
        }
        if (jpx || jbig != null)
        {
            var bytes = jbig != null
                ? Convert.FromHexString("000000003000010000001300000008000000040000000000000000030000"+jbig)
                : File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"tools/e2e/docling/fixtures/jpeg2000/small.j2c"));
            const string place = "q 300 0 0 400 0 0 cm /Pic Do Q";
            objects[2] = "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /Pic 8 0 R >> >> /Contents 6 0 R >>";
            objects[5] = $"<< /Length {place.Length} >>\nstream\n{place}\nendstream";
            var image = jbig != null ? "/Width 8 /Height 4 /BitsPerComponent 1 /Filter /JBIG2Decode"
                : "/Width 7 /Height 5 /BitsPerComponent 8 /Filter /JPXDecode";
            objects = [.. objects, $"<< /Type /XObject /Subtype /Image /ColorSpace /DeviceGray {image} /Length {bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(bytes)}\nendstream"];
        }
        if (crop) objects[2] = $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /CropBox [50 50 250 350] /Rotate {angle} >>";
        if (outline)
        {
            objects[0] = """
                << /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [(target) [4 0 R /FitH 120]] >> >>
                   /Outlines << /First << /Title (Cover) /Dest [3 0 R /Fit]
                      /First << /Title (Chapter <b>two</b>) /A << /S /GoTo /D (target) >> >>
                      /Next << /Title (Outside) /A << /S /URI /URI (https://example.invalid/) >> >> >> >> >>
                """;
            const string page = """
                0 0 1 rg 0 0 100 400 re f 0 0 0 rg BT /F1 24 Tf 1 0 0 1 130 300 Tm (Heading) Tj
                /F1 12 Tf 1 0 0 1 130 270 Tm (Body) Tj 1 0 0 1 130 240 Tm (More) Tj ET
                """;
            objects[6] = $"<< /Length {page.Length} >>\nstream\n{page}\nendstream";
        }
        if (many)
        {
            string lines = string.Join('\n', Enumerable.Range(1, 301).Select(i =>
                $"BT /F1 1 Tf 1 0 0 1 120 {390 - i} Tm (Line {i}) Tj ET"));
            objects[5] = $"<< /Length {lines.Length} >>\nstream\n{lines}\nendstream";
        }
        if (painted)
        {
            string[] modes = ["Normal","Multiply","Screen","Overlay","Darken","Lighten","ColorDodge","ColorBurn",
                "HardLight","SoftLight","Difference","Exclusion","Hue","Saturation","Color","Luminosity"];
            string page = """
                0 0 1 rg 10 10 80 80 re 35 35 30 30 re f*
                q 110 50 m 110 105 190 105 190 50 c 190 -5 110 -5 110 50 c W n
                80 0 0 80 110 10 cm BI /W 1 /H 1 /CS /RGB /BPC 8 /F /AHx ID 00ff00> EI Q
                0 g BT /F1 80 Tf 210 22 Td (O) Tj ET
                q /Half gs 1 0 0 rg 140 60 20 10 re f Q
                1 0 0 rg 210 35 25 10 re f
                0 0 1 rg 10 110 180 60 re f
                q 80 0 0 60 10 110 cm /Photo Do Q
                q 110 110 40 60 re W n /Multiply gs /Layer Do Q
                1 0 1 rg BT /F2 80 Tf 210 110 Td (A) Tj ET
                q /Half gs /Objects Do Q
                0 0 1 rg 110 190 170 60 re f
                q /Merged Do 1 0 0 1 90 0 cm /Isolated Do Q
                0 1 1 rg BT /F3 80 Tf 230 337 Td <0001> Tj ET
                /Knockout Do
                q /Lum gs 0 0 1 rg 80 340 70 30 re f Q
                q /Alpha gs 0 1 0 rg 160 340 30 30 re f Q
                q 1 0 0 1 0 20 cm /Gamma gs 0 1 0 rg 160 350 30 10 re f Q
                q /Linear cs .5 scn 190 340 15 30 re f Q
                q 15 0 0 30 210 340 cm BI /W 1 /H 1 /CS /Linear /BPC 8 /F /AHx ID 80> EI Q
                q /Perceptual ri /Press cs 0 .5 0 0 scn 10 255 40 20 re f Q
                q /Perceptual ri 40 0 0 20 50 255 cm BI /W 1 /H 1 /CS /Press /BPC 8 /F /AHx ID 00800000> EI Q
                q 1 0 0 rg 100 255 120 20 re f /Press cs 0 0 0 0 sc 100 255 40 20 re f
                /Perceptual ri 140 255 40 20 re f
                40 0 0 20 180 255 cm BI /W 1 /H 1 /CS /Press /Intent /RelativeColorimetric /BPC 8 /F /AHx ID 00000000> EI Q
                0.2 0.6 0.8 rg 10 280 272 40 re f
                """;
            for (int i = 0; i < modes.Length; i++)
                page += $"\nq /B{i} gs 0.8 0.4 0.2 rg {10+i*17} 280 17 40 re f Q";
            objects[1] = objects[1].Replace("/Font <<", """
                /XObject << /Photo 9 0 R /Layer 11 0 R /Objects 14 0 R /Merged 15 0 R /Isolated 16 0 R /Knockout 20 0 R /Fax 25 0 R >>
                /ColorSpace << /Linear [/ICCBased 23 0 R] /Press [/ICCBased 24 0 R] >>
                /Shading << /Ramp << /ShadingType 2 /Coords [5 0 85 0] /ColorSpace /DeviceRGB
                    /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >> >>
                /ExtGState << /Half << /ca 0.5 >> /Zero << /ca 0 >> /Multiply << /BM /Multiply >>
                  /Lum << /SMask << /S /Luminosity /G 21 0 R /BC [1 0 0] >> >>
                  /Gamma << /SMask << /S /Alpha /G 22 0 R /TR << /FunctionType 2 /Domain [0 1] /N 2 >> >> >>
                  /Alpha << /SMask << /S /Alpha /G 22 0 R >> >> >> /Font << /F2 12 0 R /F3 17 0 R
                """);
            objects[1] = objects[1].Replace("/ExtGState <<", "/ExtGState << " +
                string.Join(" ", modes.Select((mode,i) => $"/B{i} << /BM /{mode} >>")));
            var data = File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(), "src/Dnet.Image/Roboto-Regular.ttf"));
            objects[4] = """
                << /Type /Font /Subtype /TrueType /BaseFont /Roboto-Regular /Encoding /WinAnsiEncoding
                   /FirstChar 79 /LastChar 79 /Widths [688] /FontDescriptor << /Type /FontDescriptor
                   /FontName /Roboto-Regular /Flags 32 /FontBBox [-800 -300 1200 1100] /ItalicAngle 0
                   /Ascent 928 /Descent -244 /CapHeight 710 /StemV 80 /FontFile2 8 0 R >> >>
                """;
            if (lettering) page = """
                q 80 0 0 40 110 100 cm /Fax Do Q
                q 5 350 80 40 re W n /Ramp sh Q
                q 1 0 0 RG 3 w [10 10] 0 d 100 370 m 180 370 l S Q
                q 0 1 0 rg 80 0 0 40 200 350 cm BI /W 2 /H 1 /IM true /F /AHx ID 40> EI Q
                1 0 0 rg 0 0 1 RG 4 w
                BT /F2 100 Tf 1 Tr 15 280 Td (A) Tj 100 0 Td 2 Tr (A) Tj 100 0 Td 3 Tr (A) Tj ET
                q BT /F2 100 Tf 7 Tr 15 180 Td (A) Tj 100 0 Td (A) Tj ET
                0 1 0 rg 0 170 300 80 re f Q
                10 130 60 20 re f
                q 0 70 -50 0 60 10 cm BI /W 2 /H 1 /BPC 8 /CS /RGB /F /AHx ID ff00000000ff> EI Q
                q -70 0 0 70 150 10 cm BI /W 2 /H 1 /BPC 8 /CS /RGB /F /AHx ID ff00000000ff> EI Q
                q 45 0 35 70 170 10 cm BI /W 1 /H 1 /BPC 8 /CS /RGB /F /AHx ID 00ff00> EI Q
                q 80 0 0 20 10 100 cm BI /W 2 /H 1 /BPC 8 /CS /RGB /I true /F /AHx ID ff00000000ff> EI Q
                q 100 0 0 20 240 100 cm BI /W 2 /H 1 /BPC 8 /CS /RGB /F /AHx ID 0000ffff0000> EI Q
                """;
            objects[5] = $"<< /Length {page.Length} >>\nstream\n{page}\nendstream";
            const string layer = "1 0 0 rg 110 110 80 60 re f";
            const string objectsLayer = "1 0 0 rg 10 190 60 60 re f 0 0 1 rg 40 190 70 60 re f";
            const string multiply = "/Multiply gs 1 0 0 rg 110 190 60 60 re f";
            static string Group(string content, bool isolated, string bounds) =>
                $"<< /Type /XObject /Subtype /Form /BBox [{bounds}] /Group << /S /Transparency /I {(isolated ? "true" : "false")} >> /Length {content.Length} >>\nstream\n{content}\nendstream";
            // A compact Type1C font with a triangular outline at the standard SID for A.
            byte[] cff = [1,0,4,4, 0,1,1,1,2,65, 0,1,1,1,5,162,15,165,17, 0,0,0,0, 0,0,34,
                0,2,1,1,2,15,14, 139,139,21,247,142,248,136,247,142,252,136,5,14];
            // Width 100..200 adds up to 100 units to the first diagonal.
            byte[] cff2 = [.. "OTTO"u8, 0,2,0,32,0,1,0,0,
                .. "CFF2"u8, 0,0,0,0, 0,0,0,80, 0,0,0,84,
                .. "fvar"u8, 0,0,0,0, 0,0,0,44, 0,0,0,36,
                0,1,0,0,0,16,0,2,0,1,0,20,0,0,0,8,
                .. "wdth"u8, 0,50,0,0, 0,100,0,0, 0,200,0,0, 0,0,1,0,
                2,0,5,0,7, 155,17,181,12,36,191,24, 0,0,0,0,
                0,0,0,2,1,1,1,19, 139,15,139,139,21,247,142,248,136,239,139,141,16,247,142,252,136,5,
                0,0,0,1,1,1,4,139,139,18,
                0,30, 0,1,0,0,0,20,0,1,0,0,0,12, 0,0,0,0,0,1,0,0, 0,1,0,1,0,0,64,0,64,0];
            const string map = "1 beginbfchar <0001> <0042> endbfchar";
            var gray = new byte[156];
            gray[3] = 156;
            gray[8] = 4;
            "mntrGRAYXYZ "u8.CopyTo(gray.AsSpan(12));
            "acsp"u8.CopyTo(gray.AsSpan(36));
            gray[131] = 1;
            "kTRC"u8.CopyTo(gray.AsSpan(132));
            gray[139] = 144;
            gray[143] = 12;
            "curv"u8.CopyTo(gray.AsSpan(144));
            // Neutral Lab printer with an identity curve on each side of its CLUT.
            var press = new byte[156+2*184];
            BinaryPrimitives.WriteInt32BigEndian(press,press.Length);
            press[8] = 4;
            "prtrCMYKLab "u8.CopyTo(press.AsSpan(12));
            "acsp"u8.CopyTo(press.AsSpan(36));
            press[131] = 2;
            for (int t = 0; t < 2; t++)
            {
                int tag = 132+t*12, table = 156+t*184;
                (t == 0 ? "A2B0"u8 : "A2B1"u8).CopyTo(press.AsSpan(tag));
                BinaryPrimitives.WriteInt32BigEndian(press.AsSpan(tag+4),table);
                press[tag+11] = 184;
                "mAB "u8.CopyTo(press.AsSpan(table));
                press[table+8] = 4; press[table+9] = 3; press[table+15] = 148; press[table+27] = 80; press[table+31] = 32;
                for (int i = 0; i < 4; i++) "curv"u8.CopyTo(press.AsSpan(table+32+i*12));
                press.AsSpan(table+80,4).Fill(2);
                press[table+96] = 1;
                if (t == 0) press[table+100] = 255;
                for (int i = 0; i < 16; i++) press[table+101+3*i] = press[table+102+3*i] = 128;
                for (int i = 0; i < 3; i++) "curv"u8.CopyTo(press.AsSpan(table+148+i*12));
            }
            objects = [.. objects, $"<< /Length {data.Length} /Length1 {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream",
                "<< /Type /XObject /Subtype /Image /ColorSpace /DeviceRGB /Width 2 /Height 1 /BitsPerComponent 8 /SMask 10 0 R /Length 6 >>\nstream\nÿ\0\0ÿ\0\0\nendstream",
                "<< /Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 2 /Height 1 /BitsPerComponent 8 /Length 2 >>\nstream\n\0ÿ\nendstream",
                $"<< /Type /XObject /Subtype /Form /BBox [0 0 300 400] /Length {layer.Length} >>\nstream\n{layer}\nendstream",
                """
                << /Type /Font /Subtype /Type1 /BaseFont /A /Encoding /WinAnsiEncoding /FirstChar 65 /LastChar 65 /Widths [600]
                   /FontDescriptor << /Type /FontDescriptor /FontName /A /Flags 32 /FontBBox [0 0 500 500]
                   /ItalicAngle 0 /Ascent 500 /CapHeight 500 /Descent 0 /StemV 80 /FontFile3 13 0 R >> >>
                """,
                $"<< /Subtype /Type1C /Length {cff.Length} >>\nstream\n{Encoding.Latin1.GetString(cff)}\nendstream",
                Group(objectsLayer,true,"10 190 90 250"), Group(multiply,false,"110 190 170 250"),
                Group(multiply,true,"110 190 170 250"),
                """
                << /Type /Font /Subtype /Type0 /BaseFont /Example /Encoding /Identity-H /ToUnicode 19 0 R
                /DescendantFonts [<< /Type /Font /Subtype /CIDFontType0 /BaseFont /Example /DW 500
                /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >>
                /FontDescriptor << /Type /FontDescriptor /FontName /Example /Flags 4 /FontBBox [0 0 500 500]
                  /ItalicAngle 0 /Ascent 500 /CapHeight 500 /Descent 0 /StemV 80 /FontFile3 18 0 R >> >>] >>
                """,
                $"<< /Subtype /OpenType /Length {cff2.Length} >>\nstream\n{Encoding.Latin1.GetString(cff2)}\nendstream",
                $"<< /Length {map.Length} >>\nstream\n{map}\nendstream",
                Group("0 1 0 rg 10 340 30 30 re f /Half gs 1 0 0 rg 30 340 30 30 re f /Zero gs 20 340 10 30 re f",
                    true,"10 340 60 370").Replace("/I true", "/I true /K true"),
                Group("0 g 80 340 20 30 re f .5 g 100 340 20 30 re f 1 g 120 340 20 30 re f",true,"80 340 140 370")
                    .Replace("/I true", "/I true /CS /DeviceRGB"),
                Group("/Half gs 0 g 160 340 20 30 re f",true,"160 340 180 370"),
                $"<< /N 1 /Alternate /DeviceGray /Length {gray.Length} >>\nstream\n{Encoding.Latin1.GetString(gray)}\nendstream",
                $"<< /N 4 /Alternate /DeviceCMYK /Length {press.Length} >>\nstream\n{Encoding.Latin1.GetString(press)}\nendstream",
                "<< /Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 8 /Height 4 /BitsPerComponent 1 /Filter /CCITTFaxDecode /DecodeParms << /Columns 8 /K -1 >> /Length 7 >>\nstream\n\u002e\u00fd\u0028\u006e\u0000\u0020\u0002\nendstream"];
        }
        var pdf = new StringBuilder("%PDF-1.4\n");
        var xref = new StringBuilder($"xref\n0 {objects.Length+1}\n0000000000 65535 f \n");
        for (int i = 0; i < objects.Length; i++)
        {
            xref.Append($"{pdf.Length:D10} 00000 n \n");
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int offset = pdf.Length;
        pdf.Append(xref).Append($"trailer\n<< /Size {objects.Length+1} /Root 1 0 R >>\nstartxref\n{offset}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
