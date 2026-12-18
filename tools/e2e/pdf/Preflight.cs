using System.Diagnostics;
using System.Text.Json;
using Dnet.Pdf;

internal static class Preflight
{
    internal static int Check(string standard,string file)
    {
        var profile=standard switch
        {
            "2a"=>PdfOutputProfile.Archive2A, "2b"=>PdfOutputProfile.Archive2B,
            "ua1"=>PdfOutputProfile.Accessible1, "ua2"=>PdfOutputProfile.Accessible2, "x4"=>PdfOutputProfile.PrintX4,
            _=>throw new ArgumentException("Expected 2a, 2b, ua1, ua2 or x4.")
        };
        using var source=File.OpenRead(file);
        if (source.Length>128*1024*1024) throw new InvalidDataException("Input exceeds the validation limit.");
        var bytes=new byte[source.Length];
        source.ReadExactly(bytes);
        var result=Validate(bytes,profile);
        Console.WriteLine(JsonSerializer.Serialize(new { standard,result.Sha256,result.Engine,
            result.InternalFindings,result.ExternalIssues,result.Passed }));
        return result.Passed ? 0 : 1;
    }

    internal static PdfProfileResult Validate(byte[] bytes,PdfOutputProfile profile)
    {
        int status=-1;
        var result=PdfDocument.ValidateProfile(bytes,profile,(input,standard)=>Run(input,standard,out status));
        if (status!=0 && result.ExternalIssues.Count==0)
            throw new InvalidDataException("A failing validator returned a passing report.");
        return result;
    }

    private static string Run(ReadOnlyMemory<byte> bytes,PdfOutputProfile profile,out int status)
    {
        string variable=profile==PdfOutputProfile.PrintX4 ? "DNET_KURA" : "DNET_VERAPDF";
        string tool=Environment.GetEnvironmentVariable(variable) ?? throw new InvalidOperationException("Set "+variable);
        if (!Path.IsPathFullyQualified(tool)) throw new InvalidOperationException("Expected an absolute validator path.");
        var directory=Directory.CreateTempSubdirectory("pdf-preflight-");
        try
        {
            string file=Path.Combine(directory.FullName,"input.pdf");
            File.WriteAllBytes(file,bytes.Span);
            var start=new ProcessStartInfo(tool){UseShellExecute=false,RedirectStandardOutput=true,
                WorkingDirectory=directory.FullName};
            string[] arguments=profile==PdfOutputProfile.PrintX4 ? ["--check","--level","x4",file] :
                ["--format","xml","--flavour",profile switch
                {
                    PdfOutputProfile.Archive2A=>"2a", PdfOutputProfile.Archive2B=>"2b",
                    PdfOutputProfile.Accessible1=>"ua1", PdfOutputProfile.Accessible2=>"ua2", _=>throw new ArgumentOutOfRangeException(nameof(profile))
                },file];
            foreach (string arg in arguments) start.ArgumentList.Add(arg);
            using var process=Process.Start(start) ?? throw new InvalidOperationException("Validator did not start.");
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                var output=new System.Text.StringBuilder();
                var buffer=new char[8192];
                int n;
                while ((n=process.StandardOutput.ReadAsync(buffer.AsMemory(),timeout.Token).AsTask().GetAwaiter().GetResult())>0)
                {
                    if (output.Length+n>8388608) throw new InvalidDataException("Oversized validation report.");
                    output.Append(buffer,0,n);
                }
                process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
                status=process.ExitCode;
                if (status is not (0 or 1) || new FileInfo(file).Length!=bytes.Length ||
                    !File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes.Span))
                    throw new InvalidDataException("Validator failed or changed the input.");
                return output.ToString();
            }
            finally { if (!process.HasExited) process.Kill(entireProcessTree:true); }
        }
        finally { directory.Delete(recursive:true); }
    }
}
