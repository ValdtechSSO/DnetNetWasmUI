using System.Buffers;
using System.Buffers.Binary;
using Dnet.Image.ColorManagement;

namespace Dnet.Pdf.Rendering;

public sealed partial class PdfPreview
{
    /// <summary>Exports a flattened PDF/X-4 candidate with a CMYK printer profile. The bleed inset is
    /// measured in points inside each existing page. No bleed pixels are invented. Verify with a print
    /// preflight tool. This operation discards text, spot colors, overprint instructions and structure.</summary>
    public byte[] PrintCopy(string title,string condition,ReadOnlySpan<byte> cmykProfile,double dpi = 144,
        double bleed = 0,CancellationToken cancellation = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(condition);
        if (title.Length>4096 || condition.Length>4096 || title.Any(c=>char.IsControl(c) || char.IsSurrogate(c) ||
            c is '\uFFFE' or '\uFFFF')) throw new ArgumentException("Expected a printable title and printing condition.");
        if (!(dpi>=36 && dpi<=600)) throw new ArgumentOutOfRangeException(nameof(dpi));
        if (!(bleed>=0) || model.Pages.Any(p=>Math.Min(p.Width,p.Height)<=2*bleed))
            throw new ArgumentOutOfRangeException(nameof(bleed));
        if (cmykProfile.Length is <132 or >16777216 || BinaryPrimitives.ReadUInt32BigEndian(cmykProfile)!=cmykProfile.Length ||
            !cmykProfile.Slice(12,8).SequenceEqual("prtrCMYK"u8) || !cmykProfile.Slice(36,4).SequenceEqual("acsp"u8))
            throw new ArgumentException("Expected a CMYK output ICC profile.",nameof(cmykProfile));
        cancellation.ThrowIfCancellationRequested();
        var transform = new IccTransform(IccProfile.Srgb.Bytes,cmykProfile);
        var doc = new PdfDocument();
        for (int i=0;i<PageCount;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var page = Render(i,dpi/72);
            var original = model.Pages[i];
            var (w,h) = original.Rotation is 90 or 270 ? (original.Height,original.Width) : (original.Width,original.Height);
            int size = checked(page.Width*page.Height*4);
            var ink = ArrayPool<byte>.Shared.Rent(size);
            var row = ArrayPool<byte>.Shared.Rent(page.Width*3);
            try
            {
                var rgb = row.AsSpan(0,page.Width*3);
                for (int y=0;y<page.Height;y++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int start = y*page.Width*4;
                    for (int x=0;x<page.Width;x++) page.Pixels.Slice(start+4*x,3).CopyTo(rgb.Slice(3*x,3));
                    transform.Convert8(rgb,ink.AsSpan(start,page.Width*4));
                }
                doc.AddPage(w,h);
                doc.AddDeviceImage(i,new(0,0,w,h),page.Width,page.Height,ink.AsSpan(0,size),true);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(row,true);
                ArrayPool<byte>.Shared.Return(ink,true);
            }
        }
        cancellation.ThrowIfCancellationRequested();
        return doc.SavePrint(title,condition,cmykProfile,bleed);
    }
}
