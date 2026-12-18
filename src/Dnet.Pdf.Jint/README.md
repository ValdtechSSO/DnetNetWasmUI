# Dnet.Pdf.Jint

Optional managed ECMAScript interpreter for reviewed AcroForm and XFA field actions on .NET 10. Dnet.Pdf itself remains independent of Jint.

Start a form job and authorize each step using a policy supplied by your application. Compare the complete source, field name and activity with independently reviewed entries. Never build the approval list from the input document.

```csharp
using Dnet.Pdf;

static byte[] Recalculate(byte[] original, Dictionary<string,string> edits,
    HashSet<(string Source, string Field, string Activity)> reviewed, CancellationToken token)
{
    var job = PdfDocument.Open(original).BeginAcroFormScripts(edits);
    while (job.Pending != null)
        PdfFormInterpreter.Step(job, (code, field, activity) =>
            reviewed.Contains((code, field, activity)), token);
    return job.Result.Save();
}
```

For XFA use `BeginXfaScripts`, `BeginXdpScripts` or `BeginXfaPacketScripts` with the same loop. A forward reference can require another step and another authorization. Scripts must be deterministic and side-effect free. Use `job.SaveDynamic()` to retain the XFA packets, scripts and history, or `job.Result.Document.Save()` for a separate static AcroForm view.

Each step creates a new Jint engine with a 200,000-statement limit, depth 64, array size 65,536, 100 ms regex timeout, two-second engine timeout and a 32 MiB Jint allocation budget. The interpreter disables compilation of strings. It exposes the existing Dnet.Pdf field facade, without CLR access, browser APIs or privileged Acrobat automation. Successful calls advance the original form job. Discard a failed job.

Treat scripts as executable code that can read the form snapshot. Run only trusted, reviewed actions in an isolated process under an application-level deadline. Limits within the interpreter cannot enforce a process memory ceiling. The separate DnetPdfLab worker runs this same interpreter in .NET browser-wasm with an additional five-second host deadline per approved action. It loads only when an advanced batch starts.
