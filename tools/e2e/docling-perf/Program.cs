using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Dnet.Docling;

var cases = new[] {
    ("table.csv", "id,city,units,tag\n" + string.Concat(Enumerable.Range(1,2000).Select(i => $"{i},Madrid,12,local\n")), false),
    ("text.md", "# Notes\n\n" + string.Concat(Enumerable.Repeat("One two three four five six seven eight nine ten.\n\n",5000)), false),
    ("bytes.md", "# Notes\n\n" + string.Concat(Enumerable.Repeat("Ana compró café y té en la plaza.\n\n",500)), true)
};
Console.WriteLine("case,bytes,chunks,median_ms,median_allocated_bytes,sha256");
foreach (var (name, content, tokenize) in cases)
{
    var data = Encoding.UTF8.GetBytes(content);
    var settings = new ChunkOptions { MaxUnits = 256, Overlap = 16, Tokenizer = tokenize ? new BpeTokenizer([]) : null };
    var times = new double[9];
    var allocations = new long[9];
    string? hash = null;
    int count = 0;
    for (int i = -3; i < times.Length; i++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var doc = DocumentConverter.Convert(data, name);
        string md = doc.ToMarkdown();
        var chunks = doc.Chunk(settings);
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (i >= 0) { times[i] = ms; allocations[i] = allocated; }
        count = chunks.Count;
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(md + "\n" +
            string.Join('\n', chunks.Select(c => $"{c.Id} {c.FirstBlock}-{c.LastBlock} {c.Units} {c.Text}")))));
        hash ??= digest;
        if (digest != hash) throw new InvalidDataException("Unstable output");
    }
    Array.Sort(times);
    Array.Sort(allocations);
    Console.WriteLine(FormattableString.Invariant($"{name},{data.Length},{count},{times[4]:F3},{allocations[4]},{hash}"));
}
// Keep the converted model outside the measured region. Both exports
// include the block index. Only the string path needs the whole output.
{
    var model = DocumentConverter.Convert(Encoding.UTF8.GetBytes(cases[1].Item2),"notes.md");
    var buffered = new long[9];
    var streamed = new long[9];
    for (int i = -3; i < streamed.Length; i++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        var json = model.ToJson(true);
        long middle = GC.GetAllocatedBytesForCurrentThread();
        model.WriteJson(Stream.Null,true);
        long end = GC.GetAllocatedBytesForCurrentThread();
        GC.KeepAlive(json);
        if (i < 0) continue;
        buffered[i] = middle-before;
        streamed[i] = end-middle;
    }
    Array.Sort(buffered);
    Array.Sort(streamed);
    Console.WriteLine($"Extended JSON median allocated bytes, string {buffered[4]}, stream {streamed[4]}");
    if (streamed[4] >= buffered[4]) throw new InvalidOperationException("Streaming JSON allocation regression.");
}

// Formatting and comments should not require a second copy of the
// uncompressed XML entry. Keep the fixture out of the measured region.
{
    using var package = new MemoryStream();
    using (var zip = new ZipArchive(package,ZipArchiveMode.Create,true))
    using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
    {
        writer.Write("<document><body>");
        string comment = "<!--"+new string('a',1017)+"-->";
        for (int i = 0; i < 4096; i++) writer.Write(comment);
        writer.Write("<p><r><t>Last</t></r></p></body></document>");
    }
    var data = package.ToArray();
    var samples = new long[9];
    for (int i = -3; i < samples.Length; i++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        var doc = DocumentConverter.Convert(data,"large.docx");
        if (i >= 0) samples[i] = GC.GetAllocatedBytesForCurrentThread()-before;
        if (doc.ToMarkdown() != "Last") throw new InvalidDataException("Streamed XML mismatch.");
    }
    Array.Sort(samples);
    Console.WriteLine($"Word 4 MiB XML, median allocated bytes {samples[4]}");
    if (samples[4] >= 2*1024*1024) throw new InvalidOperationException("Office XML buffered the full entry.");
}

// A large image stream on an unrequested page must not become a UTF-16
// string during indexing. Build the fixture before measuring allocations.
{
    const int size = 4*1024*1024;
    string[] objects = [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] /MediaBox [0 0 612 792] >>",
        "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>",
        "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /XObject << /Pic 7 0 R >> >> >>",
        "<< /Length 16 >>\nstream\nBT (first) Tj ET\nendstream",
        "<< /Length 7 >>\nstream\n/Pic Do\nendstream",
        $"<< /Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 2048 /Height 2048 /BitsPerComponent 8 /Length {size} >>\nstream\n" +
            new string('\0',size)+"\nendstream"
    ];
    var pdf = new StringBuilder("%PDF-1.6\n");
    var index = new StringBuilder("xref\n0 8\n0000000000 65535 f \n");
    for (int i = 0; i < objects.Length; i++)
    {
        index.Append($"{pdf.Length:D10} 00000 n \n");
        pdf.Append($"{i+1} 0 obj\n{objects[i]}\nendobj\n");
    }
    int offset = pdf.Length;
    pdf.Append(index).Append($"trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{offset}\n%%EOF\n");
    var input = Encoding.Latin1.GetBytes(pdf.ToString());
    using var stream = new MemoryStream(input,false);
    foreach (bool seekable in new[] { false,true })
    {
        var allocations = new long[9];
        for (int i = -3; i < allocations.Length; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var page = (seekable ? DocumentConverter.ReadPdfPages(stream) : DocumentConverter.ReadPdfPages(input)).First();
            if (i >= 0) allocations[i] = GC.GetAllocatedBytesForCurrentThread()-before;
            if (page.Blocks.Single().Text != "first" || page.Images.Count != 0) throw new InvalidDataException("Page isolation.");
        }
        Array.Sort(allocations);
        Console.WriteLine($"PDF first page, seekable {seekable}, input bytes {input.Length}, median allocated bytes {allocations[4]}");
        if (allocations[4] > size/2) throw new InvalidOperationException("Unexpected full-document allocation.");
    }
}

var wasm = "samples/Dnet.NetWasm.DoclingLab/bin/Release/net10.0-netwasm/publish/browser/Dnet.NetWasm.DoclingLab.wasm";
if (File.Exists(wasm))
{
    byte[] data = File.ReadAllBytes(wasm);
    using var buffer = new MemoryStream();
    using (var stream = new BrotliStream(buffer, CompressionLevel.SmallestSize, true)) stream.Write(data);
    Console.WriteLine($"DoclingLab AOT bytes {data.Length}, Brotli {buffer.Length}");
}
