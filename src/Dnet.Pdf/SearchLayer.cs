using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal sealed class SearchLayer
    {
        private readonly PdfDocument doc;
        private readonly IPdfOutlines cascade;
        private readonly Dictionary<IPdfOutlines,EmbeddedFace> faces=[];
        private readonly Dictionary<EmbeddedFace,Reference> used=[];
        private readonly Dictionary<EmbeddedFace,string> names=[];
        private int page=-1,remaining=1_000_000;
        private bool finished;

        internal SearchLayer(PdfDocument document,IReadOnlyList<byte[]> fonts)
        {
            if (fonts.Count is <1 or >16 || fonts.Sum(f=>(long)f.Length)>32*1024*1024) throw Invalid();
            doc=document;
            var ordered=new PdfTrueType[fonts.Count];
            for (int i=0;i<fonts.Count;i++)
            {
                var face=new EmbeddedFace(fonts[i]);
                ordered[i]=(PdfTrueType)face.Outlines;
                faces.Add(face.Outlines,face);
            }
            cascade=PdfSubstitution.FieldCascade(ordered);
        }

        internal void Add(int index,string text,PdfBox box)
        {
            if (finished || text.Length is 0 or >16383 || (remaining-=text.Length)<0 || text.Any(char.IsControl))
                throw Invalid();
            var glyphs=EmbeddedFace.ShapeWith(text,cascade);
            double advance=glyphs.Sum(g=>g.Advance);
            if (!(advance>0)) throw new NotSupportedException("OCR line has no advance.");
            if (page!=index) { names.Clear(); page=index; }
            string actual=Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text));
            double unit=box.Width/advance,x=box.X;
            var ops=new StringBuilder($"/Span << /ActualText <FEFF{actual}> >> BDC\nBT 3 Tr {N(100*unit/box.Height)} Tz\n");
            EmbeddedFace? last=null;
            foreach (var glyph in glyphs)
            {
                var face=faces[glyph.Face!];
                if (face!=last)
                {
                    if (!used.TryGetValue(face,out var id)) used[face]=id=doc.Add(new Dict());
                    if (!names.TryGetValue(face,out string? name)) names[face]=name=doc.Resource(index,"/Font",id);
                    ops.Append($"{name} {N(box.Height)} Tf\n");
                    last=face;
                }
                ops.Append($"1 0 0 1 {N(x+glyph.OffsetX*unit)} {N(box.Y+glyph.OffsetY*box.Height)} Tm <")
                    .Append(face.Code(glyph.Id,glyph.Text)).Append("> Tj\n");
                x+=glyph.Advance*unit;
            }
            doc.Paint(index,ops.Append("ET\nEMC").ToString());
        }

        internal void Finish()
        {
            if (!finished)
                foreach (var (face,id) in used) face.Finish(doc,doc.Dictionary(id));
            finished=true;
        }
    }
}
