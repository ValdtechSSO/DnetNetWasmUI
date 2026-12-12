using System.Buffers.Binary;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// ITU T.4 / T.6 codewords. A high sentinel bit keeps leading zeroes distinct.
// Indices 0..63 terminate a run. Subsequent entries add multiples of 64.
internal sealed class PdfFax(ReadOnlyMemory<byte> data, int width, int height)
{
    private static readonly short[] White = Codes([
        309,71,23,24,27,28,30,31,51,52,39,40,72,
        67,116,117,106,107,167,140,136,151,131,132,168,171,
        147,164,152,258,259,282,283,274,275,276,277,278,279,
        296,297,298,299,300,301,260,261,266,267,338,339,340,
        341,292,293,344,345,346,347,330,331,306,307,308,59,
        50,87,183,310,311,356,357,360,359,716,717,722,723,
        724,725,726,727,728,729,730,731,664,665,666,88,667,
        2056,2060,2061,4114,4115,4116,4117,4118,4119,4124,4125,4126,4127]);
    private static readonly short[] Black = Codes([
        1079,10,7,6,11,19,18,35,69,68,132,133,135,
        260,263,536,1047,1048,1032,2151,2152,2156,2103,2088,2071,2072,
        4298,4299,4300,4301,4200,4201,4202,4203,4306,4307,4308,4309,4310,
        4311,4204,4205,4314,4315,4180,4181,4182,4183,4196,4197,4178,4179,
        4132,4151,4152,4135,4136,4184,4185,4139,4140,4186,4198,4199,1039,
        4296,4297,4187,4147,4148,4149,8300,8301,8266,8267,8268,8269,8306,
        8307,8308,8309,8310,8311,8274,8275,8276,8277,8282,8283,8292,8293,
        2056,2060,2061,4114,4115,4116,4117,4118,4119,4124,4125,4126,4127]);

    private static short[] Codes(int[] keys)
    {
        var table = new short[16384];
        Array.Fill(table,(short)-1);
        for (int i = 0; i < keys.Length; i++) table[keys[i]] = (short)(i < 64 ? i : 64*(i-63));
        return table;
    }

    private int bit;
    private static InvalidDataException Invalid() => new("Unsupported or damaged bilevel image.");
    private int Bit()
    {
        if (bit/8 >= data.Length) throw Invalid();
        int n = bit++;
        return (data.Span[n/8] >> (7-n%8)) & 1;
    }

    private int Run(bool black)
    {
        var table = black ? Black : White;
        int total = 0;
        while (true)
        {
            int prefix = 1;
            do
            {
                prefix = (prefix<<1) | Bit();
                if (prefix >= table.Length) throw Invalid();
            } while (table[prefix] < 0);
            int n = table[prefix];
            if ((total += n) > width) throw Invalid();
            if (n < 64) return total;
        }
    }

    internal byte[] Decode(int k, bool eol, bool align, bool blackIsOne)
    {
        int stride = (width+7)/8;
        var pixels = new byte[height*stride];
        var previous = new List<int>();
        var changes = new List<int>();
        for (int y = 0; y < height; y++)
        {
            if (align) bit = (bit+7)&~7;
            if (k >= 0)
            {
                int start = bit, zeros = 0;
                while (bit/8 < data.Length && Bit() == 0) zeros++;
                if (zeros < 11)
                {
                    if (eol) throw Invalid();
                    bit = start;
                }
            }
            bool one = k == 0 || k > 0 && Bit() == 1;
            int x = 0, index = 0, work = width*2+8;
            bool black = false, first = true;
            changes.Clear();
            while (x < width)
            {
                if (--work < 0) throw Invalid();
                if (one) { Emit(x+Run(black),true); continue; }
                while (index < previous.Count && (previous[index] < x || !first && previous[index] == x)) index++;
                int i = index + (index%2 != (black ? 1 : 0) ? 1 : 0);
                int b1 = i < previous.Count ? previous[i] : width;
                int b2 = i+1 < previous.Count ? previous[i+1] : width;
                first = false;
                int zeros = 0;
                while (Bit() == 0) if (++zeros > 5) throw Invalid();
                switch (zeros)
                {
                    case 0: Emit(b1,true); break;
                    case 2:
                        Emit(x+Run(black),true);
                        Emit(x+Run(black),true);
                        break;
                    case 3: Emit(b2,false); break;
                    default:
                        int delta = zeros == 1 ? 1 : zeros-2;
                        Emit(b1+(Bit() == 1 ? delta : -delta),true);
                        break;
                }
            }
            (previous,changes) = (changes,previous);

            void Emit(int end, bool toggle)
            {
                if (end < x || end > width) throw Invalid();
                if (black)
                    for (int p = x; p < end; p++) pixels[y*stride+p/8] |= (byte)(128>>(p%8));
                x = end;
                if (!toggle) return;
                changes.Add(end);
                black = !black;
            }
        }
        if (!blackIsOne) for (int i = 0; i < pixels.Length; i++) pixels[i] ^= 255;
        return pixels;
    }

