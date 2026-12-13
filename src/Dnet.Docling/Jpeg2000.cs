using System.Buffers.Binary;
using System.Globalization;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// JPEG 2000 Part 1, ordinary MQ coding with default precincts. Tile coordinates
// stay on the reference grid until the final component sampling step.
internal sealed partial class Jpeg2000
{
    private ReadOnlyMemory<byte> data;
    private int pos, left, current, width, height, components, levels, blockW, blockH;
    private int bits;
    private int tileW, tileH, layers, order, color;
    private bool transform, lossy;
    private const int Unit = 4096;
    private byte[] quantization = [];
    private readonly int[] dx = [1,1,1,1], dy = [1,1,1,1];
    private int alpha, alphaIndex = -1;
    private byte[]? profile;
    private int blockBudget = 131072, contributionBudget = 524288, visitBudget = 4000000;

    internal static DocumentImage? Png(ReadOnlyMemory<byte> bytes,int mask)
    {
        try { return new Jpeg2000 { alpha = mask }.Read(bytes); }
        catch (InvalidDataException) { return null; }
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid or unsupported JPEG 2000 stream.");
    }

    private static int Int(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt32BigEndian(bytes);
    private static int Short(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16BigEndian(bytes);
    private static int Ceil(int n,int step) => (n+step-1)/step;

    private ReadOnlyMemory<byte> Codestream(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Span.StartsWith((ReadOnlySpan<byte>)[255,79])) return bytes;
        while (bytes.Length >= 8)
        {
            int length = Int(bytes.Span);
            if (length == 0) length = bytes.Length;
            Require(length >= 8 && length <= bytes.Length);
            var kind = bytes.Span.Slice(4,4);
            if (kind.SequenceEqual("jp2c"u8)) return bytes[8..length];
            if (kind.SequenceEqual("jp2h"u8))
            {
                var header = bytes.Span[8..length];
                while (header.Length >= 8)
                {
                    int n = Int(header);
                    Require(n >= 8 && n <= header.Length);
                    if (header.Slice(4,4).SequenceEqual("colr"u8) && n >= 15 && header[8] == 1 && color == 0)
                        color = Int(header[11..]);
                    if (header.Slice(4,4).SequenceEqual("colr"u8) && n > 11 && header[8] == 2 && color == 0 && profile == null)
                    {
                        Require(n <= 4*1024*1024);
                        profile = header[11..n].ToArray();
                    }
                    if (header.Slice(4,4).SequenceEqual("cdef"u8))
                    {
                        Require(n >= 10 && n == 10+6*Short(header[8..]));
                        for (int i = 10; i < n; i += 6)
                        {
                            int index = Short(header[i..]), role = Short(header[(i+2)..]), association = Short(header[(i+4)..]);
                            if (role == 0) { Require(association == index+1); continue; }
                            Require(role is 1 or 2 && association == 0 && alphaIndex < 0);
                            alphaIndex = index;
                            if (alpha == 0) alpha = role;
                        }
                    }
                    header = header[n..];
                }
                Require(header.IsEmpty);
            }
            bytes = bytes[length..];
        }
        throw new InvalidDataException();
    }

    private void Size(ReadOnlySpan<byte> part)
    {
        Require(part.Length >= 36 && width == 0);
        width = Int(part[2..]);
        height = Int(part[6..]);
        tileW = Int(part[18..]);
        tileH = Int(part[22..]);
        components = Short(part[34..]);
        Require(width is > 0 and <= 32768 && height is > 0 and <= 32768 &&
            components is >= 1 and <= 4 && (components%2 == 0) == (alpha != 0) &&
            (alphaIndex < 0 || alphaIndex == components-1) && (long)width*height*components <= 12_000_000 &&
            Int(part[10..]) == 0 && Int(part[14..]) == 0 && tileW > 0 && tileH > 0 &&
            Int(part[26..]) == 0 && Int(part[30..]) == 0 && part.Length == 36+3*components);
        tileW = Math.Min(tileW,width);
        tileH = Math.Min(tileH,height);
        for (int c = 0; c < components; c++)
        {
            int i = 36+c*3;
            dx[c] = part[i+1];
            dy[c] = part[i+2];
            if (c == 0) bits = part[i]+1;
            Require(bits is >= 1 and <= 16 && part[i]+1 == bits && dx[c] is 1 or 2 && dy[c] is 1 or 2);
        }
        Require(dx[3] == 1 && dy[3] == 1 && dx[0] == 1 && dy[0] == 1 && dx[1] == dx[2] && dy[1] == dy[2] && dx[1] >= dy[1]);
    }

    private void Style(ReadOnlySpan<byte> part)
    {
        Require(part.Length == 10 && part[0] == 0 && part[1] <= 4 && Short(part[2..]) is > 0 and <= 64 &&
            part[4] <= (components >= 3 && dx[1] == 1 ? 1 : 0) && part[5] <= 12 && part[6]+part[7] <= 8 &&
            part[8] == 0 && part[9] <= 1);
        order = part[1];
        layers = Short(part[2..]);
        lossy = part[9] == 0;
        transform = part[4] != 0;
        levels = part[5];
        blockW = 4<<part[6];
        blockH = 4<<part[7];
    }

    private DocumentImage? Read(ReadOnlyMemory<byte> bytes)
    {
        var stream = Codestream(bytes);
        var s = stream.Span;
        Require(s.Length > 6 && Short(s) == 0xff4f && Short(s[2..]) == 0xff51 && Short(s[^2..]) == 0xffd9);
        pos = 2;
        while (pos <= s.Length-4 && Short(s[pos..]) != 0xff90)
        {
            int marker = Short(s[pos..]);
            pos += 2;
            int len = Short(s[pos..]);
            Require(len >= 2 && len <= s.Length-pos);
            var part = s.Slice(pos+2,len-2);
            switch (marker)
            {
                case 0xff51: Size(part); break;
                case 0xff52: Style(part); break;
                case 0xff5c:
                    Require(part.Length is >= 2 and <= 75 && (part[0]&31) is 0 or 2);
                    quantization = part.ToArray();
                    break;
                case 0xff64: break;
                default: throw new InvalidDataException();
            }
            pos += len;
        }
        Require(tileW > 0 && blockW > 0 && quantization.Length == 1+(1+3*levels)*(lossy ? 2 : 1)
            && (quantization[0]&31) == (lossy ? 2 : 0));
        int columns = Ceil(width,tileW), rows = Ceil(height,tileH);
        Require(columns*rows <= 4096 && (long)columns*rows*layers*(levels+1)*components <= 1_000_000);
        var seen = new bool[columns*rows];
        var channels = new int[components][];
        for (int c = 0; c < components; c++) channels[c] = new int[Ceil(width,dx[c])*Ceil(height,dy[c])];
        var work = new int[Math.Max(tileW,tileH)];
        for (int tile = 0; tile < seen.Length; tile++)
        {
            // Each tile has a separate packet history. Isolate its compressed
            // bytes so a malformed length cannot consume a neighboring tile.
            Require(pos <= s.Length-16 && Short(s[pos..]) == 0xff90 && Short(s[(pos+2)..]) == 10);
            int id = Short(s[(pos+4)..]), size = Int(s[(pos+6)..]);
            Require(id < seen.Length && !seen[id] && s[pos+10] == 0 && s[pos+11] <= 1);
            seen[id] = true;
            if (size == 0) size = s.Length-2-pos;
            Require(size >= 14 && size <= s.Length-2-pos);
            int end = pos+size;
            pos += 12;
            while (pos <= end-4 && Short(s[pos..]) == 0xff64)
            {
                int len = Short(s[(pos+2)..]);
                Require(len >= 2 && len <= end-pos-2);
                pos += 2+len;
            }
            Require(pos <= end-2 && Short(s[pos..]) == 0xff93);
            data = stream[(pos+2)..end];
            pos = 0;
            Tile(channels,id%columns*tileW,id/columns*tileH,work);
            Require(pos == data.Length);
            pos = end;
        }
        Require(pos == s.Length-2);
        return Render(channels);
    }

    private DocumentImage? Render(int[][] channels)
    {
        bool sycc = color == 18 || color == 0 && dx[1] == 2;
        int colors = components-(alpha == 0 ? 0 : 1);
        Require(!sycc || colors == 3 && !transform);
        var basis = colors == 1 ? PdfColorSpace.Gray : PdfColorSpace.Rgb;
        if (profile != null) basis = PdfColorSpace.Profile(profile,colors);
        int pitch = Ceil(width,dx[1]);
        var pixels = new byte[width*height*colors];
        byte[]? opacity = alpha == 0 ? null : new byte[width*height];
        for (int i = 0; i < width*height; i++)
        {
            int y = channels[0][i];
            if (opacity != null) opacity[i] = Sample(channels[colors][i]);
            if (colors == 1) { pixels[i] = Sample(y); continue; }
            int j = dx[1] == 1 ? i : i/width/dy[1]*pitch+i%width/dx[1];
            int u = channels[1][j], v = channels[2][j];
            if (sycc)
            {
                int luma = Sample(y), cb = Sample(u)-128, cr = Sample(v)-128;
                pixels[3*i] = Clamp(luma+(int)(1.402*cr));
                pixels[3*i+1] = Clamp(luma-(int)(.344*cb+.714*cr));
                pixels[3*i+2] = Clamp(luma+(int)(1.772*cb));
            }
            else if (transform && lossy)
            {
                pixels[3*i] = Sample(y+1.402*v);
                pixels[3*i+1] = Sample(y-.344136*u-.714136*v);
                pixels[3*i+2] = Sample(y+1.772*u);
            }
            else if (transform)
            {
                int g = y-((u+v)>>2);
                pixels[3*i] = Sample(g+v);
                pixels[3*i+1] = Sample(g);
                pixels[3*i+2] = Sample(g+u);
            }
            else
            {
                pixels[3*i] = Sample(y);
                pixels[3*i+1] = Sample(u);
                pixels[3*i+2] = Sample(v);
            }
        }
        if (alpha == 2)
        {
            for (int i = 0; i < opacity!.Length; i++)
            for (int c = 0; c < colors; c++)
            {
                int at = i*colors+c, a = opacity[i];
                pixels[at] = a == 0 ? (byte)0 : Clamp((pixels[at]*255+a/2)/a);
            }
        }
        var image = new Dict { ["/Width"] = width.ToString(CultureInfo.InvariantCulture),
            ["/Height"] = height.ToString(CultureInfo.InvariantCulture), ["/BitsPerComponent"] = "8" };
        return PdfImage.Decode(image,0,_ => pixels,v => v,basis,opacity:opacity);

        static byte Clamp(int sample) => (byte)Math.Clamp(sample,0,255);
        byte Sample(double sample)
        {
            double level = Math.Round(lossy ? sample/Unit : sample)+(1<<(bits-1));
            if (bits == 8) return (byte)Math.Clamp(level,0,255);
            int maximum = (1<<bits)-1;
            return (byte)Math.Round(Math.Clamp(level,0,maximum)*255/maximum);
        }
    }

    // T.800 Annex F irreversible 9/7 synthesis, with twelve fractional bits.
    private static void Synthesis(int[] line,int n,int odd)
    {
        const double k = 1.230174104914001;
        for (int i = 0; i < n; i++) line[i] = (int)Math.Round(line[i]*((i&1) == odd ? k : 1/k));
        Step(0,-.443506852043971);
        Step(1,-.882911075530934);
        Step(0,.052980118572961);
        Step(1,1.586134342059924);

        void Step(int parity,double factor)
        {
            for (int i = parity^odd; i < n; i += 2)
                line[i] += (int)Math.Round(factor*(line[i == 0 ? 1 : i-1]+line[i+1 == n ? i-1 : i+1]));
        }
    }

    private void Lift(int[] samples, int start, int step, int n, int odd, int[] line)
    {
        if (n < 2)
        {
            if (n == 1 && odd != 0 && !lossy) samples[start] /= 2;
            return;
        }
        int low = (n+1-odd)/2;
        for (int i = 0; i < n; i++)
            line[i] = samples[start+step*((i>>1)+((i&1)^odd)*low)];
        if (lossy) Synthesis(line,n,odd);
        else
        {
            for (int i = odd; i < n; i += 2)
                line[i] -= (line[i == 0 ? 1 : i-1]+line[i+1 == n ? i-1 : i+1]+2)>>2;
            for (int i = 1-odd; i < n; i += 2)
                line[i] += (line[i == 0 ? 1 : i-1]+line[i+1 == n ? i-1 : i+1])>>1;
        }
        for (int i = 0; i < n; i++) samples[start+step*i] = line[i];
    }
}
