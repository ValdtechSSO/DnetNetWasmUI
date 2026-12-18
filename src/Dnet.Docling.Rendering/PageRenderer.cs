using Dnet.Image;

namespace Dnet.Docling;

/// <summary>Rasterizes the positioned content of converted pages.</summary>
public static partial class DocumentRendering
{
    internal readonly record struct Mark(DocumentPaint Paint, int Index, DocumentShape? Shape, DocumentWord? Word,
        DocumentBlock? Block, DocumentTransparencyGroup? Group = null);

    /// <summary>Renders a one-based page at the specified pixels per page unit. The optional region
    /// uses pixel coordinates before page rotation. Samples must be 4, 8 or 16.</summary>
    public static RenderedPage RenderPage(this DoclingDocument document, int number, double scale = 1,
        PageRegion? region = null, int samples = 8)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (number < 1 || number > document.Pages.Count) throw new ArgumentOutOfRangeException(nameof(number));
        return Render(document,number,document.Pages[number-1],scale,region,samples,null);
    }

    private static readonly DocumentPaint fallback=new(int.MaxValue,1,"Normal",0);

    private static List<Mark> CollectMarks(DoclingDocument model,int number,DocumentPage page)
    {
        // Avoid repeated copies of the large Mark struct, especially for pages
        // made up of thousands of positioned cells or individual PDF glyphs.
        int capacity = page.Groups.Count*2+page.Shapes.Count+page.ArtifactWords.Count+
            page.ArtifactPictures.Count+page.MaskWords.Count+page.MaskPictures.Count;
        foreach (var block in model.Blocks)
            if (block.PageNumber == number && block.Box != null)
                capacity = checked(capacity+(block.ImageIndex == null ? Math.Max(1,block.Words.Count) : 1));
        var marks = new List<Mark>(capacity);
        foreach (var group in page.Groups)
        {
            marks.Add(new(group.Paint, marks.Count, null, null, null, group));
            marks.Add(new(group.Paint with { Order = group.EndOrder }, marks.Count, null, null, null, group));
        }
        foreach (var shape in page.Shapes)
            marks.Add(new(shape.Paint ?? fallback, marks.Count, shape, null, null));
        foreach (var word in page.ArtifactWords)
            marks.Add(new(word.Paint ?? fallback, marks.Count, null, word, null));
        foreach (var picture in page.ArtifactPictures)
            marks.Add(new(picture.Paint ?? fallback, marks.Count, null, null, picture));
        foreach (var word in page.MaskWords)
            marks.Add(new(word.Paint ?? fallback, marks.Count, null, word, null));
        foreach (var picture in page.MaskPictures)
            marks.Add(new(picture.Paint ?? fallback, marks.Count, null, null, picture));
        foreach (var block in model.Blocks)
        {
            if (block.PageNumber != number || block.Box == null || block.DrawnChart) continue;
            if (block.ImageIndex != null || block.Words.Count == 0)
                marks.Add(new(block.Paint ?? fallback, marks.Count, null, null, block));
            else foreach (var word in block.Words)
                marks.Add(new(word.Paint ?? fallback, marks.Count, null, word, null));
        }
        for (int i = 1; i < marks.Count; i++)
        {
            if (marks[i-1].Paint.Order <= marks[i].Paint.Order) continue;
            marks.Sort(static (a,b) => a.Paint.Order == b.Paint.Order
                ? a.Index.CompareTo(b.Index) : a.Paint.Order.CompareTo(b.Paint.Order));
            break;
        }
        return marks;
    }

    internal static RenderedPage Render(DoclingDocument model, int number, DocumentPage page, double scale,
        PageRegion? region, int sampling, Dictionary<int,IReadOnlyList<DocumentGlyph>>? alternate,byte[]? reusable = null,
        PageRenderCache? recycleFrom = null,PageScratch? pool = null,List<Mark>? prepared=null,
        BandState? bands=null,Action? rejectedImage=null)
    {
        if (sampling is not (4 or 8 or 16)) throw new ArgumentOutOfRangeException("samples");
        if (!(scale > 0) || !double.IsFinite(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        int fullWidth=Extent(page.Width,scale),fullHeight=Extent(page.Height,scale);
        var area = region ?? new PageRegion(0,0,fullWidth,fullHeight);
        var (ox,oy,width,height) = area;
        if (ox < 0 || oy < 0 || width < 1 || height < 1 || ox > fullWidth-width || oy > fullHeight-height)
            throw new ArgumentOutOfRangeException(nameof(region));
        if ((long)width*height > 16_777_216 || Math.Max(width,height) > 16384)
            throw new InvalidOperationException("Render a smaller region.");
        FallbackText? substitute = bands?.Fonts;
        // Reuse a decoded source for repeated placements. Filtering depends
        // on the placement and is applied separately for each footprint.
        Dictionary<DocumentImage,RgbaImage>? decoded = null;
        int decodeCacheBytes = 8*1024*1024;
        OutlineRaster? turned = null;
        int length = width * height * 4;
        if (recycleFrom != null) reusable = recycleFrom.MakeRoom(length) ?? reusable;
        // Without a cache, layers released by one group still serve the next group of this page.
        pool ??= new PageScratch(64*1024*1024);
        var bytes = reusable?.Length == length ? reusable : new byte[length];
        Array.Fill(bytes, (byte)255);
        long work = Math.Max(width,height) > 1800 ? 220000000 : 80000000;
        var marks=prepared ?? CollectMarks(model,number,page);
        bool singlePlacement=model.Images.Count>0 && marks.Count(m=>m.Block?.ImageIndex!=null)==1;
        var lastUse = new Dictionary<int, int>();
        if (page.Groups.Count != 0)
            foreach (var mark in marks)
                if (mark.Paint.SoftMask > 0) lastUse[mark.Paint.SoftMask] = mark.Index;
        var softMasks = new Dictionary<int, byte[]>();
        byte[]? softMask = null;
        int maskDepth = 0;
        byte[]? mask = null, scratch = null, clipTarget = null;
        // Soft masks and shapes stay readable for the mark that retires them.
        byte[]? retiredMask = null, retiredShape = null;
        OutlineRaster? clipper = null;
        StrokeRaster? stroke = null;
        bool pendingStroke = false, vectorStroke = false;
        int activeClip = 0;
        bool masked = false;
        List<RectangularClip>? rectangles=null;
        var layers = new List<(DocumentTransparencyGroup Group, byte[] Backdrop, byte[]? ParentShape)>();
        byte[]? spare = null, footprint = null;
        long layerBytes = 0;
        bool knockout = false;
        var paint = fallback;
        DocumentShape? gradient = null;
        var raster = new OutlineRaster(width, height, scale, Spend, Blend,ox,oy,sampling,bands?.Main);
        var vectors = new PdfStrokeRaster(raster,scale);
        void FinishStroke()
        {
            if (vectorStroke) vectors.Finish();
            else stroke!.Finish();
            pendingStroke = false;
        }
        int outlinedWords = 0, positionedWords = 0;
        foreach (var mark in marks)
        {
            if (pendingStroke && (mark.Paint.Order != paint.Order || mark.Shape is not { Filled: false, Paint: not null } ||
                (mark.Shape.Stroke != null) != vectorStroke)) FinishStroke();
            if (bands!=null)
            {
                var range=bands.Bounds[mark.Index];
                if (range!=default && (range.Bottom<oy || range.Top>oy+height)) continue;
            }
            paint = mark.Paint;
            softMask = null;
            if (paint.SoftMask > 0)
            {
                if (!softMasks.TryGetValue(paint.SoftMask, out softMask)) throw new InvalidDataException("Missing soft mask.");
                if (lastUse[paint.SoftMask] == mark.Index)
                {
                    softMasks.Remove(paint.SoftMask);
                    layerBytes -= softMask.Length;
                    pool.Return(retiredMask);
                    retiredMask = softMask;
                }
            }
            if (mark.Group is { } group)
            {
                if (paint.Order != group.EndOrder)
                {
                    // A descendant of a knockout group must pass up geometric
                    // coverage separately from its accumulated opacity.
                    if (group.MaskMode != null) maskDepth++;
                    bool trackShape = group.MaskMode == null && (knockout || footprint != null);
                    layerBytes += bytes.Length + (trackShape ? width*height : 0);
                    if (layers.Count >= 16 || layerBytes > 64*1024*1024)
                        throw new InvalidOperationException("Transparency group memory limit.");
                    Spend(width*height);
                    layers.Add((group,bytes,footprint));
                    footprint = trackShape ? pool.Rent(width*height,clear:true) : null;
                    knockout = group.Knockout;
                    if (spare != null) Array.Clear(spare);
                    bytes = spare ?? pool.Rent(bytes.Length,clear:true);
                    spare = null;
                }
                else
                {
                    if (layers.Count == 0 || layers[^1].Group != group) throw new InvalidDataException("Invalid group order.");
                    pool.Return(spare);
                    spare = bytes;
                    pool.Return(retiredShape);
                    var sourceShape = retiredShape = footprint;
                    layerBytes -= bytes.Length + (footprint?.Length ?? 0);
                    bytes = layers[^1].Backdrop;
                    footprint = layers[^1].ParentShape;
                    layers.RemoveAt(layers.Count-1);
                    knockout = layers.Count > 0 && layers[^1].Group.Knockout;
                    if (group.MaskMode != null)
                    {
                        maskDepth--;
                        if (lastUse.ContainsKey(group.Paint.Order))
                        {
                            Spend(width*height);
                            var samples = pool.Rent(width*height,clear:false);
                            layerBytes += samples.Length;
                            int rgb = group.BackdropRgb;
                            int back = Luminance(rgb >> 16, (rgb >> 8) & 255, rgb & 255);
                            bool luminosity = group.MaskMode == "Luminosity";
                            var transfer = group.MaskTransfer.Span;
                            for (int i = 0; i < samples.Length; i++)
                            {
                                int at = i*4, alpha = spare[at+3];
                                int level = luminosity ? Luminance(spare[at], spare[at+1], spare[at+2]) : 255;
                                int sample = luminosity ? (level*alpha + back*(255-alpha) + 127)/255 : alpha;
                                samples[i] = transfer.IsEmpty ? (byte)sample : transfer[sample];
                            }
                            softMasks.Add(group.Paint.Order, samples);
                        }
                        continue;
                    }
                    if (paint.Opacity == 0 && sourceShape == null) continue;
                    if (paint.Clip != activeClip) SelectClip(paint.Clip);
                    Spend(width*height);
                    for (int i = 0; i < spare.Length; i += 4)
                        if (spare[i+3] != 0 || sourceShape?[i/4] > 0)
                            Composite(i, (spare[i]<<16) | (spare[i+1]<<8) | spare[i+2], spare[i+3], sourceShape?[i/4] ?? spare[i+3]);
                }
                continue;
            }
            if (mark.Word?.RenderingMode is 3 or 7) continue;
            if (paint.Opacity == 0 && !knockout && footprint == null && mark.Word?.Stroke is not { Opacity: > 0 }) continue;
            if (paint.Clip != activeClip) SelectClip(paint.Clip);
            if (mark.Shape is { } shape)
            {
                // Initial paper is opaque white. Clipping and opacity cannot
                // change white-on-white in normal blend mode.
                if (mark.Index==0 && marks[0].Index==mark.Index && page.Groups.Count==0 &&
                    shape.Filled && shape.Rgb==0xffffff && !shape.HasGradient && paint.BlendMode=="Normal")
                    continue;
                gradient = shape.HasGradient ? shape : null;
                if (shape.Path is { } path)
                {
                    if (!masked && gradient == null && softMask == null && footprint == null &&
                        paint.Opacity == 1 && paint.BlendMode == "Normal" && CoversRaster(path))
                    {
                        Spend(width*height);
                        // The page background can cover millions of fully opaque pixels.
                        uint rgba = 0xff000000u | ((uint)(shape.Rgb & 255) << 16) |
                            (uint)(shape.Rgb & 0xff00) | ((uint)(shape.Rgb >> 16) & 255);
                        if (!BitConverter.IsLittleEndian) rgba = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(rgba);
                        System.Runtime.InteropServices.MemoryMarshal.Cast<byte,uint>(bytes.AsSpan()).Fill(rgba);
                    }
                    else raster.Draw(path,shape.Rgb);
                }
                else if (shape.Filled) Rectangle(shape);
                else if (shape.Stroke is { } geometry)
                {
                    if (!pendingStroke) vectors.Begin(geometry,shape.Rgb);
                    vectors.Segment(shape);
                    pendingStroke = vectorStroke = true;
                }
                else
                {
                    vectorStroke = false;
                    stroke ??= new StrokeRaster(width,height,scale,Spend,Blend,ox,oy,pool.Rent(width*height,clear:true));
                    if (!pendingStroke) stroke.Begin(shape.StrokeWidth,shape.Rgb);
                    stroke.Line(shape.X1,shape.Y1,shape.X2,shape.Y2);
                    pendingStroke = true;
                }
                gradient = null;
            }
            else if (mark.Word is { } word)
            {
                if (maskDepth == 0) positionedWords++;
                var glyphs = alternate != null && alternate.TryGetValue(paint.Order, out var updated) ? updated : word.Glyphs;
                if (glyphs.Count == 0 && word.VerticalCells.Count != 0)
                {
                    foreach (var cell in word.VerticalCells)
                    {
                        var (a,b,c,d,e,f) = cell.Transform;
                        var bounds = new DocumentBox(e+Math.Min(0,a)+Math.Min(0,c),f+Math.Min(0,b)+Math.Min(0,d),
                            e+Math.Max(0,a)+Math.Max(0,c),f+Math.Max(0,b)+Math.Max(0,d));
                        Draw(cell.Text,bounds,word.Style,cell.Transform);
                    }
                }
                else if (glyphs.Count == 0) Draw(word.Text, word.Box, word.Style, word.TextTransform);
                else
                {
                    foreach (var glyph in glyphs)
                    {
                        if (word.RenderingMode is not (1 or 5))
                            raster.Draw(glyph);
                        if (word.Stroke is not { } pen) continue;
                        stroke ??= new StrokeRaster(width,height,scale,Spend,Blend,ox,oy,pool.Rent(width*height,clear:true));
                        stroke.Begin(pen.Width,pen.Rgb);
                        glyph.Trace(stroke.Line,1/(16*scale));
                        paint = mark.Paint with { Opacity = pen.Opacity };
                        stroke.Finish();
                        paint = mark.Paint;
                    }
                    if (maskDepth == 0) outlinedWords++;
                }
            }
            else if (mark.Block is { Box: { } box } block)
            {
                if (block.ImageIndex is int index) Picture(block, box, model.Images[index]);
                else Draw(block.Text, box, null);
            }
        }
        if (pendingStroke) FinishStroke();
        // The output and the backdrops of unfinished groups stay out of the pool.
        pool.Return(mask);
        pool.Return(scratch);
        pool.Return(spare);
        pool.Return(retiredMask);
        pool.Return(retiredShape);
        pool.Return(stroke?.Coverage);
        foreach (var unused in softMasks.Values) pool.Return(unused);
        pool.EndRender();
        if (bands!=null) bands.Fonts=substitute;
        return new(bytes,page.Rotation,area,outlinedWords,positionedWords);

        static int Luminance(int r, int g, int b) => (30*r + 59*g + 11*b + 50)/100;

        void Rectangle(DocumentShape s)
        {
            double left = Math.Clamp(Math.Min(s.X1,s.X2)*scale-ox,0,width);
            double right = Math.Clamp(Math.Max(s.X1,s.X2)*scale-ox,0,width);
            double top = Math.Clamp(Math.Min(s.Y1,s.Y2)*scale-oy,0,height);
            double bottom = Math.Clamp(Math.Max(s.Y1,s.Y2)*scale-oy,0,height);
            int end = (int)Math.Ceiling(right);
            Spend(1+(end-(int)left)*((int)Math.Ceiling(bottom)-(int)top));
            for (int y = (int)top; y < bottom; y++)
            {
                double h = Math.Min(y+1,bottom)-Math.Max(y,top);
                for (int x = (int)left; x < end; x++)
                {
                    double w = Math.Min(x+1,right)-Math.Max(x,left);
                    Blend((y*width+x)*4,s.Rgb,(int)Math.Round(255*h*w));
                }
            }
        }

        // Match OutlineRaster's horizontal integration and vertical sample
        // centers exactly. A fractional side or partial row needs the normal path.
        bool CoversRaster(DocumentPath path)
        {
            if (path.Segments.Count != 4) return false;
            int left = 0, right = 0;
            foreach (var (x1,y1,x2,y2) in path.Segments)
            {
                double x = x1*scale-ox, top = y1*scale-oy, bottom = y2*scale-oy;
                if (!double.IsFinite(x) || !double.IsFinite(x2*scale-ox) ||
                    !double.IsFinite(top) || !double.IsFinite(bottom)) return false;
                if (top == bottom) continue;
                if (x1 != x2 || Math.Min(top,bottom) > 1d/sampling ||
                    Math.Max(top,bottom) <= height-1d/sampling) return false;
                int sign = top > bottom ? 1 : -1;
                if (x <= 0 && left == 0) left = sign;
                else if (x >= width && right == 0) right = sign;
                else return false;
            }
            return left != 0 && left == -right;
        }

        void SelectClip(int id)
        {
            activeClip = id;
            masked = false;
            rectangles?.Clear();
            if (id == 0) return;
            if (id < 1 || id > page.Clips.Count) throw new InvalidDataException("Invalid clipping region.");
            if (page.Clips[id-1] is { Parent: 0 } single && CoversRaster(single.Path)) return;
            masked = true;
            // Form widgets commonly install a small rectangular clip for
            // each field. Never clear a page-size mask for every such widget.
            int parent=id;
            while (parent!=0)
            {
                if (parent<1 || parent>page.Clips.Count || rectangles?.Count>=32)
                    throw new InvalidDataException("Invalid clipping region.");
                var clip=page.Clips[parent-1];
                if (!RectangularClip.TryCreate(clip.Path,scale,ox,oy,out var rect)) break;
                (rectangles??=[]).Add(rect);
                parent=clip.Parent;
            }
            if (parent==0) return;
            rectangles?.Clear();
            mask ??= pool.Rent(width*height,clear:false);
            var target = clipTarget = mask;
            clipper ??= new OutlineRaster(width, height, scale, Spend, (at, _, alpha) => clipTarget![at / 4] = (byte)alpha,
                ox,oy,sampling,bands==null ? null : bands.Clip ??= new(width));
            int depth = 0;
            while (id != 0)
            {
                if (++depth > 32 || id < 1 || id > page.Clips.Count) throw new InvalidDataException("Invalid clipping region.");
                var clip = page.Clips[id-1];
                Spend(mask.Length);
                if (depth > 1) target = clipTarget = scratch ??= pool.Rent(width*height,clear:false);
                Array.Clear(target);
                clipper.Draw(clip.Path, 0);
                if (depth > 1)
                    for (int i = 0; i < mask.Length; i++) mask[i] = (byte)((mask[i] * target[i] + 127) / 255);
                id = clip.Parent;
            }
        }

        void Picture(DocumentBlock block, DocumentBox box, DocumentImage resource)
        {
            int x = (int)Math.Clamp(Math.Floor(box.Left*scale)-ox,0,width), y = (int)Math.Clamp(Math.Floor(box.Top*scale)-oy,0,height);
            int w = (int)Math.Clamp(Math.Ceiling(box.Right*scale)-ox,0,width)-x;
            int h = (int)Math.Clamp(Math.Ceiling(box.Bottom*scale)-oy,0,height)-y;
            if (w <= 0 || h <= 0) return;
            var (a,b,c,d,e,f) = block.ImageTransform ?? (box.Right-box.Left,0d,0d,box.Bottom-box.Top,box.Left,box.Top);
            double det = a*d-b*c;
            if (det == 0 || !double.IsFinite(det)) return;
            double ux = d/(det*scale), uy = -c/(det*scale), vx = -b/(det*scale), vy = a/(det*scale);
            double du = .5*(Math.Abs(ux)+Math.Abs(uy)), dv = .5*(Math.Abs(vx)+Math.Abs(vy));
            if (!double.IsFinite(du+dv)) return;
            Spend(w*h);
            try
            {
                ImageRaster Decode(DocumentImage source)
                {
                    if (decoded == null || !decoded.TryGetValue(source,out var original))
                    {
                        var raster = source.MediaType is "image/jp2" or "image/j2c"
                            ? source.DecodeJpeg2000() ?? throw new InvalidDataException() : source;
                        // Feed the codecs binary input. PNG may compact IDAT chunks
                        // in place, so it must have a private encoded buffer.
                        if (raster.Bytes.Span.StartsWith((ReadOnlySpan<byte>)[255,216]))
                        {
                            double dx=Math.Sqrt(ux*ux+uy*uy),dy=Math.Sqrt(vx*vx+vy*vy);
                            if (raster.Bytes.Length>=65536 && singlePlacement &&
                                ImageRaster.TryReduceJpeg(raster.Bytes,dx,dy,Spend) is { } reduced)
                                return new(reduced,true,dx,dy,Spend);
                            original=new JpegDecoder(raster.Bytes.ToArray()).Decode();
                        }
                        else if (raster.Bytes.Span.StartsWith("RIFF"u8))
                            original=new WebPDecoder(raster.Bytes.ToArray()).Decode();
                        else if (raster.Bytes.Span.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10]))
                            original=PngDecoder.Decode(raster.Bytes.ToArray());
                        else throw new NotSupportedException("Unsupported image format.");
                        if (original.Pixels.Length <= decodeCacheBytes && (decoded?.Count ?? 0) < 128)
                        {
                            (decoded ??= []).Add(source,original);
                            decodeCacheBytes -= original.Pixels.Length;
                        }
                    }
                    return new(original,source.Interpolate,
                        Math.Sqrt(ux*ux+uy*uy),Math.Sqrt(vx*vx+vy*vy),Spend);
                }
                var image = Decode(resource);
                ImageRaster? opacity = resource.SoftMask == null ? null : Decode(resource.SoftMask);
                if (image.Filtered) Spend(3*w*h);
                if (opacity is { } maskRaster) Spend((maskRaster.Filtered ? 4 : 1)*w*h);
                // Older extended JSON used image-local paths without a page clip index.
                byte[]? legacy = null;
                if (activeClip == 0 && block.ImageClips.Count != 0)
                {
                    legacy = new byte[w*h];
                    Array.Fill(legacy, (byte)255);
                    var part = new byte[w*h];
                    var clipper = new OutlineRaster(w, h, scale, Spend, (at, _, alpha) => part[at / 4] = (byte)alpha,ox,oy,sampling);
                    foreach (var clip in block.ImageClips)
                    {
                        Spend(part.Length);
                        Array.Clear(part);
                        clipper.Draw(clip, 0, x, y);
                        for (int i = 0; i < part.Length; i++) legacy[i] = (byte)((legacy[i]*part[i]+127)/255);
                    }
                }
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                    {
                        double dx = x+i+ox+.5-e*scale, dy = y+j+oy+.5-f*scale;
                        double u = dx*ux+dy*uy, v = dx*vx+dy*vy;
                        if (!double.IsFinite(u+v) || u <= -du || v <= -dv || u >= 1+du || v >= 1+dv) continue;
                        int coverage = legacy?[j*w+i] ?? 255;
                        if (u < du || v < dv || u > 1-du || v > 1-dv)
                        {
                            int inside = 0;
                            Spend(16);
                            for (int yy = -3; yy <= 3; yy += 2)
                                for (int xx = -3; xx <= 3; xx += 2)
                                {
                                    double su = u+(ux*xx+uy*yy)/8, sv = v+(vx*xx+vy*yy)/8;
                                    if (su is >= 0 and < 1 && sv is >= 0 and < 1) inside++;
                                }
                            coverage = (coverage*inside+8)/16;
                            if (coverage == 0) continue;
                            u = Math.Clamp(u,0,1);
                            v = Math.Clamp(v,0,1);
                        }
                        var (rgb,alpha) = image.Sample(u,v);
                        if (opacity is { } samples)
                        {
                            int gray = samples.Sample(u,v).Rgb & 255;
                            if (resource.InvertMask) gray = 255-gray;
                            if (resource.MatteRgb is int matte && gray is > 0 and < 255)
                                rgb = ImageRaster.Unmatte(rgb,matte,gray);
                            alpha = (alpha*gray+127)/255;
                        }
                        Composite(((y+j)*width+x+i)*4,rgb,(alpha*coverage+127)/255,coverage);
                    }
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or ArgumentException) { rejectedImage?.Invoke(); }
        }

        void Spend(int n)
        {
            if ((work -= n) < 0) throw new InvalidOperationException("Reconstruction work limit.");
        }

        void Blend(int at, int rgb, int alpha)
        {
            if (gradient != null)
            {
                int pixel = at/4;
                if (gradient.Gradient!.Sample((pixel%width+ox+.5)/scale,(pixel/width+oy+.5)/scale,out double opacity) is not int sample) return;
                Composite(at,sample,(int)Math.Round(alpha*opacity,MidpointRounding.AwayFromZero),alpha);
                return;
            }
            Composite(at, rgb, alpha, alpha);
        }

        void Composite(int at, int rgb, int alpha, int coverage)
        {
            if (masked)
            {
                int amount;
                if (rectangles is { Count:>0 })
                {
                    int x=at/4%width,y=at/4/width;
                    Spend(rectangles.Count);
                    amount=255;
                    foreach (var rect in rectangles)
                    {
                        amount=(amount*rect.Coverage(x,y,sampling/2)+127)/255;
                        if (amount==0) return;
                    }
                }
                else amount=mask![at/4];
                coverage = (coverage * amount + 127) / 255;
                alpha = (alpha * amount + 127) / 255;
            }
            if (coverage == 0) return;
            // Normal paint over an opaque page cannot change destination alpha.
            // Dividing the premultiplied expression by 255 gives this exact rounding.
            if (layers.Count==0 && softMask==null && paint.Opacity==1 && paint.BlendMode=="Normal")
            {
                int backAlpha=255-alpha;
                bytes[at]=(byte)(((rgb>>16&255)*alpha+bytes[at]*backAlpha+127)/255);
                bytes[at+1]=(byte)(((rgb>>8&255)*alpha+bytes[at+1]*backAlpha+127)/255);
                bytes[at+2]=(byte)(((rgb&255)*alpha+bytes[at+2]*backAlpha+127)/255);
                return;
            }
            // AIS changes the shape removed from earlier siblings, not the
            // source alpha. Preserve that distinction through nested groups.
            if (paint.AlphaIsShape && (knockout || footprint!=null))
            {
                coverage=(int)Math.Round(coverage*paint.Opacity,MidpointRounding.AwayFromZero);
                if (softMask!=null) coverage=(coverage*softMask[at/4]+127)/255;
                if (coverage==0) return;
            }
            if (footprint != null)
                footprint[at/4] = (byte)(coverage + (footprint[at/4]*(255-coverage)+127)/255);
            alpha = (int)Math.Round(alpha * paint.Opacity, MidpointRounding.AwayFromZero);
            if (softMask != null) alpha = (alpha*softMask[at/4]+127)/255;
            if (alpha == 0 && !knockout) return;
            if (alpha == 255 && paint.BlendMode == "Normal")
            {
                bytes[at] = (byte)(rgb >> 16);
                bytes[at+1] = (byte)(rgb >> 8);
                bytes[at+2] = (byte)rgb;
                bytes[at+3] = 255;
                return;
            }
            int oldAlpha = bytes[at+3];
            int retained = oldAlpha*(255-(knockout ? coverage : alpha));
            int combined = alpha*255 + retained;
            if (combined == 0) { bytes[at+3] = 0; return; }
            if (paint.BlendMode != "Normal")
            {
                // Non-isolated groups see their parent backdrops for blending but
                // store only the new marks until the group is composited.
                int cover = knockout ? 0 : oldAlpha;
                int r = cover * bytes[at], g = cover * bytes[at+1], b = cover * bytes[at+2];
                for (int j = layers.Count-1; j >= 0 && cover < 255 && !layers[j].Group.Isolated; j--)
                {
                    var parent = layers[j].Backdrop;
                    if (j > 0 && layers[j-1].Group.Knockout) continue;
                    int weight = ((255-cover) * parent[at+3] + 127)/255;
                    r += parent[at] * weight;
                    g += parent[at+1] * weight;
                    b += parent[at+2] * weight;
                    cover += weight;
                }
                if (cover != 0)
                    rgb = PdfBlend.Source(paint.BlendMode,rgb,cover,(r+cover/2)/cover,(g+cover/2)/cover,(b+cover/2)/cover);
            }
            for (int c = 0; c < 3; c++)
            {
                int color = (rgb >> (16 - 8*c)) & 255, back = bytes[at+c];
                bytes[at+c] = (byte)((color*alpha*255 + back*retained + combined/2) / combined);
            }
            bytes[at+3] = (byte)((combined+127)/255);
        }

        void Draw(string value,DocumentBox box,DocumentTextStyle? style,DocumentTextTransform? placement = null)
        {
            if (value.Length == 0) return;
            Spend(value.Length);
            var matrix = placement ?? new DocumentTextTransform(box.Right-box.Left,0,0,box.Bottom-box.Top,box.Left,box.Top);
            substitute ??= new FallbackText();
            var target = raster;
            if (Math.Abs(matrix.B) > Math.Abs(matrix.A))
            {
                // Integrate along the baseline for steep text too. A right-angle
                // rotation should rotate the antialias coverage with the letters.
                turned ??= new OutlineRaster(height,width,scale,Spend,(at,rgb,alpha) =>
                {
                    int pixel = at/4;
                    Blend(((height-1-pixel%height)*width+pixel/height)*4,rgb,alpha);
                },-oy-height,ox,sampling);
                target = turned;
                matrix = new(-matrix.B,matrix.A,-matrix.D,matrix.C,-matrix.F,matrix.E);
            }
            substitute.Draw(target,value,matrix,style);
        }
    }
}
