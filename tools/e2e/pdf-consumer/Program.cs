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
var workspace = new PdfCollaboration(bytes);
using var reviewer = workspace.Connect("Sam", PdfReviewRole.Reviewer);
using var editor = workspace.Connect("Lee", PdfReviewRole.Editor);
var thread = reviewer.Commit(0, "comment", new(PdfReviewAction.Comment, 0, "Check units"));
editor.Commit(1, "resolve", new(PdfReviewAction.Resolve, 0, Thread: thread.Number));
if (PdfDocument.Open(reviewer.Read().Bytes).Notes(0).Last().ReplyTo != 0)
    throw new InvalidDataException("Review thread failed.");
var history = new PdfHistory(bytes);
var initial = history.Current;
var edited = history.Commit("Rotate", copy => copy.RotatePage(0, 90));
if (history.Undo() != initial || history.Redo() != edited || history.Restore(initial.Id) != initial)
    throw new InvalidDataException("Edit history failed.");

#if PDF_RENDERING
foreach (string module in new[] { "local-ocr.mjs", "ocr-worker.js" })
    if (!File.Exists(Path.Combine(AppContext.BaseDirectory, module)))
        throw new FileNotFoundException("Missing opt-in OCR module.");
var preview = new PdfPreview(bytes);
using var input = new MemoryStream(bytes, false);
using var encoded = new MemoryStream();
PdfPreview.WritePagePng(input, 0, encoded);
if (workspace.PageCount != 1 || input.Position != 0 || !encoded.GetBuffer().AsSpan(1, 3).SequenceEqual("PNG"u8) ||
    !preview.Render(0).Pixels.SequenceEqual(PdfPreview.RenderPage(input, 0).Pixels))
    throw new InvalidDataException("Streamed preview failed.");
var pages = new PdfVirtualViewer(bytes);
if (!preview.Render(0).Pixels.SequenceEqual(pages.Render(0).Pixels) ||
    preview.ComparePages(new PdfPreview(history.Save())).Single().Changed)
    throw new InvalidDataException("Virtual render or comparison failed.");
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
