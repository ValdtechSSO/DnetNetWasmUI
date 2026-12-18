using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

public sealed partial class PdfPreview
{
    /// <summary>Recovered reading order, logical text, tables, word cells and source styles. Page numbers
    /// start at one. Use zero-based indices into this list and each block's Words for fixed edits.</summary>
    public IReadOnlyList<DocumentBlock> LayoutBlocks => model.Blocks;

    /// <summary>Recreates positioned words with embedded static TrueType faces. Replacement text fits the
    /// original word cell. Non-text artwork and artifacts are rendered underneath. Review overlapping
    /// content, glyph substitutions and reading order. Forms and signatures do not survive reconstruction.</summary>
    public PdfDocument RebuildLayout(byte[] regular,byte[]? bold=null,
        IReadOnlyDictionary<(int Block,int Word),string>? replacements=null,double backgroundScale=1,
        CancellationToken cancellation=default)
        => Rebuild(regular,bold,replacements,backgroundScale,cancellation,false);

    /// <summary>Rebuilds unchanged words with their original embedded static TrueType subsets, glyph IDs,
    /// positions and advances when available. Supply fallback faces for edits and unsupported fonts.
    /// Use only with trusted files whose fonts may be redistributed. Whole font streams can survive edits.</summary>
    public PdfDocument RebuildWithSourceFonts(byte[] regular,byte[]? bold=null,
        IReadOnlyDictionary<(int Block,int Word),string>? replacements=null,double backgroundScale=1,
        CancellationToken cancellation=default)
        => Rebuild(regular,bold,replacements,backgroundScale,cancellation,true);

    /// <summary>Reconstructs native marks in paint order, including vector paths, transparency groups,
    /// masks, images and positioned text. Use trusted input with permission to reuse embedded fonts.
    /// The reader may approximate curves or omit unsupported marks. Interactivity is discarded.</summary>
    public PdfDocument RebuildComposition(byte[] regular,byte[]? bold=null,
        IReadOnlyDictionary<(int Block,int Word),string>? replacements=null,CancellationToken cancellation=default)
    {
        ValidateWords(replacements,cancellation);
        var result=new PdfDocument();
        new PdfDocument.RecoveredText(result,regular,bold,true).Compose(model,replacements,Decode,cancellation);
        return result;
    }

    private static (int Width,int Height,byte[] Samples) Decode(DocumentImage image,int limit)
    {
        if (image.MediaType is "image/jp2" or "image/j2c")
            image=image.DecodeJpeg2000() ?? throw new InvalidDataException("Unsupported JPEG 2000.");
        var pixels=Dnet.Image.ImageDocument.Load(image.Bytes.Span,
            new Dnet.Image.ImageDecodeLimits { MaxPixels=limit,MaxFrames=1 })[0].Image;
        return (pixels.Width,pixels.Height,pixels.Pixels.ToArray());
    }

    private static (int Width,int Height,byte[] Rgb) FlowPixels(DocumentImage image,ref int budget)
    {
        if (image.MatteRgb!=null || budget<=0) throw new NotSupportedException("Unsupported matte or pixel budget.");
        var (w,h,rgba)=Decode(image,budget);
        if ((budget-=w*h)<0) throw new InvalidDataException();
        var rgb=new byte[3*w*h];
        var mask=image.SoftMask==null ? default : Decode(image.SoftMask,budget);
        if ((budget-=mask.Width*mask.Height)<0) throw new InvalidDataException();
        for (int i=0;i<w*h;i++)
        {
            int alpha=rgba[4*i+3];
            if (mask.Samples!=null)
            {
                int x=(int)((long)(i%w)*mask.Width/w),y=(int)((long)(i/w)*mask.Height/h);
                int value=mask.Samples[4*(y*mask.Width+x)];
                alpha=(alpha*(image.InvertMask ? 255-value : value)+127)/255;
            }
            for (int c=0;c<3;c++)
                rgb[3*i+c]=(byte)((rgba[4*i+c]*alpha+255*(255-alpha)+127)/255);
        }
        return (w,h,rgb);
    }

