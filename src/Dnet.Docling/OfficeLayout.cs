namespace Dnet.Docling;

// One set of metrics and line-breaking rules per document. Font objects and
// the measurement budget are shared by all pages, cells and placeholders.
internal sealed class OfficeLayout(Dictionary<string,string> metadata)
{
    private PdfSubstitution? fonts;
    private readonly Dictionary<string,Face> faces = new(StringComparer.OrdinalIgnoreCase);
    private int shapeBudget = 200000;
    private int work = 16*1024*1024;

    internal void UseFonts(IReadOnlyDictionary<string,byte[]> sources) =>
        fonts = new PdfSubstitution(sources,new PdfTrueType.Budget());

    // Word stores embedded TrueType faces in the font table. The OOXML
    // obfuscation key is the reversed GUID byte sequence, repeated twice.
    internal void ReadWordFonts(Package file)
    {
        const string part = "word/fontTable.xml";
        if (!file.Has(part)) return;
        var relations = file.Relations(part);
        foreach (var entry in file.Xml(part).All("font"))
        {
            string name = entry.Attr("name");
            foreach (var item in entry.Children)
            {
                string? suffix = item.Name switch
                {
                    "embedRegular"=>"", "embedBold"=>"-Bold", "embedItalic"=>"-Italic",
                    "embedBoldItalic"=>"-Bold-Italic", _=>null
                };
                if (suffix == null) continue;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 240 ||
                    !relations.TryGetValue(item.Attr("r:id"),out var path) || !path.StartsWith("word/fonts/",StringComparison.Ordinal) ||
                    !file.Has(path))
                {
                    Warn("embedded-font");
                    continue;
                }
                var bytes = file.Bytes(path);
                if (item.Attr("fontKey") is { Length: > 0 } key)
                {
                    if (bytes.Length < 32 || !Guid.TryParse(key,out var guid)) { Warn("embedded-font"); continue; }
                    var mask = guid.ToByteArray(bigEndian:true);
                    for (int i = 0; i < 32; i++) bytes[i] ^= mask[15-i%16];
                }
                fonts ??= new PdfSubstitution(new Dictionary<string,byte[]>(),new PdfTrueType.Budget());
                if (!fonts.TryEmbed(name+suffix,bytes)) Warn("embedded-font");
            }
        }
    }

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
        if (fonts != null && name.Length > 0 && !fonts.HasFamily(family.Family)) Warn("font-substitution");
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

        // Preserve the average advance of the requested family when the
        // only available substitute is its Office counterpart. Ratios are
        // estimates from Latin pangrams, not per-character font tables.
        private readonly Dictionary<PdfTrueType,double> adjustments = [];
        private double Adjustment(PdfTrueType? face)
        {
            if (face == null || family is not ("calibri" or "cambria")) return 1;
            if (adjustments.TryGetValue(face,out double factor)) return factor;
            return adjustments[face] = (family,owner.fonts?.FamilyOf(face)) switch
            {
                ("cambria","calibri") => 1.055,
                ("calibri","cambria") => 1/1.055,
                _ => 1
            };
        }

        internal PdfTrueType.WordMetrics WordMetrics(int scalar) =>
            font == null ? PdfTrueType.WordMetrics.Default : Glyph(scalar).Font?.WordLayout ?? PdfTrueType.WordMetrics.Default;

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
            return Math.Clamp(width*Adjustment(face),0,5);
        }

        // A positioned Word run can use the same bidi, GSUB and GPOS
        // pipeline as a regenerated widget. Preserve logical extraction text.
        internal List<PdfText.FieldGlyph>? Shape(string text,bool joinsPrevious = false,bool joinsNext = false)
        {
            if (font == null || text.Length is 0 or > 2048) return null;
            if (owner.shapeBudget < text.Length) { owner.Warn("font-substitution"); return null; }
            owner.shapeBudget -= text.Length;
            var shaped = PdfText.ShapeLine(text,false,font,code=>Glyph(code).Advance,joinsPrevious,joinsNext);
            if (shaped.Count == 0) return null;
            List<PdfText.FieldGlyph>? expanded = null;
            for (int i = 0; i < shaped.Count; i++)
            {
                var g = shaped[i];
                if (g.Face == null) return null;
                int first = char.IsSurrogatePair(g.Text,0) ? 2 : g.Components;
                if (g.Text.Length <= first) { expanded?.Add(g); continue; }
                expanded ??= shaped.GetRange(0,i);
                expanded.Add(g with { Text = g.Text[..first] });
                int previous = 0;
                double dx = 0, dy = 0;
                foreach (var mark in g.Text.AsSpan(first).EnumerateRunes())
                {
                    if (System.Text.Rune.GetUnicodeCategory(mark) != System.Globalization.UnicodeCategory.NonSpacingMark)
                        return null;
                    int id = g.Face.FieldId(mark.Value);
                    if (id == 0) return null;
                    (dx,dy) = PdfText.PlaceMark(g,previous,id,dx,dy);
                    // The drawing pen has already advanced past the base.
                    expanded.Add(new(mark.ToString(),mark.Value,g.Face,id,0,
                        OffsetX:g.OffsetX+dx-g.Advance,OffsetY:g.OffsetY+dy));
                    previous = id;
                }
            }
            var result = expanded ?? shaped;
            for (int i = 0; i < result.Count; i++)
            {
                var glyph = result[i];
                double factor = Adjustment(glyph.Face);
                if (factor != 1) result[i] = glyph with { Advance = glyph.Advance*factor, OffsetX = glyph.OffsetX*factor };
            }
            return result;
        }

        internal static IReadOnlyList<DocumentGlyph> Place(List<PdfText.FieldGlyph>? glyphs,
            double x,double top,double size,double width,int rgb,double ascent = .85,double stretch = 1)
        {
            if (glyphs == null) return [];
            double advance = glyphs.Sum(g=>g.Advance)*size;
            if (advance <= 0) return [];
            double scale = Math.Min(stretch,width/advance);
            var outlines = new List<DocumentGlyph>(glyphs.Count);
            foreach (var g in glyphs)
            {
                if (string.IsNullOrWhiteSpace(g.Text)) { x += g.Advance*size*scale; continue; }
                var origin = PdfMatrix.Identity.Shift(x+g.OffsetX*size*scale,-top-size*(ascent-g.OffsetY));
                if (g.Face!.PlaceGlyph(g.Id,g.Code,g.Text,origin,0,size,scale,rgb) is not { } glyph) return [];
                outlines.Add(glyph);
                x += g.Advance*size*scale;
            }
            return outlines.AsReadOnly();
        }

        internal double Measure(string text,double size)
        {
            PdfTrueType? previous = null;
            int left = 0;
            double width = 0;
            for (int i = 0; i < text.Length;) width += Next(text,ref i,ref previous,ref left);
            return width*size;
        }

        private static bool EastAsian(char ch) => ch is >= '\u2e80' and <= '\u9fff' or >= '\uac00' and <= '\ud7af'
            or >= '\uf900' and <= '\ufaff' or >= '\uff01' and <= '\uff60';

        internal static bool HasEastAsianText(string text) => text.Any(EastAsian);

        internal List<string> Wrap(string text,double width,double size,int capacity,List<int>? starts=null)
        {
            if (!TryWrap(text,width,size,capacity,out var lines,starts)) owner.Warn("text-clipped");
            return lines;
        }

        // Probing a smaller size must not flag clipping until the final layout is known.
        internal bool TryWrap(string text,double width,double size,int capacity,out List<string> lines,List<int>? starts=null)
        {
            lines = [];
            text = text.ReplaceLineEndings("\n");
            int start = 0;
            while (start <= text.Length)
            {
                if (lines.Count >= capacity) return false;
                int at = start, split = -1, left = 0, prior = -1;
                double used = 0;
                PdfTrueType? previous = null;
                while (at < text.Length && text[at] != '\n')
                {
                    int before = at;
                    if (text[at] is ' ' or '\t') split = at;
                    else if (prior >= 0 && (EastAsian(text[prior]) || EastAsian(text[at])) &&
                        !"（［｛〈《「『【〔“‘".Contains(text[prior]) && !"、。，．！？：；）］｝〉》」』】〕”’".Contains(text[at]))
                        split = at;
                    // A font may have separate glyphs for a base and its marks.
                    // Measure the entire grapheme before choosing a line break.
                    int end = at+1;
                    if (text[at] >= 128 || end < text.Length && text[end] >= 128)
                        end = at+System.Globalization.StringInfo.GetNextTextElementLength(text,at);
                    do used += Next(text,ref at,ref previous,ref left)*size; while (at < end);
                    prior = before;
                    if (used <= width || before == start) continue;
                    at = split > start ? split : before;
                    break;
                }
                starts?.Add(start);
                lines.Add(text[start..at].TrimEnd());
                if (at == text.Length) break;
                start = at;
                if (text[start] == '\n') start++;
                else while (start < text.Length && text[start] is ' ' or '\t') start++;
            }
            return true;
        }
    }
}