    // Embedded JBIG2 uses sequential segments without a file header. Accept
    // just a full-page MMR generic region, never silently drop symbol regions.
    internal static ReadOnlyMemory<byte> MmrRegion(ReadOnlyMemory<byte> source, int w, int h)
    {
        static int Int(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt32BigEndian(b);
        ReadOnlyMemory<byte> region = default;
        while (!source.IsEmpty)
        {
            var bytes = source.Span;
            if (bytes.Length < 11 || bytes[5] >> 5 != 0) throw Invalid();
            int type = bytes[4]&63, header = (bytes[4]&64) != 0 ? 14 : 11;
            if (bytes.Length < header) throw Invalid();
            int size = Int(bytes[(header-4)..]);
            if (size < 0 || size > bytes.Length-header) throw Invalid();
            var payload = source.Slice(header,size);
            source = source[(header+size)..];
            if (type is 49 or 51) continue;
            var part = payload.Span;
            if (type == 48)
            {
                if (part.Length < 19 || Int(part) != w || Int(part[4..]) != h || (part[16]&4) != 0) throw Invalid();
                continue;
            }
            if (type is not (38 or 39) || !region.IsEmpty || size <= 18 || Int(part) != w || Int(part[4..]) != h ||
                Int(part[8..]) != 0 || Int(part[12..]) != 0 || part[16] is not (0 or 4) || part[17] != 1) throw Invalid();
            region = payload[18..];
        }
        return !region.IsEmpty ? region : throw Invalid();
    }
}

internal sealed partial class PdfReader
{
    private DocumentImage? ReadFax(Dict image, PdfColorSpace? space, int ink)
    {
        if (image.Get("/BitsPerComponent") is not (null or "1") ||
            !int.TryParse(image.Get("/Width") as string,out int w) || w is <= 0 or > 65536 ||
            !int.TryParse(image.Get("/Height") as string,out int h) || h is <= 0 or > 65536 || (long)w*h > 16000000) return null;
        if ((remaining -= image.Length) < 0) throw new InvalidDataException("Image limit.");
        var parms = Optional(image.Get("/DecodeParms")) as Dict;
        ReadOnlyMemory<byte> input = bytes.AsMemory(image.Offset,image.Length);
        int k = 0;
        try
        {
            if (image.Get("/Filter") is "/JBIG2Decode")
            {
                if (parms?.Get("/JBIG2Globals") != null) return null;
                input = PdfFax.MmrRegion(input,w,h);
                k = -1;
            }
            else
            {
                if (int.TryParse(parms?.Get("/Columns") as string,out int cols) && cols != w) return null;
                int.TryParse(parms?.Get("/K") as string,out k);
            }
            var packed = new PdfFax(input,w,h).Decode(k,parms?.Get("/EndOfLine") is "true",
                parms?.Get("/EncodedByteAlign") is "true",parms?.Get("/BlackIs1") is "true");
            var decoded = new Dict();
            foreach (var pair in image) if (pair.Key is not ("/Filter" or "/DecodeParms")) decoded[pair.Key] = pair.Value;
            decoded["/BitsPerComponent"] = "1";
            return PdfImage.Decode(decoded,images.Count,_ => packed,Resolve,space,ink:ink);
        }
        catch (InvalidDataException) { return null; }
    }
}
