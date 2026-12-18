using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

public sealed partial class PdfPreview
{
    /// <summary>Reads an unencrypted PDF from the current stream position without seeking.
    /// Delivers a provisional page as soon as the first linearized section is available, before reading
    /// the remaining bytes. The final snapshot supersedes it. Leave the stream open and discard
    /// provisional output if cancellation, a short transfer or final parsing fails.</summary>
    public static async Task<PdfPreview> OpenProgressiveAsync(Stream source,Action<RenderedPage> firstPage,
        long? length=null,double scale=1,int maxBytes=128*1024*1024,CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(firstPage);
        if (!source.CanRead || maxBytes is <5 or >128*1024*1024 || length is <5 || length>maxBytes)
            throw new ArgumentException("Expected a readable PDF within the byte limit.");
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        using var buffer=new MemoryStream();
        var chunk=new byte[32768];
        int target=1024;
        bool header=true;
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            int have=(int)buffer.Length;
            int request=Math.Min(chunk.Length,target>have ? target-have : chunk.Length);
            request=Math.Min(request,length.HasValue ? (int)length.Value-have : maxBytes-have+1);
            if (request==0) break;
            int read=await source.ReadAsync(chunk.AsMemory(0,request),cancellation).ConfigureAwait(false);
            if (read==0)
            {
                if (length.HasValue) throw new EndOfStreamException("Incomplete PDF transfer.");
                break;
            }
            if (read>maxBytes-have) throw new InvalidDataException("PDF transfer exceeds the limit.");
            buffer.Write(chunk,0,read);
            int size=have+read;
            if (header && size>=1024)
            {
                target=PdfDocument.FirstPageByteCount(buffer.GetBuffer().AsSpan(0,size),length);
                header=false;
            }
            if (!header && target!=0 && target<=size)
            {
                cancellation.ThrowIfCancellationRequested();
                if (TryRenderFirstPage(buffer.GetBuffer().AsSpan(0,size),scale,length) is { } preview)
                    firstPage(preview);
                target=0;
            }
        }
        cancellation.ThrowIfCancellationRequested();
        return new PdfPreview(buffer.ToArray());
    }

    /// <summary>Renders the first page from a received prefix of a classic linearized document.
    /// Returns null for incomplete or unsupported inputs. This preview is provisional.
    /// Replace it with a fresh preview of the validated complete file when the transfer finishes.</summary>
    public static RenderedPage? TryRenderFirstPage(ReadOnlySpan<byte> prefix,double scale=1,long? fileLength=null)
    {
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        int end=PdfDocument.FirstPageByteCount(prefix,fileLength);
        if (end==0 || end>prefix.Length) return null;
        try { return new PdfPreview(PdfDocument.FirstPageSnapshot(prefix)).Render(0,scale); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or OverflowException or ArgumentException)
        { return null; }
    }
}
