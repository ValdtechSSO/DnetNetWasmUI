namespace Dnet.Docling;

// Regenerated fields and Office previews share font lookups. The PDF
// advances remain authoritative for existing page text.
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
                var header = SfntTable(fontFile,"hhea"u8,true,faceIndex);
                horizontalMetrics = SfntTable(fontFile,"hmtx"u8,true,faceIndex);
                if (header.Length >= 36) metricCount = Math.Min(U16(header.Span,34),horizontalMetrics.Length/4);
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException) { }
        }
        if (metricCount == 0) return fallback;
        double width = U16(horizontalMetrics.Span,4*Math.Min(id,metricCount-1))/(double)units;
        return width <= 5 ? width : fallback;
    }

    internal readonly record struct ScriptMetrics(double Width,double Height,double Offset,double Rise);
    internal sealed record WordMetrics(double Ascent,double Descent,double Gap,ScriptMetrics Super,ScriptMetrics Sub)
    {
        internal static readonly WordMetrics Default = new(.85,.15,.2,
            new(2d/3,2d/3,0,1d/3),new(2d/3,2d/3,0,-1d/6));
    }

    private WordMetrics? wordMetrics;
    internal WordMetrics WordLayout => wordMetrics ??= ReadWordMetrics();

    private WordMetrics ReadWordMetrics()
    {
        ReadOnlyMemory<byte> Optional(ReadOnlySpan<byte> tag)
        {
            try { return SfntTable(fontFile,tag,true,faceIndex); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException) { return default; }
        }
        var os2 = Optional("OS/2"u8);
        var metrics = WordMetrics.Default;
        // USE_TYPO_METRICS selects sTypoAscender, sTypoDescender and
        // sTypoLineGap. Ignore invalid optional metrics independently.
        bool Line(ReadOnlySpan<byte> data,int offset)
        {
            if (data.Length < offset+6) return false;
            double up = S16(data,offset)/(double)units;
            double down = -S16(data,offset+2)/(double)units;
            double gap = S16(data,offset+4)/(double)units;
            if (up is < .25 or > 2 || down is < 0 or > 1 || up+down < .5 || gap is < 0 or > 1) return false;
            metrics = metrics with { Ascent = up, Descent = down, Gap = gap };
            return true;
        }
        if (os2.Length < 74 || U16(os2.Span,0) < 4 || (U16(os2.Span,62)&128) == 0 || !Line(os2.Span,68))
            Line(Optional("hhea"u8).Span,4);

        ScriptMetrics Script(int at,int direction,ScriptMetrics fallback)
        {
            if (os2.Length < at+8) return fallback;
            double width = S16(os2.Span,at)/(double)units;
            double height = S16(os2.Span,at+2)/(double)units;
            double offset = S16(os2.Span,at+4)/(double)units;
            double distance = S16(os2.Span,at+6)/(double)units;
            if (width is < .1 or > 1 || height is < .1 or > 1 || Math.Abs(offset) > 1 || distance is <= 0 or > 1)
                return fallback;
            return new(width,height,offset,direction*distance);
        }
        return metrics with { Super = Script(18,1,metrics.Super), Sub = Script(10,-1,metrics.Sub) };
    }

    private List<ReadOnlyMemory<byte>> Features(string tag)
    {
        fieldFeatures ??= [];
        if (fieldFeatures.TryGetValue(tag,out var found)) return found;
        var result = fieldFeatures[tag] = [];
        bool positioning = tag is "kern" or "mark" or "mkmk" or "ligatureMark";
        string name = tag == "ligatureMark" ? "mark" : tag;
        try
        {
            var data = positioning ? SfntTable(fontFile,"GPOS"u8,true,faceIndex) : simple.Substitutions;
            if (data.Length < 10 || U16(data.Span,0) != 1) return result;
            var features = data.Span[U16(data.Span,6)..];
            var lookups = data[U16(data.Span,8)..];
            int budget = 1024;
            for (int i = 0; i < U16(features,0) && --budget >= 0; i++)
            {
                int at = 2+6*i;
                if (features[at] != name[0] || features[at+1] != name[1] ||
                    features[at+2] != name[2] || features[at+3] != name[3]) continue;
                var feature = features[U16(features,at+4)..];
                for (int j = 0; j < U16(feature,2) && --budget >= 0; j++)
                {
                    int index = U16(feature,4+2*j);
                    if (index >= U16(lookups.Span,0)) continue;
                    var lookup = lookups[U16(lookups.Span,2+2*index)..];
                    int type = U16(lookup.Span,0), expected = tag switch { "kern"=>2, "mark"=>4, "mkmk"=>6, "ligatureMark"=>5, "calt"=>6, _=>1 };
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

    // Chaining context format 3, with a single substitution on the first input.
    internal int Alternate(ReadOnlySpan<int> glyphs,int position)
    {
        foreach (var table in Features("calt"))
        {
            try
            {
                var sub = table.Span;
                if (U16(sub,0) != 3) continue;
                int at = 2;
                if (!Matches(sub,ref at,glyphs,position-1,-1,false)) continue;
                int inputs = U16(sub,at);
                if (!Matches(sub,ref at,glyphs,position,1,true) ||
                    !Matches(sub,ref at,glyphs,position+inputs,1,false) ||
                    U16(sub,at) != 1 || U16(sub,at+2) != 0) continue;
                var gsub = simple.Substitutions.Span;
                var list = gsub[U16(gsub,8)..];
                int index = U16(sub,at+4);
                if (index >= U16(list,0)) continue;
                var lookup = list[U16(list,2+2*index)..];
                if (U16(lookup,0) != 1 || U16(lookup,2) != 0) continue;
                for (int i = 0; i < Math.Min(16,(int)U16(lookup,4)); i++)
                {
                    var rule = lookup[U16(lookup,6+2*i)..];
                    int slot = CoverageIndex(rule[U16(rule,2)..],glyphs[position]);
                    if (slot < 0) continue;
                    int result = U16(rule,0) switch
                    {
                        1 => (glyphs[position]+S16(rule,4))&65535,
                        2 when slot < U16(rule,4) => U16(rule,6+slot*2),
                        _ => 0
                    };
                    if (result > 0 && result < count) return result;
                }
            }
            catch (ArgumentOutOfRangeException) { }
        }
        return glyphs[position];

        static bool Matches(ReadOnlySpan<byte> table,ref int at,ReadOnlySpan<int> ids,int start,int step,bool required)
        {
            int length = U16(table,at);
            if (length > 16 || required && length == 0) return false;
            at += 2;
            for (int i = 0; i < length; i++,at += 2,start += step)
                if ((uint)start >= ids.Length || CoverageIndex(table[U16(table,at)..],ids[start]) < 0) return false;
            return true;
        }
    }

    internal bool HasAlternates => Features("calt").Count != 0;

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
        if (sequence.Length is < 2 or > 8 || sequence[0] != 'f' && simple.Substitutions.IsEmpty) return 0;
        try
        {
            string key = sequence.ToString();
            if (fieldLigatures.TryGetValue(key,out int cached)) return cached;
            if (fieldLigatures.Count >= 4096) return 0;
            int id = Ligature(simple.Unicode.Span,simple.Substitutions.Span,sequence);
            int resolved = id > 0 && id < count ? id : 0;
            fieldLigatures[key] = resolved;
            return resolved;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException) { return 0; }
    }

    // MarkLigPos adds a component array between the coverage and the anchor.
    internal (double X,double Y)? MarkOffset(int basis,int mark,bool stacked,int component = -1)
    {
        foreach (var table in Features(stacked ? "mkmk" : component >= 0 ? "ligatureMark" : "mark"))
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
                if (component >= 0)
                {
                    int offset = U16(bases,2+bi*2);
                    if (offset == 0) continue;
                    bases = bases[offset..];
                    if (component >= U16(bases,0)) continue;
                    bi = component;
                }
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

    internal readonly record struct Adjustment(double X,double Y,double Advance);

    // PairPos formats 1 and 2. Device offsets count towards record size,
    // but design coordinates are sufficient for unhinted horizontal text.
    internal (Adjustment First,Adjustment Second) Kerning(int left,int right)
    {
        try
        {
            foreach (var table in Features("kern"))
            {
                var sub = table.Span;
                int a = U16(sub,4), b = U16(sub,6);
                if ((a|b) is 0 or > 255) continue;
                int sizeA = 2*System.Numerics.BitOperations.PopCount((uint)a);
                int stride = sizeA+2*System.Numerics.BitOperations.PopCount((uint)b);
                int slot = CoverageIndex(sub[U16(sub,2)..],left);
                if (slot < 0) continue;
                if (U16(sub,0) == 1 && slot < U16(sub,8))
                {
                    var set = sub[U16(sub,10+slot*2)..];
                    int low = 0, high = U16(set,0);
                    while (low < high)
                    {
                        int mid = (low+high)/2, at = 2+mid*(stride+2);
                        int second = U16(set,at);
                        if (second == right)
                        {
                            var pair = set.Slice(at+2,stride);
                            return (Read(pair,a),Read(pair[sizeA..],b));
                        }
                        if (second < right) low = mid+1;
                        else high = mid;
                    }
                }
                else if (U16(sub,0) == 2)
                {
                    int first = Class(sub[U16(sub,8)..],left), second = Class(sub[U16(sub,10)..],right);
                    int columns = U16(sub,14);
                    if ((uint)first >= U16(sub,12) || (uint)second >= columns) continue;
                    long offset = 16+((long)first*columns+second)*stride;
                    if (offset+stride > sub.Length) continue;
                    var pair = sub.Slice((int)offset,stride);
                    return (Read(pair,a),Read(pair[sizeA..],b));
                }
            }
        }
        catch (ArgumentOutOfRangeException) { }
        return default;

        Adjustment Read(ReadOnlySpan<byte> record,int format)
        {
            int at = 0;
            double x = (format&1) == 0 ? 0 : S16(record,0)/(double)units;
            if ((format&1) != 0) at += 2;
            double y = (format&2) == 0 ? 0 : S16(record,at)/(double)units;
            if ((format&2) != 0) at += 2;
            double advance = (format&4) == 0 ? 0 : S16(record,at)/(double)units;
            return new(x,y,advance);
        }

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
