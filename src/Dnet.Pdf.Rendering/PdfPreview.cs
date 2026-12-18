using System.Buffers;
using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

/// <summary>Top-left pixel rectangle on the rendered, rotated page.</summary>
public readonly record struct PixelBox(int X,int Y,int Width,int Height)
{
    internal void Validate(int width,int height)
    {
        if (X<0 || Y<0 || Width<=0 || Height<=0 || X>width-Width || Y>height-Height)
            throw new ArgumentOutOfRangeException(nameof(PixelBox));
    }
}

/// <summary>Recognized text at a top-left pixel rectangle. Use a Unicode export for text outside Latin-1.</summary>
public readonly record struct RecognizedLine(string Text,PixelBox Bounds);

/// <summary>Optional local OCR provider. Pixels are top-down gray8 and are borrowed only during this call.</summary>
public delegate IReadOnlyList<RecognizedLine> PdfRecognizer(ReadOnlySpan<byte> pixels,int width,int height);

/// <summary>A fixed preview of an input PDF. Create another instance after saving edits.</summary>
public sealed partial class PdfPreview
{
    private readonly DoclingDocument model;
    internal IReadOnlyDictionary<string,string> Metadata => model.Metadata;
    private readonly PageRenderCache cache;

    /// <summary>Reads an unencrypted snapshot. The raster cache and scratch space each have the given limit.</summary>
    public PdfPreview(byte[] pdf,int capacity = 16*1024*1024)
    {
        model = PdfDocument.PreviewModel(pdf,captureFonts:true);
        cache = new PageRenderCache(model,capacity);
    }

    /// <summary>Rasterizes only the requested zero-based page, without building a searchable snapshot.
    /// The seekable input starts at its current position and is restored on return. Limits are
    /// 1792 MiB of input and 128 MiB of physical reads. Unselected page contents are not validated.</summary>
    public static RenderedPage RenderPage(Stream source,int index,double scale=1,PageRegion? region=null,
        CancellationToken cancellation=default)
    {
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        var display=PdfDocument.DisplayPage(source,index,cancellation);
        cancellation.ThrowIfCancellationRequested();
        var result=display.RenderPage(1,scale,region);
        cancellation.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Encodes one zero-based page directly to a writable PNG destination.
    /// Uses the same input constraints as RenderPage. Both streams remain open.
    /// Discard partial output on failure or cancellation.</summary>
    public static void WritePagePng(Stream source,int index,Stream destination,double scale=1,
        CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite || ReferenceEquals(source,destination))
            throw new ArgumentException("Expected a separate writable destination.",nameof(destination));
        if (!(scale>0 && scale<=8)) throw new ArgumentOutOfRangeException(nameof(scale));
        var display=PdfDocument.DisplayPage(source,index,cancellation);
        DocumentRendering.WriteDisplayPng(display,destination,scale,cancellation);
    }

    /// <summary>Renders a zero-based page, optionally limited to a rectangle in unrotated pixels.</summary>
    public RenderedPage Render(int index,double scale = 1,PageRegion? region = null) =>
        cache.RenderPage(checked(index+1),scale,region);

