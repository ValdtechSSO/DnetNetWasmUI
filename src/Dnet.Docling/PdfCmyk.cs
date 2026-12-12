using System.Buffers.Binary;

namespace Dnet.Docling;

internal sealed partial class PdfColorSpace
{
    private readonly Printer? printer, relative, saturation;
    private readonly (double X,double Y,double Z) media = (1,1,1);

    private PdfColorSpace(ReadOnlySpan<byte> data, bool xyz) : this(4)
    {
        var perceptual = Tag(data,"A2B0"u8);
        printer = new(perceptual,xyz);
        relative = Alternative(Tag(data,"A2B1"u8,true),perceptual,xyz);
        saturation = Alternative(Tag(data,"A2B2"u8,true),perceptual,xyz);
        var white = Tag(data,"wtpt"u8,true);
        if (white.Length >= 20 && white.StartsWith("XYZ "u8))
        {
            double x = Fixed(white,8), y = Fixed(white,12), z = Fixed(white,16);
            if (x > 0 && y > 0 && z > 0) media = (x/.9642,y,z/.8249);
        }

        // ICC tags can share one CLUT. Missing or damaged optional transforms
        // fall back to A2B0 without discarding the other usable intents.
        static Printer? Alternative(ReadOnlySpan<byte> tag, ReadOnlySpan<byte> primary, bool xyz)
        {
            if (tag.IsEmpty || tag == primary) return null;
            try { return new(tag,xyz); }
            catch (InvalidDataException) { return null; }
        }
    }

    // Device-to-PCS A2B transforms. Input tables map the four inks onto a
    // possibly nonuniform grid, with black varying fastest. Output is Lab or XYZ.
    private sealed class Printer
    {
        private readonly record struct Coordinate(int Offset, double Fraction);
        private readonly Coordinate[] axes = new Coordinate[4*256];
        private readonly int[] stride = new int[4];
        private readonly byte[] grid;
        private readonly int precision;
        private readonly bool xyz, legacyLab;
        private readonly double[][] output;
        private readonly double[][]? middle;
        private readonly double[]? matrix;

        internal Printer(ReadOnlySpan<byte> tag, bool xyz)
        {
            this.xyz = xyz;
            if (tag.Length < 32 || tag[8] != 4 || tag[9] != 3) throw Invalid();
            ReadOnlySpan<byte> cells;
            Span<int> dims = stackalloc int[4];
            double[][] input;
            if (tag.StartsWith("mAB "u8))
            {
                int b = Offset(tag,12), m = Offset(tag,20), mat = Offset(tag,16);
                int clut = Offset(tag,24), a = Offset(tag,28);
                if (b == 0 || a == 0 || clut == 0 || clut > tag.Length-20 || (m == 0) != (mat == 0)) throw Invalid();
                for (int i = 0; i < 4; i++) dims[i] = tag[clut+i];
                precision = tag[clut+16];
                if (precision is not (1 or 2)) throw Invalid();
                int size = GridSize(dims,precision);
                if (size > tag.Length-clut-20) throw Invalid();
                cells = tag.Slice(clut+20,size);
                input = Curves(tag,a,4,256);
                output = Curves(tag,b,3,1025);
                if (mat != 0)
                {
                    if (mat > tag.Length-48) throw Invalid();
                    middle = Curves(tag,m,3,1025);
                    matrix = new double[12];
                    for (int i = 0; i < 12; i++) matrix[i] = Fixed(tag,mat+4*i);
                }
            }
            else
            {
                bool wide = tag.StartsWith("mft2"u8);
                if (tag.Length < 52 || !wide && !tag.StartsWith("mft1"u8)) throw Invalid();
                legacyLab = wide;
                precision = wide ? 2 : 1;
                dims.Fill(tag[10]);
                int n = wide ? U16(tag,48) : 256, p = wide ? U16(tag,50) : 256;
                if (n is < 2 or > 4096 || p is < 2 or > 4096) throw Invalid();
                int first = wide ? 52 : 48;
                int clut = first+4*n*precision;
                int size = GridSize(dims,precision);
                if (size > tag.Length-clut-3*p*precision) throw Invalid();
                input = Tables(tag[first..],4,n,precision);
                cells = tag.Slice(clut,size);
                output = Tables(tag[(clut+size)..],3,p,precision);
            }
            grid = cells.ToArray();
            int step = 3*precision;
            for (int channel = 3; channel >= 0; channel--)
            {
                stride[channel] = step;
                step *= dims[channel];
                for (int v = 0; v < 256; v++)
                {
                    double pos = Lookup(input[channel],v/255d)*(dims[channel]-1);
                    int low = Math.Min((int)pos,dims[channel]-2);
                    axes[channel*256+v] = new(stride[channel]*low,pos-low);
                }
            }
        }

        private static int Offset(ReadOnlySpan<byte> tag, int at)
        {
            int value = Int(tag,at);
            if (value != 0 && (value < 32 || value >= tag.Length || value%4 != 0)) throw Invalid();
            return value;
        }

