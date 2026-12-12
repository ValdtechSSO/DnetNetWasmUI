using System.IO.Compression;
using System.Text;

namespace Dnet.NetWasm.BrowserTests;

public sealed class DoclingBrowserTests
{
    private sealed class DoclingFactAttribute : FactAttribute
    {
        public DoclingFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_DOCLING_TESTS") != "true")
                Skip = "Run tools/e2e/docling/run.sh to publish the document converter.";
        }
    }

    [DoclingFact]
    public async Task Published_module_converts_files_and_chunks_in_the_browser()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var chromium = await playwright.Chromium.LaunchAsync();
        var page = await chromium.NewPageAsync();
        await page.SetContentAsync("<meta charset=utf-8><p style='font:16px Arial'>Hola España dos tres</p>");
        var pdf = await page.PdfAsync();

        using var word = new MemoryStream();
        using (var zip = new ZipArchive(word, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                <w:body><w:p><w:r><w:t>Hola España dos tres</w:t></w:r></w:p></w:body></w:document>
                """);

        await Verify(page);
        await using var webkit = await playwright.Webkit.LaunchAsync();
        await Verify(await webkit.NewPageAsync());

        async Task Verify(IPage browserPage)
        {
            await browserPage.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            await browserPage.EvaluateAsync("async () => { window.doc = await (await import('./browser/DoclingSmoke.mjs')).open(); }");
            const string expected = "Hola España dos tres\n---\n2\ndos tres";
            Assert.Equal("# Prueba\n\n" + expected, await Read("a.md", Encoding.UTF8.GetBytes("# Prueba\nHola España dos tres")));
            Assert.Equal(expected, await Read("a.docx", word.ToArray()));
            Assert.Equal(expected, await Read("a.pdf", pdf));
            Assert.Equal(expected, await Read("a.txt", "Hola España dos tres"u8.ToArray()));
            Assert.Equal(expected, await Read("a.html", "<p>Hola España dos tres</p>"u8.ToArray()));
            Assert.Equal(expected, await Read("a.rtf", @"{\rtf1 Hola Espa\'f1a dos tres}"u8.ToArray()));
            Assert.Equal(expected, await Read("a.eml", "Content-Type: text/plain\r\n\r\nHola España dos tres"u8.ToArray()));
            Assert.Equal(expected, await Read("a.odt", Archive(("content.xml", "<body><p>Hola España dos tres</p></body>"))));
            Assert.Equal(expected, await Read("a.pptx", Archive(("ppt/presentation.xml", "<presentation><sldId/></presentation>"),
                ("ppt/slides/slide1.xml", "<sld><sp><p><r><t>Hola España dos tres</t></r></p></sp></sld>"))));
            Assert.Contains("España", await Read("a.xlsx", Archive(("xl/workbook.xml", "<workbook><sheet name='Data'/></workbook>"),
                ("xl/worksheets/sheet1.xml", "<worksheet><row><c><is><t>España</t></is></c></row></worksheet>"))));
            await browserPage.EvaluateAsync("() => window.doc.close()");

            Task<string> Read(string name, byte[] bytes) => browserPage.EvaluateAsync<string>(
                "([name, data]) => window.doc.convert(Uint8Array.from(atob(data), c => c.charCodeAt(0)), name)",
                new[] { name, Convert.ToBase64String(bytes) });
        }

        static byte[] Archive(params (string Path, string Content)[] parts)
        {
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
                foreach (var (path, content) in parts)
                {
                    using var stream = zip.CreateEntry(path).Open();
                    stream.Write(Encoding.UTF8.GetBytes(content));
                }
            return buffer.ToArray();
        }
    }
}
