using static Dnet.Docling.PdfSyntax;
using Vertex = Dnet.Docling.PdfSurface.Vertex;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private int meshBudget = 65536;

    private PdfGradient? Mesh(Dict dict,PdfMatrix inverse,PdfColorSpace space,PdfIntent intent)
    {
        int Bits(string key) => int.TryParse(Resolve(dict.Get(key)) as string,out int value) ? value : 0;
        int flag = Bits("/BitsPerFlag"), coord = Bits("/BitsPerCoordinate"), component = Bits("/BitsPerComponent");
        if (dict.Offset == 0 || dict.ContainsKey("/Function") || flag is not (2 or 4 or 8) ||
            coord is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32) || component is not (1 or 2 or 4 or 8 or 12 or 16) ||
            space.Components is < 1 or > 4 || Resolve(dict.Get("/Decode")) is not List<object> ranges ||
            ranges.Count != 4+2*space.Components || meshBudget <= 0) return null;
        var bytes = StreamData(dict);
        if (bytes.Length is 0 or > 65536) return null;
        var limits = ranges.Select(n => PdfText.Number(Resolve(n) as string)).ToArray();
        if (limits.Any(n => Math.Abs(n) > 1e12)) return null;
        var input = new MeshData(bytes,flag,coord,component,limits,space,intent);
        var mesh = new PdfSurface(0,0);
        bool valid = dict.Get("/ShadingType") is "4"
            ? input.Triangles(mesh) : input.Patches(mesh,dict.Get("/ShadingType") is "7");
        meshBudget -= mesh.Count;
        if (!valid || meshBudget < 0 || !mesh.Index()) return null;
        return new(inverse,[0,0],false,false,[]) { Surface = mesh };
    }

    private sealed class MeshData(ReadOnlyMemory<byte> data,int flagBits,int coordBits,int colorBits,
        double[] limits,PdfColorSpace space,PdfIntent intent)
    {
        private int bit;
        private int Left => data.Length*8-bit;
        private void Align() => bit = (bit+7)&~7;

        private uint Read(int bits)
        {
            uint result = 0;
            while (bits-- > 0)
            {
                result = (result<<1)|((uint)(data.Span[bit/8]>>(7-bit%8))&1);
                bit++;
            }
            return result;
        }

        private double Decode(int i,int bits) =>
            limits[i]+(limits[i+1]-limits[i])*Read(bits)/((1L<<bits)-1);

        private int Channel(int i) => i >= space.Components ? 0 :
            (int)Math.Round(Math.Clamp(Decode(4+i*2,colorBits),0,1)*255);

        private int Color() => space.Pack(Channel(0),Channel(1),Channel(2),Channel(3),intent);

        private Vertex Point()
        {
            var result = new Vertex(Decode(0,coordBits),Decode(2,coordBits),Color());
            Align();
            return result;
        }

        internal bool Triangles(PdfSurface mesh)
        {
            int stride = (flagBits+2*coordBits+space.Components*colorBits+7)&~7;
            Vertex a = default, b = default, c = default;
            while (Left > 0)
            {
                if (Left < stride || mesh.Count >= 2048) return false;
                int flag = (int)Read(flagBits)&3;
                if (flag == 0)
                {
                    if (Left < 3*stride-flagBits) return false;
                    a = Point();
                    Read(flagBits);
                    b = Point();
                    Read(flagBits);
                }
                else
                {
                    if (mesh.Count == 0 || flag == 3) return false;
                    if (flag == 1) a = b;
                    b = c;
                }
                c = Point();
                mesh.Add(a,b,c);
            }
            return mesh.Count != 0;
        }

        internal bool Patches(PdfSurface mesh,bool tensor)
        {
            int n = tensor ? 16 : 12;
            var points = new (double X,double Y)[n];
            var colors = new int[4];
            while (Left > 0)
            {
                if (mesh.Count >= 2048) return false;
                int flag = (int)Read(flagBits)&3;
                int shared = flag == 0 ? 0 : 4;
                if (Left < (n-shared)*2*coordBits+(4-shared/2)*space.Components*colorBits) return false;
                if (flag != 0)
                {
                    if (mesh.Count == 0) return false;
                    // The last edge wraps back to the original first control and colour.
                    var end = points[(flag*3+3)%12];
                    Array.Copy(points,flag*3,points,0,3);
                    points[3] = end;
                    (colors[0],colors[1]) = (colors[flag],colors[(flag+1)%4]);
                }
                for (int i = shared; i < n; i++) points[i] = (Decode(0,coordBits),Decode(2,coordBits));
                for (int i = shared/2; i < 4; i++) colors[i] = Color();
                Align();
                Tessellate(mesh,points,colors,tensor);
            }
            return mesh.Count != 0;
        }

        private static double Cubic(double a,double b,double c,double d,double t)
        {
            double r = 1-t;
            return r*r*r*a+3*r*r*t*b+3*r*t*t*c+t*t*t*d;
        }

        private static double Blend(double a,double b,double c,double d,double u,double v) =>
            (1-u)*((1-v)*a+v*b)+u*((1-v)*d+v*c);

        // PDF numbers the twelve outer controls around the boundary, starting at
        // the lower left and moving up, then gives the four interior controls for type 7.
        private static double Coordinate(ReadOnlySpan<double> p,double u,double v,bool tensor)
        {
            double bottom = Cubic(p[0],p[11],p[10],p[9],u);
            double top = Cubic(p[3],p[4],p[5],p[6],u);
            if (tensor)
                return Cubic(bottom,Cubic(p[1],p[12],p[15],p[8],u),Cubic(p[2],p[13],p[14],p[7],u),top,v);
            double left = Cubic(p[0],p[1],p[2],p[3],v);
            double right = Cubic(p[9],p[8],p[7],p[6],v);
            return (1-v)*bottom+v*top+(1-u)*left+u*right-Blend(p[0],p[3],p[6],p[9],u,v);
        }

        private static void Tessellate(PdfSurface mesh,(double X,double Y)[] points,int[] colors,bool tensor)
        {
            const int divisions = 8;
            Span<double> px = stackalloc double[16], py = stackalloc double[16];
            for (int i = 0; i < points.Length; i++) (px[i],py[i]) = points[i];
            Span<Vertex> row = stackalloc Vertex[divisions+1];
            for (int j = 0; j <= divisions; j++)
            {
                Vertex previous = default;
                for (int i = 0; i <= divisions; i++)
                {
                    double u = (double)i/divisions, v = (double)j/divisions;
                    int Mix(int shift) => (int)Math.Round(Blend((colors[0]>>shift)&255,(colors[1]>>shift)&255,
                        (colors[2]>>shift)&255,(colors[3]>>shift)&255,u,v));
                    var point = new Vertex(Coordinate(px,u,v,tensor),Coordinate(py,u,v,tensor),
                        (Mix(16)<<16)|(Mix(8)<<8)|Mix(0));
                    if (j != 0 && i != 0)
                    {
                        mesh.Add(previous,row[i],row[i-1]);
                        mesh.Add(row[i],row[i-1],point);
                    }
                    if (j != 0) previous = row[i];
                    row[i] = point;
                }
            }
        }
    }
}
