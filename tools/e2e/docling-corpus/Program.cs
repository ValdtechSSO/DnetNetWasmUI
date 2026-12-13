using Dnet.Docling;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

if (args is ["--gfm",var cases,var results])
{
    using var writer = new StreamWriter(results,false,new UTF8Encoding(false));
    foreach (string line in File.ReadLines(cases))
    {
        string[] fields = line.Split('\t');
        if (fields.Length != 3 || !int.TryParse(fields[0],out _)) throw new InvalidDataException("Invalid example row.");
        var doc = DocumentConverter.Convert(Convert.FromBase64String(fields[2]),"example.md");
        string safe = doc.ToHtml();
        if (!safe.StartsWith("<article>",StringComparison.Ordinal) || !safe.EndsWith("</article>",StringComparison.Ordinal))
            throw new InvalidDataException("Expected an HTML article.");
        string profile = doc.ToTrustedGfmHtml(filterTags:fields[1] != "html",extendedAutolinks:fields[1] != "autolink");
        writer.WriteLine(string.Join('\t',fields[0],Encode(safe[9..^10]),Encode(doc.ToTrustedGfmHtml()),Encode(profile),Encode(doc.ToTrustedCmarkGfmHtml())));
    }
    return 0;

    static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
}

bool metrics = args is ["--metrics",..];
if (metrics) args = args[1..];
using var process = metrics ? Process.GetCurrentProcess() : null;
long sampled = 0;

// A local corpus can include private documents. Record only content and
// output digests, independently of traversal order and without source paths.
string? baseline = null;
bool record = false;
var snapshots = new List<string>();
if (args is ["--record-baseline" or "--check-baseline",var manifest,..])
{
    record = args[0] == "--record-baseline";
    baseline = manifest;
    if (record ? File.Exists(baseline) : !File.Exists(baseline))
    {
        Console.Error.WriteLine(record ? "Use a new baseline file." : "Missing baseline file.");
        return 2;
    }
    args = args[2..];
}
string? output = null;
bool doclingHeadings = args is ["--docling-markdown",..];
if (doclingHeadings) args = args[1..];
bool jsonInputs = args is ["--read-json",..];
if (jsonInputs) args = args[1..];
if (args is ["--emit-markdown",var directory,..])
{
    output = Directory.CreateDirectory(directory).FullName;
    args = args[2..];
}
if (args.Length == 0)
{
    Console.Error.WriteLine("Pass one or more local files or directories.");
    return 2;
}

var supported = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    ".md",".markdown",".txt",".csv",".tsv",".pdf",".docx",".xlsx",".pptx",".html",".xhtml",".htm",
    ".odt",".ods",".odp",".epub",".tex",".latex",".rtf",".eml",".msg",".adoc",".asciidoc"
};
if (jsonInputs) supported.Add(".json");
var scan = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint,
    IgnoreInaccessible = false, MaxRecursionDepth = 32 };