    private PdfDocument Rebuild(byte[] regular,byte[]? bold,IReadOnlyDictionary<(int Block,int Word),string>? replacements,
        double backgroundScale,CancellationToken cancellation,bool sourceFonts)
    {
        ValidateWords(replacements,cancellation);
        if (!(backgroundScale>=.25 && backgroundScale<=8)) throw new ArgumentOutOfRangeException(nameof(backgroundScale));
        var result=new PdfDocument();
        var painter=new PdfDocument.RecoveredText(result,regular,bold,sourceFonts);
        var graphics=PdfDocument.Underlay(model);
        var pictures=graphics.Blocks.Select(b=>b.PageNumber).ToHashSet();
        var blocks=model.Blocks.Select((block,i)=>(block,i)).ToLookup(pair=>pair.block.PageNumber);
        for (int index=0;index<PageCount;index++)
        {
            cancellation.ThrowIfCancellationRequested();
            var page=model.Pages[index];
            var surface=graphics.Pages[index];
            if (surface.Shapes.Count>0 || surface.ArtifactWords.Count>0 || surface.ArtifactPictures.Count>0 ||
                pictures.Contains(index+1))
                AddRaster(result,graphics.RenderPage(index+1,backgroundScale),index,[],unrotated:true);
            else result.AddPage(page.Width,page.Height);
            painter.BeginPage(index,page);
            foreach (var (block,i) in blocks[index+1])
                for (int j=0;j<block.Words.Count;j++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var word=block.Words[j];
                    string text=replacements!=null && replacements.TryGetValue((i,j),out var update) ? update : word.Text;
                    painter.Word(block,word,text);
                }
            painter.Flush();
            if (page.Rotation!=0) result.RotatePage(index,page.Rotation);
        }
        painter.Finish();
        return result;
    }

    private void ValidateWords(IReadOnlyDictionary<(int Block,int Word),string>? replacements,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (replacements!=null)
            foreach (var (position,value) in replacements)
                if ((uint)position.Block>=model.Blocks.Count || (uint)position.Word>=model.Blocks[position.Block].Words.Count ||
                    value==null) throw new ArgumentException("Unknown word or null replacement.",nameof(replacements));
        if (model.Blocks.Any(b=>b.Kind!=BlockKind.Picture && b.Text.Length!=0 &&
            (b.PageNumber is not int p || p<1 || p>PageCount || b.Words.Count==0)))
            throw new NotSupportedException("Unpositioned text requires logical reflow.");
    }

    /// <summary>Infers paragraphs from reading-order blocks and paginates them in a new layout. Tables
    /// become text and pictures are omitted by default. RecoverGraphics retains supported grids and rasters. Replacement
    /// keys are zero-based LayoutBlocks indices. Supply a second face for headings and bold text.</summary>
    public PdfDocument ReflowLayout(byte[] regular,byte[]? bold=null,PdfFlowOptions? options=null,
        IReadOnlyDictionary<int,string>? replacements=null)
        => FlowBlocks(regular,bold,options,replacements,null);

    /// <summary>Reflows recovered paragraphs, tables and pictures as a new document.
    /// Edits use zero-based LayoutBlocks and cell coordinates. Small images beside text
    /// float on either or both sides regardless of paint order. Unmatched images stay
    /// in reading order. Forms, vector decorations and signatures are not copied.</summary>
    public PdfDocument ReflowEditedLayout(byte[] regular,PdfFlowOptions options,
        IReadOnlyDictionary<int,string>? paragraphs=null,
        IReadOnlyDictionary<(int Block,int Row,int Column),string>? cells=null,byte[]? bold=null)
    {
        ArgumentNullException.ThrowIfNull(options);
        return FlowBlocks(regular,bold,options with {RecoverGraphics=true},paragraphs,
            cells ?? new Dictionary<(int,int,int),string>());
    }

