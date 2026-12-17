namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    // One font and CID map for the entire OCR export, including sequential TSV sessions.
    internal sealed class SearchLayer(PdfDocument doc,byte[] font)
    {
        private readonly EmbeddedFace face=new(font);
        private Reference? id;
        private string? name;
        private int page=-1,remaining=1_000_000;
        private bool finished;

        internal void Add(int index,string text,PdfBox box)
        {
            if (finished || text.Length is 0 or >16383 || (remaining-=text.Length)<0 || text.Any(char.IsControl))
                throw Invalid();
            var glyphs=face.ShapeRun(text);
            double advance=glyphs.Sum(g=>g.Advance);
            if (!(advance>0)) throw new NotSupportedException("OCR line has no advance.");
            if (page!=index)
            {
                name=doc.Resource(index,"/Font",id ??= doc.Add(new Dict()));
                page=index;
            }
            string actual=Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text));
            var ops=new StringBuilder($"/Span << /ActualText <FEFF{actual}> >> BDC\nBT 3 Tr {name} {N(box.Height)} Tf " +
                $"{N(100*box.Width/(box.Height*advance))} Tz 1 0 0 1 {N(box.X)} {N(box.Y)} Tm <");
            foreach (var glyph in glyphs) ops.Append(face.Code(glyph.Id,glyph.Text));
            doc.Paint(index,ops.Append("> Tj ET\nEMC").ToString());
        }

        internal void Finish()
        {
            if (!finished && id!=null) face.Finish(doc,doc.Dictionary(id));
            finished=true;
        }
    }
}
