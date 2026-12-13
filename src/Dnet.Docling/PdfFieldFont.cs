namespace Dnet.Docling;

// Font metrics and layout lookups are only used when generating a new
// field appearance. The PDF advances remain authoritative for page text.
internal sealed partial class PdfTrueType
{
    private ReadOnlyMemory<byte> horizontalMetrics;
    private int metricCount = -1;
    private readonly Dictionary<string,int> fieldLigatures = [];
    private Dictionary<string,List<ReadOnlyMemory<byte>>>? fieldFeatures;

    internal int FieldId(int scalar)
    {
        if (cid || simple.Unicode.IsEmpty) return 0;
        try
        {
            int id = GlyphAt(simple.Unicode.Span,scalar);
            return id > 0 && id < count ? id : 0;
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidDataException) { return 0; }
    }

    internal double FieldAdvance(int id,double fallback)
    {
        if (metricCount < 0)
        {
            metricCount = 0;
            try
            {
                var header = SfntTable(fontFile,"hhea"u8,true);
                horizontalMetrics = SfntTable(fontFile,"hmtx"u8,true);
                if (header.Length >= 36) metricCount = Math.Min(U16(header.Span,34),horizontalMetrics.Length/4);
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException) { }
        }
        if (metricCount == 0) return fallback;
        double width = U16(horizontalMetrics.Span,4*Math.Min(id,metricCount-1))/(double)units;
        return width <= 5 ? width : fallback;
    }

