using Dnet.Pdf;
using Dnet.Pdf.Rendering;

internal static class VisualFixtures
{
    internal static void Build(string folder)
    {
        int comparisons=0;
        void Pair(string name,byte[] bytes,bool sheet=false)
        {
            var pdf=PdfDocument.Open(bytes);
            File.WriteAllBytes(Path.Combine(folder,name+".original.pdf"),bytes);
            var rebuilt=sheet ? pdf.ComposeSheets([new(300,180,[new(0,new(0,0,300,180))])])
                : pdf.CopyForViewing();
            var output=rebuilt.Save();
            File.WriteAllBytes(Path.Combine(folder,name+".output.pdf"),output);
            var originalPreview=new PdfPreview(bytes);
            var rebuiltPreview=new PdfPreview(output);
            for (int page=0;page<pdf.PageCount;page++)
                for (int scale=1;scale<=2;scale++)
                {
                    var a=originalPreview.Render(page,scale);
                    var b=rebuiltPreview.Render(page,scale);
                    if (a.Width!=b.Width || a.Height!=b.Height || !a.Pixels.SequenceEqual(b.Pixels))
                        throw new InvalidDataException($"PdfPreview {name} page {page+1} at {scale*72} dpi changed.");
                    comparisons++;
                }
        }

        Pair("report",File.ReadAllBytes("tools/e2e/docling-corpus/samples/report.pdf"));
        Pair("note",File.ReadAllBytes("tools/e2e/docling/fixtures/annotated.pdf"));
        Pair("curves",CompositionFixtures.Curves());
        Pair("layers",CompositionFixtures.Layers());
        Pair("patterns",CompositionFixtures.Patterns());
        Pair("publishing",File.ReadAllBytes(Path.Combine(folder,"publishing.pdf")));
        var booklet=new PdfReport("Stock report").Paragraph("Inventory")
            .Table(["Product","Price"],Enumerable.Range(1,110).Select(i=>new[]{i.ToString(),"125.00"})).Document;
        booklet.RotatePage(1,90);
        booklet.CropPage(1,new(10,20,550,750));
        Pair("booklet",booklet.Save());
        var typeset=PdfDocument.FlowText("AVATAR Original",File.ReadAllBytes(
            "src/Dnet.Docling.Rendering/LiberationSansRegular.ttf"),26,340,120,18);
        Pair("embedded",typeset.Save());
        if (Environment.GetEnvironmentVariable("DNET_PDF_LAYOUT_FIXTURE") is { Length:>0 } local)
            Pair("local",File.ReadAllBytes(local));
        Pair("view",CompositionFixtures.ViewAnnotations());
        Pair("filtered",CompositionFixtures.FilteredParts(),true);
        Console.WriteLine($"PdfPreview comparisons {comparisons}");
    }
}
