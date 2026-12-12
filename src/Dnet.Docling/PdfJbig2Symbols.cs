using System.Buffers.Binary;
using System.Numerics;

namespace Dnet.Docling;

internal sealed partial class PdfJbig2
{
    private sealed record Symbol(int Width,int Height,byte[] Bits);
    private readonly Dictionary<int,List<Symbol>> dictionaries = [];
    private int symbolBudget = 65536, instanceBudget = 250000;

    private static int Reference(ReadOnlySpan<byte> field,int size) =>
        size switch { 1 => field[0], 2 => BinaryPrimitives.ReadUInt16BigEndian(field), _ => Int(field) };

    private List<Symbol> References(ReadOnlySpan<byte> header,int count,int size)
    {
        var result = new List<Symbol>();
        for (int i = 0; i < count; i++)
        {
            int id = Reference(header[(6+i*size)..],size);
            if (!dictionaries.TryGetValue(id,out var symbols)) throw new InvalidDataException();
            Require((symbolBudget -= symbols.Count) >= 0);
            result.AddRange(symbols);
        }
        return result;
    }

    // Annex A arithmetic integers. Negative zero marks the end of a class or strip.
    private sealed class Integer(MqDecoder mq)
    {
        private readonly byte[] states = new byte[512];

        internal int Next() => Read() ?? throw new InvalidDataException();

        internal int? Read()
        {
            int prefix = 1;
            int Bit()
            {
                int bit = mq.Read(states,prefix);
                prefix = ((prefix*2+bit)&511) | (prefix&256);
                return bit;
            }
            int sign = Bit(), category = 0;
            while (category < 5 && Bit() != 0) category++;
            int count = category switch { 4 => 12, 5 => 32, _ => 2+category*2 };
            int value = 0;
            for (int i = 0; i < count; i++)
            {
                value = value*2+Bit();
                Require(value < 1<<22);
            }
            value += category switch { 0 => 0, 1 => 4, 2 => 20, 3 => 84, 4 => 340, _ => 4436 };
            return sign == 0 ? value : value == 0 ? null : -value;
        }
    }

    private List<Symbol> Dictionary(ReadOnlyMemory<byte> data,List<Symbol> symbols)
    {
        var b = data.Span;
        Require(b.Length >= 10);
        int flags = BinaryPrimitives.ReadUInt16BigEndian(b);
        bool huffman = (flags&1) != 0;
        Require((flags & ~(huffman ? 0x15 : 0xc00)) == 0);
        int template = flags>>10, p = huffman ? 2 : template == 0 ? 10 : 4;
        Require(b.Length > p+8);
        int exported = Int(b[p..]), count = Int(b[(p+4)..]);
        Require(count >= 0 && count <= symbolBudget && exported >= 0 && exported <= symbols.Count+count);
        symbolBudget -= count;
        if (huffman) return HuffmanDictionary(new(data[(p+8)..]),flags,symbols,exported,count);
        var offsets = Template(template,b[2..p]);
        var states = new byte[1<<offsets.Count];
        var mq = new MqDecoder(data[(p+8)..]);
        var dh = new Integer(mq);
        var dw = new Integer(mq);
        var run = new Integer(mq);
        int h = 0;
        while (count > 0)
        {
            h += dh.Next();
            Require(h is > 0 and <= 65536);
            int w = 0;
            while (dw.Read() is int delta)
            {
                w += delta;
                Require(w is > 0 and <= 65536 && (long)w*h <= remaining && count-- > 0);
                remaining -= w*h;
                symbols.Add(new(w,h,Bitmap(mq,w,h,offsets,states,false)));
            }
            Require(w != 0);
        }
        return Export(symbols,exported,run.Next);
    }

