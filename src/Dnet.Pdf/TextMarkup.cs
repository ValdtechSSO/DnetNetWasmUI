namespace Dnet.Pdf;

/// <summary>Text review marks with one or more horizontal line rectangles.</summary>
public enum PdfMarkupKind
{
    /// <summary>Fill the selected areas.</summary>
    Highlight,
    /// <summary>Draw a line near the lower edge.</summary>
    Underline,
    /// <summary>Draw a line through the middle.</summary>
    StrikeOut
}

public sealed partial class PdfDocument
{
    /// <summary>Adds one annotation with a normal appearance and a quad per line. Color is 0xRRGGBB.
    /// Opacity defaults to 35% for highlights and 100% for strokes.</summary>
    public void AddTextMarkup(int index,PdfMarkupKind kind,ReadOnlySpan<PdfBox> lines,int rgb,double? opacity=null)
    {
        Writable();
        var page=pages[index];
        string subtype=kind switch
        {
            PdfMarkupKind.Highlight=>"/Highlight",PdfMarkupKind.Underline=>"/Underline",
            PdfMarkupKind.StrikeOut=>"/StrikeOut",_=>throw new ArgumentOutOfRangeException(nameof(kind))
        };
        double alpha=opacity ?? (kind==PdfMarkupKind.Highlight ? .35 : 1);
        if (!(alpha>=0 && alpha<=1)) throw new ArgumentOutOfRangeException(nameof(opacity));
        if ((uint)rgb>0xffffff) throw new ArgumentOutOfRangeException(nameof(rgb));
        if (lines.Length is <1 or >512) throw new ArgumentOutOfRangeException(nameof(lines));
        double left=double.PositiveInfinity,bottom=left,right=double.NegativeInfinity,top=right;
        var points=new List<object>(lines.Length*8);
        foreach (var line in lines)
        {
            var b=line.Array();
            points.AddRange([b[0],b[3],b[2],b[3],b[0],b[1],b[2],b[1]]);
            left=Math.Min(left,line.X);
            bottom=Math.Min(bottom,line.Y);
            right=Math.Max(right,line.X+line.Width);
            top=Math.Max(top,line.Y+line.Height);
        }
        var box=new PdfBox(left,bottom,right-left,top-bottom);
        var color=new List<object>{N((rgb>>16)/255d),N((rgb>>8&255)/255d),N((rgb&255)/255d)};
        bool fill=kind==PdfMarkupKind.Highlight;
        var ops=new StringBuilder("/Alpha gs "+string.Join(" ",color)+(fill ? " rg\n" : " RG\n"));
        foreach (var line in lines)
        {
            string x=N(line.X-left);
            if (fill) ops.Append($"{x} {N(line.Y-bottom)} {N(line.Width)} {N(line.Height)} re f\n");
            else
            {
                string y=N(line.Y-bottom+line.Height*(kind==PdfMarkupKind.Underline ? .1 : .5));
                ops.Append($"{N(line.Height*.075)} w {x} {y} m {N(line.X-left+line.Width)} {y} l S\n");
            }
        }
        var state=new Dict{["/CA"]=N(alpha),["/ca"]=N(alpha)};
        var appearance=StreamObject(new Dict
        {
            ["/Type"]="/XObject",["/Subtype"]="/Form",["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array(),
            ["/Resources"]=new Dict{["/ExtGState"]=new Dict{["/Alpha"]=state}}
        },Encoding.ASCII.GetBytes(ops.ToString()));
        ArrayEntry(index,"/Annots",annotations).Add(Add(new Dict
        {
            ["/Type"]="/Annot",["/Subtype"]=subtype,["/F"]="4",["/P"]=page,["/Rect"]=box.Array(),
            ["/C"]=color,["/CA"]=N(alpha),["/QuadPoints"]=points,["/AP"]=new Dict{["/N"]=appearance}
        }));
    }

    private static double ReviewNumber(string? token) =>
        double.TryParse(token,NumberStyles.Float,CultureInfo.InvariantCulture,out double n) &&
        double.IsFinite(n) && Math.Abs(n)<=10000000 ? n : throw Invalid();

    private static PdfBox[] ReviewLines(string coords,PdfBox bounds)
    {
        var parts=coords.Split(',',4097);
        if (parts.Length%8!=0) throw Invalid();
        var result=new PdfBox[parts.Length/8];
        for (int i=0;i<parts.Length;i+=8)
        {
            double x=ReviewNumber(parts[i]),t=ReviewNumber(parts[i+1]),r=ReviewNumber(parts[i+2]),y=ReviewNumber(parts[i+5]);
            if (ReviewNumber(parts[i+3])!=t || ReviewNumber(parts[i+4])!=x ||
                ReviewNumber(parts[i+6])!=r || ReviewNumber(parts[i+7])!=y)
                throw new NotSupportedException("Expected horizontal rectangular quads.");
            if (x>=r || y>=t || x<bounds.X-.00001 || y<bounds.Y-.00001 ||
                r>bounds.X+bounds.Width+.00001 || t>bounds.Y+bounds.Height+.00001) throw Invalid();
            result[i/8]=new(x,y,r-x,t-y);
        }
        return result;
    }
}
