using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;
using Dnet.Docling;

if (args is ["--reader-corpus",var readerCache,var readerWork,var readerSet])
{
    ProductionChecks.ReaderCorpus(readerCache,readerWork,readerSet);
    return;
}

// Only the root file is caller-selected. Never fetch endpoints from a document or certificate.
(string Name,string Variable,string Root,string Pin,string Server,string[] Lists)[] authorities=[
    ("digicert","DNET_DIGICERT_G4","g4","552F7BDCF1A7AF9E6CE672017F4F12ABF77240C78E761AC203D1D9D20AC89988",
        "timestamp.digicert.com",["crl3.digicert.com/DigiCertTrustedG4TimeStampingRSA4096SHA2562025CA1.crl",
        "crl3.digicert.com/DigiCertTrustedRootG4.crl"]),
    ("sectigo","DNET_SECTIGO_USERTRUST","usertrust","E793C9B02FD8AA13E21C31228ACCB08119643B749C898964B1746D46C3D4CBD2",
        "timestamp.sectigo.com",["crl.sectigo.com/SectigoPublicTimeStampingCAR41.crl",
        "crl.sectigo.com/SectigoPublicTimeStampingRootR46.crl","crl.usertrust.com/USERTrustRSACertificationAuthority.crl"]),
    ("globalsign","DNET_GLOBALSIGN_R6","r6","2CABEAFE37D06CA22ABA7391C0033D25982952C453647349763A3AB5AD6CCF69",
        "timestamp.globalsign.com/tsa/r45standard",["crl.globalsign.com/gsoffliner45timestampca2025.crl",
        "crl.globalsign.com/timestamprootr45.crl","crl.globalsign.com/root-r6.crl"])
];

if (args is ["--verify-tsa",var issuerName,var fixtureFolder,..] && args.Length<=4)
{
    var provider=authorities.Single(a=>a.Name==issuerName);
    byte[] Fixture(string suffix) => File.ReadAllBytes(Path.Combine(fixtureFolder,provider.Name+"-"+suffix));
    var anchor=Fixture(provider.Root+".der");
    if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(anchor))!=provider.Pin)
        throw new InvalidDataException("Unexpected timestamp trust anchor.");
    var policy=new PdfArchivePolicy([
        new(Fixture("root.der"),DateTimeOffset.MinValue,DateTimeOffset.MaxValue,Timestamps:false),
        new(anchor,DateTimeOffset.MinValue,DateTimeOffset.MaxValue,Signatures:false)]);
    var archive=Fixture("renewed.pdf");
    var report=DocumentConverter.ValidatePdfArchiveWithPolicy(archive,"approval",policy);
    if (report.Status!="evidence-verified" || report.Stamps.Count!=2 || report.Proofs.Count!=4 ||
        report.Proofs.Any(p=>p.Digest is not ("SHA256" or "SHA384" or "SHA512") ||
            p.Kind!="signature" && p.ImprintDigest!="SHA256"))
        throw new InvalidDataException($"Invalid fixture or incomplete proofs. {report.Reason}");
    var strict=DocumentConverter.ValidatePdfArchiveWithPolicy(archive,"approval",
        policy with { AcceptProof=p=>p.CertificateDigest is "SHA256" or "SHA384" or "SHA512" });
    if (provider.Name=="sectigo" ? strict.Reason!="proof-policy-rejected" : strict.Status!="evidence-verified")
        throw new InvalidDataException("Unexpected ESS identifier policy outcome. Check for issuer rotation.");
    if (DocumentConverter.ValidatePdfArchiveWithPolicy(archive,"approval",
        policy with { Anchors=[policy.Anchors[0]] }).Status=="evidence-verified")
        throw new InvalidDataException("A timestamp cannot be trusted without a TSA anchor.");
    if (args.Length==4) PadesChecks.Verify(archive,policy,args[3]);
    archive[7]^=1; // Change the signed PDF version digit without disturbing the byte ranges.
    if (DocumentConverter.ValidatePdfArchiveWithPolicy(archive,"approval",policy).Status=="evidence-verified")
        throw new InvalidDataException("A modified revision was accepted.");
    Console.WriteLine($"{issuerName} verified, ESS {report.Proofs[^1].CertificateDigest}, SHA-2 identifier policy {strict.Status}, missing root and tamper rejected.");
    return;
}

if (args is ["--acrobat-native",..] or ["--acrobat-fill-reviewed",..])
{
    try { NativeAcrobat.Run(args); }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); Environment.ExitCode=1; }
    return;
}

if (args is ["--strategic",var strategicDirectory])
{
    StrategicFixtures.Write(strategicDirectory);
    return;
}

if (args is ["--native-ocr",var engine,var models])
{
    var font=File.ReadAllBytes("src/Dnet.Docling.Rendering/LiberationSansRegular.ttf");
    foreach (var (language,phrase) in new[]{("eng","Annual financial report"),("spa","Información pública española"),
        ("fra","Éducation française"),("deu","Grüne Häuser"),("ita","Città italiana")})
    {
        var source=PdfDocument.FromHtml($"<p style='font-size:32pt'>{phrase}</p>",[font],new(560,160,20));
        int accepted=0;
        var searchable=new PdfPreview(source.Save()).RecognizeTesseractAsync(engine,models,[language],[font],
            progress:(_,words)=>accepted=words).GetAwaiter().GetResult();
        var actual=DocumentConverter.Convert(searchable,"scan.pdf").ToPlainText().Trim();
        Console.WriteLine($"{language} {accepted} words: {actual}");
        if (!string.Join(" ",actual.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)).Equals(phrase,StringComparison.Ordinal))
            throw new InvalidDataException("OCR text mismatch.");
    }
    return;
}

if (args is ["--office",var officeDir])
{
    Directory.CreateDirectory(officeDir);
    var original=new PdfDocument();
    original.AddPage(595,842);
    original.AddText(0,"Quarter",36,790,20);
    for (int i=0;i<3;i++)
    {
        original.AddText(0,new[]{"Item","Apples","Oranges"}[i],36,740-20*i);
        original.AddText(0,new[]{"Total","42","13"}[i],270,740-20*i);
    }
    original.AddImage(0,new(36,530,80,80),2,2,[255,0,0,0,255,0,0,0,255,255,255,0]);
    original.AddPage(842,595);
    original.AddText(1,"=SUM(A1:A5)",36,540);
    var preview=new PdfPreview(original.Save());
    File.WriteAllBytes(Path.Combine(officeDir,"report.docx"),preview.ExportDocx());
    File.WriteAllBytes(Path.Combine(officeDir,"report.xlsx"),preview.ExportXlsx());
    File.WriteAllBytes(Path.Combine(officeDir,"report.pptx"),preview.ExportPptx());
    var regular=File.ReadAllBytes("src/Dnet.Docling.Rendering/LiberationSansRegular.ttf");
    var complex=PdfDocument.AccessibleContent2("Report","en",[[new("Sect",
        new("H1"){Line=new("Report",30,780,20)},
        new("L",new PdfAccessibleElement("LI",new("Lbl"){Line=new("1.",30,740)},new("LBody"){Line=new("Sales",50,740)})),
        new("Table",new("TR",new PdfAccessibleElement("TH"){Line=new("Totals",30,700),Columns=2}),
            new("TR",new("TH"){Line=new("Item",30,680)},new("TH"){Line=new("Count",180,680)}),
            new("TR",new("TD"){Line=new("Apples",30,660)},new("TD"){Line=new("42",180,660)})),
        new("Figure"){Label="Red square",Bounds=new(30,590,40,40),Image=new(1,1,[255,0,0],40)},
        new("P"){Line=new("Approved",60,550)},
        new("Form"){Label="Approved",CheckBox="approved",Bounds=new(30,545,16,16)})]],regular);
    File.WriteAllBytes(Path.Combine(officeDir,"structured2.pdf"),complex);
    File.WriteAllBytes(Path.Combine(officeDir,"structured2-web.pdf"),PdfDocument.Open(complex).SaveLinearized());
    var report=PdfDocument.FromHtml("""
        <style>.title {font-size:20pt} .row {display:flex}</style>
        <p class="title">Quarter</p><div class="row"><div>Left</div><div>Right</div></div>
        <table><tr><th>Item</th><th>Total</th></tr><tr><td>Apples</td><td>42</td></tr></table>
        <p style="break-before:page">End</p>
        """,[regular]);
    File.WriteAllBytes(Path.Combine(officeDir,"html.pdf"),report.Save());
    return;
}

