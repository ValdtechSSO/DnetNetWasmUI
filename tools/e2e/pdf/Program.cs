using System.Diagnostics;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;
using Dnet.Docling;

var directory = Directory.CreateTempSubdirectory("dnet-pdf-");
try
{
    var report = new PdfReport("Sales").Paragraph("Private 81736")
        .Table(["Line","Total"],Enumerable.Range(1,110).Select(n=>new[]{n.ToString(),"125.00"}));
    var doc = report.Document;
    byte[] original = doc.Save();
    Check("report.pdf",original);
    Run("qpdf","--linearize","report.pdf","web.pdf");
    var web = PdfDocument.Open(Read("web.pdf"));
    Check("web-rewrite.pdf",web.Save(PdfSaveMode.Compact));
    int trailer = original.AsSpan().LastIndexOf("startxref"u8);
    Check("repaired.pdf",PdfDocument.RebuildIndex(original.AsSpan(0,trailer)));
    Run("qpdf","--object-streams=generate","report.pdf","packed.pdf");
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
    var encrypted = doc.SaveEncrypted("reader","owner");
    Write("encrypted.pdf",encrypted);
    Run("qpdf","--password=reader","--check","encrypted.pdf");
    Run("qpdf","--password=owner","--decrypt","encrypted.pdf","plain.pdf");
    if (!DocumentConverter.Convert(Read("plain.pdf"),"plain.pdf").ToPlainText().Contains("81736")) throw new InvalidDataException();
    var preview = new PdfPreview(original);
    var archive = preview.ArchiveCopy(Dnet.Image.ColorManagement.IccProfile.Srgb.Bytes);
    Check("archive.pdf",archive);
    var face = File.ReadAllBytes("src/Dnet.Docling.Rendering/LiberationSansRegular.ttf");
    PdfTextLine[][] lines = [[new("Informe",30,760,18,true),new("Café € – Αθήνα",30,720)]];
    Check("tagged.pdf",PdfDocument.TaggedArchive("Informe","es",lines,face,Dnet.Image.ColorManagement.IccProfile.Srgb.Bytes));
    Check("accessible.pdf",PdfDocument.AccessibleText("Informe","es",lines,face));
    if (Environment.GetEnvironmentVariable("DNET_VERAPDF") is { Length:>0 } validator)
    {
        bool valid = true;
        foreach (var (file,profile) in new[]{("archive.pdf","2b"),("tagged.pdf","2a"),("accessible.pdf","ua1")})
        {
            var validation = Run(validator,"--format","text","--flavour",profile,file);
            Console.WriteLine($"veraPDF {profile} {validation.Trim()}");
            if (validation.StartsWith("PASS ",StringComparison.Ordinal)) continue;
            valid = false;
            Console.WriteLine(Run(validator,"--format","xml","--maxfailures","4","--flavour",profile,file));
        }
        if (!valid) throw new InvalidDataException("veraPDF validation failed.");
    }
    Check("masked.pdf",preview.MaskedCopy(0,[new PixelBox(0,0,500,140)]));
    var matches = preview.FindWords("81736").ToArray();
    Check("reviewed.pdf",preview.MaskedDocument(matches));
    Check("pages-ocr.pdf",preview.SearchableDocument((_,_,_)=>[new("Recognized",new(10,20,80,10))]));
    Check("ocr.pdf",preview.SearchableCopy(0,(_,_,_)=>[new("Recognition",new(10,20,80,10))]));
    Run("openssl","req","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Dnet PDF test only",
        "-keyout","test.key","-out","test.pem","-days","1");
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
    var stamped = PdfDocument.AppendTimestamp(twice,"date",(first,last)=>
    {
        using (var content = File.Create(Path.Combine(directory.FullName,"ranges.bin")))
        {
            content.Write(first);
            content.Write(last);
        }
        Run("openssl","ts","-query","-data","ranges.bin","-sha256","-cert","-out","request.tsq");
        Run("openssl","ts","-reply","-config","tsa.conf","-queryfile","request.tsq","-token_out","-out","token.tst");
        return Read("token.tst");
    });
    Check("timestamp.pdf",stamped);
    if (!stamped.AsSpan().StartsWith(twice)) throw new InvalidDataException("Timestamp rewrote the signed prefix.");
    Run("openssl","ts","-verify","-data","ranges.bin","-in","token.tst","-token_in","-CAfile","tsa.pem");
    var seals = DocumentConverter.Convert(stamped,"timestamp.pdf").Metadata;
    if (seals["signature.date.integrity"]!="verified" || seals["signature.date.coverage"]!="whole-file")
        throw new InvalidDataException("Timestamp verification failed.");
    Console.WriteLine("Second signature and RFC 3161 document timestamp verified.");
    var meta = DocumentConverter.Convert(signed,"signed.pdf").Metadata;
    if (meta["signature.approval.integrity"]!="verified" || meta["signature.approval.coverage"]!="whole-file")
        throw new InvalidDataException("Signature or coverage mismatch.");
    Console.WriteLine("Detached signature and whole-file coverage verified.");
    if (args.Length==1)
    {
        Run(args[0],Path.GetFullPath("tools/e2e/pdf/check.py"));
        Console.WriteLine("PDFium text, geometry and pixel checks passed.");
    }
    Measure("Save()",()=>doc.Save());
    Measure("Save(Stream.Null)",()=>doc.Save(Stream.Null));
    Console.WriteLine($"Pages {doc.PageCount}, bytes {original.Length}.");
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
    if (process.ExitCode!=0) throw new InvalidOperationException(command+" "+stderr.Result+" "+stdout.Result);
    return stdout.Result;
}
