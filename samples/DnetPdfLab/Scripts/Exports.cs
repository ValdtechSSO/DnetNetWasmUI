using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Dnet.Pdf;

namespace DnetPdfLab.Scripts;

// One worker per file, separate from the editor, credentials and revision history.
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
public static partial class Exports
{
    public static void Main() { }

    private static PdfAcroFormScriptJob? acro;
    private static PdfXfaScriptJob? xfa;
    private static string? Pending => acro?.Pending ?? xfa?.Pending;

    [JSExport]
    public static string Begin(byte[] file,bool packet,string edits,byte[] datasets)
    {
        if (file.Length>33554432 || edits.Length>65536 || acro!=null || xfa!=null) throw new ArgumentException();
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