    /// <summary>Renders a proportional thumbnail with a long side of 16 to 1024 pixels. Page rotation is respected.</summary>
    public RenderedPage Thumbnail(int index,int longSide=160)
    {
        if ((uint)index>=PageCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (longSide is <16 or >1024) throw new ArgumentOutOfRangeException(nameof(longSide));
        var page=model.Pages[index];
        return Render(index,longSide/Math.Max(page.Width,page.Height));
    }

    /// <summary>Exports visible pages to an image-only PDF. All fields, annotations and text become pixels.
    /// The output reflects the managed preview, which can differ from other viewers.</summary>
    public byte[] Flatten(double scale = 1,CancellationToken cancellation = default) =>
        RasterDocument(scale,cancellation).Save();

    /// <summary>Exports an image-only PDF/A-2b candidate using the supplied sRGB ICC profile.
    /// Validate the resulting file independently. All original text and structure are discarded.</summary>
    public byte[] ArchiveCopy(ReadOnlySpan<byte> srgb,double scale = 1,CancellationToken cancellation = default) =>
        RasterDocument(scale,cancellation).SaveRasterArchive(srgb);

    private PdfDocument RasterDocument(double scale,CancellationToken cancellation)
    {
        var result = new PdfDocument();
        for (int i=0;i<model.Pages.Count;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            AddRaster(result,Render(i,scale),i,[]);
        }
        cancellation.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Exports just one page as a new image-only PDF. Rectangles refer to the displayed raster at the given scale.
    /// No source PDF objects, text layer, annotations, revisions or document metadata are copied.</summary>
    public byte[] MaskedCopy(int index,ReadOnlySpan<PixelBox> masks,double scale = 1)
    {
        if (masks.Length is 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(masks));
        var page = Render(index,scale);
        var copy = new PdfDocument();
        AddRaster(copy,page,index,masks);
        return copy.Save();
    }

    /// <summary>Creates a new one-page PDF from the raster and a provider-supplied invisible search layer.
    /// Set a threshold for binary recognition input. Original page objects are discarded.</summary>
    public byte[] SearchableCopy(int index,PdfRecognizer recognize,double scale = 1,byte? threshold = null)
    {
        var copy = new PdfDocument();
        AddRecognized(copy,index,recognize,scale,threshold,false);
        return copy.Save();
    }

    /// <summary>Runs a provider once per page and creates a raster copy with invisible text.
    /// Empty provider results preserve blank or unrecognized pages.</summary>
    public byte[] SearchableDocument(PdfRecognizer recognize,double scale = 1,byte? threshold = null,
        CancellationToken cancellation = default) => RecognizeDocument(recognize,null,scale,threshold,cancellation);

    /// <summary>Creates a searchable raster PDF with a shared embeddable TrueType face for Unicode recognition results.
    /// Unsupported glyphs fail the export.</summary>
    public byte[] SearchableUnicodeDocument(PdfRecognizer recognize,byte[] trueType,double scale=1,byte? threshold=null,
        CancellationToken cancellation=default) =>
        RecognizeDocument(recognize,[trueType ?? throw new ArgumentNullException(nameof(trueType))],scale,threshold,cancellation);

    /// <summary>Exports provider lines in logical order with bidirectional shaping and up to sixteen fallback
    /// TrueType fonts in preference order. Only faces used by the search layer are embedded.</summary>
    public byte[] SearchableMultilingualDocument(PdfRecognizer recognize,IReadOnlyList<byte[]> fonts,double scale=1,
        byte? threshold=null,CancellationToken cancellation=default) =>
        RecognizeDocument(recognize,fonts ?? throw new ArgumentNullException(nameof(fonts)),scale,threshold,cancellation);

    private byte[] RecognizeDocument(PdfRecognizer recognize,IReadOnlyList<byte[]>? font,double scale,byte? threshold,CancellationToken cancellation)
    {
        var copy = new PdfDocument();
        var layer=font==null ? null : new PdfDocument.SearchLayer(copy,font);
        for (int i=0;i<PageCount;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            AddRecognized(copy,i,recognize,scale,threshold,true,layer);
        }
        cancellation.ThrowIfCancellationRequested();
        layer?.Finish();
        return copy.Save();
    }

    private void AddRecognized(PdfDocument copy,int index,PdfRecognizer recognize,double scale,byte? threshold,bool allowEmpty,
        PdfDocument.SearchLayer? layer=null)
    {
        ArgumentNullException.ThrowIfNull(recognize);
        var page = Render(index,scale);
        int size = page.Width*page.Height;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(size);
        IReadOnlyList<RecognizedLine> lines;
        try
        {
            var src = page.Pixels;
            for (int i=0;i<size;i++)
            {
                int k = i*4;
                byte gray = (byte)((77*src[k]+150*src[k+1]+29*src[k+2]+128)>>8);
                buffer[i] = threshold is byte t ? (gray<=t ? (byte)0 : (byte)255) : gray;
            }
            lines = recognize(buffer.AsSpan(0,size),page.Width,page.Height);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer,clearArray:true); }
        if (lines.Count>10000 || !allowEmpty && lines.Count==0) throw new InvalidDataException("Invalid OCR line count.");
        AddLayer(copy,page,index,lines,layer);
    }

    private void AddLayer(PdfDocument copy,RenderedPage page,int index,IReadOnlyList<RecognizedLine> lines,PdfDocument.SearchLayer? layer)
    {
        int target = copy.PageCount;
        AddRaster(copy,page,index,[]);
        var box = copy.Page(target).MediaBox;
        double sx = box.Width/page.Width, sy = box.Height/page.Height;
        foreach (var (text,b) in lines)
        {
            b.Validate(page.Width,page.Height);
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("Empty OCR line.");
            double font = b.Height*sy;
            double x=b.X*sx,y=box.Height-(b.Y+b.Height)*sy;
            if (layer==null) copy.Draw(target,text,x,y,font,true,100*b.Width*sx/(font*.6*text.Length));
            else layer.Add(target,text,new(x,y,b.Width*sx,font));
        }
    }

    private void AddRaster(PdfDocument result,RenderedPage page,int index,ReadOnlySpan<PixelBox> masks,bool unrotated=false)
    {
        long work = 0;
        foreach (var b in masks)
        {
            b.Validate(page.Width,page.Height);
            if ((work+=(long)b.Width*b.Height)>64000000) throw new InvalidDataException("Mask area limit.");
        }
        var original = model.Pages[index];
        var (w,h) = !unrotated && original.Rotation is 90 or 270 ? (original.Height,original.Width) : (original.Width,original.Height);
        result.AddPage(w,h);
        int pixels = page.Width*page.Height;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(pixels*3);
        try
        {
            var rgb = buffer.AsSpan(0,pixels*3);
            var rgba = page.Pixels;
            for (int i=0;i<pixels;i++) rgba.Slice(i*4,3).CopyTo(rgb.Slice(i*3,3));
            foreach (var b in masks)
                for (int y=b.Y;y<b.Y+b.Height;y++)
                    rgb.Slice((y*page.Width+b.X)*3,b.Width*3).Clear();
            result.AddImage(result.PageCount-1,new(0,0,w,h),page.Width,page.Height,rgb);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer,clearArray:true); }
    }
}