if (args is ["--business",var businessCache,var businessResults,..] && args.Length<=4)
{
    ProductionChecks.Business(businessCache,businessResults,args.Length==4 ? args[3] : null);
    return;
}

if (args is ["--page-perf",var perfCache,var perfResults])
{
    ProductionChecks.PagePerformance(perfCache,perfResults);
    return;
}

if (args is ["--render-page",var pageInput,var pageOutput])
{
    using var source=File.OpenRead(pageInput);
    using var output=File.Open(pageOutput,FileMode.CreateNew,FileAccess.Write);
    PdfPreview.WritePagePng(source,0,output);
    return;
}

if (args is ["--render-first",var inputFile,var pngFile])
{
    var snapshot=new PdfPreview(File.ReadAllBytes(inputFile));
    File.WriteAllBytes(pngFile,snapshot.Render(0).ToPng());
    return;
}

if (args is ["--validate",var standardName,var candidatePath])
{
    try { Environment.ExitCode=Preflight.Check(standardName,candidatePath); }
    catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode=2; }
    return;
}

if (args is ["--quality", var cache, var results])
{
    ProductionChecks.Run(cache, results);
    return;
}

if (args is ["--clip-form",var formPath,var folderPath])
{
    var form=PdfDocument.Open(File.ReadAllBytes(formPath)).WithClippedFormText(VisualFixtures.FormFont());
    Directory.CreateDirectory(folderPath);
    using var interactive=File.Open(Path.Combine(folderPath,"clipped-saved.pdf"),FileMode.CreateNew);
    using var flat=File.Open(Path.Combine(folderPath,"clipped-saved-static.pdf"),FileMode.CreateNew);
    form.Save(interactive);
    form.CopyForViewing().Save(flat);
    return;
}

if (args is ["--verify-reader" or "--verify-pro-win",var saved,var readerOutput])
{
    try { VisualFixtures.VerifyReader(saved,readerOutput,args[0]=="--verify-pro-win"); }
    catch (InvalidDataException ex)
    {
        Console.Error.WriteLine(ex.Message);
        Environment.ExitCode=1;
    }
    return;
}

if (args is ["--desktop",var destination])
{
    VisualFixtures.Desktop(destination);
    return;
}

if (args is ["--visual",var folder])
{
    VisualFixtures.Build(folder);
    return;
}

