using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Dnet.Pdf;

namespace DnetPdfLab.Scripts;

// One worker per file, separate from the editor, credentials and revision history.
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
public static partial class Exports
{
    public static void Main() { }

    private static PdfAcrobatJob? automation;
    private static IReadOnlyList<PdfAcrobatCommand>? reviewed;
    private static PdfAcroFormScriptJob? acro;
    private static PdfXfaScriptJob? xfa;
    private static string? Pending => acro?.Pending ?? xfa?.Pending;

    [JSExport]
    public static string BeginAutomation(byte[] file,bool save,bool print)
    {
        if (file.Length>33554432 || acro!=null || xfa!=null || automation!=null) throw new ArgumentException();
        var doc=PdfDocument.Open(file);
        if (doc.Restricted || doc.HasXfa) throw new NotSupportedException();
        var events=new List<PdfAcrobatTrigger>{new(PdfAcrobatEvent.Open)};
        if (save) events.Add(new(PdfAcrobatEvent.WillSave));
        if (print) events.Add(new(PdfAcrobatEvent.WillPrint));
        automation=doc.BeginAcrobatSequence(events);
        return automation.Pending ?? "";
    }

    [JSExport]
    public static string Propose(string approved)
    {
        if (automation==null || automation.Pending!=approved) throw new InvalidOperationException();
        PdfFormInterpreter.Step(automation,(_,_,_)=>true);
        reviewed=automation.Proposals;
        var summary=new StringBuilder();
        foreach (var command in reviewed)
        {
            string operation=command.Operation switch
            {
                PdfAcrobatOperation.SaveAs=>"Copia interactiva",
                PdfAcrobatOperation.Print=>"Copia para imprimir",
                PdfAcrobatOperation.ExtractPages=>"Extraer páginas",
                PdfAcrobatOperation.ExportXfdf=>"Datos de formulario XFDF",
                _=>throw new NotSupportedException()
            };
            summary.Append(operation).Append(" · ").Append(command.Name=="" ? "print.pdf" : command.Name)
                .Append(" · páginas ").Append(command.FirstPage+1).Append("–").Append(command.LastPage+1).AppendLine();
        }
        return summary.ToString();
    }

    [JSExport]
    public static byte[] ExportApproved()
    {
        if (automation==null || reviewed==null || reviewed.Count==0) throw new InvalidOperationException();
        int index=0;
        var outputs=automation.Execute(c=>ReferenceEquals(c,reviewed[index++]));
        using var buffer=new MemoryStream();
        using (var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            int n=0;
            foreach (var output in outputs)
            {
                if (buffer.Length+output.Content.Length>33554432) throw new InvalidDataException();
                string name=output.Command.Name=="" ? "print.pdf" : output.Command.Name;
                using var stream=zip.CreateEntry($"{++n:D2}-{name}",CompressionLevel.NoCompression).Open();
                stream.Write(output.Content.Span);
            }
        }
        return buffer.Length<=33554432 ? buffer.ToArray() : throw new InvalidDataException();
    }

    [JSExport]
    public static string Begin(byte[] file,bool packet,string edits,byte[] datasets)
    {
        if (file.Length>33554432 || edits.Length>65536 || automation!=null || acro!=null || xfa!=null) throw new ArgumentException();
        var values=new Dictionary<string,string>(StringComparer.Ordinal);
        using var parsed=JsonDocument.Parse(edits);
        foreach (var property in parsed.RootElement.EnumerateObject())
        {
            if (values.Count>=256 || property.Value.GetString() is not string value ||
                !values.TryAdd(property.Name,value)) throw new ArgumentException();
        }
        if (datasets.Length!=0) xfa=PdfDocument.BeginXfaPacketScripts(file,datasets,values);
        else if (packet) xfa=PdfDocument.BeginXdpScripts(file,values);
        else
        {
            var doc=PdfDocument.Open(file);
            if (doc.Restricted) throw new NotSupportedException();
            if (doc.HasXfa) xfa=doc.BeginXfaScripts(values);
            else acro=doc.BeginAcroFormScripts(values);
        }
        return Pending ?? "";
    }

    [JSExport]
    public static string Approve(string reviewed)
    {
        if (Pending==null || Pending!=reviewed) throw new InvalidOperationException();
        if (acro!=null) PdfFormInterpreter.Step(acro,(_,_,_)=>true);
        else PdfFormInterpreter.Step(xfa!,(_,_,_)=>true);
        return Pending ?? "";
    }

    [JSExport]
    public static byte[] Finish(bool keepXfa)
    {
        if (Pending!=null) throw new InvalidOperationException();
        var result=acro!=null ? acro.Result.Save() : keepXfa ? xfa!.SaveDynamic() : xfa!.Result.Document.Save();
        return result.Length<=33554432 ? result : throw new InvalidOperationException();
    }
}
