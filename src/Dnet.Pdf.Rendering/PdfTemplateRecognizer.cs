using System.Numerics;
using System.Text;

namespace Dnet.Pdf.Rendering;

/// <summary>Local recognition for high-contrast, separated glyphs in a known typeface.
/// Train with individual gray8 examples. Rows and glyphs must be separated by white space.
/// Unknown or ambiguous glyphs are returned as question marks.</summary>
public sealed class PdfTemplateRecognizer(byte threshold = 127)
{
    private readonly Dictionary<char,Shape> templates = [];
    private readonly record struct Shape(ulong Top,ulong Middle,ulong Bottom,int Aspect)
    {
        public int Distance(Shape other) => BitOperations.PopCount(Top^other.Top) +
            BitOperations.PopCount(Middle^other.Middle) + BitOperations.PopCount(Bottom^other.Bottom) +
            Math.Abs(Aspect-other.Aspect);
    }

    /// <summary>Sets a single printable Latin-1 template. The original pixel buffer is never retained.</summary>
    public void Learn(char character,ReadOnlySpan<byte> pixels,int width,int height)
    {
        if (character is <= ' ' or > (char)255 or >= (char)127 and <= (char)160)
            throw new ArgumentOutOfRangeException(nameof(character));
        Validate(pixels,width,height);
        int l = width, t = height, r = -1, b = -1;
        for (int y=0;y<height;y++)
            for (int x=0;x<width;x++)
                if (pixels[y*width+x]<=threshold)
                {
                    l=Math.Min(l,x); r=Math.Max(r,x);
                    t=Math.Min(t,y); b=Math.Max(b,y);
                }
        if (r<0) throw new ArgumentException("Empty glyph.",nameof(pixels));
        templates[character] = Sample(pixels,width,l,t,r+1,b+1);
    }

    /// <summary>Recognizes rows in a top-down gray8 image. Can be passed directly to SearchableDocument.</summary>
    public IReadOnlyList<RecognizedLine> Recognize(ReadOnlySpan<byte> pixels,int width,int height)
    {
        Validate(pixels,width,height);
        if (templates.Count==0) throw new InvalidOperationException("Train with at least one glyph.");
        List<RecognizedLine> lines = [];
        int comparisons = 8000000, top = -1;
        for (int y=0;y<=height;y++)
        {
            if (y<height && pixels.Slice(y*width,width).ContainsAnyInRange((byte)0,threshold))
            {
                if (top<0) top=y;
                continue;
            }
            if (top<0) continue;
            var text = new StringBuilder();
            int left = -1, start = -1, end = -1;
            for (int x=0;x<=width;x++)
            {
                int row = top;
                if (x<width)
                    while (row<y && pixels[row*width+x]>threshold) row++;
                if (x<width && row<y)
                {
                    if (start<0) start=x;
                    if (left<0) left=x;
                    continue;
                }
                if (start<0) continue;
                int t=top, b=y;
                while (t<b && !pixels.Slice(t*width+start,x-start).ContainsAnyInRange((byte)0,threshold)) t++;
                while (b>t && !pixels.Slice((b-1)*width+start,x-start).ContainsAnyInRange((byte)0,threshold)) b--;
                if (end>=0 && start-end>Math.Max(1,(y-top)/2)) text.Append(' ');
                if ((comparisons-=templates.Count)<0 || text.Length>=32766 || lines.Count>=10000)
                    throw new InvalidDataException("Template recognition limit.");
                text.Append(Match(Sample(pixels,width,start,t,x,b)));
                end=x;
                start=-1;
            }
            lines.Add(new(text.ToString(),new(left,top,end-left,y-top)));
            top=-1;
        }
        return lines;
    }

    private char Match(Shape glyph)
    {
        int best=int.MaxValue, second=int.MaxValue;
        char match='?';
        foreach (var (character,shape) in templates)
        {
            int distance = shape.Distance(glyph);
            if (distance<best) { second=best; best=distance; match=character; }
            else second=Math.Min(second,distance);
        }
        return best<=24 && second-best>=3 ? match : '?';
    }

    // A normalized 12 by 16 bitmap plus aspect ratio. Compare without allocating per glyph.
    private Shape Sample(ReadOnlySpan<byte> pixels,int stride,int left,int top,int right,int bottom)
    {
        int w=right-left, h=bottom-top;
        Span<ulong> mask = stackalloc ulong[3];
        mask.Clear();
        for (int y=0;y<16;y++)
        {
            int row = (top+(2*y+1)*h/32)*stride;
            for (int x=0;x<12;x++)
            {
                int bit = y*12+x;
                if (pixels[row+left+(2*x+1)*w/24]<=threshold) mask[bit/64] |= 1UL<<(bit%64);
            }
        }
        return new(mask[0],mask[1],mask[2],32*w/h);
    }

    private static void Validate(ReadOnlySpan<byte> pixels,int width,int height)
    {
        if (width<=0 || height<=0 || pixels.Length>16777216 || (long)width*height!=pixels.Length)
            throw new ArgumentException("Expected a bounded gray8 image.",nameof(pixels));
    }
}
