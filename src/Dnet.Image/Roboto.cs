// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Image;

using System.IO.Compression;
using static Text;

// Roboto.targets keeps the table starts from the pinned Roboto-Regular.ttf
// and rewrites loca to point at the compacted glyph records.
internal static partial class Roboto
{
    private static readonly byte[] Data = LoadTables();

    private static byte[] LoadTables()
    {
        var tables = new byte[TableSize];
        using var buffer = new MemoryStream(CompressedTables(), writable: false);
        using var stream = new DeflateStream(buffer, CompressionMode.Decompress);
        stream.ReadExactly(tables);
        return tables;
    }

    private static int Word(int pos) => Data[pos] * 256 + Data[pos + 1];
    internal static int Signed(int pos) => (short)Word(pos);
    private static int Integer(int pos) => Word(pos) * 65536 + Word(pos + 2);
    internal static int Glyph(int id) => 15132 + 2 * Word(12540 + id * 2);
    internal static int Advance(int id) => Word(520 + id * 4);

    internal static int Lookup(int scalar)
    {
        const int cmap = 8674; // format 12
        var low = 0;
        var high = Integer(cmap + 12);
        while (low < high)
        {
            var middle = (low + high) / 2;
            var group = cmap + 16 + middle * 12;
            if (scalar < Integer(group)) high = middle;
            else if (scalar > Integer(group + 4)) low = middle + 1;
            else return Integer(group + 8) + scalar - Integer(group);
        }
        return 0;
    }

    internal static void Outline(Raster raster, int glyph, float dx = 0, float dy = 0, float sx = 1, float sy = 1)
    {
        var count = Signed(glyph);
        var pos = glyph + 10;
        if (count < 0)
        {
            // Five glyphs in this font also have independent F2Dot14 scales.
            int flags;
            do
            {
                flags = Word(pos);
                var part = Glyph(Word(pos + 2));
                pos += 4;
                var wide = (flags & 1) != 0;
                var x = wide ? Signed(pos) : (sbyte)Data[pos];
                var y = wide ? Signed(pos + 2) : (sbyte)Data[pos + 1];
                pos += wide ? 4 : 2;
                float scaleX = sx, scaleY = sy;
                if ((flags & 64) != 0)
                {
                    scaleX *= Signed(pos) / 16384f;
                    scaleY *= Signed(pos + 2) / 16384f;
                    pos += 4;
                }
                Outline(raster, part, dx + sx * x, dy + sy * y, scaleX, scaleY);
            } while ((flags & 32) != 0);
            return;
        }
        if (count == 0) return;
        var ends = pos;
        pos += count * 2;
        var length = Word(pos - 2) + 1;
        pos += 2 + Word(pos);
        var flagsByPoint = new byte[length];
        for (var i = 0; i < length;)
        {
            var flag = Data[pos++];
            var repeat = (flag & 8) == 0 ? 1 : Data[pos++] + 1;
            while (repeat-- > 0) flagsByPoint[i++] = flag;
        }
        var xs = Coordinates(flagsByPoint, ref pos, 2);
        var ys = Coordinates(flagsByPoint, ref pos, 4);
        var start = 0;
        for (var i = 0; i < count; i++)
        {
            var end = Word(ends + i * 2);
            Point At(int index) => new(xs[index] * sx + dx, ys[index] * sy + dy);
            bool OnCurve(int index) => (flagsByPoint[index] & 1) != 0;
            var first = OnCurve(start) ? At(start) :
                OnCurve(start + 1) ? At(start + 1) : At(start).Lerp(At(start + 1), .5f);
            var current = first;
            Point? control = null;
            var skip = OnCurve(start) || OnCurve(start + 1) ? 1 : 0;
            var offset = OnCurve(start) ? start : start + 1;
            for (var j = skip; j <= end - start; j++)
            {
                var index = offset + j > end ? start : offset + j;
                var point = At(index);
                if (OnCurve(index))
                {
                    raster.Segment(current, control, point);
                    current = point;
                    control = null;
                }
                else
                {
                    if (control is { } previous)
                    {
                        var mid = previous.Lerp(point, .5f);
                        raster.Segment(current, previous, mid);
                        current = mid;
                    }
                    control = point;
                }
            }
            raster.Segment(current, control, first);
            start = end + 1;
        }
    }

    private static int[] Coordinates(byte[] flags, ref int pos, int mask)
    {
        var result = new int[flags.Length];
        var value = 0;
        for (var i = 0; i < flags.Length; i++)
        {
            var positiveOrSame = (flags[i] & (mask << 3)) != 0;
            if ((flags[i] & mask) != 0) value += positiveOrSame ? Data[pos++] : -Data[pos++];
            else if (!positiveOrSame)
            {
                value += Signed(pos);
                pos += 2;
            }
            result[i] = value;
        }
        return result;
    }
}
