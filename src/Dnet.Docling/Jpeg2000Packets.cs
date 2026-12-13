using System.Numerics;

namespace Dnet.Docling;

internal sealed partial class Jpeg2000
{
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

    // A nonnegative entry is a lower bound that may increase in the next
    // layer. A negative entry is the bitwise complement of the final value.
    private sealed class Tree(int columns,int rows)
    {
        private readonly int[] tags = new int[columns*rows];
        private readonly Tree? parent = columns == 1 && rows == 1 ? null : new Tree((columns+1)/2,(rows+1)/2);

        internal int Read(Jpeg2000 input,int x,int y,int limit)
        {
            ref int tag = ref tags[y*columns+x];
            if (tag < 0) return ~tag;
            int value = Math.Max(tag,parent?.Read(input,x/2,y/2,limit) ?? 0);
            while (value < limit)
            {
                if (input.Bits(1) != 0)
                {
                    tag = ~value;
                    return value;
                }
                value++;
            }
            return tag = value;
        }
    }

    private sealed class Block(int offset,int width,int height,int planes)
    {
        internal int Planes => planes;
        internal int Passes, LengthBits = 3;
        private ReadOnlyMemory<byte> first;
        private List<ReadOnlyMemory<byte>>? rest;
        private int size;

        internal void Append(ReadOnlyMemory<byte> bytes)
        {
            if (bytes.IsEmpty) return;
            if (first.IsEmpty) first = bytes;
            else (rest ??= []).Add(bytes);
            size += bytes.Length;
        }

        internal void Decode(int band,double scale,int[] channel,int pitch)
        {
            // Quality layers may split an arithmetic segment between bytes.
            // Reassemble once so the MQ state spans every contributing layer.
            ReadOnlyMemory<byte> encoded = first;
            if (rest != null)
            {
                var buffer = new byte[size];
                first.Span.CopyTo(buffer);
                int p = first.Length;
                foreach (var fragment in rest)
                {
                    fragment.Span.CopyTo(buffer.AsSpan(p));
                    p += fragment.Length;
                }
                encoded = buffer;
            }
            new Jpeg2000Block(width,height,band,encoded).Decode(planes,Passes,scale,channel,offset,pitch);
        }
    }

    private sealed class Band(int orientation,int precision,double scale,int x0,int y0,int x1,int y1,
        int offset,int pitch,int columns,int rows)
    {
        private readonly Tree include = new(columns,rows), zero = new(columns,rows);
        private readonly Block?[] blocks = new Block?[columns*rows];

        internal void Header(Jpeg2000 input,int layer,List<(Block Block,int Length)> pending)
        {
            Require((input.visitBudget -= blocks.Length) >= 0);
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                int i = y*columns+x;
                var block = blocks[i];
                if (block == null)
                {
                    if (include.Read(input,x,y,layer+1) > layer) continue;
                    int planes = precision-zero.Read(input,x,y,precision);
                    Require(planes > 0);
                    // The code-block grid is anchored to the subband origin,
                    // not the tile. Partial blocks occur on all four sides.
                    int bx = (x0/input.blockW+x)*input.blockW, by = (y0/input.blockH+y)*input.blockH;
                    int startX = Math.Max(x0,bx), startY = Math.Max(y0,by);
                    block = blocks[i] = new(offset+(startY-y0)*pitch+startX-x0,
                        Math.Min(x1,bx+input.blockW)-startX,Math.Min(y1,by+input.blockH)-startY,planes);
                }
                else if (input.Bits(1) == 0) continue;
                int passes = input.Passes();
                block.Passes += passes;
                Require(block.Passes <= block.Planes*3-2 && --input.contributionBudget >= 0);
                while (input.Bits(1) != 0) Require(++block.LengthBits <= 24);
                int n = block.LengthBits+BitOperations.Log2((uint)passes);
                Require(n <= 30);
                pending.Add((block,input.Bits(n)));
            }
        }

