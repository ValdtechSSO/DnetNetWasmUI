using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal static bool IsBold(DocumentBlock block,DocumentWord? word) =>
        block.Kind==BlockKind.Heading || PdfMetrics.Face(word?.Style?.Font ?? "").Bold;

    // Keep pictures, decorations, widget appearances and masks in the underlay. Reading-order
    // words are rebuilt separately so an edit cannot leave the previous text painted underneath.
    internal static DoclingDocument Underlay(DoclingDocument model) =>
        new(model.Blocks.Where(b=>b.ImageIndex!=null).ToList(),
            model.Pages.Select(p=>p with { Rotation=0 }).ToList(),model.Images.ToList());

    internal sealed class RecoveredText
    {
        private readonly PdfDocument doc;
        private readonly EmbeddedFace[] faces;
        private readonly RecoveredSymbols symbols;
        private readonly Dictionary<int,Reference> used=[];
        private readonly Dictionary<int,string> resources=[];
        private readonly StringBuilder ops=new();
        private int budget=1_000_000;
        private int index;
        private double height;
        private DocumentPage page=null!;

        internal RecoveredText(PdfDocument document,byte[] regular,byte[]? bold)
        {
            doc=document;
            symbols=new(doc);
            faces=bold==null ? [new(regular)] : [new(regular),new(bold)];
        }

        internal void BeginPage(int number,DocumentPage source)
        {
            index=number;
            page=source;
            height=page.Height;
            resources.Clear();
        }

        private string Font(int slot)
        {
            if (!used.TryGetValue(slot,out var id)) used[slot]=id=slot<0 ? symbols.Font(slot) : doc.Add(new Dict());
            if (!resources.TryGetValue(slot,out var name)) resources[slot]=name=doc.Resource(index,"/Font",id);
            return name;
        }

        private void Clip(int id)
        {
            for (int depth=0;id!=0;depth++)
            {
                if (depth>=64 || (uint)(id-1)>=page.Clips.Count) throw Invalid();
                var clip=page.Clips[id-1];
                var path=clip.Path;
                if ((budget-=path.Segments.Count)<0) throw Invalid();
                double? x=null,y=null;
                foreach (var (x1,y1,x2,y2) in path.Segments)
                {
                    if (x1!=x || y1!=y) ops.Append($"{N(x1)} {N(height-y1)} m ");
                    ops.Append($"{N(x2)} {N(height-y2)} l ");
                    x=x2;
                    y=y2;
                }
                if (x==null) ops.Append("0 0 0 0 re ");
                ops.Append(path.EvenOdd ? "W* n\n" : "W n\n");
                id=clip.Parent;
            }
        }

        internal void Word(DocumentBlock block,DocumentWord word,string value)
        {
            if (value.Length==0) return;
            if (value.Length>16383 || (budget-=value.Length+1)<0 || value.Any(char.IsControl))
                throw new ArgumentException("Expected a bounded, single-line replacement.");
            if (word.RenderingMode is not (0 or 3) || word.VerticalCells.Count!=0 ||
                word.Paint is { SoftMask: not 0 } or { Opacity: <1 } or { BlendMode: not ("Normal" or "Compatible") })
                throw new NotSupportedException("Unsupported text compositing or vertical writing. Use logical reflow.");
            string text=value.Normalize(NormalizationForm.FormC);
            int slot=faces.Length>1 && IsBold(block,word) ? 1 : 0;
            if (!faces[slot].Covers(text) && faces.Length>1 && faces[1-slot].Covers(text)) slot=1-slot;
            var face=faces[slot];
            if (value==word.Text && !face.Covers(text)) slot=symbols.Register(word);
            var glyphs=slot<0 ? null : face.ShapeRun(text);
            double advance=glyphs?.Sum(g=>g.Advance) ?? symbols.Advance(slot);
            var box=word.Box;
            var (a,b,c,d,e,f)=word.TextTransform ?? new DocumentTextTransform(
                box.Right-box.Left,0,0,box.Bottom-box.Top,box.Left,box.Top);
            if (!(advance>0) || a*d==b*c) throw new NotSupportedException("Degenerate word placement.");
            // The Docling cell starts 0.85 em above the original baseline. The horizontal
            // axis spans the entire source word, including character spacing and kerning.
            double xx=a/advance,xy=-b/advance,yx=-c,yy=d,x=e+.85*c,y=height-f-.85*d;
            int rgb=word.Style?.Rgb ?? 0;
            string Channel(int shift) => N(((rgb>>shift)&255)/255d);
            if (ops.Length>65536) Flush();
            ops.Append("q\n");
            Clip(word.Paint?.Clip ?? 0);
            string logical=Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value));
            ops.Append($"/Span << /ActualText <FEFF{logical}> >> BDC\nBT {Font(slot)} 1 Tf {I(word.RenderingMode)} Tr ");
            ops.Append($"{Channel(16)} {Channel(8)} {Channel(0)} rg\n");
            string basis=$"{N(xx)} {N(xy)} {N(yx)} {N(yy)}";
            double cursor=0;
            if (glyphs==null) ops.Append($"{basis} {N(x)} {N(y)} Tm <01> Tj\n");
            else foreach (var glyph in glyphs)
            {
                double offset=cursor+glyph.OffsetX;
                string px=N(x+offset*xx+glyph.OffsetY*yx),py=N(y+offset*xy+glyph.OffsetY*yy);
                ops.Append($"{basis} {px} {py} Tm <{face.Code(glyph.Id,glyph.Text)}> Tj\n");
                cursor+=glyph.Advance;
            }
            ops.Append("ET\nEMC\nQ\n");
        }

        internal void Flush()
        {
            if (ops.Length>0) doc.Paint(index,ops.ToString());
            ops.Clear();
        }

        internal void Finish()
        {
            foreach (var (slot,id) in used) if (slot>=0) faces[slot].Finish(doc,doc.Dictionary(id));
        }
    }
}
