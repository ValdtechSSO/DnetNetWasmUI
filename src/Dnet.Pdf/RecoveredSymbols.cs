using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    // A symbol embedded in the input can be absent from every supplied replacement face.
    // Rebuild its normalized contours rather than copying executable source CharProcs.
    private sealed class RecoveredSymbols(PdfDocument doc)
    {
        private readonly Dictionary<(string Text,string Font),int> slots=[];
        private readonly List<(Reference Font,double Advance)> symbols=[];
        private int edges=100000;
        internal Reference Font(int slot) => symbols[-1-slot].Font;
        internal double Advance(int slot) => symbols[-1-slot].Advance;

        internal int Register(DocumentWord word)
        {
            var key=(word.Text,word.Style?.Font ?? "");
            if (slots.TryGetValue(key,out int slot)) return slot;
            var box=word.Box;
            double height=box.Bottom-box.Top;
            if (symbols.Count>=256 || word.Text.Length is 0 or >32 || word.Glyphs.Count!=1 || word.TextTransform!=null ||
                word.VerticalCells.Count!=0 || word.Glyphs[0].LayerCount!=1 || !(height>.001 && box.Right>box.Left))
                throw new NotSupportedException("Missing glyph without a reusable horizontal outline.");
            double advance=(box.Right-box.Left)/height;
            double baseline=box.Top+.85*height,scale=1000/height;
            double left=double.PositiveInfinity,bottom=left,right=double.NegativeInfinity,top=right;
            double? x=null,y=null;
            string Point(double px,double py)
            {
                double u=(px-box.Left)*scale,v=(baseline-py)*scale;
                left=Math.Min(left,u);
                right=Math.Max(right,u);
                bottom=Math.Min(bottom,v);
                top=Math.Max(top,v);
                return N(u)+" "+N(v);
            }
            var path=new StringBuilder();
            var outline=word.Glyphs[0];
            outline.Trace((x1,y1,x2,y2)=>
            {
                if (--edges<0) throw Invalid();
                if (x1!=x || y1!=y) path.Append(Point(x1,y1)).Append(" m\n");
                path.Append(Point(x2,y2)).Append(" l\n");
                x=x2;
                y=y2;
            });
            if (x==null) throw new NotSupportedException("Empty symbol outline.");
            var bounds=new List<object>{N(left),N(bottom),N(right),N(top)};
            string width=N(1000*advance);
            string drawing=$"{width} 0 {string.Join(" ",bounds)} d1\n{path}"+(outline.EvenOdd ? "f*\n" : "f\n");
            string unicode=Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(word.Text));
            string cmap="/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"+
                "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n"+
                "/CMapName /Dnet-Symbol-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n"+
                "1 beginbfchar\n<01> <"+unicode+">\nendbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n";
            var font=doc.Add(new Dict
            {
                ["/Type"]="/Font",["/Subtype"]="/Type3",["/FontBBox"]=bounds,["/Resources"]=new Dict(),
                ["/FontMatrix"]=new List<object>{"0.001","0","0","0.001","0","0"},
                ["/FirstChar"]="1",["/LastChar"]="1",["/Widths"]=new List<object>{width},
                ["/Encoding"]=new Dict{["/Type"]="/Encoding",["/Differences"]=new List<object>{"1","/symbol"}},
                ["/CharProcs"]=new Dict{["/symbol"]=doc.StreamObject(new Dict(),Encoding.ASCII.GetBytes(drawing))},
                ["/ToUnicode"]=doc.StreamObject(new Dict(),Encoding.ASCII.GetBytes(cmap))
            });
            symbols.Add((font,advance));
            return slots[key]=-symbols.Count;
        }
    }

    internal static PdfDocument ReflowRecovered(IReadOnlyList<byte[]> faces,List<PdfParagraph> paragraphs,
        PdfFlowOptions? options,DoclingDocument model)
    {
        var flow=new RichFlow(faces,options ?? new());
        flow.SourceWords=model.Blocks.SelectMany(b=>b.Words);
        return flow.Compose(paragraphs);
    }
}
