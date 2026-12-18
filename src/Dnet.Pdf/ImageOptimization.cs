using System.IO.Compression;

namespace Dnet.Pdf;

/// <summary>Compact output and counts of unique image objects. Skipped includes images already within the limit.</summary>
public sealed record PdfImageOptimization(byte[] Bytes,int Resized,int Skipped);

public sealed partial class PdfDocument
{
    /// <summary>Creates a lossy copy by averaging sample blocks of large, simple 8-bit RGB and gray images.
    /// Preserves the drawing matrix and skips masked, unsupported or already smaller images.
    /// maxDimension is a pixel ceiling on the long side. Only smaller encoded streams replace the originals.</summary>
    public PdfImageOptimization OptimizeImages(int maxDimension,CancellationToken cancellation=default)
    {
        if (maxDimension is <1 or >16384) throw new ArgumentOutOfRangeException(nameof(maxDimension));
        cancellation.ThrowIfCancellationRequested();
        var copy=Open(Save());
        int resized=0,skipped=0;
        long budget=256L*1024*1024;
        var masks=new HashSet<int>();
        foreach (var value in copy.objects.Values)
        {
            if (value is not Dict d) continue;
            if (d.Get("/Mask") is Reference mask) masks.Add(mask.Id);
            if (d.Get("/SMask") is Reference soft) masks.Add(soft.Id);
        }
        foreach (var (id,value) in copy.objects)
        {
            cancellation.ThrowIfCancellationRequested();
            if (value is not Dict image || image.Get("/Subtype") is not "/Image") continue;
            skipped++;
            if (masks.Contains(id) || image.Offset==0 || image.Get("/ColorSpace") is not ("/DeviceRGB" or "/DeviceGray") ||
                image.Get("/BitsPerComponent") is not "8" || image.Get("/Filter") is not (null or "/FlateDecode") ||
                image.Keys.Any(k=>k is not ("/Type" or "/Subtype" or "/ColorSpace" or "/BitsPerComponent" or
                    "/Filter" or "/Width" or "/Height" or "/Length")) ||
                !int.TryParse(image.Get("/Width") as string,out int w) || !int.TryParse(image.Get("/Height") as string,out int h) ||
                w is <1 or >65536 || h is <1 or >65536 || (long)w*h>16777216 || Math.Max(w,h)<=maxDimension)
                continue;
            int channels=image.Get("/ColorSpace") is "/DeviceRGB" ? 3 : 1;
            if ((budget-=(long)w*h*channels)<0) throw Invalid();
            int width=Math.Max(1,(int)Math.Round((double)w*maxDimension/Math.Max(w,h)));
            int height=Math.Max(1,(int)Math.Round((double)h*maxDimension/Math.Max(w,h)));
            int length=copy.Bytes(image).Length;
            using var raw=new MemoryStream(copy.original,image.Offset,length,false);
            using var flate=image.ContainsKey("/Filter") ? new ZLibStream(raw,CompressionMode.Decompress) : null;
            Stream input=(Stream?)flate ?? raw;
            using var output=new MemoryStream();
            using (var z=new ZLibStream(output,CompressionLevel.Optimal,true))
            {
                var row=new byte[w*channels];
                var sums=new uint[width*channels];
                int y=0;
                for (int j=0;j<height;j++)
                {
                    Array.Clear(sums);
                    int start=y,end=((j+1)*h+height-1)/height;
                    for (;y<end;y++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        input.ReadExactly(row);
                        for (int x=0;x<w;x++)
                        {
                            int target=(x*width/w)*channels;
                            for (int c=0;c<channels;c++) sums[target+c]+=row[x*channels+c];
                        }
                    }
                    int left=0;
                    for (int i=0;i<width;i++)
                    {
                        int right=((i+1)*w+width-1)/width;
                        uint count=(uint)((right-left)*(end-start));
                        for (int c=0;c<channels;c++)
                            row[i*channels+c]=(byte)((sums[i*channels+c]+count/2)/count);
                        left=right;
                    }
                    z.Write(row,0,width*channels);
                }
            }
            if (input.ReadByte()!=-1) throw Invalid();
            if (output.Length>=length) continue;
            image["/Width"]=I(width);
            image["/Height"]=I(height);
            image["/Filter"]="/FlateDecode";
            image["/Length"]=I((int)output.Length);
            copy.data[image]=output.ToArray();
            resized++;
            skipped--;
        }
        cancellation.ThrowIfCancellationRequested();
        return new(copy.Save(PdfSaveMode.Compact),resized,skipped);
    }

    internal PdfImageOptimization TranscodePhotographs(int maxDimension,CancellationToken cancellation,
        Func<ReadOnlyMemory<byte>,int,int,int,int,byte[]?> encode)
    {
        if (maxDimension is <1 or >16384) throw new ArgumentOutOfRangeException(nameof(maxDimension));
        cancellation.ThrowIfCancellationRequested();
        var copy=Open(Save());
        int resized=0,skipped=0,remaining=48_000_000;
        var masks=new HashSet<int>();
        foreach (var value in copy.objects.Values.OfType<Dict>())
        {
            if (value.Get("/Mask") is Reference hard) masks.Add(hard.Id);
            if (value.Get("/SMask") is Reference soft) masks.Add(soft.Id);
        }
        foreach (var (id,value) in copy.objects)
        {
            cancellation.ThrowIfCancellationRequested();
            if (value is not Dict image || image.Get("/Subtype") is not "/Image") continue;
            skipped++;
            if (masks.Contains(id) || image.Offset==0 || image.Get("/ColorSpace") is not "/DeviceRGB" ||
                image.Get("/Filter") is not ("/DCTDecode" or "/JPXDecode") || image.Get("/BitsPerComponent") is not "8" ||
                image.Keys.Any(k=>k is not ("/Type" or "/Subtype" or "/ColorSpace" or "/Filter" or "/Width" or
                    "/Height" or "/Length" or "/BitsPerComponent" or "/Interpolate" or "/SMask")) ||
                image.ContainsKey("/SMask") && (image.Get("/SMask") is not Reference mask ||
                    copy.Dictionary(mask).Get("/ColorSpace") is not "/DeviceGray" || copy.Dictionary(mask).ContainsKey("/Matte")) ||
                !int.TryParse(image.Get("/Width") as string,out int w) || !int.TryParse(image.Get("/Height") as string,out int h) ||
                w<1 || h<1 || (long)w*h>16777216 || Math.Max(w,h)<=maxDimension) continue;
            if ((remaining-=w*h)<0) throw Invalid();
            var input=copy.Bytes(image);
            if (image.Get("/Filter") is "/JPXDecode")
            {
                var png=Dnet.Docling.Jpeg2000.Png(input,0);
                if (png==null) continue;
                input=png.Bytes;
            }
            else if (!input.Span.StartsWith((ReadOnlySpan<byte>)[255,216])) continue;
            int width=Math.Max(1,(int)Math.Round((double)w*maxDimension/Math.Max(w,h)));
            int height=Math.Max(1,(int)Math.Round((double)h*maxDimension/Math.Max(w,h)));
            var jpeg=encode(input,w,h,width,height);
            if (jpeg==null || jpeg.Length>=image.Length) continue;
            image["/Filter"]="/DCTDecode";
            image["/Width"]=I(width);
            image["/Height"]=I(height);
            image["/Length"]=I(jpeg.Length);
            copy.data[image]=jpeg;
            resized++;
            skipped--;
        }
        cancellation.ThrowIfCancellationRequested();
        return new(copy.Save(PdfSaveMode.Compact),resized,skipped);
    }
}
