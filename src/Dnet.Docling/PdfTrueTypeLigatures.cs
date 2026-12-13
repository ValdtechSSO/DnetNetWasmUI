namespace Dnet.Docling;

internal sealed partial class PdfTrueType
{
    // One PDF character code may expand to several Unicode characters. Only
    // substitute an exact match within that code, never across placed glyphs.
    private static int Ligature(ReadOnlySpan<byte> map,ReadOnlySpan<byte> gsub,ReadOnlySpan<char> text)
    {
        if (!gsub.IsEmpty)
        {
            Span<int> glyphs = stackalloc int[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsSurrogate(text[i])) return 0;
                glyphs[i] = GlyphAt(map,text[i]);
            }
            try
            {
                if (!glyphs.Contains(0) && MatchLigature(gsub,glyphs) is > 0 and var id) return id;
            }
            catch (ArgumentOutOfRangeException) { } // Ignore truncated optional tables.
        }
        int scalar = text switch
        {
            "ff" => 0xfb00, "fi" => 0xfb01, "fl" => 0xfb02, "ffi" => 0xfb03, "ffl" => 0xfb04, _ => 0
        };
        return scalar == 0 ? 0 : GlyphAt(map,scalar);
    }

    private static int MatchLigature(ReadOnlySpan<byte> table,ReadOnlySpan<int> glyphs)
    {
        if (U16(table,0) != 1) return 0;
        var features = table[U16(table,6)..];
        var lookups = table[U16(table,8)..];
        int budget = 1024;
        for (int f = 0; f < U16(features,0) && --budget >= 0; f++)
        {
            int record = 2+6*f;
            var tag = features.Slice(record,4);
            if (!tag.SequenceEqual("liga"u8) && !tag.SequenceEqual("rlig"u8) && !tag.SequenceEqual("clig"u8)) continue;
            var feature = features[U16(features,record+4)..];
            for (int i = 0; i < U16(feature,2) && --budget >= 0; i++)
            {
                int index = U16(feature,4+2*i);
                if (index >= U16(lookups,0)) continue;
                var lookup = lookups[U16(lookups,2+2*index)..];
                int type = U16(lookup,0);
                if (type is not (4 or 7)) continue;
                for (int j = 0; j < U16(lookup,4) && --budget >= 0; j++)
                {
                    var sub = lookup[U16(lookup,6+2*j)..];
                    if (type == 7)
                    {
                        if (U16(sub,0) != 1 || U16(sub,2) != 4) continue;
                        sub = sub[I32(sub,4)..];
                    }
                    if (U16(sub,0) != 1) continue;
                    int slot = CoverageIndex(sub[U16(sub,2)..],glyphs[0]);
                    if ((uint)slot >= U16(sub,4)) continue;
                    var set = sub[U16(sub,6+2*slot)..];
                    for (int k = 0; k < U16(set,0) && --budget >= 0; k++)
                    {
                        var rule = set[U16(set,2+2*k)..];
                        if (U16(rule,2) != glyphs.Length) continue;
                        int c = 1;
                        while (c < glyphs.Length && U16(rule,2+2*c) == glyphs[c]) c++;
                        if (c == glyphs.Length) return U16(rule,0);
                    }
                }
            }
        }
        return 0;
    }

    private static int CoverageIndex(ReadOnlySpan<byte> coverage,int glyph)
    {
        int format = U16(coverage,0);
        if (format is not (1 or 2)) return -1;
        int lo = 0, hi = U16(coverage,2);
        while (lo < hi)
        {
            int m = (lo+hi)/2, at = 4+m*(format == 1 ? 2 : 6);
            int start = U16(coverage,at);
            if (glyph < start) hi = m;
            else if (glyph > (format == 1 ? start : U16(coverage,at+2))) lo = m+1;
            else return format == 1 ? m : U16(coverage,at+4)+glyph-start;
        }
        return -1;
    }
}
