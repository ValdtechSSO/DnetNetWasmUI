namespace Dnet.Docling;

// OpenType gvar. PDF positions and advances remain authoritative. Decode the
// four phantom point deltas to consume each run but omit them from outlines.
internal sealed partial class PdfTrueType
{
    private ReadOnlyMemory<byte> gvar;
    private double[] coordinates = [];

    internal IReadOnlyList<DocumentFontAxis> SetInstance(ReadOnlyMemory<byte> font,string name,
        IReadOnlyDictionary<(string Font,string Tag),double>? settings)
    {
        try
        {
            var table = SfntTable(font,"gvar"u8,optional:true);
            var b = table.Span;
            if (b.Length < 20 || I32(b,0) != 0x10000 || U16(b,12) != count || U16(b,14) > 1) return [];
            int axes = U16(b,4);
            if (axes is < 1 or > 64 || I32(b,16) < 20+(count+1)*(U16(b,14) == 1 ? 4 : 2) ||
                I32(b,16) > b.Length) return [];
            coordinates = PdfCff.Coordinates(font,axes,name,settings,out var available);
            if (coordinates.Any(c => c != 0)) gvar = table;
            return available;
        }
        catch (ArgumentOutOfRangeException) { return []; }
    }

    private int VariationOffset(int glyph)
    {
        var b = gvar.Span;
        int offset = U16(b,14) == 1 ? I32(b,20+4*glyph) : U16(b,20+2*glyph)*2;
        int start = I32(b,16);
        if (offset < 0 || offset > b.Length-start) throw Invalid();
        return start+offset;
    }

    private (double X,double Y)[]? Variation(int glyph, int n, ReadOnlySpan<int> xs,
        ReadOnlySpan<int> ys, ReadOnlySpan<byte> contours)
    {
        try
        {
            int start = VariationOffset(glyph), end = VariationOffset(glyph+1);
            if (start == end) return null;
            var data = gvar.Span[start..end];
            int flags = U16(data,0), offset = U16(data,2), tuples = flags&4095;
            if (offset < 4 || (flags&0x7000) != 0 || (budget.VariationWork -= (n+4+coordinates.Length)*tuples+n) < 0)
                throw Invalid();
            var headers = data[..offset];
            int at = 4;
            int[]? shared = (flags&32768) != 0 ? Points(data,ref offset,n+4) : null;
            var result = new (double X,double Y)[n];
            var dx = new double[n+4];
            var dy = new double[n+4];
            for (int tuple = 0; tuple < tuples; tuple++)
            {
                int size = U16(headers,at), kind = U16(headers,at+2);
                at += 4;
                var packed = data.Slice(offset,size);
                offset += size;
                double factor = Scalar(headers,ref at,kind);
                if (factor == 0) continue;
                int pos = 0;
                var indices = (kind&8192) != 0 ? Points(packed,ref pos,n+4) : shared;
                Deltas(packed,ref pos,indices,dx);
                Deltas(packed,ref pos,indices,dy);
                if (indices != null && !contours.IsEmpty)
                {
                    Interpolate(contours,xs,dx);
                    Interpolate(contours,ys,dy);
                }
                for (int i = 0; i < n; i++)
                    if (!double.IsNaN(dx[i])) result[i] = (result[i].X+factor*dx[i],result[i].Y+factor*dy[i]);
            }
            return result;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or InvalidDataException)
        {
            // A damaged optional tuple must not discard the entire base glyph.
            return null;
        }
    }

    private double Scalar(ReadOnlySpan<byte> header,ref int at,int kind)
    {
        int length = coordinates.Length*2;
        ReadOnlySpan<byte> peak;
        if ((kind&32768) != 0)
        {
            peak = header.Slice(at,length);
            at += length;
        }
        else
        {
            int i = kind&4095;
            var b = gvar.Span;
            int start = I32(b,8);
            if (i >= U16(b,6) || start < 0 || start > b.Length) throw Invalid();
            peak = b.Slice(start+i*length,length);
        }
        bool intermediate = (kind&16384) != 0;
        var bounds = intermediate ? header.Slice(at,2*length) : default;
        at += bounds.Length;
        double scalar = 1;
        for (int j = 0; j < length; j += 2)
        {
            double v = coordinates[j/2];
            int p = S16(peak,j);
            int lo = intermediate ? S16(bounds,j) : Math.Min(0,p);
            int hi = intermediate ? S16(bounds,length+j) : Math.Max(0,p);
            if (lo < -16384 || hi > 16384 || lo > p || p > hi) throw Invalid();
            if (p == 0 || v == p || lo < 0 && hi > 0) continue;
            if (v <= lo || v >= hi) return 0;
            scalar *= v < p ? (v-lo)/(p-lo) : (hi-v)/(hi-p);
        }
        return scalar;
    }

    private static int Byte(ReadOnlySpan<byte> data,ref int at) => data.Slice(at++,1)[0];

    private static int[]? Points(ReadOnlySpan<byte> data,ref int at,int size)
    {
        int n = Byte(data,ref at);
        if (n == 0) return null;
        if (n >= 128) n = (n-128)*256 + Byte(data,ref at);
        if (n == 0 || n > size) throw Invalid();
        var indices = new int[n];
        int point = 0;
        for (int i = 0; i < n;)
        {
            int run = Byte(data,ref at), stop = i+1+(run&127);
            if (stop > n) throw Invalid();
            while (i < stop)
            {
                int step = run >= 128 ? U16(data,at) : Byte(data,ref at);
                if (run >= 128) at += 2;
                if (step == 0 && i != 0 || (point += step) >= size) throw Invalid();
                indices[i++] = point;
            }
        }
        return indices;
    }

    private static void Deltas(ReadOnlySpan<byte> data,ref int at,int[]? indices,double[] values)
    {
        if (indices != null) Array.Fill(values,double.NaN);
        int n = indices?.Length ?? values.Length;
        for (int i = 0; i < n;)
        {
            int run = Byte(data,ref at), stop = i+1+(run&63);
            if (stop > n) throw Invalid();
            while (i < stop)
            {
                int delta = 0;
                if (run < 64) delta = (sbyte)Byte(data,ref at);
                else if (run < 128) { delta = S16(data,at); at += 2; }
                values[indices?[i] ?? i] = delta;
                i++;
            }
        }
    }

    // Infer missing displacements independently on each axis of a closed
    // contour, always relative to the original unadjusted coordinate.
    private static void Interpolate(ReadOnlySpan<byte> contours,ReadOnlySpan<int> positions,double[] values)
    {
        int start = 0;
        for (int c = 0; c < contours.Length; c += 2)
        {
            int end = U16(contours,c);
            if (end < start || end >= positions.Length) throw Invalid();
            int first = start;
            while (first <= end && double.IsNaN(values[first])) first++;
            if (first <= end)
            {
                int prev = first;
                for (int i = first+1; i <= end+1; i++)
                {
                    int next = i > end ? first : i;
                    if (double.IsNaN(values[next])) continue;
                    int a = prev, b = next;
                    if (positions[a] > positions[b]) (a,b) = (b,a);
                    int x = positions[a], y = positions[b];
                    int stop = i > end ? end+1+first-start : i;
                    for (int k = prev+1; k < stop; k++)
                    {
                        int index = k > end ? start+k-end-1 : k;
                        int v = positions[index];
                        values[index] = x == y ? (values[a] == values[b] ? values[a] : 0)
                            : v <= x ? values[a] : v >= y ? values[b]
                            : values[a]+(values[b]-values[a])*(v-x)/(y-x);
                    }
                    prev = next;
                }
            }
            start = end+1;
        }
    }
}
