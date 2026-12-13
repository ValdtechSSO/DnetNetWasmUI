namespace Dnet.Docling;

internal sealed partial class PdfJbig2
{
    private sealed record Region(Symbol Image,int X,int Y,int Operator);
    private readonly Dictionary<int,Region> intermediate = [];

    private byte[] RefineRegion(ReadOnlyMemory<byte> data,int w,int h,int x,int y,int op,int? reference)
    {
        int flags = data.Span[0], start = (flags&1) == 0 ? 5 : 1;
        Require(flags <= 3 && data.Length > start);
        Symbol source;
        if (reference is int id)
        {
            if (!intermediate.TryGetValue(id,out var region)) throw new InvalidDataException();
            source = region.Image;
            Require(source.Width == w && source.Height == h && region.X == x && region.Y == y && region.Operator == op);
        }
        else
        {
            // Section 7.4.7.4 restricts the reference to this rectangle, even at its edges.
            Require(op == 4 && (remaining -= w*h) >= 0);
            source = new(w,h,new byte[((w+7)/8)*h]);
            Composite(source.Bits,w,h,page,width,height,-x,-y,4);
        }
        var decoder = new Refiner(data.Span[1..start]);
        return decoder.Decode(new(data[start..]),source,w,h,0,0,(flags&2) != 0).Bits;
    }

    // T.88 section 6.3. All refinements in one dictionary or text region share
    // their context states, including refinements inside aggregated symbols.
    private sealed class Refiner
    {
        private readonly byte[] states;
        private readonly int ax, ay, bx, by;
        private readonly bool small;

        internal byte[] States => states;

        internal Refiner(ReadOnlySpan<byte> adaptive,byte[]? inherited = null)
        {
            small = adaptive.IsEmpty;
            states = inherited ?? new byte[small ? 1024 : 8192];
            if (small) { ax = ay = -1; return; }
            ax = (sbyte)adaptive[0];
            ay = (sbyte)adaptive[1];
            bx = (sbyte)adaptive[2];
            by = (sbyte)adaptive[3];
            Require(ay < 0 || ay == 0 && ax < 0);
        }

        private static int Pixel(Symbol image,int x,int y)
        {
            if ((uint)x >= image.Width || (uint)y >= image.Height) return 0;
            return (image.Bits[y*((image.Width+7)/8)+x/8]>>(7-x%8))&1;
        }

        internal Symbol Decode(MqDecoder mq,Symbol source,int w,int h,int dx,int dy,bool typical = false)
        {
            int stride = (w+7)/8;
            var target = new Symbol(w,h,new byte[stride*h]);
            bool predict = false;
            for (int y = 0; y < h; y++)
            {
                // In reading order, only the reference centre is set in the SLTP context.
                if (typical) predict ^= mq.Read(states,small ? 8 : 16) != 0;
                for (int x = 0; x < w; x++)
                {
                    int u = x-dx, v = y-dy;
                    int centre = Pixel(source,u,v);
                    int value;
                    if (predict && Uniform(source,u,v,centre)) value = centre;
                    else
                    {
                        int key = Pixel(target,x+ax,y+ay);
                        key = 2*key+Pixel(target,x,y-1);
                        key = 2*key+Pixel(target,x+1,y-1);
                        key = 2*key+Pixel(target,x-1,y);
                        if (!small) key = 2*key+Pixel(source,u+bx,v+by);
                        key = 2*key+Pixel(source,u,v-1);
                        if (!small) key = 2*key+Pixel(source,u+1,v-1);
                        key = 2*key+Pixel(source,u-1,v);
                        key = 2*key+centre;
                        key = 2*key+Pixel(source,u+1,v);
                        if (!small) key = 2*key+Pixel(source,u-1,v+1);
                        key = 2*key+Pixel(source,u,v+1);
                        key = 2*key+Pixel(source,u+1,v+1);
                        value = mq.Read(states,key);
                    }
                    if (value != 0) target.Bits[y*stride+x/8] |= (byte)(128>>(x%8));
                }
            }
            return target;
        }

