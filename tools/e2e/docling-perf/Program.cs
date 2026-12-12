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
var wasm = "samples/Dnet.NetWasm.DoclingLab/bin/Release/net10.0-netwasm/publish/browser/Dnet.NetWasm.DoclingLab.wasm";
if (File.Exists(wasm))
{
    byte[] data = File.ReadAllBytes(wasm);
    using var buffer = new MemoryStream();
    using (var stream = new BrotliStream(buffer, CompressionLevel.SmallestSize, true)) stream.Write(data);
    Console.WriteLine($"DoclingLab AOT bytes {data.Length}, Brotli {buffer.Length}");
}
