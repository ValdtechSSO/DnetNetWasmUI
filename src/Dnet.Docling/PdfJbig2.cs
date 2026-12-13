using System.Buffers.Binary;

namespace Dnet.Docling;

// Sequential T.88 segments as embedded in PDF (no standalone file header).
// Region rasters use black = 1 until the final DeviceGray inversion.
internal sealed partial class PdfJbig2(int width, int height)
{
    private readonly byte[] page = new byte[((width+7)/8)*height];
    private int remaining = 32_000_000;
    private static int Int(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt32BigEndian(b);
    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Unsupported or damaged JBIG2 stream.");
    }

    internal byte[] Decode(ReadOnlyMemory<byte> source, ReadOnlyMemory<byte> globals = default)
    {
        if (!globals.IsEmpty) Segments(globals,true);
        Require(Segments(source,false));
        for (int i = 0; i < page.Length; i++) page[i] ^= 255;
        return page;
    }

    private bool Segments(ReadOnlyMemory<byte> source, bool global)
    {
        bool drawn = false, headerSeen = false;
        int segments = 0, stripeStart = 0, stripeHeight = 0;
        while (!source.IsEmpty)
        {
            var bytes = source.Span;
            Require(++segments <= 4096 && bytes.Length >= 11);
            int id = Int(bytes), refs = bytes[5]>>5, length = id <= 256 ? 1 : id <= 65536 ? 2 : 4;
            int start = 6;
            if (refs == 7)
            {
                refs = Int(bytes[5..])&0x1fffffff;
                Require(refs <= 256);
                start = 9+(refs+8)/8;
            }
            else Require(refs <= 4);
            Require(id >= 0);
            int type = bytes[4]&63, header = start+((bytes[4]&64) != 0 ? 8 : 5)+refs*length;
            Require(bytes.Length >= header);
            int size = Int(bytes[(header-4)..]);
            Require(size >= 0 && size <= bytes.Length-header);
            var payload = source.Slice(header,size);
            source = source[(header+size)..];
            if (type is 49 or 51) continue;
            var part = payload.Span;
            Require(!intermediate.ContainsKey(id) && !dictionaries.ContainsKey(id) && !patterns.ContainsKey(id));
            Require(!tables.ContainsKey(id));
            if (type == 53)
            {
                Require(refs == 0);
                tables.Add(id,ReadTable(payload));
                continue;
            }
            if (type == 0)
            {
                dictionaries.Add(id,Dictionary(id,payload,References(bytes[start..],refs,length)));
                continue;
            }
            if (type == 16)
            {
                Require(refs == 0);
                patterns.Add(id,Patterns(payload));
                continue;
            }
            Require(!global && (refs == 0 || type is 4 or 6 or 7 or 20 or 22 or 23 or 40 or 42 or 43));
            if (type == 48)
            {
                Require(!headerSeen && !drawn && size >= 19 && Int(part) == width);
                bool striped = (part[17]&128) != 0;
                stripeHeight = striped ? ((part[17]&127)<<8)|part[18] : 0;
                Require((!striped || stripeHeight > 0) && (Int(part[4..]) == height || striped && Int(part[4..]) == -1));
                headerSeen = true;
                if ((part[16]&4) != 0) Array.Fill(page,(byte)255);
                continue;
            }
            if (type == 50)
            {
                Require(stripeHeight > 0 && size == 4 && Int(part) >= stripeStart && Int(part) < height &&
                    Int(part)-stripeStart < stripeHeight);
                stripeStart = Int(part)+1;
                continue;
            }
            Require(size > 18);
            int w = Int(part), h = Int(part[4..]), x = Int(part[8..]), y = Int(part[12..]);
            if (stripeHeight > 0)
            {
                Require(y >= 0 && y < stripeHeight && h <= stripeHeight-y && y < height-stripeStart);
                y += stripeStart;
            }
            Require(w is > 0 and <= 65536 && h is > 0 and <= 65536 && (long)w*h <= remaining &&
                x >= 0 && y >= 0 && x < width && y < height && part[16] <= 4);
            remaining -= w*h;
            var bitmap = type switch
            {
                4 or 6 or 7 => Text(payload[17..],w,h,References(bytes[start..],refs,length)),
                20 or 22 or 23 when refs == 1 => Halftone(payload[17..],w,h,Reference(bytes[start..],length)),
                36 or 38 or 39 when part[17] == 1 => new PdfFax(payload[18..],w,h).Decode(-1,false,false,true),
                36 or 38 or 39 => Arithmetic(payload[17..],w,h),
                40 or 42 or 43 when refs <= 1 => RefineRegion(payload[17..],w,h,x,y,part[16],
                    refs == 0 ? null : Reference(bytes[start..],length)),
                _ => throw new InvalidDataException()
            };
            if (type is 4 or 20 or 36 or 40)
            {
                intermediate.Add(id,new(new(w,h,bitmap),x,y,part[16]));
                continue;
            }
            Composite(bitmap,w,h,x,y,part[16]);
            drawn = true;
        }
        return drawn;
    }

