using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Dnet.Docling;
using Dnet.Pdf;

// Desktop-only IAC host. Never imported into the library or the browser.
internal static class NativeAcrobat
{
    internal static void Run(string[] args)
    {
        bool probe=args is ["--acrobat-native",_];
        if (!probe && args is not ["--acrobat-fill-reviewed",_,_,_])
            throw new ArgumentException("Expected --acrobat-native output-dir or --acrobat-fill-reviewed trusted.pdf changes.json output-dir.");
        bool mac=OperatingSystem.IsMacOS();
        if (!mac && !OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Acrobat Pro requires macOS or Windows.");
        string destination=Path.GetFullPath(args[^1]);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Use a new output directory.");
        var changes=probe ? new Dictionary<string,string>{{"customer","Native probe"}} : ReadChanges(args[2]);
        var source=probe
            ? PdfDocument.Open(CompositionFixtures.MissingAppearances(scripted:true,probe:true,native:true))
                .WithClippedFormText(VisualFixtures.FormFont()).Save()
            : ReadBounded(args[1],32*1024*1024);
        int pageCount=Check(source,changes,false);
        var work=Directory.CreateTempSubdirectory("dnet-acrobat-");
        try
        {
            string leaf=Guid.NewGuid().ToString("N")+".pdf";
            string input=Path.Combine(work.FullName,leaf);
            string output=mac ? input : Path.Combine(work.FullName,"output.pdf");
            File.WriteAllBytes(input,source);
            string script=Path.Combine(work.FullName,"host.js");
            using var resource=typeof(NativeAcrobat).Assembly.GetManifestResourceStream("native-acrobat.js")
                ?? throw new InvalidOperationException("Missing desktop adapter.");
            using var reader=new StreamReader(resource);
            var pairs=changes.Select(pair=>$"[\"{JsonEncodedText.Encode(pair.Key)}\",\"{JsonEncodedText.Encode(pair.Value)}\"]");
            string header=$"var leaf=\"{leaf}\", changes=[{string.Join(",",pairs)}], probe={(probe ? "true" : "false")};\n";
            File.WriteAllText(script,header+reader.ReadToEnd(),Encoding.ASCII);
            var start=new ProcessStartInfo(mac ? "/usr/bin/osascript" : Path.Combine(Environment.SystemDirectory,"cscript.exe"))
                { UseShellExecute=false,WorkingDirectory=work.FullName };
            if (mac)
            {
                start.ArgumentList.Add("-l");
                start.ArgumentList.Add("JavaScript");
            }
            else start.ArgumentList.Add("//NoLogo");
            start.ArgumentList.Add(script);
            start.ArgumentList.Add(input);
            if (!mac) start.ArgumentList.Add(output);
            using var driver=Process.Start(start) ?? throw new InvalidOperationException("Cannot start the Acrobat adapter.");
            if (!driver.WaitForExit(90000))
            {
                driver.Kill(); // Only the script host. Never terminate Acrobat.
                driver.WaitForExit();
                throw new TimeoutException("Acrobat did not respond within 90 seconds.");
            }
            if (driver.ExitCode!=0) throw new InvalidOperationException("Acrobat Pro automation failed. Check installation and native automation permissions.");
            byte[] saved=ReadBounded(output,32*1024*1024);
            if (saved.AsSpan().SequenceEqual(source) || Check(saved,changes,true)!=pageCount)
                throw new InvalidDataException("Acrobat did not return a new revision with the expected page count.");
            string flat=Path.Combine(work.FullName,"approved.pdf");
            if (probe) VisualFixtures.VerifyReader(output,flat,!mac,mac);
            // Publish only verified outputs. Never overwrite the source or a prior result.
            Directory.CreateDirectory(destination);
            using var stream=File.Open(Path.Combine(destination,"pro-saved.pdf"),FileMode.CreateNew,FileAccess.Write);
            stream.Write(saved);
            if (probe) File.Copy(flat,Path.Combine(destination,"approved.pdf"));
            Console.WriteLine($"Verified {changes.Count} text edits in {pageCount} pages.");
        }
        finally { work.Delete(recursive:true); }
    }

    private static byte[] ReadBounded(string path,int limit)
    {
        using var file=File.OpenRead(path);
        if (file.Length<1 || file.Length>limit) throw new InvalidDataException("File outside desktop automation limits.");
        var bytes=new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static Dictionary<string,string> ReadChanges(string path)
    {
        using var json=JsonDocument.Parse(ReadBounded(path,65536),new JsonDocumentOptions{MaxDepth=2});
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var item in json.RootElement.EnumerateObject())
        {
            if (result.Count>=128 || item.Name.Length is 0 or >512 || item.Name.Any(char.IsControl) ||
                item.Value.GetString() is not {Length:<=4096} value || value.Contains('\0') || !result.TryAdd(item.Name,value))
                throw new ArgumentException("Invalid or duplicate text field update.");
        }
        if (result.Count==0) throw new ArgumentException("Supply at least one field.");
        return result;
    }

    private static int Check(byte[] bytes,Dictionary<string,string> changes,bool verify)
    {
        var pdf=PdfDocument.Open(bytes);
        var model=DocumentConverter.Convert(bytes,"reviewed.pdf");
        if (pdf.HasSignatures || model.Metadata.ContainsKey("xfa.present"))
            throw new NotSupportedException("Use an unsigned AcroForm.");
        var fields=model.PdfFields.ToDictionary(f=>f.Name,StringComparer.Ordinal);
        foreach (var (name,value) in changes)
            if (!fields.TryGetValue(name,out var field) || field.Kind is not ("text" or "multiline") ||
                field.MaxLength>0 && value.Length>field.MaxLength || verify && field.Value.ReplaceLineEndings()!=value.ReplaceLineEndings())
                throw new InvalidDataException("A requested text field is unavailable, protected or did not retain the supplied value.");
        return pdf.PageCount;
    }
}
