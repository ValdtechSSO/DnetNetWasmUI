using System;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;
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

    private static PdfReadOnlyPreview? recovery;
    private static bool allowRecovery;
    private static string diagnostics="";

    // Only a new local PDF may enter recovery. Changes, credentials, history
    // and signature operations always go through the strict entry point.
    [JSExport("openLocal")]
    public static int OpenLocal(byte[] bytes) => LoadCore(bytes,true);

    private static int Recover(PdfReadOnlyPreview preview)
    {
        form=null;
        xfa=null;
        viewer=null;
        viewport=null;
        allowRecovery=false;
        mode="partial";
        recovery=preview;
        document=preview.Source;
        return preview.PageCount;
    }

    [JSExport("load")]
    public static int Load(byte[] bytes) => LoadCore(bytes,false);

    private static int LoadCore(byte[] bytes,bool local)
    {
        recovery=null;
        diagnostics="";
        allowRecovery=false;
        PdfDocument next;
        try
        {
            if (PdfDocument.OpenInteractive(bytes) is not { } parsed) return -100;
            next=parsed;
        }
        catch (Dnet.Docling.PdfPasswordRequiredException required) { return -required.Revision; }
        catch (System.IO.InvalidDataException) when (local)
        {
            return Recover(new PdfReadOnlyPreview(bytes,recoverStructure:true));
        }
        form=null;
        xfa=null;
        mode=next.HasSignatures ? "signed" : next.Restricted ? "protected" : "";
        if (next.HasXfa && mode=="")
        {
            mode="unsupported";
            try
            {
                var session=new PdfXfaSession(bytes,new PdfXfaOptions { EditableFragments=true });
                var view=session.Current.Document;
                bytes=view.Save();
                next=view;
                xfa=session;
                mode="xfa";
            }
            catch (Exception ex) when (ex is NotSupportedException or System.IO.InvalidDataException or ArgumentException)
            {
                try
                {
                    var fixedForm=new PdfDocument.InteractiveForm(next,hybrid:true);
                    if (fixedForm.Count>0) { form=fixedForm; mode="hybrid"; }
                }
                catch (Exception error) when (error is NotSupportedException or System.IO.InvalidDataException or ArgumentException)
                {
                    // Incomplete or ambiguous bindings must stay read-only.
                }
            }
        }
        // Preview the loaded revision directly. A valid page tree can coexist
        // with orphan form widgets that prevent a safe full rewrite.
        var large=next.PageCount>64 && mode!="signed";
        allowRecovery=local && mode=="";
        try
        {
            viewer=large ? null : new PdfViewer(bytes,8*1024*1024);
            viewport=large ? new PdfVirtualViewer(bytes,8*1024*1024) : null;
        }
        catch (Exception e) when (allowRecovery && e is System.IO.InvalidDataException or NotSupportedException)
        {
            return Recover(new PdfReadOnlyPreview(next));
        }
        document=next;
        return next.PageCount;
    }

    [JSExport("protectRecipients")]
    public static byte[] ProtectRecipients(byte[] bytes,byte[] der,int permissions)
    {
        if (mode is not ("" or "xfa" or "hybrid")) throw new NotSupportedException();
        return Bounded(PdfDocument.Open(bytes).ProtectRecipients(der,(PdfPermissions)permissions));
    }

    [JSExport("unlockRecipient")]
    public static byte[] UnlockRecipient(byte[] bytes,byte[] der,byte[] key) =>
        Bounded(PdfDocument.UnlockRecipient(bytes,der,key));

    [JSExport("unlockPfx")]
    public static byte[] UnlockPfx(byte[] pdf,byte[] pfx,string password)
    {
        try { return Bounded(PdfDocument.OpenWithRecipientPfx(pdf,pfx,password).Save()); }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(pfx); }
    }

    [JSExport("importXdp")]
    public static byte[] ImportXdp(byte[] packet) => PdfDocument.OpenXdpSession(packet).SaveDynamic();

    [JSExport("unlock")]
    public static byte[] Unlock(byte[] bytes,string password) =>
        Bounded(PdfDocument.OpenEncrypted(bytes,password).Save());

    [JSExport("protect")]
    public static byte[] Protect(byte[] bytes,string password,string owner,int permissions)
    {
        if (mode is not ("" or "xfa" or "hybrid")) throw new NotSupportedException();
        return Bounded(PdfDocument.Open(bytes).SaveEncrypted(password,owner,(PdfPermissions)permissions));
    }

    private static byte[] Bounded(byte[] bytes) =>
        bytes.Length<=32*1024*1024 ? bytes : throw new InvalidOperationException();

    [JSExport("mode")]
    public static string Mode() => mode;

    [JSExport("review")]
    public static string Review()
    {
        if (mode=="partial") return diagnostics;
        if (mode!="signed") return "";
        return Describe(Viewer.Preview.Metadata,false);
    }

    private static byte[] DecodeRoot(byte[] root)
    {
        if (root.Length is 0 or >131072) throw new ArgumentException();
        if (root[0]!=0x30)
        {
            const string begin="-----BEGIN CERTIFICATE-----",end="-----END CERTIFICATE-----";
            string pem=System.Text.Encoding.ASCII.GetString(root).Trim();
            if (!pem.StartsWith(begin,StringComparison.Ordinal) || !pem.EndsWith(end,StringComparison.Ordinal))
                throw new ArgumentException();
            root=Convert.FromBase64String(pem[begin.Length..^end.Length]);
        }
        return root;
    }

    private static PdfArchivePolicy TrustPolicy(byte[] root,byte[] tsa,out string review)
    {
        static string Fingerprint(byte[] der) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(der));
        root=DecodeRoot(root);
        var signer=new PdfArchiveAnchor(root,DateTimeOffset.MinValue,DateTimeOffset.MaxValue,Timestamps:tsa.Length==0);
        review="Raíz SHA-256 · "+Fingerprint(root);
        PdfArchivePolicy policy=new([signer]);
        if (tsa.Length!=0)
        {
            tsa=DecodeRoot(tsa);
            policy=new([signer,new PdfArchiveAnchor(tsa,DateTimeOffset.MinValue,DateTimeOffset.MaxValue,Signatures:false)]);
            review+="\nRaíz de sellado SHA-256 · "+Fingerprint(tsa);
        }
        return policy;
    }

    [JSExport("archiveSeal")]
    public static byte[] ArchiveSeal(byte[] pdf,string approval,string name,byte[] certificates,byte[] crls,
        byte[] ocsp,byte[] token,byte[] root,byte[] tsa)
    {
        if (mode!="signed" || string.IsNullOrWhiteSpace(approval) || approval.Length>512 ||
            token.Length>36864 || certificates.Length+crls.Length+ocsp.Length>8388608)
            throw new ArgumentException();
        var evidence=new PdfDssEvidence(PdfDocument.SplitEvidence(certificates),PdfDocument.SplitEvidence(crls),
            PdfDocument.SplitEvidence(ocsp));
        if (token.Length==0) return PdfDocument.CreateArchiveTimestampRequest(pdf,name,evidence);
        var policy=TrustPolicy(root,tsa,out _);
        return Bounded(PdfDocument.SealArchive(pdf,approval,name,evidence,(_,_)=>token,policy,out _));
    }

    [JSExport("validateLta")]
    public static string ValidateLta(byte[] pdf,byte[] root,byte[] tsa,string approval,byte[] xml,string pin)
    {
        if (mode!="signed" || approval.Length is 0 or >512 || xml.Length is 0 or >8388608)
            throw new NotSupportedException();
        var digest=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(xml));
        if (!string.Equals(digest,pin,StringComparison.OrdinalIgnoreCase))
            return "PAdES-LTA · Rechazado. La huella del informe no coincide.";
        var policy=TrustPolicy(root,tsa,out string review);
        try
        {
            var result=PdfDocument.ValidatePadesLta(pdf,approval,policy,
                _=>new System.Text.UTF8Encoding(false,true).GetString(xml));
            string verdict=result.Passed && result.ReportSha256==digest
                ? "Comprobación técnica superada · "+(result.Archive.Proofs.Count-1)+" sellos"
                : "Sin validar · "+result.Issue;
            return review+"\nPAdES-LTA · "+verdict+"\nPDF SHA-256 · "+result.PdfSha256+
                "\nXML SHA-256 · "+digest+"\nResultado condicionado a la confianza en el informe y las raíces. No acredita certificación.";
        }
        catch (Exception ex) when (ex is System.IO.InvalidDataException or System.Text.DecoderFallbackException)
        {
            return "PAdES-LTA · Rechazado. Informe ETSI o archivo no válido.";
        }
    }

    [JSExport("validateTrust")]
    public static string ValidateTrust(byte[] pdf,byte[] root,byte[] evidence,string archive,byte[] tsa)
    {
        if (mode!="signed" || archive.Length>512) throw new NotSupportedException();
        var policy=TrustPolicy(root,tsa,out string review);
        review+="\n"+Describe(PdfDocument.OfflineReview(pdf,policy,evidence),true);
        if (archive.Length==0) return review;
        var report=DocumentConverter.ValidatePdfArchiveWithPolicy(pdf,archive,policy);
        string status=report.Status switch
        {
            "evidence-verified"=>"Cadena de evidencias verificada",
            "failed"=>"Fallo de integridad o de secuencia",
            _=>"Resultado indeterminado"
        };
        string reason=report.Reason switch
        {
            "missing-document-timestamp"=>"Falta el sello de documento",
            "unsupported-signature-profile"=>"Perfil de firma no admitido",
            "signature-unavailable"=>"Campo de firma no encontrado o no verificable",
            "unsealed-tail"=>"Hay cambios posteriores al último sello",
            "latest-timestamp-trust-or-revocation"=>"No se pudo validar la confianza o revocación del último sello",
            _=>""
        };
        string summary="\nArchivo PAdES · "+archive+" · "+status+
            (reason.Length==0 ? "" : " · "+reason)+" ("+report.Reason+")";
        if (report.Status=="evidence-verified")
        {
            summary+="\nSellos de documento verificados · "+report.Stamps.Count+
                " · último "+report.Stamps[^1].Time.UtcDateTime.ToString("u",System.Globalization.CultureInfo.InvariantCulture);
            summary+=report.Proofs.Any(p=>p.Kind=="signature-timestamp")
                ? "\nSello de firma verificado" : "\nSin sello de firma verificado";
        }
        return review+summary+"\nSolo evidencia incorporada al PDF y raíces seleccionadas. No certifica conformidad PAdES-LTA.";
    }

    private static string Describe(System.Collections.Generic.IReadOnlyDictionary<string,string> metadata,bool trust)
    {
        var lines=new System.Collections.Generic.List<string>();
        foreach (var (key,coverage) in metadata)
        {
            if (!key.StartsWith("signature.",StringComparison.Ordinal) ||
                !key.EndsWith(".coverage",StringComparison.Ordinal)) continue;
            var prefix=key[..^9];
            metadata.TryGetValue(prefix+".integrity",out var result);
            string check=result switch { "verified"=>"integridad verificada", "invalid"=>"firma inválida", _=>"sin verificar" };
            string scope=coverage switch { "whole-file"=>"archivo completo","partial"=>"revisión anterior",_=>"cobertura sin confirmar" };
            var name=new string(prefix[10..].Take(80).Where(c=>!char.IsControl(c) &&
                char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format).ToArray());
            string line="Firma "+(lines.Count+1)+" ("+name+") · "+check+" · "+scope;
            if (trust)
            {
                metadata.TryGetValue(prefix+".chain",out var chain);
                metadata.TryGetValue(prefix+".revocation",out var status);
                line+="\n"+(result!="verified" ? "Certificado sin verificar" : chain switch
                {
                    "trusted" when status=="good"=>"Cadena verificada · sin revocación según la evidencia",
                    "revoked"=>"Certificado revocado",
                    "revocation-unknown"=>"Cadena hasta la raíz · revocación desconocida",
                    "time-invalid"=>"Certificado fuera de vigencia",
                    "usage-invalid"=>"Uso de certificado no válido",
                    "untrusted"=>"Sin ruta a la raíz seleccionada",
                    _=>"Certificado sin verificar"
                });
                if (metadata.TryGetValue(prefix+".certificateSha256",out var digest)) line+="\nCertificado SHA-256 · "+digest;
            }
            lines.Add(line);
            if (lines.Count==32) break;
        }
        return lines.Count==0 ? "Sin firmas comprobables." : string.Join("\n",lines);
    }

    private static PdfViewer Viewer => recovery!=null ? throw new NotSupportedException() :
        viewer ??= new PdfViewer(Current.Save(),8*1024*1024);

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
        if (recovery==null)
        {
            try
            {
                var page = Current.Page(index);
                double limit = 2200/Math.Max(page.CropBox.Width,page.CropBox.Height);
                double zoom=Math.Min(limit,scale);
                return (viewport?.Render(index,zoom) ?? Viewer.Navigate(index,zoom)).ToPng();
            }
            catch (Exception e) when (allowRecovery && e is System.IO.InvalidDataException or NotSupportedException)
            {
                Recover(new PdfReadOnlyPreview(Current));
            }
        }
        return Partial(index,scale,false);
    }

    private static byte[] Partial(int index,double scale,bool thumbnail)
    {
        try
        {
            var box=Current.Page(index).CropBox;
            scale=Math.Min(scale,(thumbnail ? 224 : 2200)/Math.Max(box.Width,box.Height));
        }
        catch (System.IO.InvalidDataException) { /* The display reader checks page bounds independently. */ }
        var result=recovery!.Render(index,scale);
        if (!thumbnail)
        {
            static string DescribeIssue(string code) => code switch
            {
                "structure.rebuilt"=>"Estructura reconstruida. Se omiten formularios, anotaciones y metadatos.",
                "stream.corrupt"=>"Flujo comprimido dañado",
                "stream.truncated"=>"Flujo truncado",
                "links.skipped"=>"Enlaces de página descartados",
                "length.repaired"=>"Longitud de flujo recuperada",
                "page.omitted"=>"Página omitida",
                "page.unavailable"=>"Página no disponible",
                "font.substituted"=>"Fuente sustituida",
                "font.omitted" or "fonts.omitted"=>"Fuente omitida",
                "text.incomplete" or "text.unmapped"=>"Texto sin decodificar",
                "image.omitted" or "image.inline" or "image.decode"=>"Imagen omitida",
                "form.omitted"=>"Gráfico incrustado omitido",
                "content.omitted"=>"Flujo de contenido omitido",
                "annotation.bounds" or "annotation.omitted" or "annotations.omitted"=>"Anotación omitida",
                "notices.truncated"=>"Hay más avisos",
                _=>"Recurso omitido"
            };
            var lines=result.Notices.Take(12).Select(n=>
                (n.PageIndex is int p ? $"Pág. {p+1}" : "Documento")+
                (n.ObjectId is int id ? $" · objeto {id}" : "")+" · "+DescribeIssue(n.Code)+$" [{n.Code}]");
            diagnostics=string.Join("\n",lines);
            if (result.Notices.Count>12) diagnostics+=$"\n+{result.Notices.Count-12} avisos";
        }
        return result.Image?.ToPng() ?? [];
    }

    [JSExport("thumbnail")]
    public static byte[] Thumbnail(int index)
    {
        if (recovery!=null) return Partial(index,8,true);
        if (viewport==null) return Viewer.Preview.Thumbnail(index,224).ToPng();
        try
        {
            var crop=Current.Page(index).CropBox;
            return viewport.Render(index,Math.Min(8,224/Math.Max(crop.Width,crop.Height))).ToPng();
        }
        catch (Exception e) when (allowRecovery && e is System.IO.InvalidDataException or NotSupportedException)
        {
            // Keep the overview navigable. Selecting this page enters recovery.
            return [];
        }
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
        if (recovery==null)
        {
            try
            {
                var page = Current.Page(index);
                return $"{page.CropBox.Width:0.#} × {page.CropBox.Height:0.#} pt · {page.Rotation}° · Anotaciones {Current.AnnotationCount(index)}";
            }
            catch (System.IO.InvalidDataException) when (allowRecovery) { Recover(new PdfReadOnlyPreview(Current)); }
        }
        return $"Vista parcial · Página {index+1}";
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
        if (recovery!=null) return "null";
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
            json.WriteNumber("validations",form.Validations);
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
    public static byte[] Signature(int id,byte[] cms,double claimed,bool requestStamp,byte[] token)
    {
        _=Editable;
        form ??= new PdfDocument.InteractiveForm(Current);
        return form.Signature(id,cms,claimed==0 ? null : DateTimeOffset.FromUnixTimeSeconds((long)claimed),requestStamp,token);
    }

    [JSExport("fill")]
    public static byte[] Fill(string edits,byte[] font,bool calculate)
    {
        if (mode is not ("" or "xfa" or "hybrid")) throw new NotSupportedException();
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
