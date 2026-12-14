using static Dnet.Image.Text;

namespace Dnet.Image.Typography;

internal sealed partial class TrueType
{
    internal sealed class Outline
    {
        internal readonly List<Point> Points = [];
        internal readonly List<bool> OnCurve = [];
        internal readonly List<int> Ends = [];
        internal int Components, WidthDelta;
        internal (float X, float Y) Coordinate(int i) => (Points[i].X, Points[i].Y);

        internal void Trace(Raster raster)
        {
            int start = 0;
            foreach (int end in Ends)
            {
                // Implicit points halfway between consecutive off-curve controls also
                // apply across the last-to-first boundary of a closed contour.
                int i = start, last = end;
                var first = OnCurve[start] ? Points[i++] : OnCurve[end] ? Points[last--]
                    : Points[end].Lerp(Points[start], .5f);
                var current = first;
                Point? control = null;
                for (; i <= last; i++)
                {
                    var p = Points[i];
                    if (OnCurve[i])
                    {
                        raster.Segment(current, control, p);
                        current = p;
                        control = null;
                    }
                    else
                    {
                        if (control is { } previous)
                        {
                            var mid = previous.Lerp(p, .5f);
                            raster.Segment(current, previous, mid);
                            current = mid;
                        }
                        control = p;
                    }
                }
                raster.Segment(current, control, first);
                start = end + 1;
            }
        }
    }

    internal Outline Read(int id)
    {
        var outline = new Outline();
        Append(outline, id, 0, this);
        return outline;
    }

    internal static Outline ReadRoboto(int id)
    {
        var outline = new Outline();
        Append(outline, id, 0, null);
        return outline;
    }

    private static Table GlyphTable(TrueType? font, int id)
    {
        if (font != null)
        {
            if ((uint)id >= font.glyphCount) throw Invalid();
            int offset = font.Offset(id);
            return font.glyf.Slice(offset, font.Offset(id + 1) - offset);
        }
        // The core keeps even-aligned, unhinted glyph records. Read just the referenced records.
        int start = Roboto.Glyph(id);
        var bytes = new byte[Roboto.Glyph(id + 1) - start];
        for (int i = 0; i < bytes.Length; i += 2)
        {
            int word = Roboto.Signed(start + i);
            bytes[i] = (byte)(word >> 8);
            bytes[i+1] = (byte)word;
        }
        return new Table(bytes, 0, bytes.Length);
    }

    private static void Append(Outline output, int id, int depth, TrueType? font)
    {
        if (depth > 16 || ++output.Components > 1024) throw Invalid();
        var glyph = GlyphTable(font, id);
        int contours = glyph.Length == 0 ? 0 : glyph.S16(0);
        if (contours == 0)
        {
            if (depth == 0 && font?.coordinates.Length > 0)
                output.WidthDelta = font.Vary(id, [], [], null);
            return;
        }
        if (contours > 0)
        {
            int start = output.Points.Count;
            Simple(output, glyph, contours);
            if (font?.coordinates.Length > 0)
            {
                var points = output.Points.GetRange(start, output.Points.Count - start).ToArray();
                var ends = new int[contours];
                for (int i = 0; i < contours; i++) ends[i] = output.Ends[output.Ends.Count-contours+i] - start;
                int delta = font.Vary(id, points, ends, points);
                if (depth == 0) output.WidthDelta = delta;
                for (int i = 0; i < points.Length; i++) output.Points[start+i] = points[i];
            }
            return;
        }

        List<int>? components = font?.coordinates.Length > 0 ? new() : null;
        int parent = output.Points.Count;
        int pos = 10, flags;
        do
        {
            flags = glyph.U16(pos);
            int child = glyph.U16(pos + 2);
            pos += 4;
            bool wide = (flags & 1) != 0;
            int arg1 = wide ? glyph.U16(pos) : glyph.U8(pos);
            int arg2 = wide ? glyph.U16(pos + 2) : glyph.U8(pos + 1);
            pos += wide ? 4 : 2;
            float a = 1, b = 0, c = 0, d = 1;
            float Scale()
            {
                pos += 2;
                return glyph.S16(pos - 2) / 16384f;
            }
            switch (flags & (8 | 64 | 128))
            {
                case 0: break;
                case 8: a = d = Scale(); break;
                case 64: a = Scale(); d = Scale(); break;
                case 128: a = Scale(); b = Scale(); c = Scale(); d = Scale(); break;
                default: throw Invalid();
            }
            Point Map(Point p) => new(a * p.X + c * p.Y, b * p.X + d * p.Y);
            int first = output.Points.Count;
            components?.Add(first);
            Append(output, child, depth + 1, font);
            Point delta;
            if ((flags & 2) != 0)
            {
                delta = new Point(wide ? (short)arg1 : (sbyte)arg1, wide ? (short)arg2 : (sbyte)arg2);
                if ((flags & 2048) != 0) delta = Map(delta);
            }
            else
            {
                if (parent + arg1 >= first || first + arg2 >= output.Points.Count) throw Invalid();
                var anchor = output.Points[parent + arg1];
                var target = Map(output.Points[first + arg2]);
                delta = new Point(anchor.X - target.X, anchor.Y - target.Y);
            }
            for (int i = first; i < output.Points.Count; i++)
            {
                var point = Map(output.Points[i]);
                output.Points[i] = new Point(point.X + delta.X, point.Y + delta.Y);
            }
        } while ((flags & 32) != 0);
        if (components != null)
        {
            var shifts = new Point[components.Count];
            int delta = font!.Vary(id, shifts, [], shifts);
            if (depth == 0) output.WidthDelta = delta;
            components.Add(output.Points.Count);
            for (int i = 0; i < shifts.Length; i++)
            for (int j = components[i]; j < components[i+1]; j++)
            {
                var p = output.Points[j];
                output.Points[j] = new(p.X + shifts[i].X, p.Y + shifts[i].Y);
            }
        }
    }

    private static void Simple(Outline output, Table glyph, int contours)
    {
        int pos = 10, count = 0, start = output.Points.Count;
        for (int i = 0; i < contours; i++, pos += 2)
        {
            int end = glyph.U16(pos);
            if (end < count || start + end >= 65536) throw Invalid();
            output.Ends.Add(start + end);
            count = end + 1;
        }
        pos += 2 + glyph.U16(pos); // Skip hint instructions.
        var flags = new byte[count];
        for (int i = 0; i < count;)
        {
            byte flag = (byte)glyph.U8(pos++);
            int length = (flag & 8) == 0 ? 1 : glyph.U8(pos++) + 1;
            if (length > count - i) throw Invalid();
            flags.AsSpan(i, length).Fill(flag);
            i += length;
        }
        int Coordinate(int value, int flag, int bit)
        {
            bool positiveOrSame = (flag & (bit << 3)) != 0;
            if ((flag & bit) != 0)
            {
                int delta = glyph.U8(pos++);
                value += positiveOrSame ? delta : -delta;
            }
            else if (!positiveOrSame)
            {
                value += glyph.S16(pos);
                pos += 2;
            }
            if (value is < short.MinValue or > short.MaxValue) throw Invalid();
            return value;
        }

        int x = 0, y = 0;
        foreach (byte flag in flags)
        {
            x = Coordinate(x, flag, 2);
            output.Points.Add(new Point(x, 0));
            output.OnCurve.Add((flag & 1) != 0);
        }
        for (int i = 0; i < count; i++)
        {
            y = Coordinate(y, flags[i], 4);
            output.Points[start + i] = new Point(output.Points[start + i].X, y);
        }
    }
}
