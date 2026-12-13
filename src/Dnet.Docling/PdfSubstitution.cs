namespace Dnet.Docling;

internal static partial class PdfMetrics
{
    internal static (string Family,bool Bold,bool Italic) Face(string name)
    {
        string id = name.ToLowerInvariant().Replace(" ","").Replace("-","").Replace(",","");
        bool bold = id.Contains("bold"), italic = id.Contains("oblique") || id.Contains("italic");
        foreach (string suffix in new[] { "mt", "bolditalic", "boldoblique", "italic", "oblique", "bold", "regular", "roman", "ps" })
            if (id.EndsWith(suffix,StringComparison.Ordinal)) id = id[..^suffix.Length];
        return (id switch
        {
            "arial" or "liberationsans" => "helvetica",
            "timesnewroman" or "timesnew" or "liberationserif" => "times",
            "couriernew" or "couriernewps" or "liberationmono" => "courier",
            _ => id
        },bold,italic);
    }
}

// One conversion owns the parsed faces and their shared decoding budget.
// PDF content streams already specify the visual glyph order and advances.
internal sealed class PdfSubstitution
{
    private readonly List<(string Name, PdfTrueType Font)> fonts = [];

    private readonly PdfTrueType.Budget budget;
    private long available = 64 * 1024 * 1024;

    internal PdfSubstitution(IReadOnlyDictionary<string,byte[]> sources, PdfTrueType.Budget budget)
    {
        if (sources.Count > 32) throw new ArgumentException("At most 32 substitute fonts.",nameof(sources));
        this.budget = budget;
        foreach (var (name,data) in sources)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || data == null || data.Length < 12 ||
                (available -= data.Length) < 0) throw new ArgumentException("Invalid font name or data size.",nameof(sources));
            try { fonts.Add((name,new PdfTrueType(data,false,default,budget))); }
            catch (ArgumentOutOfRangeException e) { throw new InvalidDataException("Malformed substitute font.",e); }
        }
    }

    internal bool TryEmbed(string name,byte[] bytes)
    {
        if (fonts.Exists(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase))) return true;
        if (fonts.Count >= 32 || bytes.Length < 12 || bytes.Length > available) return false;
        try { fonts.Add((name,new PdfTrueType(bytes,false,default,budget))); }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException or NotSupportedException)
        {
            return false;
        }
        available -= bytes.Length;
        return true;
    }

    internal bool HasFamily(string family) => fonts.Exists(f=>PdfMetrics.Face(f.Name).Family == family);

    internal IPdfOutlines Resolve(string name, IPdfOutlines? embedded)
    {
        var face = PdfMetrics.Face(name);
        int Rank(string candidate)
        {
            if (string.Equals(name,candidate,StringComparison.OrdinalIgnoreCase)) return 0;
            var other = PdfMetrics.Face(candidate);
            return 1 + (face.Family == other.Family ? 0 : 4) + (face.Bold == other.Bold ? 0 : 2)
                + (face.Italic == other.Italic ? 0 : 1);
        }
        return new Cascade(embedded,fonts.OrderBy(f => Rank(f.Name)).Select(f => f.Font).ToArray());
    }

    internal static PdfTrueType? FieldFace(IPdfOutlines? font,int code) => font switch
    {
        PdfTrueType face when face.FieldId(code) > 0 => face,
        Cascade cascade => cascade.FieldFace(code),
        _ => null
    };

    private sealed class Cascade(IPdfOutlines? embedded, PdfTrueType[] substitutes) : IPdfOutlines
    {
        public PdfTrueType? FieldFace(int code)
        {
            if (embedded != null) return PdfSubstitution.FieldFace(embedded,code);
            foreach (var face in substitutes)
                if (face.FieldId(code) > 0) return face;
            return null;
        }

        public DocumentGlyph? Place(int code,ReadOnlySpan<char> text,PdfMatrix origin,double height,double size,double scale,int rgb)
        {
            if (embedded?.Place(code,text,origin,height,size,scale,rgb) is { } original) return original;
            foreach (var font in substitutes)
                if (font.Place(code,text,origin,height,size,scale,rgb) is { } glyph) return glyph;
            return null;
        }
    }
}
