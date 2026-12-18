using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

internal static partial class ProductionChecks
{
    // Historical public PDFs. Do not silently replace a fixture when the upstream file changes.
    private static readonly (string Name, int Pages, bool Restricted, string Sha256)[] PublicFiles =
    [
        ("f1040--2023", 2, true, "a410ce39e1f9b75ab3ddd8c314b9e7dce022ed6e3aebde5418a58b88f1e0213c"),
        ("f1040s1--2023", 2, true, "8b747fa3399ced68be92c199b61b3771134f2dc1b0f5faeef433e0f94278b006"),
        ("fw4--2023", 4, true, "317d5f830475bde6867554415b80c1c4eed94d21b6390fe7fcdc119d3b4e96d4"),
        ("p1--2017", 2, false, "b76c98a904265a8a25b0fd1a6cfebfe03dd29c1da4c661f2808515ae01c440ac")
    ];

    internal static void Run(string cache, string results)
    {
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(results);
        var reports = new List<object>();
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 2 * 1024 * 1024
        };
        foreach (var (name, pages, restricted, hash) in PublicFiles)
        {
            string path = Path.Combine(cache, name + ".pdf");
            bool cached = File.Exists(path);
            byte[] data = cached ? File.ReadAllBytes(path)
                : http.GetByteArrayAsync($"https://www.irs.gov/pub/irs-prior/{name}.pdf").GetAwaiter().GetResult();
            if (Convert.ToHexStringLower(SHA256.HashData(data)) != hash)
                throw new InvalidDataException($"Source changed for {name}. Review it before updating the hash.");
            if (!cached) File.WriteAllBytes(path, data);
            var doc = PdfDocument.Open(data);
            if (doc.PageCount != pages) throw new InvalidDataException(name);
            if (restricted) RequireReadOnly(doc, name);
            else CheckCopy(doc, name);
            var preview = new PdfPreview(data);
            for (int page = 0; page < pages; page++)
            {
                var image = preview.Thumbnail(page, 256);
                if (Math.Max(image.Width, image.Height) is < 255 or > 257 ||
                    !HasContrast(image.Pixels))
                    throw new InvalidDataException($"{name} page {page + 1} has no visible content");
            }
            reports.Add(new { name, hash, pages, restricted });
            Console.WriteLine($"{name} checked {pages} pages, restricted={restricted}");
        }