var options = new ChunkOptions { MaxUnits = 256, Overlap = 16 };
int checkedFiles = 0, failed = 0, references = 0;
foreach (string root in args)
{
    IEnumerable<string> files = Directory.Exists(root)
        ? Directory.EnumerateFiles(root,"*",scan).Where(p => supported.Contains(Path.GetExtension(p))).Order(StringComparer.Ordinal)
        : [root];
    foreach (string path in files)
    {
        if (path.EndsWith(".expected.md",StringComparison.OrdinalIgnoreCase)) continue;
        checkedFiles++;
        string label = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            using var input = File.OpenRead(path);
            long begin = Stopwatch.GetTimestamp();
            long memory = metrics ? GC.GetTotalAllocatedBytes(true) : 0;
            var doc = await DocumentConverter.ConvertAsync(input,Path.GetFileName(path));
            if (metrics)
            {
                var elapsed = Stopwatch.GetElapsedTime(begin).TotalMicroseconds;
                long allocated = GC.GetTotalAllocatedBytes(true)-memory;
                process!.Refresh();
                sampled = Math.Max(sampled,process.WorkingSet64);
                Console.WriteLine($"metrics\t{checkedFiles}\t{(long)elapsed}\t{allocated}\t{doc.Pages.Count}\t{doc.Images.Count}\t{doc.LogicalTables().Count()}\t{doc.CompatibilityWarnings.Count}");
                foreach (string warning in doc.CompatibilityWarnings)
                    Console.WriteLine($"warning\t{checkedFiles}\t{Convert.ToBase64String(Encoding.UTF8.GetBytes(warning))}");
            }
            string markdown = doc.ToMarkdown();
            var parts = doc.Chunk(options);
            string archive = doc.ToJson(true);
            var restored = DocumentConverter.Convert(Encoding.UTF8.GetBytes(archive),"roundtrip.json",64*1024*1024);
            var copy = restored.Chunk(options);
            if (doc.Blocks.Count != restored.Blocks.Count || doc.Pages.Count != restored.Pages.Count ||
                !doc.CompatibilityWarnings.SequenceEqual(restored.CompatibilityWarnings) ||
                doc.Images.Count != restored.Images.Count || markdown != restored.ToMarkdown() ||
                doclingHeadings && doc.ToDoclingMarkdown() != restored.ToDoclingMarkdown() ||
                doc.ToPlainText() != restored.ToPlainText() || parts.Any(p => p.Units > options.MaxUnits) ||
                !parts.Select(Key).SequenceEqual(copy.Select(Key)))
                throw new InvalidDataException("Round trip mismatch.");
            string reference = path+".expected.md";
            if (File.Exists(reference))
            {
                references++;
                if (Normalize(File.ReadAllText(reference)) != Normalize(markdown))
                    throw new InvalidDataException("Reference Markdown mismatch.");
            }
            if (output != null)
            {
                input.Position = 0;
                string id = Convert.ToHexString(SHA256.HashData(input));
                File.WriteAllText(Path.Combine(output,id+label),doclingHeadings ? doc.ToDoclingMarkdown() : markdown);
                var dir = Directory.CreateDirectory(Path.Combine(output,"json"));
                File.WriteAllText(Path.Combine(dir.FullName,id+label+".json"),doc.ToJson());
            }
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(markdown)));
            if (baseline != null)
            {
                input.Position = 0;
                string id = Convert.ToHexString(SHA256.HashData(input));
                string model = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(archive)));
                using var retrieval = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                foreach (var chunk in parts)
                {
                    retrieval.AppendData(Encoding.UTF8.GetBytes(FormattableString.Invariant(
                        $"{chunk.Id}\t{chunk.Units}\t{chunk.FirstBlock}\t{chunk.LastBlock}\t{chunk.PageNumber}\t{chunk.Text.Length}\n")));
                    retrieval.AppendData(Encoding.UTF8.GetBytes(chunk.Text));
                }
                snapshots.Add($"{id}{label}\t{hash}\t{model}\t{Convert.ToHexString(retrieval.GetHashAndReset())}");
            }
            Console.WriteLine($"{checkedFiles}\t{label}\t{doc.Blocks.Count}\t{parts.Count}\t{hash}");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or ArgumentException or InvalidOperationException
            or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Diagnostics identify an ordinal, never document text or a user's path.
            Console.Error.WriteLine($"Failed input {checkedFiles} ({label}) during conversion or comparison. {ex.GetType().Name}");
            failed++;
        }
    }
}
if (baseline != null && failed == 0 && checkedFiles > 0)
{
    snapshots.Sort(StringComparer.Ordinal);
    if (record)
    {
        using var writer = new StreamWriter(new FileStream(baseline,FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false));
        foreach (var row in snapshots) writer.WriteLine(row);
    }
    else if (!File.ReadLines(baseline).SequenceEqual(snapshots,StringComparer.Ordinal))
    {
        Console.Error.WriteLine("Corpus changed. Review inputs, Markdown, extended JSON and retrieval digests.");
        failed++;
    }
}
if (metrics)
{
    process!.Refresh();
    Console.WriteLine($"peak\t{process.PeakWorkingSet64}\t{sampled}");
}
Console.WriteLine($"Documents {checkedFiles}, references {references}, failures {failed}");
return failed == 0 && checkedFiles > 0 ? 0 : 1;

static string Normalize(string s) => s.Replace("\r\n","\n").Replace('\r','\n').TrimEnd('\n');
static (string,string,int,int,int,int?,string?) Key(RetrievalChunk c) =>
    (c.Id,c.Text,c.Units,c.FirstBlock,c.LastBlock,c.PageNumber,c.Source);
