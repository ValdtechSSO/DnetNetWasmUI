using System.Buffers.Binary;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal sealed partial class RecoveredText
    {
        private List<object> GradientMatrix(PdfGradient gradient)
        {
            var m=gradient.Inverse;
            double det=m.A*m.D-m.B*m.C;
            if (det==0) throw Invalid();
            return [N(m.D/det),N(m.B/det),N(-m.C/det),N(-m.A/det),
                N((m.C*m.F-m.D*m.E)/det),N(height-(m.B*m.E-m.A*m.F)/det)];
        }

        private Reference Pattern(PdfGradient gradient)
        {
            var matrix=GradientMatrix(gradient);
            var caller=(page,height,ops,scope);
            ops=new StringBuilder();
            scope=new Dict();
            double x,y;
            List<object> bounds;
            if (gradient.Tile is { } tile)
            {
                var cell=tile.Geometry;
                x=cell.X;
                y=cell.Y;
                bounds=[N(cell.Left),N(cell.Bottom),N(cell.Right),N(cell.Top)];
                // The tile interpreter stores paths relative to its own zero-height origin.
                page=new DocumentPage(1,x,y){Clips=tile.Clips};
                height=0;
                var marks=tile.Shapes.Select(s=>new Mark(s.Paint?.Order ?? 0,Shape:s)).ToArray();
                if ((budget-=marks.Length)<0) throw Invalid();
                int at=0;
                while (at<marks.Length)
                {
                    var shape=marks[at++].Shape!;
                    if (shape.HasGradient) throw Invalid();
                    ops.Append("q\n");
                    State(shape.Paint);
                    if (shape.Filled) Fill(shape);
                    else Stroke(marks,ref at);
                    ops.Append("Q\n");
                }
            }
            else
            {
                var surface=gradient.Surface ?? throw Invalid();
                if ((budget-=surface.Count)<0) throw Invalid();
                (x,y)=surface.Step;
                bounds=["0","0",N(x),N(y)];
                foreach (var (a,b,_) in surface.Pieces)
                    if (b.X>a.X && b.Y>a.Y)
                        ops.Append($"{Color(a.Color)} rg {N(a.X)} {N(a.Y)} {N(b.X-a.X)} {N(b.Y-a.Y)} re f\n");
            }
            var pattern=doc.StreamObject(new Dict{["/Type"]="/Pattern",["/PatternType"]="1",
                ["/PaintType"]="1",["/TilingType"]="1",["/XStep"]=N(x),["/YStep"]=N(y),
                ["/Matrix"]=matrix,["/Resources"]=scope,["/BBox"]=bounds},Encoding.ASCII.GetBytes(ops.ToString()));
            (page,height,ops,scope)=caller;
            return pattern;
        }

        // Re-emit the reader's tessellation as independent Gouraud triangles. Bound each stream
        // to the reader's 64 KiB limit and use the same quantization across chunk boundaries.
        private void Mesh(PdfSurface mesh)
        {
            if ((budget-=mesh.Count)<0 || mesh.Count==0) throw Invalid();
            double left=double.PositiveInfinity,bottom=left,right=double.NegativeInfinity,top=right;
            void Include(PdfSurface.Vertex v)
            {
                left=Math.Min(left,v.X);
                right=Math.Max(right,v.X);
                bottom=Math.Min(bottom,v.Y);
                top=Math.Max(top,v.Y);
            }
            foreach (var (a,b,c) in mesh.Pieces) { Include(a); Include(b); Include(c); }
            if (!(left<right && bottom<top)) return;
            foreach (var batch in mesh.Pieces.Chunk(2730))
            {
                var data=new byte[24*batch.Length];
                int at=0;
                void Vertex(PdfSurface.Vertex v)
                {
                    data[at++]=0;
                    BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(at),(ushort)Math.Round((v.X-left)/(right-left)*65535));
                    BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(at+2),(ushort)Math.Round((v.Y-bottom)/(top-bottom)*65535));
                    at+=4;
                    data[at++]=(byte)(v.Color>>16);
                    data[at++]=(byte)(v.Color>>8);
                    data[at++]=(byte)v.Color;
                }
                foreach (var (a,b,c) in batch) { Vertex(a); Vertex(b); Vertex(c); }
                var stream=doc.StreamObject(new Dict{["/ShadingType"]="4",["/ColorSpace"]="/DeviceRGB",
                    ["/BitsPerFlag"]="8",["/BitsPerCoordinate"]="16",["/BitsPerComponent"]="8",
                    ["/Decode"]=new List<object>{N(left),N(right),N(bottom),N(top),"0","1","0","1","0","1"}},data);
                ops.Append(Bind("/Shading",stream)).Append(" sh\n");
            }
        }
    }
}
