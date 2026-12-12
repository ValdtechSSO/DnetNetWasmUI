namespace Dnet.Docling;

// T.800 Annex D. Significance and sign are available to later samples in
// the same stripe as soon as the first nonzero bit is decoded.
internal sealed class Jpeg2000Block(int width, int height, int band, ReadOnlyMemory<byte> data)
{
    private readonly MqDecoder mq = new(data);
    private readonly byte[] states = new byte[19];
    private readonly int stride = width+2;
    private readonly int[] values = new int[(width+2)*(height+2)];
    private readonly int[] lastBit = new int[(width+2)*(height+2)];
    private readonly bool[] visited = new bool[(width+2)*(height+2)];

    private int Read(int context) => mq.Read(states,context);
    private int Significant(int i) => values[i] == 0 ? 0 : 1;

    private int Context(int i)
    {
        int x = Significant(i-1)+Significant(i+1);
        int y = Significant(i-stride)+Significant(i+stride);
        int d = Significant(i-stride-1)+Significant(i-stride+1)+Significant(i+stride-1)+Significant(i+stride+1);
        if (band == 3)
            return d switch
            {
                0 => Math.Min(2,x+y), 1 => 3+Math.Min(2,x+y), 2 => x+y == 0 ? 6 : 7, _ => 8
            };
        if (band == 1) (x,y) = (y,x);
        if (x == 2) return 8;
        if (x == 1) return y > 0 ? 7 : d > 0 ? 6 : 5;
        return y > 0 ? 2+y : Math.Min(2,d);
    }

    private void First(int i, int bit)
    {
        int h = Math.Sign(Math.Sign(values[i-1])+Math.Sign(values[i+1]));
        int v = Math.Sign(Math.Sign(values[i-stride])+Math.Sign(values[i+stride]));
        int prediction = h < 0 || h == 0 && v < 0 ? 1 : 0;
        int context = h == 0 ? 9+Math.Abs(v) : 12+h*v;
        values[i] = Read(context) == prediction ? bit : -bit;
        lastBit[i] = bit;
    }

    internal void Decode(int planes, int passes, double scale, int[] target, int offset, int pitch)
    {
        states[0] = 4<<1;
        states[17] = 3<<1;
        states[18] = 46<<1;
        for (int bit = 1<<(planes-1); bit != 0; bit >>= 1)
        {
            Array.Clear(visited);
            for (int pass = bit == 1<<(planes-1) ? 2 : 0; pass <= 2 && passes-- > 0; pass++)
            for (int row = 0; row < height; row += 4)
            for (int x = 1; x <= width; x++)
            {
                int i = (row+1)*stride+x, rows = Math.Min(4,height-row);
                int y = 0;
                if (pass == 2 && rows == 4 && Empty(i) && Empty(i+stride) && Empty(i+2*stride) && Empty(i+3*stride))
                {
                    if (Read(17) == 0) continue;
                    y = 2*Read(18)+Read(18);
                    First(i+y*stride,bit);
                    y++;
                }
                for (; y < rows; y++)
                {
                    int p = i+y*stride;
                    if (visited[p]) continue;
                    if (pass == 1)
                    {
                        if (values[p] == 0) continue;
                        int cx = Math.Abs(values[p]) >= 4*bit ? 16 : Context(p) == 0 ? 14 : 15;
                        lastBit[p] = bit;
                        if (Read(cx) != 0) values[p] += Math.Sign(values[p])*bit;
                        continue;
                    }
                    if (values[p] != 0) continue;
                    int context = Context(p);
                    if (pass == 0 && context == 0) continue;
                    visited[p] = true;
                    if (Read(context) != 0) First(p,bit);
                }
            }
        }
        for (int y = 0; y < height; y++)
        {
            int start = (y+1)*stride+1;
            for (int x = 0; x < width; x++)
            {
                int i = start+x, value = values[i];
                // Truncated code blocks reconstruct to the midpoint of the
                // surviving magnitude interval, including in reversible mode.
                target[offset+y*pitch+x] = scale == 0
                    ? value+Math.Sign(value)*(lastBit[i]>>1)
                    : (int)Math.Round((value+Math.Sign(value)*lastBit[i]*.5)*scale);
            }
        }

        bool Empty(int i) => !visited[i] && values[i] == 0 && Context(i) == 0;
    }
}
