namespace Dnet.Image.Typography;

internal static partial class WebFont
{
    // WOFF2 section 5.1. The seven streams advance independently. Repack with
    // long loca offsets and uncompressed point flags for the internal outline reader.
    private static void RestoreGlyphs(Dictionary<string,byte[]> tables, int count, byte[] head)
    {
        var src = tables["glyf"];
        if (Short(src,0) != 0 || Short(src,2) > 1 || Short(src,4) != count || Short(src,6) != Short(head,50))
            throw Bad();
        int cursor = 36;
        Reader StreamAt(int field)
        {
            int length = Int(src,8+4*field);
            if (length > src.Length-cursor) throw Bad();
            var reader = new Reader(src,cursor,length);
            cursor += length;
            return reader;
        }
        var contours = StreamAt(0);
        var points = StreamAt(1);
        var flags = StreamAt(2);
        var coordinates = StreamAt(3);
        var components = StreamAt(4);
        var bounds = StreamAt(5);
        var instructions = StreamAt(6);
        var bitmap = bounds.Take(((count+31)/32)*4);
        if (cursor+(Short(src,2) == 1 ? (count+7)/8 : 0) != src.Length) throw Bad();
        var offsets = new byte[4*(count+1)];
        using var output = new MemoryStream();
        void U16(int n)
        {
            output.WriteByte((byte)(n>>8));
            output.WriteByte((byte)n);
        }
        void Hints()
        {
            int length = coordinates.Compact();
            U16(length);
            output.Write(instructions.Take(length));
        }
        for (int id = 0; id < count; id++)
        {
            int start = (int)output.Position;
            Put(offsets,id*4,start);
            int n = (short)contours.U16();
            bool explicitBox = (bitmap[id/8] & (128 >> (id%8))) != 0;
            if (n == 0)
            {
                if (explicitBox) throw Bad();
                continue;
            }
            if (n < -1 || n < 0 && !explicitBox) throw Bad();
            U16(n);
            if (explicitBox) output.Write(bounds.Take(8));
            else output.Write(new byte[8]);
            if (n < 0)
            {
                bool hints = false;
                int f, parts = 0;
                do
                {
                    if (++parts > 1024) throw Bad();
                    f = components.U16();
                    hints |= (f & 256) != 0;
                    U16(f);
                    int matrix = (f & 200) switch { 0 => 0, 8 => 2, 64 => 4, 128 => 8, _ => throw Bad() };
                    output.Write(components.Take(2+((f & 1) == 0 ? 2 : 4)+matrix));
                } while ((f & 32) != 0);
                if (hints) Hints();
            }
            else
            {
                int total = 0;
                for (int j = 0; j < n; j++)
                {
                    int length = points.Compact();
                    total += length;
                    if (length == 0 || total > 65536) throw Bad();
                    U16(total-1);
                }
                var pointFlags = new byte[total];
                var deltas = new byte[4*total];
                int x = 0, y = 0, xmin = int.MaxValue, ymin = int.MaxValue, xmax = int.MinValue, ymax = int.MinValue;
                for (int j = 0; j < total; j++)
                {
                    int f = flags.U8();
                    pointFlags[j] = (byte)(1-(f>>7));
                    var (dx,dy) = Triplet(f&127,coordinates);
                    x += dx;
                    y += dy;
                    if (x is < -32768 or > 32767 || y is < -32768 or > 32767 ||
                        dx is < -32768 or > 32767 || dy is < -32768 or > 32767) throw Bad();
                    xmin = Math.Min(xmin,x);
                    xmax = Math.Max(xmax,x);
                    ymin = Math.Min(ymin,y);
                    ymax = Math.Max(ymax,y);
                    Word(deltas,2*j,dx);
                    Word(deltas,2*(total+j),dy);
                }
                Hints();
                output.Write(pointFlags);
                output.Write(deltas);
                if (!explicitBox)
                {
                    var buffer = output.GetBuffer();
                    Word(buffer,start+2,xmin);
                    Word(buffer,start+4,ymin);
                    Word(buffer,start+6,xmax);
                    Word(buffer,start+8,ymax);
                }
            }
            if (output.Length > Limit) throw Bad();
        }
        foreach (var reader in new[] { contours, points, flags, coordinates, components, bounds, instructions })
            reader.Finish();
        Put(offsets,4*count,(int)output.Length);
        Word(head,50,1);
        tables["loca"] = offsets;
        tables["glyf"] = output.ToArray();
    }

    private static (int X,int Y) Triplet(int f, Reader data)
    {
        static int Signed(int flag, int magnitude) => (flag&1) == 1 ? magnitude : -magnitude;
        if (f < 10) return (0,Signed(f,(f/2)*256+data.U8()));
        if (f < 20) return (Signed(f,((f-10)/2)*256+data.U8()),0);
        int x,y;
        if (f < 84)
        {
            int v = data.U8();
            x = 1+((f-20)/16)*16+(v>>4);
            y = 1+(((f-20)/4)%4)*16+(v&15);
        }
        else if (f < 120)
        {
            x = 1+((f-84)/12)*256+data.U8();
            y = 1+(((f-84)/4)%3)*256+data.U8();
        }
        else if (f < 124)
        {
            int pair = data.U16();
            x = pair>>4;
            y = (pair&15)*256+data.U8();
        }
        else { x = data.U16(); y = data.U16(); }
        return (Signed(f,x),Signed(f>>1,y));
    }
}