        private static bool Uniform(Symbol source,int x,int y,int value)
        {
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
                if (Pixel(source,x+i,y+j) != value) return false;
            return true;
        }
    }

    private sealed record Refinement(Refiner Decoder,Func<int> Flag,Func<int> Width,Func<int> Height,
        Func<int> X,Func<int> Y,Func<MqDecoder> Stream);

    private sealed record TextCodes(Func<int> DeltaT,Func<int> FirstS,Func<int?> DeltaS,Func<int> InStrip,
        Func<int> Id,Refinement? Refinement);

    private static TextCodes ArithmeticCodes(MqDecoder mq,int capacity,Refiner? refiner)
    {
        int bits = System.Numerics.BitOperations.Log2((uint)capacity*2-1);
        var ids = new byte[1<<bits];
        int SymbolId()
        {
            int id = 1;
            for (int j = 0; j < bits; j++) id = 2*id+mq.Read(ids,id);
            return id-(1<<bits);
        }
        Func<int> Field() => new Integer(mq).Next;
        var refinement = refiner == null ? null : new Refinement(refiner,Field(),Field(),Field(),Field(),Field(),() => mq);
        return new(Field(),Field(),new Integer(mq).Read,Field(),SymbolId,refinement);
    }

    private static TextCodes HuffmanCodes(Huffman input,int tables,int stripBits,Func<int> id,Refiner? refiner,Inputs? custom = null)
    {
        var refs = custom ?? new Inputs();
        var firstS = refs.Select(tables,Codes.F,Codes.G);
        var deltaS = refs.Select(tables>>2,Codes.H,Codes.I,Codes.J);
        var deltaT = refs.Select(tables>>4,Codes.K,Codes.L,Codes.M);
        Require((tables & (refiner == null ? 0xffc0 : 0x8000)) == 0);
        Func<int> Field(int bit)
        {
            var table = refs.Select(tables>>bit,Codes.N,Codes.O);
            return () => input.Number(table);
        }
        Func<MqDecoder> Stream()
        {
            var sizes = (tables&0x4000) != 0 ? refs.Custom() : Codes.A;
            return () => new MqDecoder(input.Bytes(input.Number(sizes)));
        }
        // In a Huffman stream only the refinement bitmap itself is arithmetic coded.
        var refinement = refiner == null ? null : new Refinement(refiner,() => input.Read(1),
            Field(6),Field(8),Field(10),Field(12),Stream());
        return new(() => input.Number(deltaT),() => input.Number(firstS),() => input.Value(deltaS),
            () => input.Read(stripBits),id,refinement);
    }

    private static Symbol ReferenceSymbol(List<Symbol> symbols,TextCodes codes)
    {
        int id = codes.Id();
        Require((uint)id < symbols.Count);
        return symbols[id];
    }

    private Symbol Instance(List<Symbol> symbols,TextCodes codes)
    {
        var source = ReferenceSymbol(symbols,codes);
        if (codes.Refinement is not { } refine) return source;
        int flag = refine.Flag();
        if (flag == 0) return source;
        Require(flag == 1);
        int dw = refine.Width(), dh = refine.Height();
        int w = source.Width+dw, h = source.Height+dh;
        Require(w is > 0 and <= 65536 && h is > 0 and <= 65536 && (long)w*h <= remaining);
        remaining -= w*h;
        int dx = (dw>>1)+refine.X(), dy = (dh>>1)+refine.Y();
        return refine.Decoder.Decode(refine.Stream(),source,w,h,dx,dy);
    }

    private Symbol Aggregate(List<Symbol> symbols,TextCodes codes,int w,int h,int instances)
    {
        Require(instances > 0 && instances <= instanceBudget);
        instanceBudget -= instances;
        if (instances == 1)
        {
            // The dictionary supplies the output dimensions directly, without a refinement flag.
            var source = ReferenceSymbol(symbols,codes);
            var refine = codes.Refinement!;
            int dx = refine.X(), dy = refine.Y();
            return refine.Decoder.Decode(refine.Stream(),source,w,h,dx,dy);
        }
        return new(w,h,PaintText(w,h,symbols,0x10,instances,codes,true));
    }
}
