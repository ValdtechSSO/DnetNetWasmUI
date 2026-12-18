using System;
using Dnet.Image;

namespace Dnet.Docling;

// Sample the decoded resource in its own pixel grid, including when a PDF
// placement or its grayscale soft mask has a different resolution.
internal readonly struct ImageRaster
{
    private readonly RgbaImage image;
    private readonly bool smoothX,smoothY;

    internal ImageRaster(RgbaImage decoded,bool interpolate,double du,double dv,Action<int> spend)
    {
        // The inverse placement gives the footprint of one output pixel in
        // texture space. Filter only shrinking axes unless explicitly requested.
        smoothX = interpolate || decoded.Width*du > 1.00001;
        smoothY = interpolate || decoded.Height*dv > 1.00001;
        while (true)
        {
            bool reduceX = decoded.Width > 1 && decoded.Width*du > 2;
            bool reduceY = decoded.Height > 1 && decoded.Height*dv > 2;
            if (!reduceX && !reduceY) break;
            spend(decoded.Width*decoded.Height);
            decoded = Reduce(decoded,reduceX,reduceY);
        }
        image = decoded;
    }

    internal bool Filtered => smoothX || smoothY;

    // A JPEG scan emits even-height bands except at the bottom. The first
    // 2x2 filter can therefore operate directly on each band, with identical
    // rounding and edge replication to the full-frame reduction below.
    internal static RgbaImage? TryReduceJpeg(ReadOnlyMemory<byte> data,double du,double dv,Action<int> spend)
    {
        if (!System.Runtime.InteropServices.MemoryMarshal.TryGetArray(data,out var segment)) return null;

        RgbaImage? result=null;
        try
        {
            if (segment.Offset==0 && segment.Count==segment.Array!.Length &&
                new JpegDecoder(segment.Array).TryHalfGray(du,dv,spend) is { } gray) return gray;
            using var stream=new MemoryStream(segment.Array!,segment.Offset,segment.Count,false);
            var decoder=new JpegDecoder(new byte[65535]);
            decoder.ReadBands(new CodecReader(stream,data.Length),new ImageDecodeLimits(),(band,first,height)=>
            {
                if (first==0)
                {
                    if (band.Width<2 || height<2 || band.Width*du<=2 || height*dv<=2)
                        throw new NotSupportedException();
                    spend(checked(band.Width*height));
                    result=new RgbaImage((band.Width+1)/2,(height+1)/2);
                }
                ReduceInto(band,true,true,result!.Buffer.AsSpan(first/2*result.Width*4));
            });
            return result;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException)
        {
            // Progressive or non-interleaved scans use the full decoder.
            return null;
        }
    }

    private static RgbaImage Reduce(RgbaImage input,bool reduceX,bool reduceY)
    {
        int w = reduceX ? (input.Width+1)/2 : input.Width;
        int h = reduceY ? (input.Height+1)/2 : input.Height;
        var target = new byte[checked(w*h*4)];
        ReduceInto(input,reduceX,reduceY,target);
        return RgbaImage.TakeOwnership(target,w,h);
    }

    private static void ReduceInto(RgbaImage input,bool reduceX,bool reduceY,Span<byte> target)
    {
        int w = reduceX ? (input.Width+1)/2 : input.Width;
        int h = reduceY ? (input.Height+1)/2 : input.Height;
        var pixels = input.Pixels;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int u = reduceX ? x*2 : x, v = reduceY ? y*2 : y;
            int a = (v*input.Width+u)*4;
            int b = a+(reduceX && u+1 < input.Width ? 4 : 0);
            int c = a+(reduceY && v+1 < input.Height ? 4*input.Width : 0);
            int d = c+(b-a);
            int alpha = pixels[a+3]+pixels[b+3]+pixels[c+3]+pixels[d+3];
            if (alpha == 0) continue;
            int offset = (y*w+x)*4;
            for (int k = 0; k < 3; k++)
                target[offset+k] = (byte)((pixels[a+k]*pixels[a+3]+pixels[b+k]*pixels[b+3]+
                    pixels[c+k]*pixels[c+3]+pixels[d+k]*pixels[d+3]+alpha/2)/alpha);
            target[offset+3] = (byte)((alpha+2)/4);
        }
    }

    internal static int Unmatte(int rgb,int matte,int alpha)
    {
        // The stored sample is foreground * alpha + matte * (1 - alpha).
        int result = 0;
        for (int shift = 0; shift <= 16; shift += 8)
        {
            int value = (rgb >> shift) & 255, back = (matte >> shift) & 255;
            int straight = back+(int)Math.Round((value-back)*255d/alpha);
            result |= Math.Clamp(straight,0,255) << shift;
        }
        return result;
    }

    internal (int Rgb,int Alpha) Sample(double u, double v)
    {
        int width = image.Width, height = image.Height;
        var pixels = image.Pixels;
        if (!Filtered)
        {
            int px = Math.Min(width-1,(int)(u*width)), py = Math.Min(height-1,(int)(v*height));
            int i = (py*width+px)*4;
            return ((pixels[i]<<16) | (pixels[i+1]<<8) | pixels[i+2],pixels[i+3]);
        }
        double x = Math.Clamp(smoothX ? u*width-.5 : (int)(u*width),0,width-1);
        double y = Math.Clamp(smoothY ? v*height-.5 : (int)(v*height),0,height-1);
        int x0 = (int)x, y0 = (int)y;
        int a = (y0*width+x0)*4, b = a+(x0 < width-1 ? 4 : 0);
        int c = a+(y0 < height-1 ? width*4 : 0), d = c+(b-a);
        double tx = x-x0, ty = y-y0;
        // Interpolate premultiplied components to avoid dark transparent edges.
        double wa = (1-tx)*(1-ty)*pixels[a+3], wb = tx*(1-ty)*pixels[b+3];
        double wc = (1-tx)*ty*pixels[c+3], wd = tx*ty*pixels[d+3];
        double alpha = wa+wb+wc+wd;
        if (alpha < .5) return (0,0);
        int rgb = 0;
        for (int i = 0; i < 3; i++)
            rgb = (rgb<<8) | (int)Math.Round((wa*pixels[a+i]+wb*pixels[b+i]+wc*pixels[c+i]+wd*pixels[d+i])/alpha);
        return (rgb,(int)Math.Round(alpha));
    }
}
