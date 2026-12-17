namespace Dnet.Pdf;

/// <summary>Horizontal alignment within a paragraph's bounding box.</summary>
public enum PdfAlignment
{
    /// <summary>Align with the left edge.</summary>
    Left,
    /// <summary>Center each line.</summary>
    Center,
    /// <summary>Align with the right edge.</summary>
    Right,
    /// <summary>Distribute word spacing on wrapped lines.</summary>
    Justify
}

internal static class PdfWrapping
{
    internal static IEnumerable<(string Text,bool Wrapped)> Lines(string text,int columns)
    {
        if (columns<1 || text.Length>1048576) throw new ArgumentOutOfRangeException(nameof(columns));
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            int start = 0;
            while (paragraph.Length-start > columns)
            {
                int n = paragraph.AsSpan(start,columns).LastIndexOf(' ');
                if (n<1) n=columns;
                yield return (paragraph.Substring(start,n),true);
                start+=n;
                while (start<paragraph.Length && paragraph[start]==' ') start++;
            }
            yield return (paragraph[start..],false);
        }
    }
}

public sealed partial class PdfDocument
{
    /// <summary>Places a wrapped Latin-1 paragraph in a rectangle. Throws before painting if it does not fit.
    /// Returns the number of lines. RGB is a packed 24-bit color.</summary>
    public int AddParagraph(int index,PdfBox box,string text,double size = 12,PdfAlignment alignment = PdfAlignment.Left,
        int rgb = 0,bool bold = false)
    {
        Writable();
        _ = box.Array();
        if (!(size>=1 && size<=4096) || (uint)rgb>0xffffff || alignment is < PdfAlignment.Left or > PdfAlignment.Justify)
            throw new ArgumentOutOfRangeException(nameof(size));
        double leading = 1.25*size, advance = .6*size;
        int columns = (int)Math.Min(32766,Math.Floor(box.Width/advance));
        int capacity = (int)Math.Min(10000,Math.Floor(box.Height/leading));
        var lines = PdfWrapping.Lines(text,columns).Take(capacity+1).ToList();
        if (lines.Count>capacity) throw new ArgumentException("Paragraph exceeds its box.",nameof(text));
        string Channel(int offset) => N(((rgb>>offset)&255)/255d);
        var ops = new StringBuilder($"{Channel(16)} {Channel(8)} {Channel(0)} rg\n");
        double y = box.Y+box.Height-size;
        foreach (var (line,wrapped) in lines)
        {
            double slack = Math.Max(0,box.Width-line.Length*advance);
            double x = box.X+(alignment switch { PdfAlignment.Center=>slack/2, PdfAlignment.Right=>slack, _=>0 });
            int spaces = line.AsSpan().Count(' ');
            double spacing = alignment==PdfAlignment.Justify && wrapped && spaces>0 ? slack/spaces : 0;
            ops.Append($"{N(spacing)} Tw 1 0 0 1 {N(x)} {N(y)} Tm <{Latin(line)}> Tj\n");
            y-=leading;
        }
        var id = pages[index];
        Reference face = bold ? (boldCourier ??= Add(new Dict { ["/Type"]="/Font", ["/Subtype"]="/Type1",
            ["/BaseFont"]="/Courier-Bold", ["/Encoding"]="/WinAnsiEncoding" })) : Font();
        if (!paragraphFonts.TryGetValue((id.Id,bold),out string? name))
            paragraphFonts[(id.Id,bold)] = name = Resource(index,"/Font",face);
        Paint(index,$"BT {name} {N(size)} Tf\n{ops}ET");
        return lines.Count;
    }

    private Reference? boldCourier;
    private readonly Dictionary<(int Page,bool Bold),string> paragraphFonts = [];
}
