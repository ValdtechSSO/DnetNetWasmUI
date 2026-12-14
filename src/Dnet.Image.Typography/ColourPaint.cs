using System.Numerics;

namespace Dnet.Image.Typography;

internal sealed partial class TrueType
{
    private Table colourBases, colourLayers;
    internal bool HasPaintGraphs => colourBases.Length != 0;
    internal sealed record InkLayer(int Glyph, Matrix3x2 Transform, Rgba? Tint, float Opacity,
        Func<float,float,Rgba,Rgba>? Sample);

    private Table RootPaint(int glyph)
    {
        if (colourBases.Length == 0) return default;
        int lo = 0, hi = colourBases.U32(0);
        if (hi > glyphCount || hi > (colourBases.Length-4)/6) throw Invalid();
        while (lo < hi)
        {
            int m = (lo+hi)/2, p = 4+6*m, id = colourBases.U16(p);
            if (id == glyph) return Tail(colourBases,colourBases.U32(p+2));
            if (id < glyph) lo = m+1;
            else hi = m;
        }
        return default;
    }

    // Flatten only source-over paint groups. Other operators require isolated surfaces.
    internal InkLayer[]? PaintGraph(int glyph)
    {
        var root = RootPaint(glyph);
        if (root.Length == 0) return null;
        var result = new List<InkLayer>();
        int budget = 1024;
        void Visit(Table t, int id, Matrix3x2 shape, Matrix3x2 map, int depth)
        {
            if (--budget < 0 || depth > 32 || result.Count >= 256) throw Invalid();
            int type = t.U8(0);
            Table Child(int p) => Tail(t,U24(t,p));
            void Next(Matrix3x2 change) => Visit(Child(1),id,shape,change*map,depth+1);
            float Fraction(int p) => t.S16(p)/16384f;
            switch (type)
            {
                case 1:
                    int start = t.U32(2), n = t.U8(1), total = colourLayers.U32(0);
                    if (total > (colourLayers.Length-4)/4 || start > total-n) throw Invalid();
                    for (int i = 0; i < n; i++)
                        Visit(Tail(colourLayers,colourLayers.U32(4+4*(start+i))),id,shape,map,depth+1);
                    break;
                case 2 when id >= 0:
                    result.Add(new(id,shape,Palette(t.U16(1)),Math.Clamp(Fraction(3),0,1),null));
                    break;
                case 4 or 6 or 8 when id >= 0:
                    result.Add(new(id,shape,null,1,ColourRamp(t,Child(1),map)));
                    break;
                case 10 when id < 0:
                    Visit(Child(1),CheckedGlyph(t.U16(4)),map,map,depth+1);
                    break;
                case 11 when id < 0:
                    Visit(RootPaint(t.U16(1)),id,shape,map,depth+1);
                    break;
                case 12:
                    var affine = Child(4);
                    float Fixed(int p) => affine.S16(p)+affine.U16(p+2)/65536f;
                    Next(new(Fixed(0),Fixed(4),Fixed(8),Fixed(12),Fixed(16),Fixed(20)));
                    break;
                case 14: Next(Matrix3x2.CreateTranslation(t.S16(4),t.S16(6))); break;
                case 16 or 18 or 20 or 22:
                    bool uniform = type >= 20;
                    int c = uniform ? 6 : 8;
                    Next(Matrix3x2.CreateScale(Fraction(4),uniform ? Fraction(4) : Fraction(6),
                        type is 18 or 22 ? new Vector2(t.S16(c),t.S16(c+2)) : default));
                    break;
                case 24 or 26:
                    Next(Matrix3x2.CreateRotation(MathF.PI*Fraction(4),
                        type == 26 ? new Vector2(t.S16(6),t.S16(8)) : default));
                    break;
                case 32 when t.U8(4) == 3:
                    Visit(Child(5),id,shape,map,depth+1);
                    Visit(Child(1),id,shape,map,depth+1);
                    break;
                default: throw new NotSupportedException("Unsupported COLR paint or clip structure.");
            }
        }
        Visit(root,-1,Matrix3x2.Identity,Matrix3x2.Identity,0);
        return result.ToArray();
    }

    private Func<float,float,Rgba,Rgba> ColourRamp(Table t, Table line, Matrix3x2 map)
    {
        int extend = line.U8(0), n = line.U16(1), kind = t.U8(0);
        if (n is < 1 or > 256 || extend > 2 || !Matrix3x2.Invert(map,out var inverse)) throw Invalid();
        var stops = new (float Position,Rgba? Colour,float Alpha)[n];
        for (int i = 0; i < n; i++)
        {
            int k = 3+6*i;
            stops[i] = (line.S16(k)/16384f,Palette(line.U16(k+2)),Math.Clamp(line.S16(k+4)/16384f,0,1));
            if (i > 0 && stops[i].Position < stops[i-1].Position) throw Invalid();
        }
        float x = t.S16(4), y = t.S16(6), u = t.S16(8), v = t.S16(10);
        float a = 0, b = 0;
        if (kind == 4)
        {
            float dx = t.S16(12)-x, dy = t.S16(14)-y;
            float area = (u-x)*dy-(v-y)*dx;
            if (area == 0) throw Invalid();
            a = dy/area;
            b = -dx/area;
        }
        if (kind == 6)
        {
            if (x != t.S16(10) || y != t.S16(12)) throw new NotSupportedException("Expected concentric COLR circles.");
            a = t.U16(8);
            b = t.U16(14)-a;
            if (b == 0) throw Invalid();
        }
        if (kind == 8)
        {
            a = 1+u/16384f;
            b = (v-u)/16384f;
            if (b == 0) throw Invalid();
        }
        return (px,py,foreground) =>
        {
            var point = Vector2.Transform(new(px,py),inverse);
            float sx = point.X-x, sy = point.Y-y;
            float q = kind switch
            {
                4 => a*sx+b*sy,
                6 => (MathF.Sqrt(sx*sx+sy*sy)-a)/b,
                _ => ((MathF.Atan2(sy,sx)/MathF.PI+2)%2-a)/b
            };
            float first = stops[0].Position, range = stops[^1].Position-first;
            if (extend != 0 && range > 0)
            {
                float f = (q-first)/range;
                float r = f-MathF.Floor(f);
                if (extend == 2 && MathF.Abs(MathF.Floor(f)%2) == 1) r = 1-r;
                q = first+range*r;
            }
            int next = 0;
            while (next < n && stops[next].Position <= q) next++;
            var left = stops[Math.Max(0,next-1)];
            var right = stops[Math.Min(n-1,next)];
            float amount = left.Position == right.Position ? 0 : (q-left.Position)/(right.Position-left.Position);
            var l = left.Colour ?? foreground;
            var rgt = right.Colour ?? foreground;
            float la = l.Alpha*left.Alpha*(1-amount), ra = rgt.Alpha*right.Alpha*amount;
            float alpha = la+ra;
            if (alpha <= 0) return default;
            byte Mix(byte p, byte s) => (byte)MathF.Round((p*la+s*ra)/alpha);
            return new Rgba(Mix(l.Red,rgt.Red),Mix(l.Green,rgt.Green),Mix(l.Blue,rgt.Blue),(byte)MathF.Round(alpha));
        };
    }
}
