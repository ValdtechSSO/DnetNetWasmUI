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
        bool aggregate = (flags&2) != 0;
        Require((flags & ~(huffman ? 0x1017 : 0x1c02)) == 0);
        int template = (flags>>10)&3, baseEnd = huffman ? 2 : template == 0 ? 10 : 4;
        int p = baseEnd+(aggregate && (flags&4096) == 0 ? 4 : 0);
        Require(b.Length > p+8);
        int exported = Int(b[p..]), count = Int(b[(p+4)..]);
        Require(count >= 0 && count <= symbolBudget && exported >= 0 && exported <= symbols.Count+count);
        symbolBudget -= count;
        var payload = data[(p+8)..];
        if (huffman && !aggregate) return HuffmanDictionary(new(payload),flags,symbols,exported,count);

        var refiner = aggregate ? new Refiner(b[baseEnd..p]) : null;
        int capacity = Math.Max(1,symbols.Count+count);
        Func<int> nextHeight, nextRun;
        Func<int?> nextWidth;
        Func<int,int,Symbol> decode;
        if (huffman)
        {
            var input = new Huffman(payload);
            int bits = Math.Max(1,BitOperations.Log2((uint)capacity*2-1));
            // T.88 table 17 selects F/H/K for placement and O for each refinement delta.
            var codes = HuffmanCodes(input,0x1540,0,() => input.Read(bits),refiner);
            nextHeight = () => input.Number((flags&4) == 0 ? Codes.D : Codes.E);
            nextWidth = () => input.Value((flags&16) == 0 ? Codes.B : Codes.C);
            nextRun = () => input.Number(Codes.A);
            decode = (w,h) => Aggregate(symbols,codes,w,h,nextRun());
        }
        else
        {
            var mq = new MqDecoder(payload);
            nextHeight = new Integer(mq).Next;
            nextWidth = new Integer(mq).Read;
            nextRun = new Integer(mq).Next;
            if (aggregate)
            {
                var instances = new Integer(mq);
                var codes = ArithmeticCodes(mq,capacity,refiner);
                decode = (w,h) => Aggregate(symbols,codes,w,h,instances.Next());
            }
            else
            {
                var offsets = Template(template,b[2..baseEnd]);
                var states = new byte[1<<offsets.Count];
                decode = (w,h) => new(w,h,Bitmap(mq,w,h,offsets,states,false));
            }
        }
        int h = 0;
        while (count > 0)
        {
            h += nextHeight();
            Require(h is > 0 and <= 65536);
            int w = 0;
            while (nextWidth() is int delta)
            {
                w += delta;
                Require(w is > 0 and <= 65536 && (long)w*h <= remaining && count-- > 0);
                remaining -= w*h;
                symbols.Add(decode(w,h));
            }
            Require(w != 0);
        }
        return Export(symbols,exported,nextRun);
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
        bool refine = (flags&2) != 0;
        int start = huffman ? 4 : 2;
        int p = start+(refine && (flags&0x8000) == 0 ? 4 : 0);
        Require(data.Length > p+4);
        var refiner = refine ? new Refiner(data.Span[start..p]) : null;
        int count = Int(data.Span[p..]);
        Require(count >= 0 && count <= instanceBudget);
        instanceBudget -= count;
        var payload = data[(p+4)..];
        TextCodes codes;
        if (huffman)
        {
            int tables = BinaryPrimitives.ReadUInt16BigEndian(data.Span[2..]);
            var input = new Huffman(payload);
            var table = input.SymbolIds(symbols.Count);
            codes = HuffmanCodes(input,tables,(flags>>2)&3,() => input.Number(table),refiner);
        }
        else codes = ArithmeticCodes(new(payload),symbols.Count,refiner);
        return PaintText(w,h,symbols,flags,count,codes);
    }

    private byte[] PaintText(int w,int h,List<Symbol> symbols,int flags,int count,TextCodes codes,bool embedded = false)
    {
        int strips = 1<<((flags>>2)&3), corner = (flags>>4)&3, op = (flags>>7)&3;
        bool transposed = (flags&64) != 0;
        int delta = (short)(flags<<1)>>11;
        var region = new byte[((w+7)/8)*h];
        if ((flags&512) != 0) Array.Fill(region,(byte)255);
        long strip = -(long)codes.DeltaT()*strips, first = 0;
        while (count > 0)
        {
            strip += (long)codes.DeltaT()*strips;
            first += codes.FirstS();
            long s = first;
            while (true)
            {
                int t = strips == 1 ? 0 : codes.InStrip();
                Require(t >= 0 && t < strips);
                var symbol = Instance(symbols,codes);
                Require((remaining -= symbol.Width*symbol.Height) >= 0);
                long x = transposed ? strip+t-((corner&2) != 0 ? symbol.Width-1 : 0) : s;
                long y = transposed ? s : strip+t-((corner&1) == 0 ? symbol.Height-1 : 0);
                if (x > -symbol.Width && x < w && y > -symbol.Height && y < h)
                    Composite(region,w,h,symbol.Bits,symbol.Width,symbol.Height,(int)x,(int)y,op);
                if (--count == 0)
                {
                    // In a dictionary the next field follows the final strip terminator.
                    if (embedded) Require(codes.DeltaS() == null);
                    break;
                }
                if (codes.DeltaS() is not int advance) break;
                s += (transposed ? symbol.Height : symbol.Width)-1+advance+delta;
            }
        }
        return region;
    }
}
