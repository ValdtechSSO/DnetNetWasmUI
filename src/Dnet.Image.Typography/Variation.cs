using static Dnet.Image.Text;

namespace Dnet.Image.Typography;

/// <summary>A TrueType design axis, expressed in unnormalized design units.</summary>
public readonly record struct FontAxis(string Tag, float Minimum, float Default, float Maximum);

internal sealed partial class TrueType
{
    internal FontAxis[] Axes { get; private set; } = [];
    private Table gvar;
    private float[] coordinates = [];
    private int?[] widthDeltas = [];

    private void ReadAxes(Table fvar, Table avar, Table variations, IReadOnlyDictionary<string,float>? values)
    {
        int count = fvar.Length == 0 ? 0 : fvar.U16(8);
        if (count > 64 || count != 0 && (fvar.U16(0) != 1 || fvar.U16(10) < 20)) throw Invalid();
        Axes = new FontAxis[count];
        var normalized = new float[count];
        int found = 0, pos = 8;
        bool active = false;
        for (int i = 0; i < count; i++)
        {
            int p = fvar.U16(4) + fvar.U16(10)*i;
            float Fixed(int k) => fvar.S16(k) + fvar.U16(k+2)/65536f;
            string tag = new string([(char)fvar.U8(p), (char)fvar.U8(p+1), (char)fvar.U8(p+2), (char)fvar.U8(p+3)]);
            float min = Fixed(p+4), origin = Fixed(p+8), max = Fixed(p+12);
            if (!(min <= origin && origin <= max)) throw Invalid();
            Axes[i] = new(tag, min, origin, max);
            float n = 0;
            if (values != null && values.TryGetValue(tag, out float value))
            {
                found++;
                if (!float.IsFinite(value) || value < min || value > max) throw new ArgumentOutOfRangeException(nameof(values), tag);
                if (value != origin) n = (value-origin)/(value > origin ? max-origin : origin-min);
            }
            if (avar.Length > 0 && values?.Count > 0)
            {
                if (avar.U16(0) != 1 || avar.U16(6) != count) throw new NotSupportedException("Expected avar version 1.");
                int size = avar.U16(pos);
                pos += 2;
                float lastX = -2, lastY = -1, mapped = n;
                for (int k = 0; k < size; k++, pos += 4)
                {
                    float x = avar.S16(pos)/16384f, y = avar.S16(pos+2)/16384f;
                    if (x <= lastX || x is < -1 or > 1 || y is < -1 or > 1) throw Invalid();
                    if (lastX < n && n <= x) mapped = lastY + (y-lastY)*(n-lastX)/(x-lastX);
                    lastX = x;
                    lastY = y;
                }
                n = mapped;
            }
            normalized[i] = n;
            active |= n != 0;
        }
        if (found != (values?.Count ?? 0)) throw new ArgumentException("Unknown font axis.", nameof(values));
        if (!active) return;
        gvar = variations;
        if (gvar.Length == 0 || gvar.U16(0) != 1 || gvar.U16(4) != count || gvar.U16(12) != glyphCount)
            throw new NotSupportedException("Expected matching TrueType gvar data.");
        coordinates = normalized;
        widthDeltas = new int?[glyphCount];
    }

    private static int[]? ReadIndices(Table data, ref int pos, int limit)
    {
        int count = data.U8(pos++);
        if ((count & 128) != 0) count = (count & 127)*256 + data.U8(pos++);
        if (count == 0) return null;
        if (count > limit) throw Invalid();
        int[] points = new int[count];
        int k = 0, point = 0;
        while (k < count)
        {
            int flags = data.U8(pos++), run = 1 + (flags & 127);
            if (k + run > count) throw Invalid();
            for (int j = 0; j < run; j++)
            {
                if (flags < 128) point += data.U8(pos++);
                else { point += data.U16(pos); pos += 2; }
                if (point >= limit || k > 0 && point <= points[k-1]) throw Invalid();
                points[k++] = point;
            }
        }
        return points;
    }

    private static float[] ReadDeltas(Table data, ref int pos, int count, int[]? indices)
    {
        var result = new float[count];
        int n = indices?.Length ?? count;
        for (int i = 0; i < n;)
        {
            int flags = data.U8(pos++), run = 1 + (flags & 63);
            if (i + run > n) throw Invalid();
            for (int j = 0; j < run; j++, i++)
            {
                int id = indices == null ? i : indices[i];
                if ((flags & 128) != 0) continue;
                if ((flags & 64) == 0) result[id] = (sbyte)data.U8(pos++);
                else { result[id] = data.S16(pos); pos += 2; }
            }
        }
        return result;
    }