    private List<ReadOnlyMemory<byte>> Features(string tag)
    {
        fieldFeatures ??= [];
        if (fieldFeatures.TryGetValue(tag,out var found)) return found;
        var result = fieldFeatures[tag] = [];
        bool positioning = tag is "kern" or "mark" or "mkmk";
        try
        {
            var data = positioning ? SfntTable(fontFile,"GPOS"u8,true) : simple.Substitutions;
            if (data.Length < 10 || U16(data.Span,0) != 1) return result;
            var features = data.Span[U16(data.Span,6)..];
            var lookups = data[U16(data.Span,8)..];
            int budget = 1024;
            for (int i = 0; i < U16(features,0) && --budget >= 0; i++)
            {
                int at = 2+6*i;
                if (features[at] != tag[0] || features[at+1] != tag[1] ||
                    features[at+2] != tag[2] || features[at+3] != tag[3]) continue;
                var feature = features[U16(features,at+4)..];
                for (int j = 0; j < U16(feature,2) && --budget >= 0; j++)
                {
                    int index = U16(feature,4+2*j);
                    if (index >= U16(lookups.Span,0)) continue;
                    var lookup = lookups[U16(lookups.Span,2+2*index)..];
                    int type = U16(lookup.Span,0), expected = tag switch { "kern"=>2, "mark"=>4, "mkmk"=>6, _=>1 };
                    for (int k = 0; k < U16(lookup.Span,4) && --budget >= 0; k++)
                    {
                        var sub = lookup[U16(lookup.Span,6+2*k)..];
                        if (type == (positioning ? 9 : 7))
                        {
                            if (U16(sub.Span,0) != 1 || U16(sub.Span,2) != expected) continue;
                            sub = sub[I32(sub.Span,4)..];
                        }
                        else if (type != expected) continue;
                        result.Add(sub);
                        if (result.Count >= 32) return result;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            result.Clear();
        }
        return result;
    }

    internal int Contextual(int id,string feature,int presentation)
    {
        try
        {
            foreach (var table in Features(feature))
            {
                var sub = table.Span;
                int at = CoverageIndex(sub[U16(sub,2)..],id);
                if (at < 0) continue;
                int target = U16(sub,0) switch
                {
                    1 => (id+S16(sub,4))&65535,
                    2 when at < U16(sub,4) => U16(sub,6+2*at),
                    _ => 0
                };
                if (target > 0 && target < count) return target;
            }
        }
        catch (ArgumentOutOfRangeException) { }
        return FieldId(presentation) is > 0 and var alternative ? alternative : id;
    }

    internal int FieldLigature(ReadOnlySpan<char> sequence)
    {
        try
        {
            string key = sequence.ToString();
            if (fieldLigatures.TryGetValue(key,out int cached)) return cached;
            int id = Ligature(simple.Unicode.Span,simple.Substitutions.Span,sequence);
            return fieldLigatures[key] = id > 0 && id < count ? id : 0;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException) { return 0; }
    }

    // MarkBasePos and MarkMarkPos format 1 share the same anchor array layout.
    internal (double X,double Y)? MarkOffset(int basis,int mark,bool stacked)
    {
        foreach (var table in Features(stacked ? "mkmk" : "mark"))
        {
            try
            {
                var sub = table.Span;
                if (U16(sub,0) != 1) continue;
                int mi = CoverageIndex(sub[U16(sub,2)..],mark);
                int bi = CoverageIndex(sub[U16(sub,4)..],basis);
                var marks = sub[U16(sub,8)..];
                var bases = sub[U16(sub,10)..];
                if ((uint)mi >= U16(marks,0) || (uint)bi >= U16(bases,0)) continue;
                int classes = U16(sub,6), column = U16(marks,2+mi*4);
                long slot = (long)bi*classes+column;
                if (column >= classes || 4+2*slot > bases.Length) continue;
                int m = U16(marks,4+mi*4), b = U16(bases,2+2*(int)slot);
                if (m == 0 || b == 0 || U16(marks,m) is < 1 or > 3 || U16(bases,b) is < 1 or > 3) continue;
                return ((S16(bases,b+2)-S16(marks,m+2))/(double)units,
                        (S16(bases,b+4)-S16(marks,m+4))/(double)units);
            }
            catch (ArgumentOutOfRangeException) { }
        }
        return null;
    }

    // PairPos formats 1 and 2, horizontal advance of the first glyph.
    internal double Kerning(int left,int right)
    {
        try
        {
            foreach (var table in Features("kern"))
            {
                var sub = table.Span;
                if (U16(sub,4) != 4 || U16(sub,6) != 0) continue;
                int slot = CoverageIndex(sub[U16(sub,2)..],left);
                if (slot < 0) continue;
                if (U16(sub,0) == 1 && slot < U16(sub,8))
                {
                    var set = sub[U16(sub,10+slot*2)..];
                    int low = 0, high = U16(set,0);
                    while (low < high)
                    {
                        int mid = (low+high)/2, at = 2+mid*4;
                        int second = U16(set,at);
                        if (second == right) return S16(set,at+2)/(double)units;
                        if (second < right) low = mid+1;
                        else high = mid;
                    }
                }
                else if (U16(sub,0) == 2)
                {
                    int first = Class(sub[U16(sub,8)..],left), second = Class(sub[U16(sub,10)..],right);
                    int columns = U16(sub,14);
                    if ((uint)first >= U16(sub,12) || (uint)second >= columns) continue;
                    long index = (long)first*columns+second;
                    if (16+index*2+2 <= sub.Length) return S16(sub,16+(int)index*2)/(double)units;
                }
            }
        }
        catch (ArgumentOutOfRangeException) { }
        return 0;

        static int Class(ReadOnlySpan<byte> table,int id)
        {
            if (U16(table,0) == 1)
            {
                int offset = id-U16(table,2);
                return (uint)offset < U16(table,4) ? U16(table,6+2*offset) : 0;
            }
            if (U16(table,0) != 2) return -1;
            int lo = 0, hi = U16(table,2);
            while (lo < hi)
            {
                int mid = (lo+hi)/2, at = 4+mid*6;
                if (id < U16(table,at)) hi = mid;
                else if (id > U16(table,at+2)) lo = mid+1;
                else return U16(table,at+4);
            }
            return 0;
        }
    }
}
