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
    Check("flat.pdf",new PdfPreview(Read("form.pdf")).Flatten());
    var encrypted = doc.SaveEncrypted("reader","owner");
    Write("encrypted.pdf",encrypted);
    Run("qpdf","--password=reader","--check","encrypted.pdf");
    Run("qpdf","--password=owner","--decrypt","encrypted.pdf","plain.pdf");
    if (!DocumentConverter.Convert(Read("plain.pdf"),"plain.pdf").ToPlainText().Contains("81736")) throw new InvalidDataException();
    var preview = new PdfPreview(original);
    Check("masked.pdf",preview.MaskedCopy(0,[new PixelBox(0,0,500,140)]));
    Check("ocr.pdf",preview.SearchableCopy(0,(_,_,_)=>[new("Recognition",new(10,20,80,10))]));
    Run("openssl","req","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Dnet PDF test only",
        "-keyout","test.key","-out","test.pem","-days","1");
    var signed = doc.Sign((first,last)=>
    {
        using (var content = File.Create(Path.Combine(directory.FullName,"signed.bin")))
        {
            content.Write(first);
            content.Write(last);
        }
        Run("openssl","cms","-sign","-binary","-in","signed.bin","-signer","test.pem","-inkey","test.key",
            "-md","sha256","-nosmimecap","-outform","DER","-out","sig.der");
        return Read("sig.der");
    });
    Check("signed.pdf",signed);
    var meta = DocumentConverter.Convert(signed,"signed.pdf").Metadata;
    if (meta["signature.approval.integrity"]!="verified" || meta["signature.approval.coverage"]!="whole-file")
        throw new InvalidDataException("Signature or coverage mismatch.");
    Console.WriteLine("Detached signature and whole-file coverage verified.");
    if (args.Length==1) Run(args[0],Path.GetFullPath("tools/e2e/pdf/check.py"));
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
void Run(string command,params string[] arguments)
{
    var start = new ProcessStartInfo(command) { WorkingDirectory=directory.FullName,UseShellExecute=false,
        RedirectStandardError=true,RedirectStandardOutput=true };
    foreach (string value in arguments) start.ArgumentList.Add(value);
    using var process = Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    process.WaitForExit();
    if (process.ExitCode!=0) throw new InvalidOperationException(command+" "+stderr.Result+" "+stdout.Result);
}
