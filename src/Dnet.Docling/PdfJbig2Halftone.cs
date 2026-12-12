using System.Buffers.Binary;
using System.Numerics;

namespace Dnet.Docling;

internal sealed partial class PdfJbig2
{
    private readonly Dictionary<int,Symbol[]> patterns = [];

    private static List<(int X,int Y)> PatternTemplate(int template,int patternWidth)
    {
        var offsets = Template(template,[]);
        offsets.Add(patternWidth == 0 ? (template <= 1 ? 3 : 2,-1) : (-patternWidth,0));
        if (template == 0) offsets.AddRange([(-3,-1),(2,-2),(-2,-2)]);
        return offsets;
    }

    private Symbol[] Patterns(ReadOnlyMemory<byte> data)
    {
        Require(data.Length > 7);
        var b = data.Span;
        int flags = b[0], w = b[1], h = b[2], max = Int(b[3..]);
        Require(flags is 0 or 1 or 2 or 4 or 6 && w > 0 && h > 0 && max >= 0 && max < symbolBudget);
        int count = max+1, total = count*w;
        Require(total <= 1_048_576 && total*h <= remaining);
        remaining -= total*h;
        symbolBudget -= count;
        var offsets = PatternTemplate(flags>>1,w);
        var sheet = flags == 1
            ? new PdfFax(data[7..],total,h).Decode(-1,false,false,true)
            : Bitmap(new MqDecoder(data[7..]),total,h,offsets,new byte[1<<offsets.Count],false);
        var result = new Symbol[count];
        for (int i = 0; i < count; i++)
        {
            var bits = new byte[((w+7)/8)*h];
            Composite(bits,w,h,sheet,total,h,-i*w,0,4);
            result[i] = new(w,h,bits);
        }
        return result;
    }

    private byte[] Halftone(ReadOnlyMemory<byte> data,int w,int h,int id)
    {
        if (!patterns.TryGetValue(id,out var tiles)) throw new InvalidDataException();
        Require(data.Length >= 21);
        var b = data.Span;
        int flags = b[0], op = (flags>>4)&7, columns = Int(b[1..]), rows = Int(b[5..]);
        bool mmr = (flags&1) != 0;
        Require(op <= 4 && (!mmr || (flags&14) == 0) && columns is > 0 and <= 65536 && rows is > 0 and <= 65536);
        int pw = tiles[0].Width, ph = tiles[0].Height, depth = BitOperations.Log2((uint)tiles.Length*2-1);
        long work = (long)columns*rows*(pw*ph+depth);
        Require(work <= remaining && (long)columns*rows <= 4_000_000);
        remaining -= (int)work;

        // T.88 section 6.6.5. Grid origins are signed and the two step components are unsigned.
        long gx = Int(b[9..]), gy = Int(b[13..]);
        long rx = BinaryPrimitives.ReadUInt16BigEndian(b[17..]), ry = BinaryPrimitives.ReadUInt16BigEndian(b[19..]);
        (int X,int Y) Position(int i)
        {
            int row = i/columns, column = i%columns;
            return ((int)((gx+row*ry+column*rx)>>8),(int)((gy+row*rx-column*ry)>>8));
        }
        byte[]? skip = null;
        if ((flags&8) != 0)
        {
            skip = new byte[columns*rows];
            for (int i = 0; i < skip.Length; i++)
            {
                var (x,y) = Position(i);
                if (x <= -pw || x >= w || y <= -ph || y >= h) skip[i] = 1;
            }
        }

        // Decode Gray codes most significant bit first, carrying arithmetic contexts between planes.
        var values = new ushort[columns*rows];
        var offsets = PatternTemplate((flags>>1)&3,0);
        var states = new byte[1<<offsets.Count];
        var fax = mmr ? new PdfFax(data[21..],columns,rows) : null;
        var mq = mmr || depth == 0 ? null : new MqDecoder(data[21..]);
        int stride = (columns+7)/8;
        for (int j = 0; j < depth; j++)
        {
            var plane = fax != null ? fax.GrayPlane() : Bitmap(mq!,columns,rows,offsets,states,false,skip);
            for (int i = 0; i < values.Length; i++)
            {
                int x = i%columns, y = i/columns;
                int bit = (plane[y*stride+x/8]>>(7-x%8))&1;
                values[i] = (ushort)((values[i]<<1)|((values[i]^bit)&1));
            }
        }
        var result = new byte[((w+7)/8)*h];
        if ((flags&128) != 0) Array.Fill(result,(byte)255);
        for (int i = 0; i < values.Length; i++)
        {
            Require(values[i] < tiles.Length);
            var (x,y) = Position(i);
            Composite(result,w,h,tiles[values[i]].Bits,pw,ph,x,y,op);
        }
        return result;
    }
}
