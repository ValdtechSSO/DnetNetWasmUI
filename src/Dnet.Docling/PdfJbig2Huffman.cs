namespace Dnet.Docling;

internal sealed partial class PdfJbig2
{
    // T.88 Annex B. Each row gives the start of a range, prefix length and
    // extra bits. Negative extra bits denote the descending lower escape.
    private const int Oob = int.MinValue;
    private static class Codes
    {
        internal static readonly CodeTable A = new((0,1,4),(16,2,8),(272,3,16),(65808,3,32));
        internal static readonly CodeTable B = new((0,1,0),(1,2,0),(2,3,0),(3,4,3),(11,5,6),(75,6,32),(Oob,6,0));
        internal static readonly CodeTable C = new((-256,8,8),(0,1,0),(1,2,0),(2,3,0),(3,4,3),(11,5,6),
            (-257,8,-32),(75,7,32),(Oob,6,0));
        internal static readonly CodeTable D = new((1,1,0),(2,2,0),(3,3,0),(4,4,3),(12,5,6),(76,5,32));
        internal static readonly CodeTable E = new((-255,7,8),(1,1,0),(2,2,0),(3,3,0),(4,4,3),(12,5,6),
            (-256,7,-32),(76,6,32));
        internal static readonly CodeTable F = new((-2048,5,10),(-1024,4,9),(-512,4,8),(-256,4,7),(-128,5,6),
            (-64,5,5),(-32,4,5),(0,2,7),(128,3,7),(256,3,8),(512,4,9),(1024,4,10),(-2049,6,-32),(2048,6,32));
        internal static readonly CodeTable G = new((-1024,4,9),(-512,3,8),(-256,4,7),(-128,5,6),(-64,5,5),
            (-32,4,5),(0,4,5),(32,5,5),(64,5,6),(128,4,7),(256,3,8),(512,3,9),(1024,3,10),(-1025,5,-32),(2048,5,32));
        internal static readonly CodeTable H = new((-15,8,3),(-7,9,1),(-5,8,1),(-3,9,0),(-2,7,0),(-1,4,0),
            (0,2,1),(2,5,0),(3,6,0),(4,3,4),(20,6,1),(22,4,4),(38,4,5),(70,5,6),(134,5,7),(262,6,7),
            (390,7,8),(646,6,10),(-16,9,-32),(1670,9,32),(Oob,2,0));
        internal static readonly CodeTable I = new((-31,8,4),(-15,9,2),(-11,8,2),(-7,9,1),(-5,7,1),(-3,4,1),
            (-1,3,1),(1,3,1),(3,5,1),(5,6,1),(7,3,5),(39,6,2),(43,4,5),(75,4,6),(139,5,7),(267,5,8),
            (523,6,8),(779,7,9),(1291,6,11),(-32,9,-32),(3339,9,32),(Oob,2,0));
        internal static readonly CodeTable J = new((-21,7,4),(-5,8,0),(-4,7,0),(-3,5,0),(-2,2,2),(2,5,0),(3,6,0),
            (4,7,0),(5,8,0),(6,2,6),(70,5,5),(102,6,5),(134,6,6),(198,6,7),(326,6,8),(582,6,9),(1094,6,10),
            (2118,7,11),(-22,8,-32),(4166,8,32),(Oob,2,0));
        internal static readonly CodeTable K = new((1,1,0),(2,2,1),(4,4,0),(5,4,1),(7,5,1),(9,5,2),(13,6,2),
            (17,7,2),(21,7,3),(29,7,4),(45,7,5),(77,7,6),(141,7,32));
        internal static readonly CodeTable L = new((1,1,0),(2,2,0),(3,3,1),(5,5,0),(6,5,1),(8,6,1),(10,7,0),
            (11,7,1),(13,7,2),(17,7,3),(25,7,4),(41,8,5),(73,8,32));
        internal static readonly CodeTable M = new((1,1,0),(2,3,0),(3,4,0),(4,5,0),(5,4,1),(7,3,3),(15,6,1),
            (17,6,2),(21,6,3),(29,6,4),(45,6,5),(77,7,6),(141,7,32));
        internal static readonly CodeTable N = new((-2,3,0),(-1,3,0),(0,1,0),(1,3,0),(2,3,0));
        internal static readonly CodeTable O = new((-24,7,4),(-8,6,2),(-4,5,1),(-2,4,0),(-1,3,0),(0,1,0),
            (1,3,0),(2,4,0),(3,5,1),(5,6,2),(9,7,4),(-25,7,-32),(25,7,32));
    }

    private readonly Dictionary<int,CodeTable> tables = [];
    private int lineBudget = 65536;

