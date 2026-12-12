using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Single tile / layer LRCP codestreams. Unsupported coding
// styles keep their source resource, just as a damaged stream does.
internal sealed class Jpeg2000
{
    private ReadOnlyMemory<byte> data;
    private int pos, left, current, width, height, components, levels, blockW, blockH;
    private bool transform, lossy;
    private const int Unit = 4096;
    private byte[] quantization = [];

    internal static DocumentImage? Png(ReadOnlyMemory<byte> bytes)
    {
        try { return new Jpeg2000().Read(bytes); }
        catch (InvalidDataException) { return null; }
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid or unsupported JPEG 2000 stream.");
    }

    private static int Int(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt32BigEndian(bytes);
    private static int Short(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16BigEndian(bytes);

    private static ReadOnlyMemory<byte> Codestream(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Span.StartsWith((ReadOnlySpan<byte>)[255,79])) return bytes;
        while (bytes.Length >= 8)
        {
            int length = Int(bytes.Span);
            if (length == 0) length = bytes.Length;
            Require(length >= 8 && length <= bytes.Length);
            if (bytes.Span.Slice(4,4).SequenceEqual("jp2c"u8)) return bytes[8..length];
            bytes = bytes[length..];
        }
        throw new InvalidDataException();
    }

    private DocumentImage? Read(ReadOnlyMemory<byte> bytes)
    {
        data = Codestream(bytes);
        var s = data.Span;
        Require(s.Length > 6 && Short(s) == 0xff4f && Short(s[2..]) == 0xff51);
        pos = 2;
        int tileEnd = 0;
        while (true)
        {
            Require(pos <= s.Length-4);
            int marker = Short(s[pos..]);
            pos += 2;
            if (marker == 0xff93) break;
            int len = Short(s[pos..]);
            Require(len >= 2 && len <= s.Length-pos);
            var part = s.Slice(pos+2,len-2);
            switch (marker)
            {
                case 0xff51:
                    Require(part.Length >= 36 && width == 0);
                    width = Int(part[2..]);
                    height = Int(part[6..]);
                    components = Short(part[34..]);
                    Require(width is > 0 and <= 32768 && height is > 0 and <= 32768 &&
                        components is 1 or 3 && (long)width*height*components <= 12_000_000 &&
                        Int(part[10..]) == 0 && Int(part[14..]) == 0 &&
                        Int(part[18..]) >= width && Int(part[22..]) >= height &&
                        Int(part[26..]) == 0 && Int(part[30..]) == 0 && part.Length == 36+3*components);
                    for (int c = 36; c < part.Length; c += 3)
                        Require(part[c] == 7 && part[c+1] == 1 && part[c+2] == 1);
                    break;
                case 0xff52:
                    Require(part.Length == 10 && Short(part) == 0 && Short(part[2..]) == 1 &&
                        part[4] <= (components == 3 ? 1 : 0) && part[5] <= 12 && part[6]+part[7] <= 8 &&
                        part[8] == 0 && part[9] <= 1);
                    lossy = part[9] == 0;
                    transform = part[4] != 0;
                    levels = part[5];
                    blockW = 4<<part[6];
                    blockH = 4<<part[7];
                    break;
                case 0xff5c:
                    Require(part.Length is >= 2 and <= 75 && (part[0]&31) is 0 or 2);
                    quantization = part.ToArray();
                    break;
                case 0xff90:
                    Require(tileEnd == 0 && part.Length == 8 && Short(part) == 0 && part[6] == 0 && part[7] <= 1);
                    int size = Int(part[2..]);
                    tileEnd = size == 0 ? s.Length-2 : pos-2+size;
                    Require(tileEnd == s.Length-2);
                    break;
                case 0xff64: break;
                default: throw new InvalidDataException();
            }
            pos += len;
        }
        Require(tileEnd > pos && Short(s[tileEnd..]) == 0xffd9 && blockW > 0 && quantization.Length == 1+(1+3*levels)*(lossy ? 2 : 1)
            && (quantization[0]&31) == (lossy ? 2 : 0));
        data = data[..tileEnd];
        int[][] channels = new int[components][];
        for (int c = 0; c < components; c++) channels[c] = new int[width*height];
        int[] work = new int[Math.Max(width,height)];
        for (int r = 0; r <= levels; r++)
        {
            int divisor = 1<<(levels-r);
            int w = (width+divisor-1)/divisor, h = (height+divisor-1)/divisor;
            foreach (var channel in channels)
            {
                Packet(channel,r,w,h);
                if (r == 0) continue;
                for (int y = 0; y < h; y++) Lift(channel,y*width,1,w,work);
                for (int x = 0; x < w; x++) Lift(channel,x,width,h,work);
            }
        }
        Require(pos == tileEnd);
        var pixels = new byte[width*height*components];
        for (int i = 0; i < width*height; i++)
        {
            if (transform && lossy)
            {
                double y = channels[0][i], u = channels[1][i], v = channels[2][i];
                pixels[3*i] = Sample(y+1.402*v);
                pixels[3*i+1] = Sample(y-.344136*u-.714136*v);
                pixels[3*i+2] = Sample(y+1.772*u);
            }
            else if (transform)
            {
                int u = channels[1][i], v = channels[2][i], g = channels[0][i]-((u+v)>>2);
                pixels[3*i] = Sample(g+v);
                pixels[3*i+1] = Sample(g);
                pixels[3*i+2] = Sample(g+u);
            }
            else for (int c = 0; c < components; c++) pixels[i*components+c] = Sample(channels[c][i]);
        }
        var image = new Dict { ["/Width"] = width.ToString(CultureInfo.InvariantCulture),
            ["/Height"] = height.ToString(CultureInfo.InvariantCulture), ["/BitsPerComponent"] = "8" };
        return PdfImage.Decode(image,0,_ => pixels,v => v,components == 1 ? PdfColorSpace.Gray : PdfColorSpace.Rgb);

        byte Sample(double sample) => (byte)Math.Clamp(Math.Round(lossy ? sample/Unit : sample)+128,0,255);
    }

    // T.800 Annex F irreversible 9/7 synthesis, with twelve fractional bits.
    private static void Synthesis(int[] line,int n)
    {
        const double k = 1.230174104914001;
        for (int i = 0; i < n; i++) line[i] = (int)Math.Round(line[i]*((i&1) == 0 ? k : 1/k));
        Step(0,-.443506852043971);
        Step(1,-.882911075530934);
        Step(0,.052980118572961);
        Step(1,1.586134342059924);

        void Step(int parity,double factor)
        {
            for (int i = parity; i < n; i += 2)
                line[i] += (int)Math.Round(factor*(line[i == 0 ? 1 : i-1]+line[i+1 == n ? i-1 : i+1]));
        }
    }

    private void Lift(int[] samples, int start, int step, int n, int[] line)
    {
        if (n < 2) return;
        int low = (n+1)/2;
        for (int i = 0; i < n; i++)
            line[i] = samples[start+step*((i>>1)+(i&1)*low)];
        if (lossy) Synthesis(line,n);
        else
        {
            for (int i = 0; i < n; i += 2)
                line[i] -= (line[i == 0 ? 1 : i-1]+line[i+1 == n ? i-1 : i+1]+2)>>2;
            for (int i = 1; i < n; i += 2)
                line[i] += (line[i-1]+line[i+1 == n ? i-1 : i+1])>>1;
        }
        for (int i = 0; i < n; i++) samples[start+step*i] = line[i];
    }

    private int Bits(int count)
    {
        int value = 0;
        while (count-- > 0)
        {
            if (left == 0)
            {
                Require(pos < data.Length);
                left = current == 255 ? 7 : 8;
                current = data.Span[pos++];
                Require(left == 8 || current < 128);
            }
            value = (value<<1) | ((current>>--left)&1);
        }
        return value;
    }

    private int Passes()
    {
        if (Bits(1) == 0) return 1;
        if (Bits(1) == 0) return 2;
        int n = Bits(2);
        if (n < 3) return 3+n;
        n = Bits(5);
        return n < 31 ? 6+n : 37+Bits(7);
    }

    // Each tag-tree node is visited once, sharing its lower bound with descendants.
    private sealed class Tree(int columns, int rows)
    {
        private readonly int[] tags = new int[columns*rows];
        private readonly Tree? parent = columns == 1 && rows == 1 ? null : new Tree((columns+1)/2,(rows+1)/2);

        internal int Read(Jpeg2000 input, int x, int y, int limit)
        {
            ref int tag = ref tags[y*columns+x];
            if (tag != 0) return tag-1;
            int value = parent?.Read(input,x/2,y/2,limit) ?? 0;
            while (value < limit && input.Bits(1) == 0) value++;
            tag = 1+value;
            return value;
        }
    }

    private void Packet(int[] channel, int r, int w, int h)
    {
        left = current = 0;
        var blocks = new List<(int Offset,int W,int H,int Band,int Planes,int Passes,double Scale,int Length)>();
        if (Bits(1) != 0)
        for (int b = r == 0 ? 0 : 1; b <= (r == 0 ? 0 : 3); b++)
        {
            int x0 = (b&1) == 0 ? 0 : (w+1)/2, y0 = (b&2) == 0 ? 0 : (h+1)/2;
            int bw = x0 == 0 ? (r == 0 ? w : (w+1)/2) : w/2;
            int bh = y0 == 0 ? (r == 0 ? h : (h+1)/2) : h/2;
            if (bw == 0 || bh == 0) continue;
            int nx = (bw+blockW-1)/blockW, ny = (bh+blockH-1)/blockH;
            Require(nx*ny <= 65536);
            var include = new Tree(nx,ny);
            var zero = new Tree(nx,ny);
            int index = 1+(r == 0 ? 0 : 3*(r-1)+b)*(lossy ? 2 : 1);
            int exponent = quantization[index]>>3;
            double scale = 0;
            if (lossy)
            {
                int mantissa = Short(quantization.AsSpan(index))&2047;
                int gain = b == 0 ? 0 : b == 3 ? 2 : 1;
                scale = Unit*(1+mantissa/2048d)*Math.Pow(2,8+gain-exponent);
            }
            int precision = (quantization[0]>>5)+exponent-1;
            Require(precision is > 0 and <= 16);
            for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
            {
                if (include.Read(this,x,y,1) != 0) continue;
                int planes = precision-zero.Read(this,x,y,precision);
                int passes = Passes();
                Require(planes > 0 && (lossy ? passes <= planes*3-2 : passes == planes*3-2));
                int n = 3+BitOperations.Log2((uint)passes);
                while (Bits(1) != 0) Require(++n <= 24);
                blocks.Add(((y0+y*blockH)*width+x0+x*blockW,Math.Min(blockW,bw-x*blockW),
                    Math.Min(blockH,bh-y*blockH),b,planes,passes,scale,Bits(n)));
            }
        }
        if (current == 255) Require(Bits(1) == 0);
        foreach (var block in blocks)
        {
            Require(block.Length <= data.Length-pos);
            new Jpeg2000Block(block.W,block.H,block.Band,data.Slice(pos,block.Length))
                .Decode(block.Planes,block.Passes,block.Scale,channel,block.Offset,width);
            pos += block.Length;
        }
    }
}