        string[] signed = Directory.GetFiles("tools/e2e/docling-corpus", "signed*.pdf");
        if (signed.Length != 10) throw new InvalidDataException("Review the signed corpus count.");
        foreach (string path in signed)
        {
            var doc = PdfDocument.Open(File.ReadAllBytes(path));
            if (!doc.HasSignatures || doc.PageCount != 1) throw new InvalidDataException(path);
            RequireReadOnly(doc, path);
        }
        string[] encrypted = ["aes128", "aes256", "aes256-r5", "legacy40", "legacy128", "linearized", "latin", "open", "restricted"];
        foreach (string name in encrypted)
        {
            byte[] data = File.ReadAllBytes($"tools/e2e/docling/fixtures/{name}.pdf");
            var doc = PdfDocument.OpenEncrypted(data, "manager");
            if (doc.PageCount != 1) throw new InvalidDataException(name);
            CheckCopy(doc, name);
        }
        Console.WriteLine($"{signed.Length} signed and {encrypted.Length} encrypted inputs passed.");
        var document = new PdfReport("Sales").Paragraph("Private 81736")
            .Table(["Line", "Total"], Enumerable.Range(1, 110).Select(n => new[] { n.ToString(), "125.00" })).Document;
        byte[] source = document.Save();
        if (document.PageCount != 3) throw new InvalidDataException("Unexpected performance workload.");
        var metrics = new[]
        {
            Measure("open", () => PdfDocument.Open(source), 10, 256_000, 5),
            Measure("save", () => document.Save(), 20, 240_000, 3),
            Measure("stream", () => document.Save(Stream.Null), 20, 16_384, 3),
            Measure("thumbnail", () => new PdfPreview(source).Thumbnail(0, 224), 1, 1_600_000, 90)
        };
        var report = new { runtime = Environment.Version.ToString(), documents = reports,
            signed = signed.Length, encrypted = encrypted.Length, sourceBytes = source.Length, metrics };
        File.WriteAllText(Path.Combine(results, "quality.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        if (metrics.Any(m => m.Bytes > m.MaxBytes || m.Milliseconds > m.MaxMilliseconds))
            throw new InvalidOperationException("PDF performance budget exceeded. See quality.json.");
    }

    private static readonly (string Name,int Pages,string Kind,string Url,string Hash)[] BusinessFiles=
    [
        ("f1120--2023",6,"corporation",
            "https://www.irs.gov/pub/irs-prior/f1120--2023.pdf",
            "af3f3912d57e9212fe0952247d7bfa8a727a5c40bfec516e57a469c55d659e07"),
        ("f941--2023",6,"payroll",
            "https://www.irs.gov/pub/irs-prior/f941--2023.pdf",
            "2864f13fde26fcf737170fb79255ca7369a0d0cb63bbfb63da56fb2bbef82703"),
        ("fw9--2018",6,"vendor",
            "https://www.irs.gov/pub/irs-prior/fw9--2018.pdf",
            "78366390cd4e3db89e06009fce54df272bee0d3b34003f3a786c4835239bfdff"),
        ("p583--2021",28,"bookkeeping",
            "https://www.irs.gov/pub/irs-prior/p583--2021.pdf",
            "ae7065986646ce6e2ed74fd658ebe8496ea7c8d8908aa98f06737412a8e0f687"),
        ("w3c-table",1,"accessible table",
            "https://www.w3.org/WAI/WCAG21/working-examples/pdf-table/table.pdf",
            "a693998ff2a475d128c11644fbf02374249f08ac134d526a4d9b913d8b5834a5"),
        ("rfc9110",194,"technical standard",
            "https://www.rfc-editor.org/rfc/rfc9110.pdf",
            "60b30efa1048900833d1758440247fe8ac85a3134f2327388dcb24e07d814c89"),
        ("berkshire-2023",16,"shareholder letter",
            "https://www.berkshirehathaway.com/letters/2023ltr.pdf",
            "829169be21f4ce05202720fe5645cc1b9a5b1ae20bf5e6ebaff987349766eafd")
    ];

    internal static void PagePerformance(string cache,string results)
    {
        Directory.CreateDirectory(results);
        var report=new List<object>();
        foreach (var (name,pages,_,_,hash) in BusinessFiles)
        {
            byte[] data=File.ReadAllBytes(Path.Combine(cache,name+".pdf"));
            if (Convert.ToHexStringLower(SHA256.HashData(data))!=hash)
                throw new InvalidDataException("Review changed source "+name);
            using var stream=new MemoryStream(data,false);
            var baseline=new PdfPreview(data,0);
            for (int i=0;i<pages;i++)
            {
                var full=baseline.Render(i);
                using var output=new MemoryStream();
                PdfPreview.WritePagePng(stream,i,output);
                var streamed=Dnet.Image.ImageDocument.Load(output.GetBuffer().AsSpan(0,(int)output.Length))[0].Image;
                if (stream.Position!=0 || full.Width!=streamed.Width || full.Height!=streamed.Height ||
                    !full.Pixels.SequenceEqual(streamed.Pixels))
                    throw new InvalidDataException($"Single-page pixel mismatch in {name}, page {i+1}.");
            }
            Console.WriteLine($"{name} matched {pages} pages.");
            var whole=Measure("snapshot",()=>new PdfPreview(data).Render(0).ToPng(),1,long.MaxValue,double.MaxValue);
            var single=Measure("page",()=>PdfPreview.WritePagePng(stream,0,Stream.Null),1,long.MaxValue,double.MaxValue);
            report.Add(new { name,hash,pages,
                snapshot=new { whole.Milliseconds,whole.Bytes },page=new { single.Milliseconds,single.Bytes } });
        }
        File.WriteAllText(Path.Combine(results,"page-warm.json"),JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented=true }));
    }

    internal static void Business(string cache,string results,string? copies)
    {
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(results);
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false})
            {Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=4*1024*1024};
        if (copies!=null) Directory.CreateDirectory(copies);
        var report=new List<object>();
        bool failed=false;
        foreach (var (name,pages,kind,url,sha256) in BusinessFiles)
        {
            string path=Path.Combine(cache,name+".pdf");
            bool cached=File.Exists(path);
            var bytes=cached ? File.ReadAllBytes(path) : http.GetByteArrayAsync(url).GetAwaiter().GetResult();
            if (Convert.ToHexStringLower(SHA256.HashData(bytes))!=sha256)
                throw new InvalidDataException("Review changed source "+name);
            if (!cached) File.WriteAllBytes(path,bytes);
            int rendered=0,visible=0;
            string? error=null;
            string mode="open";
            try
            {
                var doc=PdfDocument.Open(bytes);
                if (doc.PageCount!=pages) throw new InvalidDataException("Wrong page count");
                mode="preview";
                var preview=new PdfPreview(bytes);
                if (preview.PageCount!=pages) throw new InvalidDataException("Missing preview page");
                for (int i=0;i<pages;i++)
                {
                    if (HasContrast(preview.Thumbnail(i,256).Pixels)) visible++;
                    rendered++;
                }
                if (visible!=pages) throw new InvalidDataException("A previously visible page is blank.");
                mode="rewrite";
                bool expectedProtected=name is "f1120--2023" or "f941--2023" or "fw9--2018";
                if ((doc.HasSignatures || doc.Keys(doc.CatalogId).Contains("/Perms"))!=expectedProtected)
                    throw new InvalidDataException("Unexpected document protection state.");
                if (expectedProtected)
                {
                    mode="protected";
                    RequireReadOnly(doc,name);
                }
                else
                {
                    byte[] compact=CheckCopy(doc,name);
                    if (copies!=null) File.WriteAllBytes(Path.Combine(copies,name+".pdf"),compact);
                }
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidDataException or InvalidOperationException)
            {
                failed=true;
                error=ex.Message;
            }
            Console.WriteLine($"{name} {mode} rendered={rendered} visible={visible} {error}");
            report.Add(new {name,kind,pages,url,sha256,rendered,visible,mode,error});
        }
        File.WriteAllText(Path.Combine(results,"business.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        if (failed) throw new InvalidDataException("Business corpus regression.");
    }

    private static bool HasContrast(ReadOnlySpan<byte> rgba)
    {
        for (int i = 4; i < rgba.Length; i += 4)
            if (!rgba.Slice(i, 3).SequenceEqual(rgba[..3])) return true;
        return false;
    }

    private static void RequireReadOnly(PdfDocument doc, string name)
    {
        try { doc.AddPage(); }
        catch (NotSupportedException) { return; }
        throw new InvalidDataException($"Unexpectedly edited a restricted document: {name}");
    }

    private static byte[] CheckCopy(PdfDocument doc, string name)
    {
        byte[] bytes=doc.Save(PdfSaveMode.Compact);
        var copy=PdfDocument.Open(bytes);
        if (copy.PageCount != doc.PageCount) throw new InvalidDataException(name);
        return bytes;
    }

    private sealed record Metric(string Name, long Bytes, double Milliseconds, double Minimum, double Maximum,
        long MaxBytes, double MaxMilliseconds);

    private static Metric Measure(string name, Action operation, int count, long maxBytes, double maxMilliseconds)
    {
        for (int i = 0; i < 5; i++) operation();
        var times = new double[7];
        var allocations = new long[times.Length];
        for (int i = 0; i < times.Length; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int n = 0; n < count; n++) operation();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds / count;
            allocations[i] = (GC.GetAllocatedBytesForCurrentThread() - before) / count;
        }
        Array.Sort(times);
        Array.Sort(allocations);
        var metric = new Metric(name, allocations[3], times[3], times[0], times[^1], maxBytes, maxMilliseconds);
        Console.WriteLine(metric);
        return metric;
    }
}
