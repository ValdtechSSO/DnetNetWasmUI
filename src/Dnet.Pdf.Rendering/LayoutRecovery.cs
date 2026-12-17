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
    /// become one text line per row. Pictures, artifacts and repeating margins are omitted. Replacement
    /// keys are zero-based LayoutBlocks indices. Supply a second face for headings and bold text.</summary>
    public PdfDocument ReflowLayout(byte[] regular,byte[]? bold=null,PdfFlowOptions? options=null,
        IReadOnlyDictionary<int,string>? replacements=null)
    {
        static bool Include(DocumentBlock b) => b.Kind is not (BlockKind.Picture or BlockKind.Header or BlockKind.Footer);
        if (replacements!=null)
            foreach (var (i,value) in replacements)
                if ((uint)i>=model.Blocks.Count || !Include(model.Blocks[i]) || value==null)
                    throw new ArgumentException("Unknown block or null replacement.",nameof(replacements));

        var paragraphs=new List<PdfParagraph>();
        List<PdfTextRun> runs=[];
        DocumentBlock? previous=null;
        bool heading=false,pageBreak=false;
        int? lastPage=null;
        int budget=500000;
        void Flush()
        {
            if (runs.Count>0) paragraphs.Add(new(runs,SpaceAfter:5,KeepWithNext:heading){PageBreakBefore=pageBreak});
            runs=[];
        }
        for (int i=0;i<model.Blocks.Count;i++)
        {
            var block=model.Blocks[i];
            if (!Include(block)) { Flush(); previous=null; continue; }
            var first=block.Words.FirstOrDefault();
            double size=Math.Clamp(first?.Style?.Size ?? 12,5,96);
            bool join=previous is { Kind:BlockKind.Paragraph,Box:{ } before } && block.Kind==BlockKind.Paragraph &&
                previous.PageNumber==block.PageNumber && block.Box is { } next &&
                Math.Abs(next.Left-before.Left)<size && next.Top>=before.Bottom-size*.25 && next.Top-before.Bottom<size*.65;
            if (!join) Flush();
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