var directory = Directory.CreateTempSubdirectory("dnet-pdf-");
try
{
    var report = new PdfReport("Sales").Paragraph("Private 81736")
        .Table(["Line","Total"],Enumerable.Range(1,110).Select(n=>new[]{n.ToString(),"125.00"}));
    var doc = report.Document;
    byte[] original = doc.Save();
    Check("report.pdf",original);
    // Keep resources and content streams. Destroy both the root catalog and the entire index.
    var torn=original.AsSpan(0,original.AsSpan().LastIndexOf("\nxref\n"u8)).ToArray();
    int catalogAt=torn.AsSpan().IndexOf("/Catalog"u8);
    "/Damaged"u8.CopyTo(torn.AsSpan(catalogAt));
    var salvaged=PdfDocument.SalvagePages(torn);
    if (salvaged.UsedPhysicalOrder || salvaged.OmittedObjectIds.Count!=0 || salvaged.RecoveredObjectIds.Count!=3)
        throw new InvalidDataException("Page recovery changed the page graph.");
    Check("salvaged.pdf",salvaged.Bytes);
    var shared = doc.Extract(0,1);
    shared.DuplicatePage(1);
    foreach (var (file,source) in new[]{("linear.pdf",doc),("single.pdf",doc.Extract(0)),("shared.pdf",shared)})
    {
        Check(file,source.SaveLinearized());
        Run("qpdf","--check-linearization",file);
    }
    shared.SetBookmarks([new("Start",0),new("End",2)]);
    Check("outline-web.pdf",shared.SaveLinearized());
    Run("qpdf","--check-linearization","outline-web.pdf");
    shared.SetOutline([new("Start",0),new("Detail",1,1,false),new("End",2,2)]);
    shared.SetPageLabels([new(0,PdfLabelStyle.RomanLower),new(1,PdfLabelStyle.Decimal,"A-")]);
    Check("nested-web.pdf",shared.SaveLinearized());
    Run("qpdf","--check-linearization","nested-web.pdf");
    var interactive=new PdfDocument();
    for (int i=0;i<3;i++) interactive.AddPage(300,200);
    interactive.AddText(1,"Order",20,130);
    interactive.AddTextField(0,"name",new(20,30,160,20),"Invoice");
    interactive.AddChoiceField(1,"city",new(20,30,160,20),["Madrid","Paris"],1);
    interactive.AddCheckBox(2,"paid",new(20,30,20,20),true);
    interactive.SetOutline([new("Entry",0),new("Review",1,1)]);
    var webForm=interactive.SaveLinearized();
    Check("interactive-web.pdf",webForm);
    Run("qpdf","--check-linearization","interactive-web.pdf");
    Check("interactive-updated.pdf",PdfDocument.Open(webForm).FillFields(new Dictionary<string,string>{{"name","Updated"}}));
    var xfaWeb=PdfDocument.OpenXdpSession("""
        <xdp><template><subform name="order" layout="tb"><field name="name"/></subform></template>
        <datasets><data><order><name>Test</name></order></data></datasets></xdp>
        """u8).SaveDynamic();
    Check("xfa-web.pdf",PdfDocument.Open(xfaWeb).SaveLinearized());
    Run("qpdf","--check-linearization","xfa-web.pdf");
    var xfaSession=PdfDocument.Open(Read("xfa-web.pdf")).OpenXfaSession();
    xfaSession.Apply(new Dictionary<string,string>{{"order[0].name[0]","Changed"}});
    if (!System.Text.Encoding.UTF8.GetString(xfaSession.SaveDynamic()).Contains("<name>Changed</name>"))
        throw new InvalidDataException("Linearized XFA field did not update.");
    Run("qpdf","--linearize","report.pdf","web.pdf");
    foreach (string name in new[]{"linear.pdf","web.pdf"})
    {
        byte[] transfer=Read(name);
        int prefix=PdfDocument.FirstPageByteCount(transfer.AsSpan(0,1024),transfer.Length);
        if (prefix<=0 || prefix>=transfer.Length) throw new InvalidDataException("Missing first section.");
        var partialPage=PdfPreview.TryRenderFirstPage(transfer.AsSpan(0,prefix),1,transfer.Length);
        if (partialPage==null || !partialPage.Pixels.SequenceEqual(new PdfPreview(transfer).Render(0).Pixels))
            throw new InvalidDataException($"First section differs for {name}.");
        Console.WriteLine($"First section {name} {prefix}/{transfer.Length} bytes, matching full render.");
    }
    var web = PdfDocument.Open(Read("web.pdf"));
    Check("web-rewrite.pdf",web.Save(PdfSaveMode.Compact));
    int trailer = original.AsSpan().LastIndexOf("startxref"u8);
    Check("repaired.pdf",PdfDocument.RebuildIndex(original.AsSpan(0,trailer)));
    Run("qpdf","--object-streams=generate","report.pdf","packed.pdf");
    Run("qpdf","--linearize","--object-streams=generate","report.pdf","web-stream.pdf");
    var webStream = PdfDocument.Open(Read("web-stream.pdf"));
    if (webStream.PageCount != doc.PageCount) throw new InvalidDataException("Linearized stream page count.");
    Check("web-stream-rewrite.pdf",webStream.Save(PdfSaveMode.Compact));
    var packed = PdfDocument.Open(Read("packed.pdf"));
    packed.RotatePage(0,90);
    packed.AddNote(0,new(12,40,22,22),"Note");
    Check("updated.pdf",packed.Save(PdfSaveMode.Incremental));
    Check("compact.pdf",packed.Save(PdfSaveMode.Compact));
    var changed = PdfDocument.Open(original);
    if (changed.ReplaceText(0,"Private 81736","Public")!=1) throw new InvalidDataException("Replacement failed.");
    changed.Attach("test.txt","Example"u8);
    changed.SetBookmarks([new("Sales",0)]);
    Check("edited.pdf",changed.Save(PdfSaveMode.Compact));
    Check("structured.pdf",PdfDocument.TaggedText("Review","en",
        [[new("Title",30,220,16,true),new("Body",30,120)]]).Save());
    var form = PdfDocument.Open(original);
    form.AddTextField(0,"name",new(150,10,180,22),"Before");
    Check("form.pdf",form.FillFields(new Dictionary<string,string>{{"name","After"}}));
    form.AddChoiceField(0,"region",new(10,10,110,20),["West","East"]);
    form.AddCheckBox(0,"accepted",new(340,10,18,18),true);
    form.AddTextField(1,"private",new(10,10,180,22),"Hidden");
    var subset = form.Extract(0);
    Check("subset.pdf",subset.FillXfdf(subset.ExportXfdf().Replace("West","East")));
    var sparse = PdfDocument.Open(original);
    sparse.RemovePage(0);
    Check("preserved.pdf",sparse.Save(PdfSaveMode.PreserveNumbers));
    Check("flat.pdf",new PdfPreview(Read("form.pdf")).Flatten());
    Write("print-only.pdf",doc.SaveEncrypted("reader","owner",PdfPermissions.Print));
    Run("qpdf","--password=reader","--check","print-only.pdf");
    var rights=Run("qpdf","--password=reader","--show-encryption","print-only.pdf");
    if (!rights.Contains("print low resolution: allowed") || !rights.Contains("extract for any purpose: not allowed"))
        throw new InvalidDataException(rights);
    var encrypted = doc.SaveEncrypted("reader","owner");
    Write("encrypted.pdf",encrypted);
    Run("qpdf","--password=reader","--check","encrypted.pdf");
    Run("qpdf","--password=owner","--decrypt","encrypted.pdf","plain.pdf");
    if (!DocumentConverter.Convert(Read("plain.pdf"),"plain.pdf").ToPlainText().Contains("81736")) throw new InvalidDataException();
    Run("qpdf","--allow-weak-crypto","--encrypt","reader","owner","40","--","report.pdf","legacy2.pdf");
    Run("qpdf","--allow-weak-crypto","--encrypt","reader","owner","128","--use-aes=n","--","report.pdf","legacy3.pdf");
    Run("qpdf","--encrypt","reader","owner","256","--force-R5","--","report.pdf","legacy5.pdf");
    Run("qpdf","--encrypt","reader","owner","256","--","packed.pdf","protected.pdf");
    Run("qpdf","--encrypt","reader","owner","128","--use-aes=y","--modify=none","--","report.pdf","limited.pdf");
    try
    {
        _=PdfDocument.OpenEncrypted(Read("limited.pdf"),"reader");
        throw new InvalidDataException("Restricted user opened an editable document.");
    }
    catch (System.Security.SecurityException) { }
    foreach (var (file,credential) in new[]{("protected","reader"),("limited","owner"),
        ("legacy2","owner"),("legacy3","reader"),("legacy5","reader")})
    {
        var clear=PdfDocument.OpenEncrypted(Read(file+".pdf"),credential);
        clear.AddText(0,"Unlocked",35,30);
        var copy=clear.Save(PdfSaveMode.Incremental);
        Check(file+"-edited.pdf",copy);
        var content=DocumentConverter.Convert(copy,"clear.pdf").ToPlainText();
        if (!content.Contains("81736") || !content.Contains("Unlocked")) throw new InvalidDataException("Lost encrypted content.");
    }
    var preview = new PdfPreview(original);
    var face = File.ReadAllBytes("src/Dnet.Docling.Rendering/LiberationSansRegular.ttf");
    var bold = File.ReadAllBytes("src/Dnet.Docling.Rendering/LiberationSansBold.ttf");
    var sample=new PdfDocument();
    sample.AddPage(160,100);
    sample.AddText(0,"Original",10,70);
    sample.AddPage(160,100);
    sample.AddText(1,"Second",10,70);
    var drawings=new PdfDocument();
    drawings.AddPage(300,200);
    drawings.AddInk(0,[new(10,10),new(60,40),new(80,30)],0xff0000,4);
    drawings.AddPolygon(0,[new(90,20),new(100,50),new(140,10)],0x00ff00,4);
    drawings.AddQuadHighlight(0,[new(10,100),new(90,110),new(92,94),new(12,84)],0xffff00);
    drawings.AddImageStamp(0,new(160,20,40,40),1,1,[0,0,255],"Reviewed");
    var drawingBytes=drawings.Save();
    Check("drawings.pdf",drawingBytes);
    Check("recovered.pdf",PdfDocument.RecoverMissingTrailer(drawingBytes.AsSpan(0,drawingBytes.AsSpan().IndexOf("xref"u8))));
    var dossier=new PdfDocument();
    foreach (int turn in new[]{0,90,180,270})
    {
        int page=dossier.PageCount;
        dossier.AddPage(400,300);
        dossier.CropPage(page,new(20,30,360,240));
        dossier.RotatePage(page,turn);
        // Keep all four margins clear so the pixel probe isolates the overlaid number on every turn.
        dossier.AddText(page,"Dnet.Pdf  /  Dossier",78,211,16);
        dossier.AddText(page,"Prueba de rotacion "+turn,78,185,12);
    }
    dossier.SetOutline([new("Inicio",0),new("Anexos",1,1,false),new("Ángulo",2,2),new("Fin",3)]);
    dossier.SetPageLabels([new(0,PdfLabelStyle.RomanLower),new(2,PdfLabelStyle.Decimal,"A-",7)]);
    dossier.SetProperties(new("Dossier & revisión","Equipo PDF","Ejemplo","PDF","Dnet.Pdf"));
    dossier.Attach("retained.txt","Dnet.Pdf"u8);
    dossier.Attach("removed.txt","remove me"u8);
    dossier.RemoveAttachment("removed.txt");
    var marked=dossier.WithPageMarks(new("BORRADOR",.2,98,"DOC-",4));
    Check("dossier.pdf",marked.Save(PdfSaveMode.Compact));
    dossier.SetLocalizedProperties(new(
        new Dictionary<string,string>{{"x-default","Review"},{"es","Revisión"}},
        new Dictionary<string,string>{{"x-default","File"},{"el","Αρχείο"}},["Ana","José"]));
    var multilingual=dossier.WithUnicodePageMarks(new("ΔΟΚΙΜΗ",.2,98,"Лист-",4),face);
    Check("multilingual.pdf",multilingual.Save(PdfSaveMode.Compact));
    var small=new PdfPreview(sample.Save());
    Check("unicode-ocr.pdf",small.SearchableUnicodeDocument((_,_,_)=>[new("Αθήνα Москва",new(10,30,110,15))],face));
    Check("ocr-raster.pdf",small.Flatten());
    Check("numbered.pdf",small.ReflowLayout(face,options:new(220,140,24)
        { PreservePageBreaks=true,Header=new("Informe",Size:10),Footer=new("{page} / {pages}",Size:10) }).Save());
    sample.AddTextMarkup(0,PdfMarkupKind.Highlight,[new(10,20,50,12),new(10,5,35,10)],0xff0000,.5);
    var blank=new PdfDocument();
    blank.AddPage(160,100);
    Check("marks.pdf",blank.WithReviewXfdf(sample.ExportReviewXfdf()).Save());
    var noise=new byte[512*256*3];
    new Random(77).NextBytes(noise);
    blank.AddImage(0,new(0,0,160,100),512,256,noise);
    var smaller=blank.OptimizeImages(128);
    Console.WriteLine($"Downsampled {smaller.Resized} image from {blank.Save().Length} to {smaller.Bytes.Length} bytes");
    Check("smaller.pdf",smaller.Bytes);
    Check("region-source.pdf",CompositionFixtures.RegionPage());
    var region=new PdfPreview(Read("region-source.pdf"));
    var selection=region.LayoutBlocks.Select((b,i)=>(b,i)).Where(x=>x.b.Words.Any(w=>w.Box.Top<70)).Select(x=>x.i).ToArray();
    var paragraph=region.RewriteParagraph(selection,new(18,16,220,110),"Revisión de Αθήνα con varias palabras y otra línea",
        face,fontSize:14);
    Check("paragraph-edit.pdf",paragraph.Save());
    Check("vector-redaction.pdf",region.RedactWords(region.FindWords("SECRET"),face).Content);
    var customer=PdfDocument.Open(CompositionFixtures.MissingAppearances()).WithFormAppearances();
    var combined=customer.MergeWith(customer,"billing");
    Check("merged-forms.pdf",combined.Save());
    Check("merged-web.pdf",combined.SaveLinearized());
    Run("qpdf","--check-linearization","merged-web.pdf");
    var layering=PdfDocument.Open(CompositionFixtures.OptionalLayer());
    Check("merged-layers.pdf",layering.MergeWith(layering).Save());
    var structure=PdfDocument.Open(Read("structured.pdf"));
    Check("merged-tags.pdf",structure.MergeWith(structure).Save());
    Check("layers-web.pdf",layering.MergeWith(layering).SaveLinearized());
    Check("tags-web.pdf",structure.MergeWith(structure).SaveLinearized());
    Run("qpdf","--check-linearization","layers-web.pdf");
    Run("qpdf","--check-linearization","tags-web.pdf");
    var catalog=new PdfDocument();
    catalog.AddPage(350,240);
    catalog.AddImage(0,new(200,20,90,35),1,1,[255,0,0]);
    catalog.AddText(0,"Quarter",15,205,20);
    for (int i=0;i<3;i++)
    {
        catalog.AddText(0,new[]{"Item","Apples","Oranges"}[i],15,170-20*i);
        catalog.AddText(0,new[]{"Total","42","13"}[i],190,170-20*i);
    }
    catalog.AddPage(160,110);
    catalog.AddText(1,"Turned",15,60);
    catalog.RotatePage(1,90);
    var action=PdfDocument.Open(CompositionFixtures.Automation()).BeginAcrobatAutomation(PdfAcrobatEvent.Open);
    action.Accept("""
        [{"operation":"extractPages","name":"screen.pdf","first":0,"last":0},
         {"operation":"print","name":"","first":0,"last":0}]
        """);
    var outputs=action.Execute(c=>c.Source==CompositionFixtures.BatchScript &&
        c.Operation is PdfAcrobatOperation.ExtractPages or PdfAcrobatOperation.Print);
    Check("screen.pdf",outputs[0].Content.ToArray());
    Check("print.pdf",outputs[1].Content.ToArray());
    var curves=CompositionFixtures.Curves();
    Check("curves-input.pdf",curves);
    Check("curves-reference.pdf",CompositionFixtures.Curves(twoUp:true));
    Check("curves-native.pdf",new PdfPreview(curves).RebuildComposition(face).Save());
    var art=PdfDocument.Open(curves);
    Check("curves-art.pdf",art.RebuildArtwork().Save());
    Check("curves-sheet.pdf",art.ComposeSheets([new(600,180,
        [new(0,new(0,0,300,180)),new(0,new(300,0,300,180))])]).Save());
    if (art.ReplaceText(0,"DRAFT","FINAL")!=1) throw new InvalidDataException("Expected one edited operand.");
    Check("curves-edit.pdf",art.RebuildArtwork().Save());
    var patterns=CompositionFixtures.Patterns();
    Check("patterns-input.pdf",patterns);
    Check("patterns-art.pdf",PdfDocument.Open(patterns).RebuildArtwork().Save());
    Check("patterns-native.pdf",new PdfPreview(patterns).RebuildComposition(face).Save());
    var painted=CompositionFixtures.Layers();
    Check("layers-input.pdf",painted);
    Check("layers-art.pdf",PdfDocument.Open(painted).RebuildArtwork().Save());
    var composition=new PdfPreview(painted);
    Check("layers-native.pdf",composition.RebuildComposition(face,bold).Save());
    int behind=composition.LayoutBlocks.ToList().FindIndex(b=>b.Text.Contains("BEHIND",StringComparison.Ordinal));
    Check("layers-edit.pdf",composition.RebuildComposition(face,bold,
        new Dictionary<(int,int),string>{{(behind,0),"REVISED"}}).Save());
    var order=PdfDocument.Open(CompositionFixtures.OrderForm()).BeginAcroFormScripts(
        new Dictionary<string,string>{{"qty","10"}});
    foreach (string value in new[]{"10","10","1255","1506.00","$1,506.00"}) order.Accept(value);
    Check("invoice-fields.pdf",order.Result.Save());
    var typeSample=PdfDocument.FlowText("AVATAR Original",bold,26,340,120,18).Save();
    Check("glyph-input.pdf",typeSample);
    var typeLayout=new PdfPreview(typeSample);
    Check("glyph-rebuilt.pdf",typeLayout.RebuildWithSourceFonts(face).Save());
    Check("glyph-edit.pdf",typeLayout.RebuildWithSourceFonts(face,
        replacements:new Dictionary<(int,int),string>{{(0,1),"After"}}).Save());
    var layout=new PdfPreview(catalog.Save());
    int table=layout.LayoutBlocks.ToList().FindIndex(b=>b.Kind==BlockKind.Table);
    int position=layout.LayoutBlocks[table].Words.ToList().FindIndex(w=>w.Text=="42");
    Check("rebuilt.pdf",layout.RebuildLayout(face,bold,new Dictionary<(int,int),string>{{(table,position),"97"}}).Save());
    Check("reflow.pdf",layout.ReflowLayout(face,bold,new(160,100,10)).Save());
    if (Environment.GetEnvironmentVariable("DNET_PDF_LAYOUT_FIXTURE") is {Length:>0} input)
    {
        var sourceBytes=File.ReadAllBytes(input);
        var existing=new PdfPreview(sourceBytes);
        foreach (var candidate in new[]{"local-substitute.pdf","local-layout.pdf","local-composition.pdf","local-art.pdf"})
        {
            var rebuilt=candidate switch
            {
                "local-substitute.pdf"=>existing.RebuildLayout(face,bold).Save(),
                "local-layout.pdf"=>existing.RebuildWithSourceFonts(face,bold).Save(),
                "local-composition.pdf"=>existing.RebuildComposition(face,bold).Save(),
                _=>PdfDocument.Open(sourceBytes).RebuildArtwork().Save()
            };
            var copy=new PdfPreview(rebuilt);
            if (existing.PageCount!=copy.PageCount) throw new InvalidDataException("Page count changed.");
            var before=existing.LayoutBlocks.SelectMany(b=>b.Words.Select(w=>(b.PageNumber,w.Text,w.Box)))
                .OrderBy(x=>x.PageNumber).ThenBy(x=>x.Text,StringComparer.Ordinal).ThenBy(x=>Math.Round(x.Box.Top,2)).ThenBy(x=>x.Box.Left).ToArray();
            var after=copy.LayoutBlocks.SelectMany(b=>b.Words.Select(w=>(b.PageNumber,w.Text,w.Box)))
                .OrderBy(x=>x.PageNumber).ThenBy(x=>x.Text,StringComparer.Ordinal).ThenBy(x=>Math.Round(x.Box.Top,2)).ThenBy(x=>x.Box.Left).ToArray();
            if (before.Length!=after.Length || before.Length==0) throw new InvalidDataException("Word count changed.");
            double error=0;
            for (int i=0;i<before.Length;i++)
            {
                if (before[i].Text!=after[i].Text || before[i].PageNumber!=after[i].PageNumber)
                    throw new InvalidDataException($"Source word {i} did not round-trip.");
                var a=before[i].Box;
                var b=after[i].Box;
                error=Math.Max(error,new[]{Math.Abs(a.Left-b.Left),Math.Abs(a.Top-b.Top),Math.Abs(a.Right-b.Right),Math.Abs(a.Bottom-b.Bottom)}.Max());
            }
            Console.WriteLine($"{candidate} largest absolute word boundary delta {error:F5} pt.");
            if (error>.1) throw new InvalidDataException("Word box drift exceeds 0.1 pt.");
            Check(candidate,rebuilt);
            Console.WriteLine($"Local geometry fixture {existing.PageCount} pages, {existing.LayoutBlocks.Count} blocks, "+
                $"{existing.LayoutBlocks.Sum(b=>b.Words.Count)} source words, {copy.LayoutBlocks.Sum(b=>b.Words.Count)} rebuilt.");
        }
        Check("local-reflow.pdf",existing.ReflowLayout(face,bold).Save());
    }
    if (Environment.GetEnvironmentVariable("DNET_CMYK_ICC") is {Length:>0} profilePath)
    {
        var print = preview.PrintCopy("Sales & review","Test press",File.ReadAllBytes(profilePath),72,9);
        Check("press.pdf",print);
        var press=PdfPressDocument.FlowRichText([face,bold],[
            new([new("Press ",1,18),new("42",0,18,new(0,1,1,0))])],new(300,200,25));
        press.FillRectangle(0,new(12,12,100,70),new(1,0,0,0));
        press.FillPolygon(0,[(50,20),(175,20),(175,120)],new(0,.8,.2,0),"Orange",.75,true,.65);
        press.AddImage(0,new(215,20,45,55),1,1,[0,0,0,255]);
        press.AddPage(200,300);
        press.FillRectangle(1,new(10,10,120,120),new(0,.8,.2,0),"Orange",.5);
        var vector=press.Save("Proof & review","Test press",File.ReadAllBytes(profilePath),9);
        Check("native-press.pdf",vector);
        // Optional provider-specific wrapper. Require a zero exit status for both deliverables.
        if (Environment.GetEnvironmentVariable("DNET_PDFX_PREFLIGHT") is {Length:>0} preflight)
            foreach (string file in new[]{"press.pdf","native-press.pdf"})
                Console.WriteLine(Run(preflight,Path.Combine(directory.FullName,file)));
        foreach (var output in new[]{print,vector})
            foreach (var issue in PdfDocument.Open(output).InspectProfile(PdfOutputProfile.PrintX4)) throw new InvalidDataException(issue.Code);
        if (Environment.GetEnvironmentVariable("DNET_PYHANKO") is {Length:>0} inspect)
            Console.WriteLine(Run(inspect,Path.GetFullPath("tools/e2e/pdf/check_press.py"),profilePath).Trim());
        if (Environment.GetEnvironmentVariable("DNET_KURA") is {Length:>0})
            foreach (var candidate in new[]{print,vector})
                if (!Preflight.Validate(candidate,PdfOutputProfile.PrintX4).Passed)
                    throw new InvalidDataException("Combined X-4 preflight failed.");
        var plain = System.Text.Encoding.Latin1.GetString(print);
        foreach (var key in new[]{"/GTS_PDFX ","/DeviceCMYK","/TrimBox","/BleedBox","PDF/X-4"})
            if (!plain.Contains(key,StringComparison.Ordinal)) throw new InvalidDataException("Missing print entry "+key);
        if (plain.Contains("/DeviceRGB") || PdfDocument.Open(print).PageCount!=doc.PageCount) throw new InvalidDataException();
    }
    var nonzero=PdfDocument.Open("""
        %PDF-1.7
        1 4 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Count 1 /Kids [3 5 R] >>
        endobj
        3 5 obj
        << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 500] /Resources << >> >>
        endobj
        trailer
        << /Root 1 4 R /Size 4 >>
        startxref
        0
        %%EOF
        """u8).Save(PdfSaveMode.PreserveReferences);
    Check("generations.pdf",nonzero);
    var newRevision=PdfDocument.Open(nonzero);
    newRevision.AddText(0,"Revision",10,50);
    Check("generation-update.pdf",newRevision.Save(PdfSaveMode.Incremental));
    var staticForm=PdfDocument.ImportXdp("""
        <xdp><template><subform name="order" layout="tb">
          <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
          <field name="sum"><calculate><script>Sum($form.order.row[*].qty)</script></calculate></field>
        </subform></template>
        <datasets><data><order><row><qty>3</qty></row><row><qty>7</qty></row></order></data></datasets></xdp>
        """u8);
    Check("converted.pdf",staticForm.Document.Save());
    var live=PdfDocument.OpenXdpSession("""
        <xdp><template><subform name="form" layout="tb">
          <field name="notes" w="180pt"><ui><textEdit multiLine="1"/></ui></field>
          <field name="qty"/><field name="sum"><calculate><script>qty * 3</script></calculate></field>
        </subform></template>
        <datasets><data><form><notes>Before</notes><qty>3</qty><sum>9</sum></form></data></datasets></xdp>
        """u8);
    live.Apply(new Dictionary<string,string>{{"form[0].notes[0]","First\nSecond\nThird"},{"form[0].qty[0]","5"}});
    Check("live-xfa.pdf",live.SaveDynamic());
    Check("multiline.pdf",live.Current.Document.Save());
    var unicode=PdfDocument.OpenXdpSession("""
        <template><subform layout="tb"><field name="notes" w="180pt"><ui><textEdit multiLine="1"/></ui>
          <caption placement="top"><value><text>Τίτλος</text></value></caption></field></subform></template>
        """u8,"<datasets><data><notes>Before</notes></data></datasets>"u8,new PdfXfaOptions(face));
    unicode.Apply(new Dictionary<string,string>{{"notes[0]","Αθήνα\nשלום 17"}});
    Check("unicode-form.pdf",unicode.Current.Document.Save());
    Check("columns.pdf",PdfDocument.FlowRichText([face,bold],[
        new([new("Total ",1,14),new("q\u0301 שלום 17",0,10)],KeepWithNext:true),
        new([new("alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi")],
            PdfAlignment.Justify)],new(290,95,10,2,10)).Save());
    Check("archive-review.pdf",doc.WithReviewXfdf(packed.ExportReviewXfdf()).Save());
    var archive = preview.ArchiveCopy(Dnet.Image.ColorManagement.IccProfile.Srgb.Bytes);
    Check("archive.pdf",archive);
    Check("bidi.pdf",PdfDocument.FlowText("שלום 123\nInvoice 417",face).Save());
    var taggedSubset=PdfDocument.TaggedText("Book","en",[[new("Chapter",20,740,16,true)],[new("Appendix",20,720)]]);
    Check("chapter.pdf",taggedSubset.Extract(0).Save());
    PdfTextLine[][] lines = [[new("Informe",30,760,18,true),new("Café € – Αθήνα",30,720)]];
    Check("tagged.pdf",PdfDocument.TaggedArchive("Informe","es",lines,face,Dnet.Image.ColorManagement.IccProfile.Srgb.Bytes));
    Check("accessible2.pdf",PdfDocument.AccessibleText2("Informe","es",lines,face));
    Check("accessible.pdf",PdfDocument.AccessibleText("Informe","es",lines,face));
    foreach (var (candidate,standard) in new[]{("archive.pdf",PdfOutputProfile.Archive2B),
        ("tagged.pdf",PdfOutputProfile.Archive2A),("accessible.pdf",PdfOutputProfile.Accessible1),
            ("accessible2.pdf",PdfOutputProfile.Accessible2)})
        foreach (var issue in PdfDocument.Open(Read(candidate)).InspectProfile(standard))
            throw new InvalidDataException(candidate+" "+issue.Code);
    if (Environment.GetEnvironmentVariable("DNET_VERAPDF") is { Length:>0 })
    {
        foreach (var (name,standard) in new[]{("archive.pdf",PdfOutputProfile.Archive2B),
            ("tagged.pdf",PdfOutputProfile.Archive2A),("accessible.pdf",PdfOutputProfile.Accessible1),
            ("accessible2.pdf",PdfOutputProfile.Accessible2)})
        {
            var result=Preflight.Validate(Read(name),standard);
            if (!result.Passed) throw new InvalidDataException("Combined preflight failed for "+name);
            Console.WriteLine($"{result.Engine} PASS {name} {result.Sha256}");
        }
        var invalid=System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(Read("accessible.pdf"))
            .Replace("/DisplayDocTitle","/IgnoredDocTitle"));
        if (!PdfDocument.Open(invalid).InspectProfile(PdfOutputProfile.Accessible1).Contains(new PdfFinding("ua-display-title")))
            throw new InvalidDataException("Missing title preference was not detected.");
        var rejected=Preflight.Validate(invalid,PdfOutputProfile.Accessible1);
        if (rejected.Passed || rejected.ExternalIssues.Count==0) throw new InvalidDataException("No UA issues reported.");
        Console.WriteLine("veraPDF ua1 rejected missing title preference.");
        var badRevision=System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(Read("accessible2.pdf"))
            .Replace("pdfuaid:rev=\"2024\"","pdfuaid:rev=\"2023\""));
        var badUa2=Preflight.Validate(badRevision,PdfOutputProfile.Accessible2);
        if (badUa2.Passed || badUa2.ExternalIssues.Count==0 || !badUa2.InternalFindings.Contains(new PdfFinding("profile-xmp")))
            throw new InvalidDataException("Missing UA-2 revision findings.");
        Console.WriteLine("veraPDF ua2 rejected wrong revision.");
    }
    Check("masked.pdf",preview.MaskedCopy(0,[new PixelBox(0,0,500,140)]));
    var matches = preview.FindWords("81736").ToArray();
    Check("reviewed.pdf",preview.MaskedDocument(matches));
    Check("pages-ocr.pdf",preview.SearchableDocument((_,_,_)=>[new("Recognized",new(10,20,80,10))]));
    Check("ocr.pdf",preview.SearchableCopy(0,(_,_,_)=>[new("Recognition",new(10,20,80,10))]));
    Run("openssl","req","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Dnet PDF test only",
        "-keyout","test.key","-out","test.pem","-days","1","-addext","subjectKeyIdentifier=hash");
    using var firstCert=System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(System.Text.Encoding.ASCII.GetString(Read("test.pem")));
    var confidential=PdfDocument.Open(original);
    confidential.SetProperties(new("Private report"));
    byte[] Unwrap(ReadOnlyMemory<byte> envelope)
    {
        Write("envelope.der",envelope.ToArray());
        Run("openssl","cms","-decrypt","-binary","-inform","DER","-in","envelope.der",
            "-recip","test.pem","-inkey","test.key","-out","unwrapped.bin");
        return Read("unwrapped.bin");
    }
    var opened=PdfDocument.OpenForRecipient(confidential.SaveForCertificates([firstCert]),Unwrap);
    opened.AddText(0,"Reopened",35,30);
    var reopened=opened.Save();
    Check("recipient-edited.pdf",reopened);
    if (opened.ReadProperties().Title!="Private report" ||
        !DocumentConverter.Convert(reopened,"clear.pdf").ToPlainText().Contains("81736"))
        throw new InvalidDataException("Recipient round trip failed.");
    try
    {
        PdfDocument.OpenForRecipient(confidential.SaveForCertificates([firstCert],PdfPermissions.Copy),Unwrap);
        throw new InvalidDataException("Copy-only recipient edited the document.");
    }
    catch (System.Security.SecurityException) { }
    if (Environment.GetEnvironmentVariable("DNET_PYHANKO") is {Length:>0} py)
    {
        foreach (var name in new[]{"second","other"})
            Run("openssl","req","-x509","-newkey","rsa:2048","-nodes","-subj","/CN="+name,
                "-keyout",name+".key","-out",name+".pem","-days","1");
        using var secondCert=System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(System.Text.Encoding.ASCII.GetString(Read("second.pem")));
        Write("recipients.pdf",confidential.SaveForCertificates([firstCert,secondCert],PdfPermissions.Print));
        Console.WriteLine(Run(py,Path.GetFullPath("tools/e2e/pdf/check_recipients.py")));
    }
    PdfCmsSigner sign = (first,last)=>
    {
        using (var content = File.Create(Path.Combine(directory.FullName,"signed.bin")))
        {
            content.Write(first);
            content.Write(last);
        }
        Run("openssl","cms","-sign","-binary","-in","signed.bin","-signer","test.pem","-inkey","test.key",
            "-md","sha256","-nosmimecap","-outform","DER","-out","sig.der");
        return Read("sig.der");
    };
    var addressed=confidential.SaveForCertificates([firstCert],PdfPermissions.All,true);
    Check("keyid.pdf",PdfDocument.OpenForRecipient(addressed,Unwrap).Save());
    using (var key=System.Security.Cryptography.RSA.Create())
    {
        key.ImportFromPem(System.Text.Encoding.ASCII.GetString(Read("test.key")));
        var sealedCopy=doc.SignForCertificates([firstCert],sign,useKeyIdentifier:true);
        var review=PdfDocument.ReviewRecipientSignatures(sealedCopy,firstCert,key).Single();
        if (review is not { Integrity:"verified",Coverage:"whole-file" } || review.CoveredEnd!=sealedCopy.Length)
            throw new InvalidDataException("Encrypted signature integrity.");
        sealedCopy[10]^=1; // binary comment in the header, outside encrypted streams
        if (PdfDocument.ReviewRecipientSignatures(sealedCopy,firstCert,key).Single().Integrity=="verified")
            throw new InvalidDataException("Accepted changed ciphertext file.");
        Console.WriteLine("OpenSSL SKI and signed ciphertext with mutation control verified.");
    }
    var signed = doc.Sign(sign);
    Check("signed.pdf",signed);
    var twice = PdfDocument.AppendSignature(signed,"second",sign);
    Check("twice.pdf",twice);
    var second = DocumentConverter.Convert(twice,"twice.pdf").Metadata;
    if (!twice.AsSpan().StartsWith(signed) || second["signature.approval.integrity"]!="verified" ||
        second["signature.second.integrity"]!="verified" || second["signature.second.coverage"]!="whole-file")
        throw new InvalidDataException("Multiple signature verification failed.");
    // A one-day local TSA for this fixture only. No external authority or network request.
    Run("openssl","req","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Dnet timestamp test only",
        "-addext","basicConstraints=critical,CA:FALSE","-addext","extendedKeyUsage=critical,timeStamping",
        "-addext","keyUsage=critical,digitalSignature","-keyout","tsa.key","-out","tsa.pem","-days","1");
    Write("serial","01\n"u8.ToArray());
    Write("tsa.conf","""
        [ tsa ]
        default_tsa = local
        [ local ]
        serial = serial
        crypto_device = builtin
        signer_cert = tsa.pem
        signer_key = tsa.key
        signer_digest = sha256
        default_policy = 1.2.3.4
        digests = sha256
        ess_cert_id_alg = sha256
        ess_cert_id_chain = no
        ordering = no
        tsa_name = no
        """u8.ToArray());
    PdfCmsSigner stamp = (first,last)=>
    {
        using (var content = File.Create(Path.Combine(directory.FullName,"ranges.bin")))
        {
            content.Write(first);
            content.Write(last);
        }
        Run("openssl","ts","-query","-data","ranges.bin","-sha256","-cert","-out","request.tsq");
        Run("openssl","ts","-reply","-config","tsa.conf","-queryfile","request.tsq","-out","reply.tsr");
        Run("openssl","ts","-reply","-in","reply.tsr","-token_out","-out","token.tst");
        return Read("token.tst");
    };
    var stamped = PdfDocument.AppendTimestamp(twice,"date",stamp);
    Check("timestamp.pdf",stamped);
    if (!stamped.AsSpan().StartsWith(twice)) throw new InvalidDataException("Timestamp rewrote the signed prefix.");
    Run("openssl","ts","-verify","-data","ranges.bin","-in","token.tst","-token_in","-CAfile","tsa.pem");
    var seals = DocumentConverter.Convert(stamped,"timestamp.pdf").Metadata;
    if (seals["signature.date.integrity"]!="verified" || seals["signature.date.coverage"]!="whole-file")
        throw new InvalidDataException("Timestamp verification failed.");
    Console.WriteLine("Second signature and RFC 3161 document timestamp verified.");
    var enabled=authorities.Where(a=>!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(a.Variable))).ToArray();
    if (Run("openssl","list","-options","cms").Contains("no_signing_time",StringComparison.Ordinal))
    {
        Run("openssl","req","-new","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Dnet archive root",
            "-days","1","-keyout","root.key","-out","root.pem","-addext","basicConstraints=critical,CA:TRUE",
            "-addext","keyUsage=critical,keyCertSign,cRLSign");
        Run("openssl","x509","-in","root.pem","-outform","DER","-out","root.der");
        foreach (var leaf in new[]{"approval","tsa"})
        {
            Run("openssl","req","-new","-newkey","rsa:2048","-nodes","-subj","/CN="+leaf,
                "-keyout",leaf+".key","-out",leaf+".csr");
            Write("usage",System.Text.Encoding.ASCII.GetBytes("basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature"+
                (leaf=="tsa" ? "\nextendedKeyUsage=critical,timeStamping\n" : ",nonRepudiation\n")));
            Run("openssl","x509","-req","-in",leaf+".csr","-CA","root.pem","-CAkey","root.key",
                "-CAcreateserial","-days","1","-extfile","usage","-out",leaf+".pem");
            Run("openssl","x509","-in",leaf+".pem","-outform","DER","-out",leaf+".der");
        }
        Write("index",[]);
        Write("number","01\n"u8.ToArray());
        Write("ca.cnf","""
            [ca]
            default_ca = local
            [local]
            database = index
            certificate = root.pem
            private_key = root.key
            default_md = sha256
            default_crl_days = 1
            crlnumber = number
            """u8.ToArray());
        Run("openssl","ca","-config","ca.cnf","-gencrl","-out","crl.pem");
        Run("openssl","crl","-in","crl.pem","-outform","DER","-out","crl.der");
        PdfCmsSigner issue=(first,last)=>
        {
            using (var stream=File.Create(Path.Combine(directory.FullName,"ranges.bin")))
            {
                stream.Write(first);
                stream.Write(last);
            }
            Run("openssl","cms","-sign","-binary","-in","ranges.bin","-signer","approval.pem","-inkey","approval.key",
                "-cades","-no_signing_time","-nosmimecap","-md","sha256","-outform","DER","-out","cades.der");
            Run("openssl","cms","-verify","-binary","-inform","DER","-in","cades.der","-content","ranges.bin",
                "-CAfile","root.pem","-out","verified.bin");
            return Read("cades.der");
        };
        var fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Read("approval.der")));
        var visible=PdfDocument.AppendVerifiedSignature(original,"review",issue,fingerprint,[Read("root.der")],
            [Read("crl.der")],new(0,new(18,18,140,24),"Reviewed"));
        Check("visible.pdf",visible);
        var tampered=visible.ToArray();
        int captionAt=tampered.AsSpan().LastIndexOf("5265766965776564"u8);
        if (captionAt<0) throw new InvalidDataException("Visible signature missing.");
        tampered[captionAt]=(byte)'4';
        if (PdfDocument.ReviewSignatures(tampered,[Read("root.der")],[Read("crl.der")]).Single().Integrity!="invalid")
            throw new InvalidDataException("Visible signature changes went undetected.");
        var review=PdfDocument.ReviewSignatures(visible,[Read("root.der")],[Read("crl.der")]).Single();
        if (!review.MatchesTrustPolicy(fingerprint) || review.MatchesTrustPolicy(new string('0',64)) ||
            review.MatchesTrustPolicy(fingerprint,fingerprint)) throw new InvalidDataException("Signer pin policy failed.");
        if (!review.TrustedWholeFile || !visible.AsSpan().StartsWith(original) ||
            PdfDocument.ReviewSignatures(visible,[Read("root.der")]).Single().TrustedWholeFile)
            throw new InvalidDataException("Unexpected signer verification result.");
        try
        {
            _=PdfDocument.AppendVerifiedSignature(original,"wrong",issue,new string('0',64),[Read("root.der")],[Read("crl.der")]);
            throw new InvalidOperationException("Accepted the wrong signer.");
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("signer, coverage",StringComparison.Ordinal)) { }
        PdfCmsSigner response=(first,last)=>
        {
            stamp(first,last);
            return Read("reply.tsr");
        };
        var cades=PdfDocument.AppendTimestampedSignature(original,"approval",DateTimeOffset.UtcNow,issue,response);
        Check("cades.pdf",cades);
        var tsaFingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Read("tsa.der")));
        var timestamped=PdfDocument.ReviewSignatures(cades,[Read("root.der")],[Read("crl.der")]).Single();
        if (!timestamped.MatchesTrustPolicy(fingerprint,tsaFingerprint) || timestamped.MatchesTrustPolicy(fingerprint,fingerprint))
            throw new InvalidDataException("Unexpected timestamp authority.");
        Console.WriteLine("Pinned signer and timestamp authority verified.");
        var trust = new PdfArchivePolicy([new(Read("root.der"),DateTimeOffset.MinValue,DateTimeOffset.MaxValue)]);
        var evidence = new PdfDssEvidence([Read("approval.der"),Read("tsa.der"),Read("root.der")],[Read("crl.der")],[]);
        try
        {
            _ = PdfDocument.SealArchive(cades,"approval","noEvidence",new([],[],[]),stamp,trust,out _);
            throw new InvalidOperationException("Archive accepted without revocation evidence.");
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("not verified",StringComparison.Ordinal)) { }
        var firstSeal = PdfDocument.SealArchive(cades,"approval","archive",evidence,stamp,trust,out var initial);
        var renewed = PdfDocument.SealArchive(firstSeal,"approval","renewal",evidence,response,trust,out var final);
        if (!PdfDocument.CreateArchiveTimestampRequest(firstSeal,"renewal",evidence).AsSpan()
            .SequenceEqual(PdfDocument.CreateArchiveTimestampRequest(firstSeal,"renewal",new([],[],[]))))
            throw new InvalidDataException("Repeated evidence was embedded twice.");
        Check("renewed.pdf",renewed);
        var history=PdfDocument.ReviewSignatures(renewed,[Read("root.der")]);
        if (history.Count!=3 || history[0].Name!="approval" || history[0].TrustedWholeFile ||
            history[0].CoveredByTimestamp!="renewal" || !history[2].TrustedWholeFile)
            throw new InvalidDataException("Unexpected timestamp coverage.");
        if (!firstSeal.AsSpan().StartsWith(cades) || !renewed.AsSpan().StartsWith(firstSeal) ||
            initial.Stamps.Count!=1 || final.Stamps.Count!=2) throw new InvalidDataException("Renewal mismatch.");
        Run("openssl","ts","-verify","-data","ranges.bin","-in","token.tst","-token_in","-CAfile","root.pem");
        Console.WriteLine("CAdES, embedded CRL, two RFC 3161 seals and archive evidence verified.");
        if (Environment.GetEnvironmentVariable("DNET_PYHANKO") is {Length:>0} checker)
            Console.WriteLine(Run(checker,Path.GetFullPath("tools/e2e/pdf/check_lta.py")).Trim());
        var approved=PdfDocument.AppendTimestampedSignature(cades,"second",DateTimeOffset.UtcNow,issue,response);
        var jointlySealed=PdfDocument.SealArchive(approved,"second","joint",evidence,response,trust,out _);
        string[] names=["approval","second"];
        int refreshes=0;
        PdfDssEvidence Refresh(IReadOnlyList<PdfArchiveReport> reports)
        {
            if (reports.Count!=2) throw new InvalidDataException("Missing approval");
            refreshes++;
            return evidence;
        }
        var fresh=PdfDocument.MaintainArchive(jointlySealed,names,trust,TimeSpan.FromHours(1),"later",Refresh,response);
        if (fresh.Renewed || refreshes!=0 || !fresh.Document.AsSpan().SequenceEqual(jointlySealed))
            throw new InvalidDataException("Unexpected premature renewal.");
        var maintained=PdfDocument.MaintainArchive(jointlySealed,names,trust,TimeSpan.Zero,"later",Refresh,response);
        if (!maintained.Renewed || refreshes!=1 || !maintained.Document.AsSpan().StartsWith(jointlySealed) ||
            maintained.Approvals.Any(r=>r.Proofs.Count!=4) ||
            PdfDocument.ValidateArchiveApprovals(maintained.Document,["second","approval"],trust).Any(r=>r.Status=="evidence-verified") ||
            PdfDocument.ValidateArchiveApprovals(maintained.Document,["second"],trust).Any(r=>r.Status=="evidence-verified") ||
            DocumentConverter.ValidatePdfArchiveWithPolicy(maintained.Document,"approval",trust).Status=="evidence-verified")
            throw new InvalidDataException("Unexpected approval sequence or renewal.");
        Check("joint.pdf",maintained.Document);
        Console.WriteLine("Two approvals, conditional renewal, missing approval and reversed order verified.");
        ArchiveCrlChecks.Verify(directory.FullName,original,visible,issue,response,trust,evidence);
        foreach (var authority in enabled)
        {
            var anchor=File.ReadAllBytes(Environment.GetEnvironmentVariable(authority.Variable)!);
            if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(anchor))!=authority.Pin)
                throw new InvalidDataException($"Unexpected {authority.Name} trust anchor.");
            Write(authority.Root+".der",anchor);
            Run("openssl","x509","-inform","DER","-in",authority.Root+".der","-out","anchor.pem");
            byte[] Crl(string url)
            {
                Run("curl","-q","-fsS","--max-filesize","2097152","--max-time","30",
                    "http://"+url,"-o","issuer.crl");
                return Read("issuer.crl");
            }
            var liveEvidence=new PdfDssEvidence([Read("approval.der"),Read("root.der"),anchor],
                [Read("crl.der"),..authority.Lists.Select(Crl)],[]);
            var livePolicy=new PdfArchivePolicy([
                new(Read("root.der"),DateTimeOffset.MinValue,DateTimeOffset.MaxValue,Timestamps:false),
                new(anchor,DateTimeOffset.MinValue,DateTimeOffset.MaxValue,Signatures:false)]);
            byte[] Timestamp(ReadOnlySpan<byte> before,ReadOnlySpan<byte> after)
            {
                using var hash=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                hash.AppendData(before);
                hash.AppendData(after);
                Run("openssl","ts","-query","-digest",Convert.ToHexString(hash.GetHashAndReset()),"-sha256","-cert","-out","live.tsq");
                Run("curl","-q","-fsS","--max-filesize","36864","--max-time","30","-H","Content-Type: application/timestamp-query",
                    "--data-binary","@live.tsq","http://"+authority.Server,"-o","live.tsr");
                Run("openssl","ts","-verify","-queryfile","live.tsq","-in","live.tsr","-CAfile","anchor.pem");
                return Read("live.tsr");
            }
            var approval=PdfDocument.AppendTimestampedSignature(original,"approval",DateTimeOffset.UtcNow,issue,Timestamp);
            if (authority.Name=="globalsign")
            {
                // The long-lived issuer CRL can predate the TSA certificate. Obtain
                // fresher status for this specific leaf before sealing the DSS.
                Run("openssl","ts","-reply","-in","live.tsr","-token_out","-out","issued.der");
                Run("openssl","pkcs7","-inform","DER","-in","issued.der","-print_certs","-out","issued.pem");
                var certificates=new X509Certificate2Collection();
                certificates.ImportFromPem(System.Text.Encoding.ASCII.GetString(Read("issued.pem")));
                try
                {
                    var leaf=certificates.Single(c=>!c.Extensions.OfType<X509BasicConstraintsExtension>().Any(b=>b.CertificateAuthority) &&
                        c.Extensions.OfType<X509EnhancedKeyUsageExtension>()
                        .Any(e=>e.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>().Any(o=>o.Value=="1.3.6.1.5.5.7.3.8")));
                    var issuer=certificates.Single(c=>c.SubjectName.RawData.AsSpan().SequenceEqual(leaf.IssuerName.RawData));
                    Write("leaf.pem",System.Text.Encoding.ASCII.GetBytes(leaf.ExportCertificatePem()));
                    Write("issuer.pem",System.Text.Encoding.ASCII.GetBytes(issuer.ExportCertificatePem()));
                }
                finally { foreach (var cert in certificates) cert.Dispose(); }
                Run("openssl","ocsp","-issuer","issuer.pem","-cert","leaf.pem","-no_nonce","-reqout","tsa.req");
                Run("curl","-q","--max-time","30","-fsS","--max-filesize","65536","-H","Content-Type: application/ocsp-request",
                    "--data-binary","@tsa.req","http://ocsp.globalsign.com/gsoffliner45timestampca2025","-o","status.ocsp");
                var status=Run("openssl","ocsp","-respin","status.ocsp","-issuer","issuer.pem","-cert","leaf.pem",
                    "-no_nonce","-CAfile","anchor.pem","-verify_other","issued.pem");
                if (!status.Contains("leaf.pem: good",StringComparison.Ordinal))
                    throw new InvalidDataException("GlobalSign TSA status did not verify.");
                liveEvidence=liveEvidence with { Ocsp=[Read("status.ocsp")] };
            }
            var liveArchive=PdfDocument.SealArchive(approval,"approval","archive",liveEvidence,Timestamp,livePolicy,out _);
            var renewal=PdfDocument.SealArchive(liveArchive,"approval","renewal",new([],[],[]),Timestamp,livePolicy,out var liveReport);
            if (liveReport.Status!="evidence-verified" || liveReport.Stamps.Count!=2 || liveReport.Proofs.Count!=4 || !renewal.AsSpan().StartsWith(liveArchive) ||
                DocumentConverter.ValidatePdfArchiveWithPolicy(renewal,"approval",trust).Status=="evidence-verified")
                throw new InvalidDataException($"Unexpected {authority.Name} proof chain or trust decision.");
            Check("renewed.pdf",renewal);
            Write(authority.Name+"-renewed.pdf",renewal);
            Console.WriteLine($"{authority.Name} {liveReport.Status}, {liveReport.Proofs.Count} proofs, latest seal {liveReport.Stamps[^1].Time:O}");
            if (Environment.GetEnvironmentVariable("DNET_PYHANKO") is {Length:>0} liveChecker)
                Console.WriteLine(Run(liveChecker,Path.GetFullPath("tools/e2e/pdf/check_lta.py"),authority.Root+".der").Trim());
        }
    }
    else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DNET_PYHANKO")) ||
        enabled.Length>0)
        throw new NotSupportedException("The requested archive checks require OpenSSL with -no_signing_time.");
    else Console.WriteLine("Skipped CAdES issuance. OpenSSL with -no_signing_time required.");
    var meta = DocumentConverter.Convert(signed,"signed.pdf").Metadata;
    if (meta["signature.approval.integrity"]!="verified" || meta["signature.approval.coverage"]!="whole-file")
        throw new InvalidDataException("Signature or coverage mismatch.");
    Console.WriteLine("Detached signature and whole-file coverage verified.");
    if (args.Length==1)
    {
        Console.Write(Run(args[0],Path.GetFullPath("tools/e2e/pdf/check.py")));
        Console.WriteLine("PDFium text, geometry and pixel checks passed.");
    }
    Measure("Save()",()=>doc.Save());
    Measure("Save(Stream.Null)",()=>doc.Save(Stream.Null));
    Console.WriteLine($"Pages {doc.PageCount}, bytes {original.Length}.");
    if (Environment.GetEnvironmentVariable("DNET_PDF_EDIT_SAMPLES") is { Length:>0 } samples)
    {
        Directory.CreateDirectory(samples);
        foreach (var name in new[]{"region-source.pdf","paragraph-edit.pdf","vector-redaction.pdf",
            "interactive-web.pdf","interactive-updated.pdf","merged-web.pdf",
            "merged-forms.pdf","merged-tags.pdf","merged-layers.pdf","dossier.pdf","multilingual.pdf"})
            File.Copy(Path.Combine(directory.FullName,name),Path.Combine(samples,name));
        string approvalPath=Path.Combine(directory.FullName,"visible.pdf");
        if (File.Exists(approvalPath)) File.Copy(approvalPath,Path.Combine(samples,"visible.pdf"));
        foreach (var authority in enabled)
        {
            // Export public material only, under distinct names when several issuers run together.
            string prefix=authority.Name+"-";
            foreach (string file in new[]{"root.der",authority.Root+".der"})
                File.Copy(Path.Combine(directory.FullName,file),Path.Combine(samples,prefix+file));
            File.Copy(Path.Combine(directory.FullName,prefix+"renewed.pdf"),Path.Combine(samples,prefix+"renewed.pdf"));
        }
    }
}
finally { directory.Delete(recursive:true); }

static void Measure(string name, Action operation)
{
    for (int i=0;i<5;i++) operation();
    long start = GC.GetAllocatedBytesForCurrentThread();
    for (int i=0;i<30;i++) operation();
    long delta = GC.GetAllocatedBytesForCurrentThread()-start;
    Console.WriteLine($"{name} managed bytes per write {delta/30}");
}
void Check(string file,byte[] content)
{
    Write(file,content);
    Run("qpdf","--check",file);
    Console.WriteLine($"qpdf OK {file}");
}
void Write(string name,byte[] content) => File.WriteAllBytes(Path.Combine(directory.FullName,name),content);
byte[] Read(string name) => File.ReadAllBytes(Path.Combine(directory.FullName,name));
string Run(string command,params string[] arguments)
{
    var start = new ProcessStartInfo(command) { WorkingDirectory=directory.FullName,UseShellExecute=false,
        RedirectStandardError=true,RedirectStandardOutput=true };
    foreach (string value in arguments) start.ArgumentList.Add(value);
    using var process = Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    process.WaitForExit();
    if (process.ExitCode!=0)
        throw new InvalidOperationException($"{command} exited {process.ExitCode} {stderr.Result} {stdout.Result}");
    return stdout.Result;
}
