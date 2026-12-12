namespace Dnet.Docling;

// Binary arithmetic coding shared by T.800 Annex C and T.88 Annex E.
// A context stores the state in the upper bits and the probable symbol in bit 0.
internal sealed class MqDecoder
{
    private static ReadOnlySpan<ushort> Qe => [
        0x5601,0x3401,0x1801,0x0ac1,0x0521,0x0221,0x5601,0x5401,0x4801,0x3801,
        0x3001,0x2401,0x1c01,0x1601,0x5601,0x5401,0x5101,0x4801,0x3801,0x3401,
        0x3001,0x2801,0x2401,0x2201,0x1c01,0x1801,0x1601,0x1401,0x1201,0x1101,
        0x0ac1,0x09c1,0x08a1,0x0521,0x0441,0x02a1,0x0221,0x0141,0x0111,0x0085,
        0x0049,0x0025,0x0015,0x0009,0x0005,0x0001,0x5601];
    private static ReadOnlySpan<byte> NextMps => [
        1,2,3,4,5,38,7,8,9,10,11,12,13,29,15,16,17,18,19,20,21,22,23,24,25,
        26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,44,45,45,46];
    private static ReadOnlySpan<byte> NextLps => [
        1,6,9,12,29,33,6,14,14,14,17,18,20,21,14,14,15,16,17,18,19,19,20,21,
        22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,46];

    private readonly ReadOnlyMemory<byte> data;
    private uint range = 0x8000, code;
    private int pos, count, padding;

    internal MqDecoder(ReadOnlyMemory<byte> input)
    {
        if (input.IsEmpty) throw new InvalidDataException();
        data = input;
        code = (uint)input.Span[0]<<16;
        Fill();
        code <<= 7;
        count -= 7;
    }

    private void Fill()
    {
        bool stuffed = data.Span[pos] == 255;
        count = 8;
        if (pos+1 == data.Length || stuffed && data.Span[pos+1] > 0x8f)
        {
            if (++padding > 3) throw new InvalidDataException();
            code += 0xff00;
            return;
        }
        if (stuffed) count--;
        code += (uint)data.Span[++pos] << (16-count);
    }

    internal int Read(byte[] states, int index)
    {
        int state = states[index]>>1, mps = states[index]&1;
        uint q = Qe[state];
        range -= q;
        bool lps;
        if (code >> 16 < q)
        {
            lps = range >= q;
            range = q;
        }
        else
        {
            code -= q << 16;
            if (range >= 0x8000) return mps;
            lps = range < q;
        }
        int next = lps ? NextLps[state] : NextMps[state];
        states[index] = (byte)((next<<1) | (lps && state is 0 or 6 or 14 ? 1-mps : mps));
        do
        {
            if (count == 0) Fill();
            range <<= 1;
            code <<= 1;
            count--;
        } while (range < 0x8000);
        return lps ? 1-mps : mps;
    }
}
