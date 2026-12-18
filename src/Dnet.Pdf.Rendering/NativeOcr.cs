using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace Dnet.Pdf.Rendering;

public sealed partial class PdfPreview
{
    /// <summary>Runs a caller-selected local Tesseract executable, one page at a time through pipes.
    /// The caller controls the trusted executable and local model directory. No temporary page files.</summary>
    [UnsupportedOSPlatform("browser")]
    public Task<byte[]> RecognizeTesseractAsync(string executable,string modelDirectory,
        IReadOnlyList<string> languages,IReadOnlyList<byte[]> fonts,double minConfidence=30,
        Action<int,int>? progress=null,CancellationToken cancellation=default,int secondsPerPage=60)
    {
        if (!Path.IsPathFullyQualified(executable) || !Path.IsPathFullyQualified(modelDirectory))
            throw new ArgumentException("Expected absolute engine and model paths.");
        if (secondsPerPage is <1 or >600) throw new ArgumentOutOfRangeException(nameof(secondsPerPage));
        return RecognizeLocalAsync(languages,fonts,Run,minConfidence,progress,cancellation);

        async Task<string> Run(PdfOcrRequest request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(secondsPerPage));
            var settings=new ProcessStartInfo(executable)
            {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=new UTF8Encoding(false,true),
                ArgumentList={"stdin","stdout","--tessdata-dir",modelDirectory,"-l",string.Join('+',request.Languages),
                    "-c","tessedit_create_tsv=1"}
            };
            using var process=Process.Start(settings) ?? throw new IOException("OCR process did not start.");
            void Stop()
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree:true); }
                catch (InvalidOperationException) { }
            }
            using var registration=timeout.Token.Register(Stop);
            async Task<string> Read(StreamReader reader,int limit)
            {
                try
                {
                    var buffer=new char[4096];
                    var result=new StringBuilder();
                    while (await reader.ReadAsync(buffer.AsMemory(),timeout.Token).ConfigureAwait(false) is int n && n>0)
                    {
                        if (n>limit-result.Length) throw new InvalidDataException("OCR output exceeds limit.");
                        result.Append(buffer,0,n);
                    }
                    return result.ToString();
                }
                catch { Stop(); throw; }
            }
            async Task Send()
            {
                try { await process.StandardInput.BaseStream.WriteAsync(request.Png,timeout.Token).ConfigureAwait(false); }
                finally { process.StandardInput.Close(); }
            }
            try
            {
                var output=Read(process.StandardOutput,4*1024*1024);
                await Task.WhenAll(output,Read(process.StandardError,65536),Send(),
                    process.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
                timeout.Token.ThrowIfCancellationRequested();
                if (process.ExitCode!=0) throw new InvalidDataException("OCR failed. Check the installed language models.");
                return await output.ConfigureAwait(false);
            }
            catch (Exception) when (timeout.IsCancellationRequested)
            {
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("OCR page time limit.");
            }
            finally { Stop(); }
        }
    }
}
