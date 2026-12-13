namespace Dnet.Docling;

// One set of metrics and line-breaking rules per document. Font objects and
// the measurement budget are shared by all pages, cells and placeholders.
internal sealed class OfficeLayout(Dictionary<string,string> metadata)
{
    private PdfSubstitution? fonts;
    private readonly Dictionary<string,Face> faces = new(StringComparer.OrdinalIgnoreCase);
    private int work = 16*1024*1024;

    internal void UseFonts(IReadOnlyDictionary<string,byte[]> sources) =>
        fonts = new PdfSubstitution(sources,new PdfTrueType.Budget());

    internal void Warn(string code) => metadata["compatibility."+code] = "true";

    internal Face Resolve(string name,bool bold = false,bool italic = false)
    {
        if (name.Length > 256) name = "";
        string id = name+(bold ? "-Bold" : "")+(italic ? "-Italic" : "");
        if (faces.TryGetValue(id,out var face)) return face;
        if (faces.Count >= 256) throw new InvalidDataException("Too many layout fonts.");
        var family = PdfMetrics.Face(id);
        ushort[]? widths = family.Family switch
        {
            "courier" => null,
            "times" => family.Bold ? family.Italic ? PdfMetrics.TimesBoldItalic : PdfMetrics.TimesBold :
                family.Italic ? PdfMetrics.TimesItalic : PdfMetrics.TimesRoman,
            _ => family.Bold ? PdfMetrics.HelveticaBold : PdfMetrics.Helvetica
        };
        return faces[id] = new Face(this,fonts?.Resolve(id,null),widths,family.Family);
    }

    internal sealed class Face(OfficeLayout owner,IPdfOutlines? font,ushort[]? widths,string family)
    {
        private readonly Dictionary<int,(PdfTrueType? Font,int Id,double Advance)> advances = [];
        private (PdfTrueType? Font,int Id,double Advance) Glyph(int scalar)
        {
            if (advances.TryGetValue(scalar,out var cached)) return cached;
            double fallback = scalar switch
            {
                >= 0x300 and <= 0x36f or 0x200b or 0x200c or 0x200d or >= 0xfe00 and <= 0xfe0f => 0,
                >= 0x2e80 => 1,
                _ when widths == null => .6,
                >= 32 and < 256 when widths[scalar] > 0 => widths[scalar]/1000d,
                _ => .55
            };
            var face = PdfSubstitution.FieldFace(font,scalar);
            int id = face?.FieldId(scalar) ?? 0;
            if (face == null && (family is not ("helvetica" or "times" or "courier") || scalar > 255))
                owner.Warn("font-substitution");
            var metric = (face,id,face?.FieldAdvance(id,fallback) ?? fallback);
            if (advances.Count < 4096) advances[scalar] = metric;
            return metric;
        }

        private double Next(string text,ref int at,ref PdfTrueType? previous,ref int left)
        {
            if (--owner.work < 0) throw new InvalidDataException("Document text layout limit.");
            int scalar = char.IsSurrogatePair(text,at) ? char.ConvertToUtf32(text,at) : text[at];
            at += scalar > 65535 ? 2 : 1;
            var (face,id,width) = Glyph(scalar);
            if (face != null && face == previous)
            {
                var pair = face.Kerning(left,id);
                width += pair.First.Advance+pair.Second.Advance;
            }
            previous = face;
            left = id;
            return Math.Clamp(width,0,5);
        }

        internal double Measure(string text,double size)
        {
            PdfTrueType? previous = null;
            int left = 0;
            double width = 0;
            for (int i = 0; i < text.Length;) width += Next(text,ref i,ref previous,ref left);
            return width*size;
        }

        internal List<string> Wrap(string text,double width,double size,int capacity)
        {
            var lines = new List<string>();
            text = text.ReplaceLineEndings("\n");
            int start = 0;
            while (start <= text.Length)
            {
                if (lines.Count >= capacity) { owner.Warn("text-clipped"); break; }
                int at = start, split = -1, left = 0;
                double used = 0;
                PdfTrueType? previous = null;
                while (at < text.Length && text[at] != '\n')
                {
                    int before = at;
                    if (text[at] is ' ' or '\t') split = at;
                    used += Next(text,ref at,ref previous,ref left)*size;
                    if (used <= width || before == start) continue;
                    at = split > start ? split : before;
                    break;
                }
                lines.Add(text[start..at].TrimEnd());
                if (at == text.Length) break;
                start = at;
                if (text[start] == '\n') start++;
                else while (start < text.Length && text[start] is ' ' or '\t') start++;
            }
            return lines;
        }
    }
}
