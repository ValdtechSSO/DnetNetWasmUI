using System.IO.Compression;

namespace Dnet.Pdf;

/// <summary>A vertex in unrotated PDF page coordinates.</summary>
public readonly record struct PdfVertex(double X,double Y);

public sealed partial class PdfDocument
{
    /// <summary>Adds a continuous freehand stroke with round ends. Color is 0xRRGGBB.</summary>
    public void AddInk(int index,ReadOnlySpan<PdfVertex> stroke,int rgb,double width=2) =>
        DrawAnnotation(index,stroke,"/Ink",rgb,width);

    /// <summary>Adds a closed polygon outline using the supplied vertices in perimeter order.</summary>
    public void AddPolygon(int index,ReadOnlySpan<PdfVertex> vertices,int rgb,double width=2) =>
        DrawAnnotation(index,vertices,"/Polygon",rgb,width);

    /// <summary>Highlights a convex quadrilateral. Supply the four corners in perimeter order,
    /// starting at the upper left and proceeding along the upper edge of the text.</summary>
    public void AddQuadHighlight(int index,ReadOnlySpan<PdfVertex> corners,int rgb)
    {
        if (corners.Length!=4) throw new ArgumentException("Expected four corners.",nameof(corners));
        for (int i=0;i<4;i++)
        {
            var a=corners[i];
            var b=corners[(i+1)%4];
            var c=corners[(i+2)%4];
            if (!((b.X-a.X)*(c.Y-b.Y)-(b.Y-a.Y)*(c.X-b.X)<-0.000001))
                throw new ArgumentException("Expected a clockwise convex quad.",nameof(corners));
        }
        DrawAnnotation(index,corners,"/Highlight",rgb,0);
    }

    private void DrawAnnotation(int index,ReadOnlySpan<PdfVertex> points,string kind,int rgb,double width)
    {
        Writable();
        _=pages[index];
        bool highlight=kind=="/Highlight";
        if (!highlight && !(width>=.01 && width<=256)) throw new ArgumentOutOfRangeException(nameof(width));
        if ((uint)rgb>0xffffff) throw new ArgumentOutOfRangeException(nameof(rgb));
        if (points.Length<(kind=="/Polygon" ? 3 : 2) || points.Length>16384)
            throw new ArgumentOutOfRangeException(nameof(points));
        double left=points[0].X,right=left,top=points[0].Y,bottom=top;
        var coords=new List<object>(2*points.Length);
        foreach (var p in points)
        {
            coords.Add(N(p.X));
            coords.Add(N(p.Y));
            left=Math.Min(left,p.X);
            bottom=Math.Min(bottom,p.Y);
            top=Math.Max(top,p.Y);
            right=Math.Max(right,p.X);
        }
        if (right==left && top==bottom) throw new ArgumentException("Empty stroke.",nameof(points));
        var box=new PdfBox(left-width/2,bottom-width/2,right-left+width,top-bottom+width);
        var color=new List<object>{N((rgb>>16)/255d),N((rgb>>8&255)/255d),N((rgb&255)/255d)};
        var note=new Dict { ["/Subtype"]=kind,["/C"]=color };
        var resources=new Dict();
        var ops=new StringBuilder(string.Join(" ",color));
        if (highlight)
        {
            note["/QuadPoints"]=new List<object>{coords[0],coords[1],coords[2],coords[3],coords[6],coords[7],coords[4],coords[5]};
            note["/CA"]="0.35";
            resources["/ExtGState"]=new Dict{["/Fade"]=new Dict{["/ca"]="0.35"}};
            ops.Append(" rg /Fade gs\n");
        }
        else
        {
            if (kind=="/Ink") note["/InkList"]=new List<object>{coords};
            else note["/Vertices"]=coords;
            note["/BS"]=new Dict{["/S"]="/S",["/W"]=N(width)};
            ops.Append($" RG {N(width)} w 1 J 1 j\n");
        }
        for (int i=0;i<points.Length;i++)
            ops.Append($"{N(points[i].X-box.X)} {N(points[i].Y-box.Y)} ").Append(i==0 ? "m\n" : "l\n");
        ops.Append(highlight ? "h f" : kind=="/Ink" ? "S" : "h S");
        AddDrawing(index,box,note,resources,ops.ToString());
    }

    /// <summary>Embeds a custom stamp with its own RGB8 image and printable normal appearance.</summary>
    public void AddImageStamp(int index,PdfBox box,int width,int height,ReadOnlySpan<byte> rgb,string caption)
    {
        Writable();
        _=pages[index];
        _=box.Array();
        ArgumentException.ThrowIfNullOrWhiteSpace(caption);
        var note=new Dict { ["/Subtype"]="/Stamp",["/Name"]="/DnetImage",["/Contents"]=Text(caption) };
        if (width<1 || height<1 || (long)width*height>4194304 || rgb.Length!=width*height*3)
            throw new ArgumentException("Expected tightly packed RGB8 pixels.",nameof(rgb));
        using var buffer=new MemoryStream();
        using (var z=new ZLibStream(buffer,CompressionLevel.Optimal,true)) z.Write(rgb);
        var image=StreamObject(new Dict{["/Type"]="/XObject",["/Subtype"]="/Image",["/Width"]=I(width),
            ["/Height"]=I(height),["/BitsPerComponent"]="8",["/ColorSpace"]="/DeviceRGB",["/Filter"]="/FlateDecode"},
            buffer.ToArray());
        AddDrawing(index,box,note,new Dict{["/XObject"]=new Dict{["/Stamp"]=image}},
            $"{N(box.Width)} 0 0 {N(box.Height)} 0 0 cm /Stamp Do");
    }

    private void AddDrawing(int index,PdfBox box,Dict annotation,Dict resources,string operators)
    {
        annotation["/Type"]="/Annot";
        annotation["/P"]=pages[index];
        annotation["/F"]="4";
        annotation["/Rect"]=box.Array();
        var appearance=StreamObject(new Dict{["/Type"]="/XObject",["/Subtype"]="/Form",
            ["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array(),["/Resources"]=resources},
            Encoding.ASCII.GetBytes(operators));
        annotation["/AP"]=new Dict{["/N"]=appearance};
        ArrayEntry(index,"/Annots",annotations).Add(Add(annotation));
    }
}
