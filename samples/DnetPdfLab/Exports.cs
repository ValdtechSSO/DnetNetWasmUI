using System;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace DnetPdfLab;

public static partial class Exports
{
    private static PdfDocument? document;
    private static PdfDocument.InteractiveForm? form;
    private static PdfXfaSession? xfa;
    private static string mode="";
    private static PdfDocument Editable => mode=="" ? Current : throw new NotSupportedException();
    private static PdfViewer? viewer;
    private static PdfVirtualViewer? viewport;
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
        xfa=null;
        mode=next.HasSignatures ? "signed" : next.Restricted ? "protected" : "";
        if (next.HasXfa && mode=="")
        {
            mode="unsupported";
            try
            {
                var session=new PdfXfaSession(bytes,null);
                var view=session.Current.Document;
                bytes=view.Save();
                next=view;
                xfa=session;
                mode="xfa";
            }
            catch (Exception ex) when (ex is NotSupportedException or System.IO.InvalidDataException or ArgumentException)
            {
                // Preserve an unsupported template intact, including its original pages.
            }
        }
        // Preview the loaded revision directly. A valid page tree can coexist
        // with orphan form widgets that prevent a safe full rewrite.
        var large=next.PageCount>64 && mode!="signed";
        viewer=large ? null : new PdfViewer(bytes,8*1024*1024);
        viewport=large ? new PdfVirtualViewer(bytes,8*1024*1024) : null;
        document=next;
        form=null;
        return next.PageCount;
    }

    [JSExport("mode")]
    public static string Mode() => mode;

    [JSExport("review")]
    public static string Review()
    {
        if (mode!="signed") return "";
        var metadata=Viewer.Preview.Metadata;
        var lines=new System.Collections.Generic.List<string>();
        foreach (var (key,coverage) in metadata)
        {
            if (!key.StartsWith("signature.",StringComparison.Ordinal) ||
                !key.EndsWith(".coverage",StringComparison.Ordinal)) continue;
            var prefix=key[..^9];
            metadata.TryGetValue(prefix+".integrity",out var result);
            string check=result switch { "verified"=>"integridad verificada", "invalid"=>"firma inválida", _=>"sin verificar" };
            string scope=coverage switch { "whole-file"=>"archivo completo","partial"=>"revisión anterior",_=>"cobertura sin confirmar" };
            lines.Add(prefix[10..]+" · "+check+" · "+scope);
            if (lines.Count==32) break;
        }
        return string.Join("\n",lines);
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
    public static void BeginOcr(byte[] regular,byte[] fallback) => recognition = mode!="" ? throw new NotSupportedException() :
        Viewer.Preview.BeginMultilingualOcr(fallback.Length==0 ? [regular] : [regular,fallback],2.5,2100);

    [JSExport("scan")]
    public static byte[] Scan() => recognition!.NextPng();

    [JSExport("words")]
    public static int Words(string tsv,double confidence) => recognition!.AcceptTsv(tsv,confidence);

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
        double zoom=Math.Min(limit,scale);
        return (viewport?.Render(index,zoom) ?? Viewer.Navigate(index,zoom)).ToPng();
    }

    [JSExport("thumbnail")]
    public static byte[] Thumbnail(int index)
    {
        if (viewport==null) return Viewer.Preview.Thumbnail(index,224).ToPng();
        var crop=Current.Page(index).CropBox;
        return viewport.Render(index,Math.Min(8,224/Math.Max(crop.Width,crop.Height))).ToPng();
    }

    [JSExport("prefixSize")]
    public static int PrefixSize(byte[] head,int size)=>PdfDocument.FirstPageByteCount(head,size);

    [JSExport("firstPage")]
    public static byte[] FirstPage(byte[] prefix,int size)=>PdfPreview.TryRenderFirstPage(prefix,1,size)?.ToPng() ?? [];

    private static System.Collections.Generic.IEnumerator<PdfPageDifference>? comparison;

    [JSExport("compare")]
    public static bool Compare(byte[] bytes)
    {
        var other=new PdfPreview(bytes,0);
        comparison=Viewer.Preview.ComparePages(other,.5,includeMap:true).GetEnumerator();
        return Viewer.Preview.SameStructure(other);
    }

    [JSExport("difference")]
    public static string Difference()
    {
        if (comparison==null || !comparison.MoveNext())
        {
            comparison?.Dispose();
            comparison=null;
            return "";
        }
        var item=comparison.Current;
        if (!item.Changed) return "[]";
        string a=item.BeforeText ?? "",b=item.AfterText ?? "";
        int start=0;
        while (start<a.Length && start<b.Length && a[start]==b[start]) start++;
        start=Math.Max(0,start-48);
        string Snippet(string text)=>text.Substring(start,Math.Min(200,text.Length-start));
        using var buffer=new System.IO.MemoryStream();
        using (var json=new System.Text.Json.Utf8JsonWriter(buffer))
        {
            json.WriteStartArray();
            json.WriteNumberValue(item.PageIndex+1);
            json.WriteNumberValue(item.ChangedPixels);
            json.WriteBooleanValue(item.StructureChanged);
            json.WriteBooleanValue(item.TextChanged);
            json.WriteStringValue(item.BeforeText==null ? null : Snippet(a));
            json.WriteStringValue(item.AfterText==null ? null : Snippet(b));
            json.WriteEndArray();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    [JSExport("differenceMap")]
    public static byte[] DifferenceMap()=>comparison!.Current.DifferencePng!;

    [JSExport("inspect")]
    public static string Inspect(int index)
    {
        var page = Current.Page(index);
        return $"{page.CropBox.Width:0.#} × {page.CropBox.Height:0.#} pt · {page.Rotation}° · Anotaciones {Current.AnnotationCount(index)}";
    }

    [JSExport("office")]
    public static byte[] Office(string format)
    {
        var preview=Viewer.Preview;
        return format switch
        {
            "docx"=>preview.ExportDocx(),
            "xlsx"=>preview.ExportXlsx(),
            "pptx"=>preview.ExportPptx(),
            _=>throw new NotSupportedException()
        };
    }

    [JSExport("formSample")]
    public static byte[] FormSample()
    {
        var doc=new PdfDocument();
        doc.AddPage(420,420);
        doc.AddText(0,"Ficha de contacto",36,364,21);
        doc.AddText(0,"Nombre y apellidos",36,312);
        doc.AddTextField(0,"Nombre",new(36,274,348,28));
        doc.AddText(0,"Correo electrónico",36,241);
        doc.AddTextField(0,"Correo",new(36,203,348,28));
        doc.AddText(0,"Idioma",36,170);
        doc.AddChoiceField(0,"Idioma",new(36,132,180,28),["Español","English","Português"]);
        doc.AddCheckBox(0,"Recibir noticias",new(36,76,16,16));
        doc.AddText(0,"Quiero recibir noticias",62,80);
        return doc.Save();
    }

    [JSExport("fields")]
    public static string Fields(int index)
    {
        form ??= new PdfDocument.InteractiveForm(Current);
        if (form.Count==0) return "null";
        var page=Current.Page(index);
        var crop=page.CropBox;
        using var buffer=new System.IO.MemoryStream();
        using (var json=new System.Text.Json.Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("count",form.Count);
            json.WriteNumber("calculations",form.Calculations);
            json.WriteNumber("formats",form.Formats);
            json.WriteNumber("otherRules",form.OtherRules);
            json.WriteNumber("width",crop.Width);
            json.WriteNumber("height",crop.Height);
            json.WriteNumber("rotation",page.Rotation);
            json.WriteStartArray("controls");
            foreach (var c in form.Page(index))
            {
                json.WriteStartObject();
                json.WriteNumber("id",c.Id);
                json.WriteString("name",c.Name);
                json.WriteString("label",c.Label);
                json.WriteString("kind",c.Kind);
                json.WriteBoolean("locked",c.Locked);
                json.WriteString("value",c.Value);
                json.WriteNumber("limit",c.Limit);
                json.WriteString("on",c.On);
                json.WriteNumber("x",c.Box.X-crop.X);
                json.WriteNumber("y",crop.Y+crop.Height-c.Box.Y-c.Box.Height);
                json.WriteNumber("w",c.Box.Width);
                json.WriteNumber("h",c.Box.Height);
                json.WriteStartArray("options");
                foreach (var (code,label) in c.Options)
                {
                    json.WriteStartArray();
                    json.WriteStringValue(code);
                    json.WriteStringValue(label);
                    json.WriteEndArray();
                }
                json.WriteEndArray();
                json.WriteEndObject();
                if (json.BytesCommitted+json.BytesPending>4*1024*1024) throw new InvalidOperationException();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    [JSExport("signature")]
    public static byte[] Signature(int id,byte[] cms)
    {
        _=Editable;
        form ??= new PdfDocument.InteractiveForm(Current);
        return form.Signature(id,cms);
    }

    [JSExport("fill")]
    public static byte[] Fill(string edits,byte[] font,bool calculate)
    {
        if (mode is not ("" or "xfa")) throw new NotSupportedException();
        if (edits.Length>1048576) throw new ArgumentException();
        using var input=System.Text.Json.JsonDocument.Parse(edits,new System.Text.Json.JsonDocumentOptions{MaxDepth=3});
        var changes=new System.Collections.Generic.Dictionary<int,string>();
        foreach (var pair in input.RootElement.EnumerateArray())
            changes.Add(pair[0].GetInt32(),pair[1].GetString() ?? throw new ArgumentException());
        form ??= new PdfDocument.InteractiveForm(Current);
        var result=form.Apply(changes,font.Length==0 ? null : font,calculate,xfa);
        if (result.Length>32*1024*1024) throw new InvalidOperationException();
        return result;
    }

    [JSExport("items")]
    public static string Items(int index)
    {
        var page=Current.Page(index);
        var box=page.CropBox;
        using var buffer=new System.IO.MemoryStream();
        using (var json=new System.Text.Json.Utf8JsonWriter(buffer))
        {
            json.WriteStartArray();
            json.WriteNumberValue(box.Width);
            json.WriteNumberValue(box.Height);
            json.WriteNumberValue(page.Rotation);
            foreach (var item in Current.VisualItems(index))
            {
                var b=item.Bounds;
                json.WriteStartArray();
                json.WriteNumberValue(item.Slot);
                json.WriteNumberValue(b.X-box.X);
                json.WriteNumberValue(box.Height+box.Y-b.Y-b.Height);
                json.WriteNumberValue(b.Width);
                json.WriteNumberValue(b.Height);
                json.WriteStringValue(item.Text);
                json.WriteBooleanValue(item.FillRgb!=null);
                json.WriteEndArray();
                if (buffer.Length>2097152) throw new InvalidOperationException("Demasiados objetos.");
            }
            json.WriteEndArray();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    [JSExport("visual")]
    public static byte[] Visual(int index,string kind,int slot,double x,double y,double width,double height,string text,byte[] rgb)
    {
        var doc=Editable;
        var crop=doc.Page(index).CropBox;
        var box=new PdfBox(crop.X+x,crop.Y+crop.Height-y-height,width,height);
        if (kind=="newText") doc.AddText(index,text,box.X,box.Y+height*.2,height);
        else if (kind=="newBox") doc.AddRectangle(index,box,0x297e78);
        else if (kind=="newImage")
        {
            int w=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(rgb);
            int h=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(rgb.AsSpan(4));
            doc.AddImage(index,box,w,h,rgb.AsSpan(8));
        }
        else
        {
            var item=doc.VisualItems(index).Single(i=>i.Slot==slot);
            if (kind=="remove") doc.RemoveVisual(index,item);
            else doc.ChangeVisual(index,item,box,item.Text==null ? null : text);
        }
        return doc.Save();
    }

    [JSExport("edit")]
    public static byte[] Edit(string action,int index,string text,string before,byte[] extra)
    {
        // The UI owns the last successful snapshot. A failed operation discards this worker.
        var copy = Editable;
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