        internal void Decode(int[] channel)
        {
            foreach (var block in blocks) block?.Decode(orientation,scale,channel,pitch);
        }
    }

    private sealed class Resolution(int[] channel,int start,int pitch,int x0,int y0,int x1,int y1)
    {
        internal readonly List<Band> Bands = [];

        internal void Add(Jpeg2000 input,int r,int b)
        {
            bool highX = (b&1) != 0, highY = (b&2) != 0;
            int left = r == 0 ? x0 : highX ? x0/2 : (x0+1)/2;
            int top = r == 0 ? y0 : highY ? y0/2 : (y0+1)/2;
            int right = r == 0 ? x1 : highX ? x1/2 : (x1+1)/2;
            int bottom = r == 0 ? y1 : highY ? y1/2 : (y1+1)/2;
            if (left == right || top == bottom) return;
            int columns = Ceil(right,input.blockW)-left/input.blockW;
            int rows = Ceil(bottom,input.blockH)-top/input.blockH;
            Require((input.blockBudget -= columns*rows) >= 0);
            int offset = start+(highX ? (x1+1)/2-(x0+1)/2 : 0)+(highY ? (y1+1)/2-(y0+1)/2 : 0)*pitch;
            int index = 1+(r == 0 ? 0 : 3*(r-1)+b)*(input.lossy ? 2 : 1);
            int exponent = input.quantization[index]>>3;
            double scale = 0;
            if (input.lossy)
            {
                int mantissa = Short(input.quantization.AsSpan(index))&2047;
                int gain = b == 0 ? 0 : b == 3 ? 2 : 1;
                scale = Unit*(1+mantissa/2048d)*Math.Pow(2,input.bits+gain-exponent);
            }
            int precision = (input.quantization[0]>>5)+exponent-1;
            Require(precision > 0 && precision <= (input.lossy ? 16 : 20));
            Bands.Add(new(b,precision,scale,left,top,right,bottom,offset,pitch,columns,rows));
        }

        internal void Decode(Jpeg2000 input,int r,int[] work)
        {
            foreach (var band in Bands) band.Decode(channel);
            if (r == 0) return;
            for (int y = 0; y < y1-y0; y++) input.Lift(channel,start+y*pitch,1,x1-x0,x0&1,work);
            for (int x = 0; x < x1-x0; x++) input.Lift(channel,start+x,pitch,y1-y0,y0&1,work);
        }
    }

    private void Tile(int[][] channels,int x,int y,int[] work)
    {
        var grids = new Resolution?[(levels+1)*components];
        for (int c = 0; c < components; c++)
        {
            int pitch = Ceil(width,dx[c]);
            int x0 = Ceil(x,dx[c]), y0 = Ceil(y,dy[c]);
            int x1 = Ceil(Math.Min(x+tileW,width),dx[c]), y1 = Ceil(Math.Min(y+tileH,height),dy[c]);
            for (int r = 0; r <= levels; r++)
            {
                int divisor = 1<<(levels-r);
                int xMin = Ceil(x0,divisor), yMin = Ceil(y0,divisor);
                int xMax = Ceil(x1,divisor), yMax = Ceil(y1,divisor);
                if (xMax == xMin || yMax == yMin) continue;
                var grid = grids[r*components+c] = new Resolution(channels[c],y0*pitch+x0,pitch,xMin,yMin,xMax,yMax);
                if (r == 0) grid.Add(this,0,0);
                else for (int b = 1; b <= 3; b++) grid.Add(this,r,b);
            }
        }

        // At most one default precinct per component and resolution at this
        // image size, making the spatial loop a single position.
        var pending = new List<(Block Block,int Length)>();
        switch (order)
        {
            case 0: // LRCP
                for (int l = 0; l < layers; l++)
                foreach (var grid in grids) Packet(grid,l);
                break;
            case 1: // RLCP
                for (int r = 0; r <= levels; r++)
                for (int l = 0; l < layers; l++)
                for (int c = 0; c < components; c++) Packet(grids[r*components+c],l);
                break;
            case 2: // RPCL
                foreach (var grid in grids)
                for (int l = 0; l < layers; l++) Packet(grid,l);
                break;
            default: // PCRL, CPRL
                for (int c = 0; c < components; c++)
                for (int r = 0; r <= levels; r++)
                for (int l = 0; l < layers; l++) Packet(grids[r*components+c],l);
                break;
        }
        for (int r = 0; r <= levels; r++)
        for (int c = 0; c < components; c++) grids[r*components+c]?.Decode(this,r,work);

        void Packet(Resolution? grid,int layer)
        {
            if (grid == null) return;
            left = current = 0;
            pending.Clear();
            if (Bits(1) != 0)
                foreach (var band in grid.Bands) band.Header(this,layer,pending);
            if (current == 255) Require(Bits(1) == 0);
            foreach (var (block,length) in pending)
            {
                Require(length <= data.Length-pos);
                block.Append(data.Slice(pos,length));
                pos += length;
            }
        }
    }
}
