using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    private static bool Intersects(DocumentBox a,DocumentBox b) =>
        a.Right>b.Left && a.Left<b.Right && a.Bottom>b.Top && a.Top<b.Bottom;

    internal sealed partial class RecoveredText
    {
        internal DoclingDocument Paragraph(DoclingDocument model,IReadOnlyList<int> selected,DocumentBox area,
            string text,double? size,double lineSpacing,CancellationToken cancel)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(text);
            if (text.Length>65536 || selected.Count is <1 or >4096 || !(lineSpacing>=1 && lineSpacing<=4))
                throw new ArgumentOutOfRangeException(nameof(selected));
            var indices=selected.ToHashSet();
            if (indices.Count!=selected.Count || indices.Any(i=>(uint)i>=model.Blocks.Count))
                throw new ArgumentException("Expected distinct existing block indices.",nameof(selected));
            int first=indices.Min();
            var block=model.Blocks[first];
            if (block.PageNumber is not int number || number<1 || number>model.Pages.Count) throw Invalid();
            var page=model.Pages[number-1];
            if (!(0<=area.Left && area.Left<area.Right && area.Right<=page.Width &&
                  0<=area.Top && area.Top<area.Bottom && area.Bottom<=page.Height))
                throw new ArgumentOutOfRangeException(nameof(area));
            foreach (int i in indices)
            {
                var b=model.Blocks[i];
                if (b.PageNumber!=number || b.Kind is BlockKind.Picture or BlockKind.Table || b.Words.Count==0 ||
                    b.Words.Any(w=>w.RenderingMode!=0 || w.VerticalCells.Count!=0 || w.TextTransform!=null ||
                        w.Paint is { Clip:not 0 } or { SoftMask:not 0 }))
                    throw new NotSupportedException("Expected ordinary horizontal text on one page.");
            }
            if (page.Groups.Count>0 || page.ArtifactWords.Any(w=>Intersects(area,w.Box)) ||
                model.Blocks.Where((b,i)=>!indices.Contains(i) && b.PageNumber==number)
                    .Any(b=>b.Words.Any(w=>Intersects(area,w.Box)) || b.ImageIndex!=null && b.Box!=null && Intersects(area,b.Box)))
                throw new InvalidOperationException("The selected area overlaps other text, images or groups.");
            var seed=block.Words[0];
            double em=size ?? seed.Style?.Size ?? 12;
            if (!(em>=1 && em<=1024)) throw new ArgumentOutOfRangeException(nameof(size));
            var face=faces[fallbackCount>1 && IsBold(block,seed) ? 1 : 0];
            double Measure(string run) => face.ShapeRun(run).Sum(g=>g.Advance)*em;
            double space=Measure(" "),top=area.Top;
            var lines=new List<DocumentWord>();
            foreach (string paragraph in text.ReplaceLineEndings("\n").Normalize().Split('\n'))
            {
                var line=new StringBuilder();
                double width=0;
                void Commit()
                {
                    if (top+em>area.Bottom) throw new InvalidOperationException("Paragraph does not fit the selected area.");
                    if (line.Length!=0)
                    {
                        string value=line.ToString();
                        double actual=Measure(value);
                        if (!(actual>0 && actual<=area.Right-area.Left+.001)) throw new InvalidOperationException("Line too wide.");
                        lines.Add(seed with { Text=value,Box=new(area.Left,top,area.Left+actual,top+em),Glyphs=[],
                            Style=new(seed.Style?.Font ?? "",em,seed.Style?.Rgb ?? 0) });
                    }
                    top+=lineSpacing*em;
                    width=0;
                    line.Clear();
                }
                foreach (string word in paragraph.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (word.Length>8192 || word.Any(char.IsControl)) throw new ArgumentException("Invalid paragraph word.");
                    double advance=Measure(word);
                    if (line.Length!=0 && width+space+advance>area.Right-area.Left) Commit();
                    if (line.Length!=0) { line.Append(' '); width+=space; }
                    line.Append(word);
                    width+=advance;
                }
                Commit();
            }
            var blocks=model.Blocks.Select((b,i)=>i==first ? b with { Words=lines,Text=text,Box=area } :
                indices.Contains(i) ? b with { Words=[],Text="" } : b with { }).ToList();
            return new(blocks,model.Pages.ToList(),model.Images.ToList());
        }
    }

    // Only numeric geometry and newly shaped visible words enter the new graph. A complex page
    // is painted and masked before encoding. No source streams or font programs are imported.
    internal static PdfDocument Redacted(DoclingDocument model,byte[] font,Dictionary<int,List<DocumentBox>> zones,
        Action<PdfDocument,int> raster,CancellationToken cancel)
    {
        var result=new PdfDocument();
        var blocks=new List<DocumentBlock>();
        var pages=new List<DocumentPage>();
        var byPage=model.Blocks.ToLookup(b=>b.PageNumber);
        var fallback=new HashSet<int>();
        int budget=8_000_000;
        for (int p=0;p<model.Pages.Count;p++)
        {
            cancel.ThrowIfCancellationRequested();
            var page=model.Pages[p];
            var regions=zones.GetValueOrDefault(p);
            bool Hit(DocumentBox box)
            {
                if (regions==null) return false;
                if ((budget-=regions.Count)<0) throw Invalid();
                return regions.Any(r=>Intersects(r,box));
            }
            static bool Complex(DocumentWord w) => w.RenderingMode!=0 || w.VerticalCells.Count!=0 ||
                w.TextTransform!=null || w.Paint is { Opacity:<1 } or { SoftMask:not 0 } or { Clip:not 0 };
            bool Overlaps(DocumentShape s)
            {
                double d=s.Filled ? 0 : Math.Max(1,s.StrokeWidth);
                return Hit(new(Math.Min(s.X1,s.X2)-d,Math.Min(s.Y1,s.Y2)-d,
                    Math.Max(s.X1,s.X2)+d,Math.Max(s.Y1,s.Y2)+d));
            }
            var source=byPage[p+1];
            if (page.Groups.Count!=0 || page.Clips.Count!=0 || page.ArtifactPictures.Count!=0 ||
                page.MaskPictures.Count!=0 || page.MaskWords.Count!=0 || page.ArtifactWords.Count!=0 ||
                page.Shapes.Any(s=>s.HasGradient || Overlaps(s)) ||
                source.Any(b=>b.ImageIndex!=null || b.Words.Any(Complex)))
            {
                fallback.Add(p);
                pages.Add(page);
                continue;
            }
            foreach (var b in source)
            {
                var words=b.Words.Where(w=>!Hit(w.Box) && w.Box.Left>=0 && w.Box.Top>=0 &&
                    w.Box.Right<=page.Width && w.Box.Bottom<=page.Height).Select(w=>w with { Glyphs=[] }).ToArray();
                if (words.Length!=0) blocks.Add(new(b.Kind,"",PageNumber:p+1){Words=words});
            }
            pages.Add(page);
        }
        var safe=new DoclingDocument(blocks,pages);
        new RecoveredText(result,font,null,false).Compose(safe,null,(_,_)=>throw Invalid(),cancel,
            p=>
            {
                if (!fallback.Contains(p)) return false;
                raster(result,p);
                return true;
            });
        foreach (var (p,regions) in zones)
        {
            if (fallback.Contains(p)) continue;
            var ops=new StringBuilder("0 g\n");
            foreach (var r in regions)
                ops.Append($"{N(r.Left)} {N(pages[p].Height-r.Bottom)} {N(r.Right-r.Left)} {N(r.Bottom-r.Top)} re f\n");
            result.Paint(p,ops.ToString());
        }
        return result;
    }
}