        private static int GridSize(ReadOnlySpan<int> dims, int bytes)
        {
            long length = 3*bytes;
            foreach (int d in dims)
            {
                if (d < 2 || (length *= d) > 4*1024*1024) throw Invalid();
            }
            return (int)length;
        }

        private static int U16(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt16BigEndian(data[at..]);

        private static double[][] Tables(ReadOnlySpan<byte> data, int channels, int count, int size)
        {
            var result = new double[channels][];
            for (int i = 0, at = 0; i < channels; i++)
            {
                var curve = result[i] = new double[count];
                for (int j = 0; j < count; j++, at += size)
                    curve[j] = size == 1 ? data[at]/255d : U16(data,at)/65535d;
            }
            return result;
        }

        private static double[][] Curves(ReadOnlySpan<byte> data, int at, int channels, int samples)
        {
            var result = new double[channels][];
            for (int i = 0; i < channels; i++)
            {
                if (at > data.Length-12) throw Invalid();
                var curve = data[at..];
                int size;
                if (curve.StartsWith("curv"u8))
                {
                    int entries = Int(curve,8);
                    if (entries < 0 || entries > (curve.Length-12)/2) throw Invalid();
                    size = 12+entries*2;
                }
                else if (curve.StartsWith("para"u8))
                    size = U16(curve,8) switch { 0 => 16, 1 => 24, 2 => 28, 3 => 32, 4 => 40, _ => throw Invalid() };
                else throw Invalid();
                if (size > curve.Length) throw Invalid();
                var table = result[i] = new double[samples];
                for (int j = 0; j < samples; j++)
                {
                    double v = Evaluate(curve[..size],j/(double)(samples-1));
                    if (!double.IsFinite(v)) throw Invalid();
                    table[j] = Math.Clamp(v,0,1);
                }
                at += (size+3) & ~3;
            }
            return result;
        }

        private static double Lookup(double[] curve, double x)
        {
            double pos = Math.Clamp(x,0,1)*(curve.Length-1);
            int i = Math.Min((int)pos,curve.Length-2);
            return curve[i]+(curve[i+1]-curve[i])*(pos-i);
        }

        internal int Pack(int c, int m, int y, int k, (double X,double Y,double Z) scale)
        {
            var u = axes[c];
            var v = axes[256+m];
            var w = axes[512+y];
            var t = axes[768+k];
            int origin = u.Offset+v.Offset+w.Offset+t.Offset;
            double a = 0, b = 0, d = 0;
            // Multilinear interpolation of the 16 corners in source space.
            for (int i = 0; i < 16; i++)
            {
                double weight = ((i&8) == 0 ? 1-u.Fraction : u.Fraction) * ((i&4) == 0 ? 1-v.Fraction : v.Fraction)
                    * ((i&2) == 0 ? 1-w.Fraction : w.Fraction) * ((i&1) == 0 ? 1-t.Fraction : t.Fraction);
                if (weight == 0) continue;
                int at = origin + ((i&8) == 0 ? 0 : stride[0]) + ((i&4) == 0 ? 0 : stride[1])
                    + ((i&2) == 0 ? 0 : stride[2]) + ((i&1) == 0 ? 0 : stride[3]);
                if (precision == 1)
                {
                    weight /= 255;
                    a += grid[at]*weight;
                    b += grid[at+1]*weight;
                    d += grid[at+2]*weight;
                }
                else
                {
                    weight /= 65535;
                    a += U16(grid,at)*weight;
                    b += U16(grid,at+2)*weight;
                    d += U16(grid,at+4)*weight;
                }
            }
            if (matrix != null && middle != null)
            {
                double p = Lookup(middle[0],a), q = Lookup(middle[1],b), r = Lookup(middle[2],d);
                a = p*matrix[0]+q*matrix[1]+r*matrix[2]+matrix[9];
                b = p*matrix[3]+q*matrix[4]+r*matrix[5]+matrix[10];
                d = p*matrix[6]+q*matrix[7]+r*matrix[8]+matrix[11];
            }
            a = Lookup(output[0],a);
            b = Lookup(output[1],b);
            d = Lookup(output[2],d);
            if (xyz)
            {
                const double factor = 65535d/32768;
                a *= factor;
                b *= factor;
                d *= factor;
            }
            else
            {
                double norm = legacyLab ? 65535d/65280 : 1;
                double fy = (100*a*norm+16)/116;
                a = .9642*Lab(fy+(255*b*norm-128)/500);
                b = Lab(fy);
                d = .8249*Lab(fy-(255*d*norm-128)/200);
            }
            var rgb = FromXyz(a*scale.X,b*scale.Y,d*scale.Z);
            return (Encode(rgb.R)<<16) | (Encode(rgb.G)<<8) | Encode(rgb.B);

            static double Lab(double f) => f > 6d/29 ? f*f*f : (116*f-16)*(27d/24389);
        }
    }
}