    // TrueType IUP interpolates untouched points per axis, wrapping within each contour.
    private static void Interpolate(Point[] source, int[] ends, int[] indices, float[] deltas, bool horizontal)
    {
        float At(int i) => horizontal ? source[i].X : source[i].Y;
        int start = 0, k = 0;
        foreach (int end in ends)
        {
            int first = k;
            while (k < indices.Length && indices[k] <= end) k++;
            for (int i = first; i < k; i++)
            {
                int a = indices[i], b = indices[i+1 == k ? first : i+1];
                float x = At(a), y = At(b), l = deltas[a], r = deltas[b];
                if (x > y) { (x,y) = (y,x); (l,r) = (r,l); }
                int Next(int j) => j == end ? start : j+1;
                for (int j = Next(a); j != b; j = Next(j))
                {
                    float value = At(j);
                    deltas[j] = x == y ? (l == r ? l : 0) : value <= x ? l : value >= y ? r : l+(r-l)*(value-x)/(y-x);
                }
            }
            start = end+1;
        }
    }

    private int Vary(int id, Point[] source, int[] ends, Point[]? output)
    {
        bool large = (gvar.U16(14) & 1) != 0;
        int Offset(int index) => large ? gvar.U32(20+4*index) : 2*gvar.U16(20+2*index);
        int start = Offset(id), size = Offset(id+1)-start;
        if (size == 0) return 0;
        var data = gvar.Slice(gvar.U32(16)+start, size);
        int count = source.Length+4, tuples = data.U16(0) & 4095, pos = data.U16(2), h = 4;
        if ((long)count*tuples > 2_000_000) throw Invalid();
        var headers = data.Slice(0,pos);
        int[]? shared = (data.U16(0) & 0x8000) != 0 ? ReadIndices(data, ref pos, count) : null;
        var sum = new Point[count];
        int bytes = coordinates.Length*2;
        for (int k = 0; k < tuples; k++)
        {
            int length = headers.U16(h), flags = headers.U16(h+2);
            h += 4;
            var payload = data.Slice(pos,length);
            pos += length;
            Table peak;
            if ((flags & 0x8000) != 0) { peak = headers.Slice(h,bytes); h += bytes; }
            else
            {
                int index = flags & 4095;
                if (index >= gvar.U16(6)) throw Invalid();
                peak = gvar.Slice(gvar.U32(8)+index*bytes,bytes);
            }
            bool intermediate = (flags & 0x4000) != 0;
            float factor = 1;
            for (int i = 0; i < coordinates.Length; i++)
            {
                float value = coordinates[i], p = peak.S16(i*2)/16384f;
                if (p == 0 || value == p) continue;
                float a = intermediate ? headers.S16(h+2*i)/16384f : Math.Min(0,p);
                float b = intermediate ? headers.S16(h+bytes+2*i)/16384f : Math.Max(0,p);
                if (a > p || p > b || a < 0 && b > 0) continue;
                if (value <= a || value >= b) { factor = 0; break; }
                factor *= value < p ? (value-a)/(p-a) : (b-value)/(b-p);
            }
            if (intermediate) h += 2*bytes;
            if (factor == 0) continue;
            int offset = 0;
            var indices = (flags & 0x2000) != 0 ? ReadIndices(payload,ref offset,count) : shared;
            var dx = ReadDeltas(payload,ref offset,count,indices);
            var dy = ReadDeltas(payload,ref offset,count,indices);
            if (indices != null && ends.Length > 0)
            {
                Interpolate(source,ends,indices,dx,true);
                Interpolate(source,ends,indices,dy,false);
            }
            for (int j = 0; j < count; j++) sum[j] = new(sum[j].X+factor*dx[j], sum[j].Y+factor*dy[j]);
        }
        if (output != null)
            for (int i = 0; i < source.Length; i++) output[i] = new(source[i].X+sum[i].X, source[i].Y+sum[i].Y);
        return (int)MathF.Round(sum[^3].X-sum[^4].X);
    }
}
