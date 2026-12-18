namespace Dnet.Pdf;

/// <summary>Page overlays. Set BatesStart to enable consecutive numbers in the lower right.
/// Set Watermark for a diagonal translucent caption. Distances are in display points.</summary>
public sealed record PdfPageMarks(string? Watermark=null,double Opacity=.18,int? BatesStart=null,
    string BatesPrefix="",int Digits=6,double Margin=14,double NumberSize=10);

public sealed partial class PdfDocument
{
    /// <summary>Creates an independent copy with page marks on a consecutive range. Indices start at zero.
    /// Honors the crop box and rotation. Marks use standard Courier and are removable page content.</summary>
    public PdfDocument WithPageMarks(PdfPageMarks marks,int firstPage=0,int? pageCount=null,
        CancellationToken cancellation=default) => MarkPages(marks,null,firstPage,pageCount,cancellation);

    /// <summary>Marks a range using a single embeddable TrueType face for both watermark and Bates labels.
    /// Supports left-to-right text without complex shaping. The caller supplies the font and embedding rights.</summary>
    public PdfDocument WithUnicodePageMarks(PdfPageMarks marks,ReadOnlySpan<byte> trueType,int firstPage=0,
        int? pageCount=null,CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        return MarkPages(marks,new EmbeddedFace(trueType),firstPage,pageCount,cancellation);
    }

    private PdfDocument MarkPages(PdfPageMarks marks,EmbeddedFace? embedded,int firstPage,int? pageCount,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(marks);
        if ((uint)firstPage>=PageCount) throw new ArgumentOutOfRangeException(nameof(firstPage));
        int count=pageCount ?? PageCount-firstPage;
        if (count<=0 || count>PageCount-firstPage) throw new ArgumentOutOfRangeException(nameof(pageCount));
        if (marks.Watermark==null && marks.BatesStart==null || marks.Watermark is {Length:>256} ||
            marks.Watermark!=null && string.IsNullOrWhiteSpace(marks.Watermark) ||
            !(marks.Opacity is >=.01 and <=1 && marks.Margin is >=0 and <=4096 && marks.NumberSize is >=1 and <=144) ||
            marks.BatesStart is <0 || marks.BatesStart>int.MaxValue-(count-1) || marks.Digits is <1 or >10 ||
            marks.BatesPrefix is not {Length:<=128}) throw new ArgumentException("Invalid page mark settings.",nameof(marks));
        string Encode(string text) => embedded?.Encode(text) ?? Latin(text);
        double Width(string text) => embedded?.EncodedWidth(text) ?? .6*text.Length;
        string? watermark=marks.Watermark==null ? null : Encode(marks.Watermark);
        double captionWidth=marks.Watermark==null ? 0 : Width(marks.Watermark);
        if (embedded==null) _=Latin(marks.BatesPrefix);
        cancellation.ThrowIfCancellationRequested();
        var copy=Open(Save());
        var font=embedded==null ? copy.Font() : copy.Add(new Dict());
        Reference? state=watermark==null ? null : copy.Add(new Dict{["/ca"]=N(marks.Opacity)});
        for (int offset=0;offset<count;offset++)
        {
            cancellation.ThrowIfCancellationRequested();
            int index=firstPage+offset;
            var page=copy.Page(index);
            var (x,y,w,h)=page.CropBox;
            string matrix=page.Rotation switch
            {
                0=>$"1 0 0 1 {N(x)} {N(y)}",
                90=>$"0 1 -1 0 {N(x+w)} {N(y)}",
                180=>$"-1 0 0 -1 {N(x+w)} {N(y+h)}",
                270=>$"0 -1 1 0 {N(x)} {N(y+h)}",
                _=>throw Invalid()
            };
            if (page.Rotation is 90 or 270) (w,h)=(h,w);
            string face=copy.Resource(index,"/Font",font);
            var ops=new StringBuilder($"/Artifact BMC\n{matrix} cm\n");
            if (state is Reference transparency)
            {
                string name=copy.Resource(index,"/ExtGState",transparency);
                double diagonal=Math.Sqrt(w*w+h*h);
                double c=w/diagonal,s=h/diagonal;
                double length=captionWidth;
                double size=Math.Min(144,Math.Min(.78*w/(length*c+s),.78*h/(length*s+c)));
                if (size<1) throw new InvalidOperationException("Watermark does not fit.");
                double left=(w-size*(length*c-.55*s))/2,bottom=(h-size*(length*s+.55*c))/2;
                ops.Append($"q {name} gs 0.3 g BT {face} {N(size)} Tf {N(c)} {N(s)} {N(-s)} {N(c)} " +
                    $"{N(left)} {N(bottom)} Tm <{watermark}> Tj ET Q\n");
            }
            if (marks.BatesStart is int start)
            {
                string label=marks.BatesPrefix+(start+offset).ToString("D"+I(marks.Digits),CultureInfo.InvariantCulture);
                double left=w-marks.Margin-Width(label)*marks.NumberSize;
                if (left<marks.Margin || h<2*marks.Margin+marks.NumberSize)
                    throw new InvalidOperationException("Bates number does not fit.");
                ops.Append($"0 g BT {face} {N(marks.NumberSize)} Tf {N(left)} {N(marks.Margin+.2*marks.NumberSize)} Td <{Encode(label)}> Tj ET\n");
            }
            copy.Paint(index,ops.Append("EMC").ToString());
        }
        cancellation.ThrowIfCancellationRequested();
        embedded?.Finish(copy,copy.Dictionary(font));
        return copy;
    }
}