    private void Composite(byte[] bitmap, int w, int h, int x, int y, int op) =>
        Composite(page,width,height,bitmap,w,h,x,y,op);

    private static void Composite(byte[] target, int columns, int rows, byte[] bitmap, int w, int h, int x, int y, int op)
    {
        if (x <= -w || y <= -h || x >= columns || y >= rows) return;
        int targetStride = (columns+7)/8;
        int row = (w+7)/8;
        for (int j = Math.Max(-y,0); j < Math.Min(h,rows-y); j++)
        for (int i = Math.Max(-x,0); i < Math.Min(w,columns-x); i++)
        {
            bool src = (bitmap[row*j+i/8] & (128>>(i%8))) != 0;
            ref byte dest = ref target[targetStride*(y+j)+(x+i)/8];
            byte mask = (byte)(128>>((x+i)%8));
            bool old = (dest&mask) != 0;
            bool pixel = op switch { 0 => old || src, 1 => old && src, 2 => old != src, 3 => old == src, _ => src };
            if (pixel) dest |= mask;
            else dest &= (byte)~mask;
        }
    }

    private static byte[] Arithmetic(ReadOnlyMemory<byte> input, int w, int h)
    {
        byte flags = input.Span[0];
        Require((flags&0xf1) == 0);
        int template = (flags>>1)&3;
        int start = template == 0 ? 9 : 3;
        Require(input.Length > start);
        var offsets = Template(template,input.Span[1..start]);
        return Bitmap(new MqDecoder(input[start..]),w,h,offsets,new byte[(1<<offsets.Count)+1],(flags&8) != 0);
    }

    private static List<(int X,int Y)> Template(int template,ReadOnlySpan<byte> adaptive)
    {
        var offsets = new List<(int X,int Y)>();
        void Row(int y, int from, int to)
        {
            for (int x = from; x <= to; x++) offsets.Add((x,y));
        }
        switch (template)
        {
            case 0: Row(-2,-1,1); Row(-1,-2,2); Row(0,-4,-1); break;
            case 1: Row(-2,-1,2); Row(-1,-2,2); Row(0,-3,-1); break;
            case 2: Row(-2,-1,1); Row(-1,-2,1); Row(0,-2,-1); break;
            case 3: Row(-1,-3,1); Row(0,-4,-1); break;
        }
        for (int i = 0; i < adaptive.Length; i += 2)
        {
            int dx = (sbyte)adaptive[i], dy = (sbyte)adaptive[i+1];
            Require(dy < 0 || dy == 0 && dx < 0);
            offsets.Add((dx,dy));
        }
        return offsets;
    }

    private static byte[] Bitmap(MqDecoder mq,int w,int h,List<(int X,int Y)> offsets,byte[] states,bool typical,byte[]? skip = null)
    {
        int stride = (w+7)/8;
        var pixels = new byte[stride*h];
        bool duplicate = false;
        for (int y = 0; y < h; y++)
        {
            if (typical) duplicate ^= mq.Read(states,states.Length-1) != 0;
            if (duplicate)
            {
                if (y > 0) Array.Copy(pixels,(y-1)*stride,pixels,y*stride,stride);
                continue;
            }
            for (int x = 0; x < w; x++)
            {
                if (skip != null && skip[y*w+x] != 0) continue;
                int context = 0;
                foreach (var (dx,dy) in offsets)
                {
                    int u = x+dx, v = y+dy;
                    context <<= 1;
                    if ((uint)u < (uint)w && v >= 0)
                        context |= (pixels[v*stride+u/8]>>(7-u%8))&1;
                }
                if (mq.Read(states,context) != 0) pixels[y*stride+x/8] |= (byte)(128>>(x%8));
            }
        }
        return pixels;
    }
}
