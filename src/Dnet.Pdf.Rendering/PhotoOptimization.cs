using Dnet.Image;

namespace Dnet.Pdf.Rendering;

/// <summary>Optional image transcoding backed by the managed photographic codecs.</summary>
public static class PdfPhotoOptimization
{
    /// <summary>Downsamples supported DeviceRGB JPEG and JPEG 2000 objects to smaller JPEG streams.
    /// Preserves independent soft-mask grids and skips color-key, embedded-alpha and custom decode cases.
    /// Lossy. Review fine detail and transparent edges before distribution.</summary>
    public static PdfImageOptimization OptimizePhotographs(this PdfDocument document,int maxDimension,int quality=85,
        CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (quality is <1 or >100) throw new ArgumentOutOfRangeException(nameof(quality));
        return document.TranscodePhotographs(maxDimension,cancellation,(input,w,h,width,height)=>
        {
            var image=ImageDocument.Load(input.Span,new ImageDecodeLimits{MaxPixels=w*h,MaxFrames=1})[0].Image;
            if (image.Width!=w || image.Height!=h) throw new InvalidDataException("Image dimensions disagree with the PDF.");
            for (int i=3;i<image.Pixels.Length;i+=4)
                if (image.Pixels[i]!=255) return null;
            var smaller=Transform.Resize(image,width,height,SamplingFilter.Lanczos3);
            cancellation.ThrowIfCancellationRequested();
            return smaller.GetBytesJpeg(quality);
        });
    }
}
