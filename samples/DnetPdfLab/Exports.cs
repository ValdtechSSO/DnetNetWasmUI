using System;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace DnetPdfLab;

public static partial class Exports
{
    private static PdfDocument? document;
    private static PdfViewer? viewer;
    private static PdfDocument Current => document ?? throw new InvalidOperationException();

    [JSExport("sample")]
    public static byte[] Sample()
    {
        var report = new PdfReport("Dnet.Pdf   /   Cuaderno de campo",420,540,32);
        report.Paragraph("Observatorio del Teide  /  Tenerife").Paragraph(" ")
            .Paragraph("Registro de observaciones").Paragraph(" ")
            .Table(["Hora","Objeto","Altitud"],Enumerable.Range(0,40).Select(i=>new[]
            {
                (19+i/12).ToString()+":"+((i%12)*5).ToString("D2"),"Estrella "+(i+1),(42+i)+" grados"
            }));
        return report.Document.Save();
    }

    [JSExport("load")]
    public static int Load(byte[] bytes)
    {
        var next = PdfDocument.Open(bytes);
        if (next.HasSignatures) throw new NotSupportedException("PDF firmado");
        document = next;
        viewer = null;
        return next.PageCount;
    }

    private static PdfViewer Viewer => viewer ??= new PdfViewer(Current.Save(),8*1024*1024);

    private static PdfPreview.OcrSession? recognition;

    [JSExport("hasOcr")]
    public static bool HasOcr()
    {
#if PDF_OCR_ASSETS
        return true;
#else
        return false;
#endif
    }

    [JSExport("beginOcr")]
    public static void BeginOcr() => recognition = Viewer.Preview.BeginOcr(2.5,2100);

    [JSExport("scan")]
    public static byte[] Scan() => recognition!.NextPng();

    [JSExport("words")]
    public static int Words(string tsv) => recognition!.AcceptTsv(tsv);

    [JSExport("finishOcr")]
    public static byte[] FinishOcr()
    {
        var result = recognition!.Finish();
        recognition = null;
        return result;
    }

    [JSExport("find")]
    public static int Find(string query,int index) => Viewer.FindNextPage(query,index);

    [JSExport("render")]
    public static byte[] Render(int index,double scale)
    {
        var page = Current.Page(index);
        double limit = 2200/Math.Max(page.CropBox.Width,page.CropBox.Height);
        return Viewer.Navigate(index,Math.Min(limit,scale)).ToPng();
    }

    [JSExport("thumbnail")]
    public static byte[] Thumbnail(int index) => Viewer.Preview.Thumbnail(index,224).ToPng();

    [JSExport("inspect")]
    public static string Inspect(int index)
    {
        var page = Current.Page(index);
        return $"{page.CropBox.Width:0.#} × {page.CropBox.Height:0.#} pt · {page.Rotation}° · Anotaciones {Current.AnnotationCount(index)}";
    }

    [JSExport("edit")]
    public static byte[] Edit(string action,int index,string text,string before,byte[] extra)
    {
        // The UI owns the last successful snapshot. A failed operation discards this worker.
        var copy = Current;
        var box = copy.Page(index).CropBox;
        double x = box.X+18, top = box.Y+box.Height;
        switch (action)
        {
            case "rotate": copy.RotatePage(index,90); break;
            case "duplicate": copy.DuplicatePage(index); break;
            case "delete": copy.RemovePage(index); break;
            case "left": copy.MovePage(index,index-1); break;
            case "right": copy.MovePage(index,index+1); break;
            case "merge": copy.Append(PdfDocument.Open(extra)); break;
            case "extract": return copy.Extract(index).Save();
            case "replace":
                if (copy.ReplaceOccurrences(index,before,text)==0)
                    throw new InvalidOperationException("No se encontró texto compatible.");
                break;
            case "watermark": return copy.WithPageMarks(new(Watermark:text)).Save();
            case "bates": return copy.WithPageMarks(new(BatesStart:1,BatesPrefix:text)).Save();
            case "stamp": copy.AddText(index,text,x,box.Y+16,11); break;
            case "note": copy.AddNote(index,new PdfBox(x,top-40,20,20),text); break;
            case "highlight": copy.Highlight(index,new PdfBox(x,top-50,Math.Min(290,box.Width-36),18)); break;
            case "linear": return copy.SaveLinearized();
            case "compact": return copy.Save(PdfSaveMode.Compact);
            default: throw new ArgumentException("Operación desconocida.");
        }
        return copy.Save();
    }
}
