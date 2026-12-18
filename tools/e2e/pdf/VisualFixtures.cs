using Dnet.Pdf;
using Dnet.Pdf.Rendering;

internal static class VisualFixtures
{
    internal static byte[] FormFont() => File.ReadAllBytes("src/Dnet.Docling.Rendering/LiberationSansRegular.ttf");

    internal static void Desktop(string folder)
    {
        Directory.CreateDirectory(folder);
        void Write(string name,byte[] content) => File.WriteAllBytes(Path.Combine(folder,name+".pdf"),content);
        var original=CompositionFixtures.MissingAppearances();
        var doc=PdfDocument.Open(original);
        Write("missing",original);
        Write("interactive",doc.WithFormAppearances().Save());
        Write("static",doc.CopyForViewing().Save());
        var face=FormFont();
        void Clipped(string name,PdfDocument input)
        {
            var form=input.WithClippedFormText(face);
            Write(name,form.Save());
            Write(name+"-static",form.CopyForViewing().Save());
        }
        Clipped("clipped",doc);
        Write("without-widgets",doc.RebuildArtwork(includeAppearances:false).Save());
        Write("events",PdfDocument.Open(CompositionFixtures.MissingAppearances(scripted:true)).WithFormAppearances().Save());
        Write("pro-windows",PdfDocument.Open(CompositionFixtures.MissingAppearances(scripted:true,probe:true))
            .WithClippedFormText(face).Save());
        var unicode=PdfDocument.Open(CompositionFixtures.MissingAppearances(name:"placeholder"));
        var edited=PdfDocument.Open(unicode.FillFields(new Dictionary<string,string>{{"customer","Αθήνα Vega"}}));
        var embedded=doc.WithFormAppearances(face);
        Write("embedded",embedded.Save());
        Write("embedded-static",embedded.CopyForViewing().Save());
        Write("unicode",edited.WithFormAppearances(face).Save());
        Clipped("clipped-unicode",edited);
        Write("curves-input",CompositionFixtures.Curves());
        Write("curves-output",PdfDocument.Open(CompositionFixtures.Curves()).CopyForViewing().Save());
    }

    internal static void VerifyReader(string saved,string output,bool proWindows=false,bool proMac=false)
    {
        var bytes=File.ReadAllBytes(saved);
        var doc=PdfDocument.Open(bytes);
        var metadata=Dnet.Docling.DocumentConverter.Convert(bytes,"events.pdf").Metadata;
        if (doc.PageCount!=1 || !metadata.TryGetValue("form.status",out var status) || status!="APPROVED")
            throw new InvalidDataException("Expected the saved status from the Reader button action.");
        if (proWindows || proMac)
        {
            if (!metadata.TryGetValue("form.batch",out var identity) ||
                identity.Split('|') is not ["Exchange-Pro",var platform,var version] || platform!=(proMac ? "MAC" : "WIN") ||
                !decimal.TryParse(version,System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture,out var number) || number<6)
                throw new InvalidDataException("Expected the Acrobat Pro probe saved on the selected platform after approval.");
            Console.WriteLine($"Viewer reported {identity}");
        }
        var copy=doc.CopyForViewing().Save();
        var text=Dnet.Docling.DocumentConverter.Convert(copy,"saved.pdf").ToPlainText();
        if (!text.Contains("APPROVED",StringComparison.Ordinal) || text.Contains("DRAFT",StringComparison.Ordinal))
            throw new InvalidDataException("Saved appearance did not survive the static export.");
        using var stream=File.Open(output,FileMode.CreateNew);
        stream.Write(copy);
        string viewer=proMac ? "Acrobat Pro Mac probe" : proWindows ? "Acrobat Pro Windows probe" : "Reader";
        Console.WriteLine($"{viewer} round trip passed for {doc.RevisionCount} revisions.");
    }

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
                    using var input=new MemoryStream(bytes,false);
                    var direct=PdfPreview.RenderPage(input,page,scale);
                    using var stream=new MemoryStream();
                    PdfPreview.WritePagePng(input,page,stream,scale);
                    var png=Dnet.Image.ImageDocument.Load(stream.ToArray())[0].Image;
                    if (a.Width!=direct.Width || a.Height!=direct.Height || !a.Pixels.SequenceEqual(direct.Pixels) ||
                        a.Width!=png.Width || a.Height!=png.Height || !a.Pixels.SequenceEqual(png.Pixels))
                        throw new InvalidDataException($"Single-page rendering changed {name} page {page+1} at {scale*72} dpi.");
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
