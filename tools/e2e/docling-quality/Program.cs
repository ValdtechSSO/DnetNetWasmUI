using Dnet.Docling;
using System.Diagnostics;
using System.Text.Json;

if (args is not [var file,var output,.. var mappings]) throw new ArgumentException("Expected an Office input and a new output directory.");
if (Directory.Exists(output)) throw new IOException("Use a new output directory.");
Directory.CreateDirectory(output);
using var input = File.OpenRead(file);
var fonts = mappings.Select(pair=>pair.Split('=',2)).ToDictionary(pair=>pair[0],pair=>File.ReadAllBytes(pair[1]));
var timer = Stopwatch.StartNew();
var doc = fonts.Count == 0 ? DocumentConverter.ConvertPackage(input,Path.GetFileName(file)) :
    DocumentConverter.ConvertPackageWithFonts(input,Path.GetFileName(file),fonts);
var conversion = timer.Elapsed.TotalMilliseconds;
if (doc.Pages.Count is 0 or > 100) throw new InvalidDataException("Expected 1 to 100 pages.");
var pages = new List<object>();
long remaining = 100_000_000;
foreach (var page in doc.Pages)
{
    if ((remaining -= (long)Math.Ceiling(page.Width)* (long)Math.Ceiling(page.Height)) < 0)
        throw new InvalidDataException("Raster budget exceeded.");
    var image = doc.RenderPage(page.Number);
    File.WriteAllBytes(Path.Combine(output,$"{page.Number}.png"), image.ToPng());
    var pictures = doc.Blocks.Where(b=>b.PageNumber == page.Number && b.ImageIndex != null && b.Box != null)
        .Select(b=>new[] {b.Box!.Left,b.Box.Top,b.Box.Right,b.Box.Bottom});
    var positioned = doc.Blocks.Where(b=>b.PageNumber == page.Number).SelectMany(b=>b.Words)
        .Concat(page.ArtifactWords).Select(w=>w.Text);
    pages.Add(new { page.Number, image.Width, image.Height, pictures, positioned });
}
using var process = Process.GetCurrentProcess();
var report = new { pages, conversion, elapsed = timer.Elapsed.TotalMilliseconds,
    peak = process.PeakWorkingSet64 is > 0 and var peak ? peak : (long?)null, resident = process.WorkingSet64, text = doc.ToPlainText(),
    tables = doc.LogicalTables().Select(t=>t.Rows), warnings = doc.CompatibilityWarnings };
File.WriteAllText(Path.Combine(output,"model.json"),JsonSerializer.Serialize(report));