    // Annex B.2 range rows precede the lower and upper escape codes and
    // the optional end-of-band code. Bound both the table and total work.
    private CodeTable ReadTable(ReadOnlyMemory<byte> data)
    {
        Require(data.Length >= 10);
        var b = data.Span;
        int flags = b[0], low = Int(b[1..]), high = Int(b[5..]);
        Require(flags < 128 && low > int.MinValue+1 && low < high);
        var input = new Huffman(data[9..]);
        int Prefix() => input.Read(1+((flags>>1)&7));
        var rows = new List<(int,int,int)>();
        for (long start = low; start < high;)
        {
            Require(--lineBudget >= 0 && rows.Count < 4096);
            int length = Prefix(), extra = input.Read(1+(flags>>4));
            Require(extra <= 32);
            rows.Add(((int)start,length,extra));
            start += 1L<<extra;
        }
        rows.Add((low-1,Prefix(),-32));
        rows.Add((high,Prefix(),32));
        if ((flags&1) != 0) rows.Add((Oob,Prefix(),0));
        return new CodeTable(rows.ToArray());
    }

    private sealed class CodeTable
    {
        private readonly Dictionary<long,(int Start,int Extra)> entries = [];
        private readonly int max;

        internal bool HasOob { get; }

        public CodeTable(params (int Start,int Length,int Extra)[] rows)
        {
            // Canonical prefixes, in row order within each code length.
            Span<long> next = stackalloc long[32];
            next.Clear();
            foreach (var row in rows)
            {
                if (row.Length == 0) continue;
                Require(row.Length < next.Length);
                if (row.Start == Oob) HasOob = true;
                next[row.Length]++;
                max = Math.Max(max,row.Length);
            }
            long first = 0;
            for (int length = 1; length <= max; length++)
            {
                long end = first+next[length];
                Require(end <= 1L<<length);
                next[length] = (1L<<length)+first;
                first = end<<1;
            }
            foreach (var row in rows)
                if (row.Length > 0) entries.Add(next[row.Length]++,(row.Start,row.Extra));
        }

        public int? Decode(Huffman input)
        {
            long key = 1;
            for (int i = 0; i < max; i++)
            {
                key = 2*key+input.Read(1);
                if (!entries.TryGetValue(key,out var row)) continue;
                if (row.Start == Oob) return null;
                int delta = input.Read(Math.Abs(row.Extra));
                long result = (long)row.Start+(row.Extra < 0 ? -delta : delta);
                Require(result is >= -32_000_000 and <= 32_000_000);
                return (int)result;
            }
            throw new InvalidDataException();
        }
    }

    private sealed class Huffman(ReadOnlyMemory<byte> data)
    {
        private int index, bit;

        internal int Read(int n)
        {
            long value = 0;
            for (int i = 0; i < n; i++)
            {
                Require(index < data.Length);
                value = value*2+((data.Span[index]>>(7-bit))&1);
                if (++bit == 8) { index++; bit = 0; }
            }
            Require(value <= 32_000_000);
            return (int)value;
        }

        internal int? Value(CodeTable table) => table.Decode(this);
        internal int Number(CodeTable table) => Value(table) ?? throw new InvalidDataException();

        private void Align()
        {
            if (bit != 0) { index++; bit = 0; }
        }

        internal ReadOnlyMemory<byte> Bytes(int size)
        {
            Align();
            Require(size >= 0 && size <= data.Length-index);
            var result = data.Slice(index,size);
            index += size;
            return result;
        }

        // Section 7.4.3.1.7. The first alphabet encodes runs of lengths for the second.
        internal CodeTable SymbolIds(int count)
        {
            var runs = new (int,int,int)[35];
            for (int i = 0; i < runs.Length; i++) runs[i] = (i,Read(4),0);
            var codes = new CodeTable(runs);
            var ids = new (int,int,int)[count];
            int previous = 0;
            for (int i = 0; i < count;)
            {
                int code = Number(codes);
                int repeat = code switch { 32 => 3+Read(2), 33 => 3+Read(3), 34 => 11+Read(7), _ => 1 };
                Require(repeat <= count-i);
                previous = code switch { 32 => previous, 33 or 34 => 0, _ => code };
                for (int j = 0; j < repeat; j++,i++) ids[i] = (i,previous,0);
            }
            Align();
            return new CodeTable(ids);
        }
    }

    private List<Symbol> HuffmanDictionary(Huffman input,CodeTable dh,CodeTable dw,CodeTable sizes,
        List<Symbol> symbols,int exported,int count)
    {
        var widths = new List<int>();
        int h = 0;
        while (count > 0)
        {
            h += input.Number(dh);
            Require(h is > 0 and <= 65536);
            int w = 0, total = 0;
            widths.Clear();
            while (input.Value(dw) is int delta)
            {
                w += delta;
                Require(w is > 0 and <= 65536 && (long)w*h <= remaining && count-- > 0);
                remaining -= w*h;
                total += w;
                widths.Add(w);
            }
            Require(total is > 0 and <= 1_048_576);
            int size = input.Number(sizes);
            var collective = size == 0
                ? input.Bytes(((total+7)/8)*h).ToArray()
                : new PdfFax(input.Bytes(size),total,h).Decode(-1,false,false,true);
            int x = 0;
            foreach (int width in widths)
            {
                var pixels = new byte[((width+7)/8)*h];
                Composite(pixels,width,h,collective,total,h,-x,0,4);
                symbols.Add(new(width,h,pixels));
                x += width;
            }
        }
        return Export(symbols,exported,() => input.Number(Codes.A));
    }
}
