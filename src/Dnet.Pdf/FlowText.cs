namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Wraps left-to-right and right-to-left paragraphs across new pages using one embedded TrueType
    /// face. Applies Docling's bidirectional ordering, contextual forms, ligatures and kerning. Preserves logical
    /// line text with ActualText. Whitespace between words is collapsed. Unsupported clusters are rejected.</summary>
    public static PdfDocument FlowText(string text,ReadOnlySpan<byte> trueType,double size = 12,
        double width = 595,double height = 842,double margin = 36,PdfAlignment alignment = PdfAlignment.Left)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (text.Length>1000000 || !(size>=1 && size<=512) || !(margin>=0 && width<=14400 && height<=14400 &&
            width-2*margin>=size && height-2*margin>=size*1.35) || alignment is <PdfAlignment.Left or >PdfAlignment.Justify)
            throw new ArgumentOutOfRangeException(nameof(size));
        var face=new EmbeddedFace(trueType);
        var doc=new PdfDocument();
        var id=doc.Add(new Dict());
        int work=8000000;
        double max=(width-2*margin)/size, space=Measure(" "), y=0;
        string font="";
        double Measure(string value)
        {
            if ((work-=value.Length)<0) throw Invalid();
            return face.Shape(value).Sum(g=>g.Advance);
        }
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line=new StringBuilder();
            double used=0;
            foreach (var word in paragraph.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries))
            {
                if (word.Length>16383 || word.Any(char.IsControl)) throw Invalid();
                double length=Measure(word);
                if (line.Length>0 && (used+space+length>max || line.Length+1+word.Length>16383))
                {
                    PaintLine(line.ToString(),true);
                    line.Clear();
                    used=0;
                }
                if (length>max)
                {
                    // Binary search over grapheme boundaries, never split a surrogate pair.
                    var starts=StringInfo.ParseCombiningCharacters(word);
                    int pos=0;
                    while (pos<starts.Length)
                    {
                        int lo=pos, hi=starts.Length;
                        string Part(int to) => word[starts[pos]..(to==starts.Length ? word.Length : starts[to])];
                        while (lo<hi)
                        {
                            int mid=(lo+hi+1)/2;
                            if (Measure(Part(mid))<=max) lo=mid;
                            else hi=mid-1;
                        }
                        if (lo==pos) throw new ArgumentException("A glyph exceeds the column width.");
                        if (lo==starts.Length) { line.Append(Part(lo)); used=Measure(line.ToString()); }
                        else PaintLine(Part(lo),true);
                        pos=lo;
                    }
                    continue;
                }
                if (line.Length>0) { line.Append(' '); used+=space; }
                line.Append(word);
                used+=length;
            }
            if (line.Length>0) PaintLine(line.ToString(),false);
            else y-=size*1.35;
        }
        if (doc.PageCount==0) throw Invalid();
        face.Finish(doc,doc.Dictionary(id));
        return doc;

        void PaintLine(string logical,bool wrapped)
        {
            if (y<margin+.3*size)
            {
                doc.AddPage(width,height);
                font=doc.Resource(doc.PageCount-1,"/Font",id);
                y=height-margin-size;
            }
            var glyphs=face.Shape(logical);
            double slack=width-2*margin-size*glyphs.Sum(g=>g.Advance);
            if (slack<-.001) throw new ArgumentException("Shaped line exceeds the column width.");
            int gaps=glyphs.Count(g=>g.Code==' ');
            double extra=alignment==PdfAlignment.Justify && wrapped && gaps>0 ? slack/gaps : 0;
            double x=margin+(alignment switch { PdfAlignment.Center=>slack/2, PdfAlignment.Right=>slack, _=>0 });
            string actual=Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(logical));
            var ops=new StringBuilder($"/Span << /ActualText <FEFF{actual}> >> BDC\nBT {font} {N(size)} Tf\n");
            foreach (var g in glyphs)
            {
                ops.Append($"1 0 0 1 {N(x+g.OffsetX*size)} {N(y+g.OffsetY*size)} Tm <{face.Code(g.Id,g.Text)}> Tj\n");
                x+=g.Advance*size+(g.Code==' ' ? extra : 0);
            }
            doc.Paint(doc.PageCount-1,ops.Append("ET\nEMC").ToString());
            y-=size*1.35;
        }
    }
}
