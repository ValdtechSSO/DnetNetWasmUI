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

    internal sealed partial class RecoveredText
    {
        private readonly PdfDocument doc;
        private readonly List<EmbeddedFace> faces;
        private readonly int fallbackCount;
        private readonly Dictionary<ReadOnlyMemory<byte>,int>? originals;
        private int fontBudget=32*1024*1024;
        private readonly RecoveredSymbols symbols;
        private readonly Dictionary<int,Reference> used=[];
        private readonly Dictionary<int,string> resources=[];
        private StringBuilder ops=new();
        private int budget=1_000_000;
        private int index;
        private double height;
        private DocumentPage page=null!;

        internal RecoveredText(PdfDocument document,byte[] regular,byte[]? bold,bool sourceFonts)
        {
            doc=document;
            symbols=new(doc);
            if (sourceFonts) originals=[];
            fallbackCount=bold==null ? 1 : 2;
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
            if (scope!=null) return Bind("/Font",id);
            if (!resources.TryGetValue(slot,out var name)) resources[slot]=name=doc.Resource(index,"/Font",id);
            return name;
        }

        private void Clip(int id)
        {
            for (int depth=0;id!=0;depth++)
            {
                if (depth>=64 || (uint)(id-1)>=page.Clips.Count) throw Invalid();
                var clip=page.Clips[id-1];
                Path(clip.Path);
                ops.Append(clip.Path.EvenOdd ? "W* n\n" : "W n\n");
                id=clip.Parent;
            }
        }

        private void Path(DocumentPath path)
        {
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
        }

        private int Original(DocumentWord word)
        {
            if (originals==null || word.Glyphs.Count==0 || word.Glyphs[0].Source is not { } first) return -1;
            var remaining=word.Text.AsSpan();
            foreach (var glyph in word.Glyphs)
            {
                if (glyph.Source is not { } src || !src.Font.Equals(first.Font) || !remaining.StartsWith(src.Text.AsSpan()))
                    return -1;
                remaining=remaining[src.Text.Length..];
            }
            if (!remaining.IsEmpty) return -1;
            if (originals.TryGetValue(first.Font,out int slot)) return slot;
            if (originals.Count>=128 || first.Font.Length>fontBudget) return -1;
            fontBudget-=first.Font.Length;
            try
            {
                slot=faces.Count;
                faces.Add(new(first.Font.Span,recovered:true));
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidDataException or ArgumentOutOfRangeException)
            {
                slot=-1;
            }
            return originals[first.Font]=slot;
        }

        private void BeginWord(DocumentWord word,string value,int slot)
        {
            if (ops.Length>65536 && scope==null) Flush();
            ops.Append("q\n");
            if (scope!=null)
            {
                State(word.Paint,word.Stroke?.Opacity);
                if (word.Stroke is { } pen) ops.Append($"{Color(pen.Rgb)} RG {N(pen.Width)} w\n");
            }
            else Clip(word.Paint?.Clip ?? 0);
            string logical=Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value));
            ops.Append($"/Span << /ActualText <FEFF{logical}> >> BDC\nBT {Font(slot)} 1 Tf {I(word.RenderingMode & 3)} Tr ");
            ops.Append(Color(word.Style?.Rgb ?? 0)).Append(" rg\n");
        }

        internal void Word(DocumentBlock? block,DocumentWord word,string value)
        {
            if (value.Length==0) return;
            if (value.Length>16383 || (budget-=value.Length+1)<0 || value.Any(char.IsControl))
                throw new ArgumentException("Expected a bounded, single-line replacement.");
            if (scope==null && (word.RenderingMode is not (0 or 3) || word.VerticalCells.Count!=0 ||
                word.Paint is { SoftMask: not 0 } or { Opacity: <1 } or { BlendMode: not ("Normal" or "Compatible") }))
                throw new NotSupportedException("Unsupported text compositing or vertical writing. Use logical reflow.");
            int original=value==word.Text ? Original(word) : -1;
            if (original>=0)
            {
                BeginWord(word,value,original);
                foreach (var glyph in word.Glyphs)
                {
                    var src=glyph.Source!;
                    var m=glyph.Placement;
                    double u=src.Units;
                    string code=faces[original].Code(src.Id,src.Text,src.Advance);
                    ops.Append($"{N(m.A*u)} {N(-m.B*u)} {N(m.C*u)} {N(-m.D*u)} {N(m.E)} {N(height-m.F)} Tm <{code}> Tj\n");
                }
                ops.Append("ET\nEMC\nQ\n");
                return;
            }
            if (word.VerticalCells.Count!=0)
            {
                var parts=value==word.Text ? word.VerticalCells.Select(c=>c.Text).ToArray() :
                    value.EnumerateRunes().Select(r=>r.ToString()).ToArray();
                if (parts.Length!=word.VerticalCells.Count) throw new NotSupportedException("Expected one replacement per vertical cell.");
                for (int i=0;i<parts.Length;i++)
                    Word(block,word with { Text=parts[i],TextTransform=word.VerticalCells[i].Transform,VerticalCells=[],Glyphs=[] },parts[i]);
                return;
            }
            string text=value.Normalize(NormalizationForm.FormC);
            int slot=fallbackCount>1 && block!=null && IsBold(block,word) ? 1 : 0;
            if (!faces[slot].Covers(text) && fallbackCount>1 && faces[1-slot].Covers(text)) slot=1-slot;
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
            BeginWord(word,value,slot);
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
