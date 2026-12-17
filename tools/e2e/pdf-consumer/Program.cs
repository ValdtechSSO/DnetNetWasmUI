using Dnet.Pdf;
#if PDF_RENDERING
using Dnet.Pdf.Rendering;
#endif

var document = new PdfDocument();
document.AddPage(300, 200);
document.AddText(0, "Invoice 42", 20, 130);
document.SetProperties(new PdfProperties("Invoice 42", "Sales"));
document.Attach("lines.csv", "Units,Price\n2,10\n"u8);
var bytes = document.Save(PdfSaveMode.Compact);
var restored = PdfDocument.Open(bytes);
if (restored.PageCount != 1 || restored.ReadProperties().Title != "Invoice 42" ||
    !restored.ReadAttachment("lines.csv").AsSpan().SequenceEqual("Units,Price\n2,10\n"u8))
    throw new InvalidDataException("Invoice round trip failed.");
File.WriteAllBytes("invoice.pdf", bytes);

#if PDF_RENDERING
var preview = new PdfPreview(bytes);
var png = preview.Thumbnail(0, longSide: 192).ToPng();
if (!preview.FindWords("Invoice").Any() || !png.AsSpan(1, 3).SequenceEqual("PNG"u8))
    throw new InvalidDataException("Search or PNG export failed.");
File.WriteAllBytes("invoice.png", png);
Console.WriteLine("Rendering package passed search and thumbnail export.");
#else
if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "xfa-worker.mjs")))
    throw new FileNotFoundException("Missing opt-in XFA worker.");
if (Directory.EnumerateFiles(AppContext.BaseDirectory, "*Rendering.dll").Any() ||
    Directory.EnumerateFiles(AppContext.BaseDirectory, "Dnet.Image*.dll").Any())
    throw new InvalidDataException("Core unexpectedly pulled in rendering.");
Console.WriteLine("Core package passed editing and compact save.");
#endif
