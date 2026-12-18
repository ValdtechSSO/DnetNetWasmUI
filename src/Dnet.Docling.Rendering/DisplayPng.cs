namespace Dnet.Docling;

public static partial class DocumentRendering
{
    private static int Extent(double size,double scale)
    {
        double pixels=Math.Ceiling(size*scale);
        if (!(pixels is >=1 and <=1000000)) throw new InvalidDataException("Invalid page size.");
        // A scale computed from a pixel limit can overshoot that limit by one ULP.
        double nearest=Math.Round(size*scale);
        return nearest>=1 && Math.Abs(size*scale-nearest)<1e-9 ? (int)nearest : (int)pixels;
    }

    internal sealed class BandState(int width,int count)
    {
        internal readonly (double Top,double Bottom)[] Bounds=new (double,double)[count];
        internal readonly OutlineRaster.Workspace Main=new(width);
        internal OutlineRaster.Workspace? Clip;
        internal FallbackText? Fonts;
    }

    internal static void WriteDisplayPng(DoclingDocument model,Stream output,double scale,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var page=model.Pages[0];
        int width=Extent(page.Width,scale),height=Extent(page.Height,scale);
        if ((long)width*height>16_777_216 || Math.Max(width,height)>16384)
            throw new InvalidOperationException("Render a smaller region.");

        // Avoid repeated image decodes, group backdrops and rotated column access.
        // Reuse a strip and its clip buffers. For ordinary page sizes keep
        // RGBA storage below the large-object threshold, with a bounded pass count.
        if (page.Rotation!=0 || model.Images.Count!=0 || page.Groups.Count!=0 || width*height<262144)
        {
            var raster=model.RenderPage(1,scale);
            PdfImage.WritePagePng(output,raster.Width,raster.Height,z=>Write(z,raster,0));
            return;
        }

        PdfImage.WritePagePng(output,width,height,z=>
        {
            int rows=Math.Clamp(80*1024/(width*4),(height+23)/24,(height+7)/8);
            var marks=CollectMarks(model,1,page);
            // A quadratic Bézier stays inside the convex hull of its control
            // points. Compute the vertical range once for every filled word.
            var bands=new BandState(width,marks.Count);
            int points=0;
            foreach (var mark in marks)
            {
                if (mark.Word is not { Glyphs.Count: >0, Stroke: null } word) continue;
                double min=double.PositiveInfinity,max=double.NegativeInfinity;
                foreach (var glyph in word.Glyphs)
                {
                    if ((points+=glyph.PointCount)>80000000) throw new InvalidOperationException("Reconstruction work limit.");
                    for (int i=0;i<glyph.PointCount;i++)
                    {
                        double y=glyph.GetPoint(i).Y*scale;
                        min=Math.Min(min,y);
                        max=Math.Max(max,y);
                    }
                }
                if (double.IsFinite(min) && double.IsFinite(max)) bands.Bounds[mark.Index]=(min,max);
            }
            var scratch=new PageScratch(4*1024*1024);
            byte[]? pixels=null;
            for (int first=0;first<height;first+=rows)
            {
                token.ThrowIfCancellationRequested();
                // Overlap the final strip to reuse the same buffer at the bottom.
                int top=Math.Min(first,height-rows);
                var strip=Render(model,1,page,scale,new PageRegion(0,top,width,rows),8,null,pixels,null,scratch,marks,bands);
                pixels=strip.Buffer;
                Write(z,strip,first-top);
            }
        });

        void Write(Stream z,RenderedPage image,int skip)
        {
            int stride=image.Width*4;
            for (int i=skip;i<image.Height;i++)
            {
                token.ThrowIfCancellationRequested();
                z.Write([0]);
                z.Write(image.Pixels.Slice(i*stride,stride));
            }
        }
    }
}