    private static List<Symbol> Export(List<Symbol> symbols,int exported,Func<int> next)
    {
        var result = new List<Symbol>(exported);
        for (int i = 0, r = 0; i < symbols.Count; r++)
        {
            int n = next();
            Require(n >= 0 && n <= symbols.Count-i && r <= 2*symbols.Count);
            if ((r&1) != 0)
                for (int j = 0; j < n; j++) result.Add(symbols[i+j]);
            i += n;
        }
        Require(result.Count == exported);
        return result;
    }

    private byte[] Text(ReadOnlyMemory<byte> data,int w,int h,List<Symbol> symbols)
    {
        Require(data.Length > 6 && symbols.Count > 0);
        int flags = BinaryPrimitives.ReadUInt16BigEndian(data.Span);
        bool huffman = (flags&1) != 0;
        Require((flags&0x8002) == 0 && (!huffman || data.Length > 8));
        int count = Int(data.Span[(huffman ? 4 : 2)..]);
        Require(count >= 0 && count <= instanceBudget);
        instanceBudget -= count;
        if (huffman)
        {
            int tables = BinaryPrimitives.ReadUInt16BigEndian(data.Span[2..]);
            var input = new Huffman(data[8..]);
            var firstS = (tables&3) switch { 0 => Codes.F, 1 => Codes.G, _ => throw new InvalidDataException() };
            var deltaS = ((tables>>2)&3) switch { 0 => Codes.H, 1 => Codes.I, 2 => Codes.J, _ => throw new InvalidDataException() };
            var deltaT = ((tables>>4)&3) switch { 0 => Codes.K, 1 => Codes.L, 2 => Codes.M, _ => throw new InvalidDataException() };
            var table = input.SymbolIds(symbols.Count);
            return PaintText(w,h,symbols,flags,count,() => input.Number(deltaT),() => input.Number(firstS),
                () => input.Value(deltaS),() => input.Read((flags>>2)&3),() => input.Number(table));
        }
        var mq = new MqDecoder(data[6..]);
        var dt = new Integer(mq);
        var fs = new Integer(mq);
        var ds = new Integer(mq);
        var it = new Integer(mq);
        int bits = BitOperations.Log2((uint)symbols.Count*2-1);
        var ids = new byte[1<<bits];
        int SymbolId()
        {
            int id = 1;
            for (int j = 0; j < bits; j++) id = 2*id+mq.Read(ids,id);
            return id-(1<<bits);
        }
        return PaintText(w,h,symbols,flags,count,dt.Next,fs.Next,ds.Read,it.Next,SymbolId);
    }

    private byte[] PaintText(int w,int h,List<Symbol> symbols,int flags,int count,
        Func<int> dt,Func<int> fs,Func<int?> ds,Func<int> it,Func<int> symbolId)
    {
        int strips = 1<<((flags>>2)&3), corner = (flags>>4)&3, op = (flags>>7)&3;
        bool transposed = (flags&64) != 0;
        int delta = (short)(flags<<1)>>11;
        var region = new byte[((w+7)/8)*h];
        if ((flags&512) != 0) Array.Fill(region,(byte)255);
        long strip = -(long)dt()*strips, first = 0;
        while (count > 0)
        {
            strip += (long)dt()*strips;
            first += fs();
            long s = first;
            while (true)
            {
                int t = strips == 1 ? 0 : it();
                Require(t >= 0 && t < strips);
                int id = symbolId();
                Require(id < symbols.Count);
                var symbol = symbols[id];
                Require((remaining -= symbol.Width*symbol.Height) >= 0);
                long x = transposed ? strip+t-((corner&2) != 0 ? symbol.Width-1 : 0) : s;
                long y = transposed ? s : strip+t-((corner&1) == 0 ? symbol.Height-1 : 0);
                if (x > -symbol.Width && x < w && y > -symbol.Height && y < h)
                    Composite(region,w,h,symbol.Bits,symbol.Width,symbol.Height,(int)x,(int)y,op);
                if (--count == 0 || ds() is not int advance) break;
                s += (transposed ? symbol.Height : symbol.Width)-1+advance+delta;
            }
        }
        return region;
    }
}