    private PdfDocument FlowBlocks(byte[] regular,byte[]? bold,PdfFlowOptions? options,
        IReadOnlyDictionary<int,string>? replacements,IReadOnlyDictionary<(int Block,int Row,int Column),string>? cells)
    {
        static bool Include(DocumentBlock b) => b.Kind is not (BlockKind.Picture or BlockKind.Header or BlockKind.Footer);
        if (replacements!=null)
            foreach (var (i,value) in replacements)
                if ((uint)i>=model.Blocks.Count || !Include(model.Blocks[i]) || value==null ||
                    cells!=null && model.Blocks[i].Kind==BlockKind.Table)
                    throw new ArgumentException("Unknown block or null replacement.",nameof(replacements));

        var paragraphs=new List<PdfParagraph>();
        List<PdfTextRun> runs=[];
        DocumentBlock? previous=null;
        bool heading=false,pageBreak=false;
        int? lastPage=null;
        int budget=500000,pixels=16_777_216;
        var anchors=new Dictionary<int,List<int>>();
        var anchored=new HashSet<int>();
        var tables=new Dictionary<int,string[][]>();
        double columnWidth=options==null ? 0 : (options.Width-options.Margin*2-(options.Columns-1)*options.Gutter)/options.Columns;
        if (cells!=null)
        {
            foreach (var ((block,row,col),value) in cells)
            {
                if ((uint)block>=model.Blocks.Count || model.Blocks[block].Kind!=BlockKind.Table || value==null)
                    throw new ArgumentException("Expected a recovered table and a cell value.",nameof(cells));
                var rows=model.Blocks[block].Rows;
                if ((uint)row>=rows.Count || (uint)col>=rows[row].Count || (budget-=value.Length+1)<0)
                    throw new ArgumentException("Invalid cell or text limit.",nameof(cells));
                if (!tables.TryGetValue(block,out var copy))
                    tables[block]=copy=rows.Select(r=>r.ToArray()).ToArray();
                copy[row][col]=value;
            }
            // Bound geometric matching even for dense pages with many small images.
            var byPage=model.Blocks.Select((b,i)=>(b,i)).Where(x=>x.b.Kind==BlockKind.Paragraph && x.b.Box!=null)
                .ToLookup(x=>x.b.PageNumber);
            int work=1_000_000;
            for (int i=0;i<model.Blocks.Count && work>0;i++)
            {
                var image=model.Blocks[i];
                if (image.Kind!=BlockKind.Picture || image.Box is not { } box || image.PageNumber is not int page ||
                    box.Right-box.Left+6>columnWidth*.38) continue;
                int anchor=-1;
                double best=double.MaxValue;
                bool right=box.Left+box.Right>model.Pages[page-1].Width;
                foreach (var (b,index) in byPage[page])
                {
                    if (--work<0) break;
                    var text=b.Box!;
                    if (text.Top>=box.Bottom || text.Bottom<=box.Top ||
                        (right ? text.Right>box.Left+1 : text.Left<box.Right-1)) continue;
                    double distance=Math.Abs(text.Top-box.Top);
                    if (distance<best) { anchor=index; best=distance; }
                }
                if (anchor<0) continue;
                if (!anchors.TryGetValue(anchor,out var list)) anchors[anchor]=list=[];
                if (list.Any(other=> (model.Blocks[other].Box!.Left+model.Blocks[other].Box!.Right>
                    model.Pages[page-1].Width)==right)) continue;
                list.Add(i);
                anchored.Add(i);
            }
        }
        PdfFlowImage Picture(DocumentBlock block)
        {
            if (block.ImageIndex is not int image || block.Box is not { } box || options==null)
                throw new NotSupportedException("Picture has no recoverable raster or bounds.");
            var (w,h,rgb)=FlowPixels(model.Images[image],ref pixels);
            double display=Math.Min(Math.Min(columnWidth,box.Right-box.Left),(options.Height-2*options.Margin)*w/h);
            return new(w,h,rgb,display,block.PageNumber is int n && box.Left+box.Right>model.Pages[n-1].Width);
        }
        PdfFlowImage? pending=null,opposite=null;
        bool pictureBreak=false;
        void Flush()
        {
            if (runs.Count>0 || pending!=null)
                paragraphs.Add(new(runs,SpaceAfter:5,KeepWithNext:heading && runs.Count>0)
                    {PageBreakBefore=pageBreak || pictureBreak,Picture=pending,OppositePicture=opposite});
            runs=[];
            pending=opposite=null;
            pageBreak=pictureBreak=false;
        }
        for (int i=0;i<model.Blocks.Count;i++)
        {
            var block=model.Blocks[i];
            if (anchored.Contains(i)) continue;
            if (anchors.TryGetValue(i,out var floats))
            {
                Flush();
                previous=null;
                pending=Picture(model.Blocks[floats[0]]);
                if (floats.Count==2) opposite=Picture(model.Blocks[floats[1]]);
                pictureBreak=options!.PreservePageBreaks && lastPage.HasValue && block.PageNumber!=lastPage;
            }
            if (options?.RecoverGraphics==true && (block.Kind==BlockKind.Picture ||
                block.Kind==BlockKind.Table && block.Rows.Count!=0 && replacements?.ContainsKey(i)!=true))
            {
                Flush();
                previous=null;
                bool start=options.PreservePageBreaks && lastPage.HasValue && block.PageNumber!=lastPage;
                lastPage=block.PageNumber;
                if (block.Kind==BlockKind.Table)
                {
                    paragraphs.Add(new([],SpaceAfter:5){Table=new(tables.TryGetValue(i,out var rows) ? rows : block.Rows),PageBreakBefore=start});
                    continue;
                }
                pending=Picture(block);
                pictureBreak=start;
                if (cells!=null || pending.DisplayWidth+6>columnWidth*.5 || i+1==model.Blocks.Count || model.Blocks[i+1].Kind!=BlockKind.Paragraph ||
                    model.Blocks[i+1].PageNumber!=block.PageNumber) Flush();
                continue;
            }
            if (!Include(block)) { Flush(); previous=null; continue; }
            var first=block.Words.FirstOrDefault();
            double size=Math.Clamp(first?.Style?.Size ?? 12,5,96);
            bool join=previous is { Kind:BlockKind.Paragraph,Box:{ } before } && block.Kind==BlockKind.Paragraph &&
                previous.PageNumber==block.PageNumber && block.Box is { } next &&
                Math.Abs(next.Left-before.Left)<size && next.Top>=before.Bottom-size*.25 && next.Top-before.Bottom<size*.65;
            if (!join && (pending==null || runs.Count>0)) Flush();
            heading=block.Kind==BlockKind.Heading;
            string text=replacements!=null && replacements.TryGetValue(i,out var update) ? update :
                block.Kind==BlockKind.Table && block.Rows.Count!=0 ?
                    string.Join("\n",block.Rows.Select(row=>string.Join(" | ",row))) : block.Text;
            if ((budget-=text.Length+1)<0) throw new InvalidDataException("Reflow text budget exceeded.");
            if (string.IsNullOrWhiteSpace(text)) { previous=null; continue; }
            int face=bold!=null && PdfDocument.IsBold(block,first) ? 1 : 0;
            if (runs.Count==0) pageBreak=options?.PreservePageBreaks==true && lastPage.HasValue && block.PageNumber!=lastPage;
            lastPage=block.PageNumber;
            runs.Add(new((runs.Count==0 ? "" : " ")+text,face,size));
            previous=block;
        }
        Flush();
        if (paragraphs.Count==0) throw new NotSupportedException("Reflow needs extractable text. Use OCR for scans.");
        return PdfDocument.ReflowRecovered(bold==null ? [regular] : [regular,bold],paragraphs,options,model);
    }
}
