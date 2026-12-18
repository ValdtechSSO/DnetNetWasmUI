namespace Dnet.Docling;

internal sealed partial class PdfCff
{
    // Type 2 drawing operators (Adobe Technical Note 5177). A subroutine
    // shares operands, the current point and the hint count with its caller.
    private sealed class CharString(Index global, Index local, PdfTrueType.Budget budget, double[][]? regions, int initialVariation)
    {
        private readonly double[] stack = new double[regions == null ? 48 : 513];
        private int variation = initialVariation;
        private bool selected, blended;
        private readonly List<DocumentGlyph.Point> points = budget.BeginOutline();
        private int n, stems, work = 32768;
        private bool started, widthSeen = regions != null;
        private double x, y;

        public DocumentGlyph.Point[] Read(ReadOnlyMemory<byte> code)
        {
            if (!Run(code.Span, 0)) throw Invalid();
            Close();
            return points.ToArray();
        }

        private void Add(double px, double py, bool onCurve)
        {
            if (--budget.Points < 0 || points.Count >= 8192 || Math.Abs(px) > 1e7 || Math.Abs(py) > 1e7)
                throw Invalid();
            points.Add(new(px,py,onCurve,false));
        }

        private void Close()
        {
            if (started) points[^1] = points[^1] with { End = true };
            started = false;
        }

        private void Move(double dx, double dy)
        {
            Close();
            Add(x += dx, y += dy, true);
            started = true;
        }

        private void Line(double dx, double dy)
        {
            if (!started) throw Invalid();
            Add(x += dx, y += dy, true);
        }

        private void Curve(double dx1, double dy1, double dx2, double dy2, double dx3, double dy3)
        {
            if (!started) throw Invalid();
            double bx = x+dx1, by = y+dy1, cx = bx+dx2, cy = by+dy2;
            Cubic(x,y,bx,by,cx,cy,cx+dx3,cy+dy3,0);
            x = cx+dx3;
            y = cy+dy3;
        }

        // Match endpoints and midpoint. Subdivide until the cubic residual
        // is small enough to use the same quadratic rasterizer as TrueType.
        private void Cubic(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy, int depth)
        {
            if (depth < 6 && Math.Abs(dx-3*cx+3*bx-ax) + Math.Abs(dy-3*cy+3*by-ay) > 8)
            {
                double abx = (ax+bx)/2, aby = (ay+by)/2, cdx = (cx+dx)/2, cdy = (cy+dy)/2;
                double ex = (ax+2*bx+cx)/4, ey = (ay+2*by+cy)/4;
                double fx = (bx+2*cx+dx)/4, fy = (by+2*cy+dy)/4;
                double mx = (ex+fx)/2, my = (ey+fy)/2;
                Cubic(ax,ay,abx,aby,ex,ey,mx,my,depth+1);
                Cubic(mx,my,fx,fy,cdx,cdy,dx,dy,depth+1);
                return;
            }
            Add((3*(bx+cx)-ax-dx)/4,(3*(by+cy)-ay-dy)/4,false);
            Add(dx,dy,true);
        }

        private void Width(bool present)
        {
            if (!widthSeen && present)
            {
                if (n == 0) throw Invalid();
                Array.Copy(stack,1,stack,0,--n);
            }
            widthSeen = true;
        }

        private bool Run(ReadOnlySpan<byte> code, int depth)
        {
            if (depth > 10) throw Invalid();
            var a = stack;
            int pos = 0;
            while (pos < code.Length)
            {
                if (--work < 0 || --budget.CffWork < 0) throw Invalid();
                int op = Byte(code,ref pos);
                if (op == 28 || op >= 32)
                {
                    if (n >= a.Length) throw Invalid();
                    a[n++] = Number(op,code,ref pos);
                    continue;
                }
                if (op == 12) op = 1200 + Byte(code,ref pos);
                int i = 0;
                switch (op)
                {
                    case 10 or 29:
                        if (n < 1) throw Invalid();
                        Index subrs = op == 10 ? local : global;
                        int bias = subrs.Count < 1240 ? 107 : subrs.Count < 33900 ? 1131 : 32768;
                        int index = (int)a[--n] + bias;
                        if (Run(subrs[index].Span,depth+1)) return true;
                        continue;
                    case 15 when regions != null && !selected && !blended && n == 1:
                        if (a[0] != (int)a[0] || (uint)(int)a[0] >= regions.Length) throw Invalid();
                        selected = true;
                        variation = (int)a[0];
                        break;
                    case 16 when regions != null:
                        n = Blend(a,n,regions,variation);
                        blended = true;
                        continue;
                    case 11 when depth > 0 && regions == null: return false;
                    case 14 when regions == null:
                        Width(n == 1);
                        if (n != 0) throw Invalid(); // deprecated seac composition
                        return true;
                    case 1 or 3 or 18 or 23 or 19 or 20:
                        Width(n % 2 == 1);
                        if (n % 2 != 0 || (stems += n/2) > 96) throw Invalid();
                        if (op is 19 or 20) pos += (stems+7)/8;
                        break;
                    case 4 or 21 or 22:
                        int count = op == 21 ? 2 : 1;
                        Width(n > count);
                        if (n != count) throw Invalid();
                        Move(op == 4 ? 0 : a[0], op == 22 ? 0 : a[n-1]);
                        break;
                    case 5 when n >= 2 && n % 2 == 0:
                        for (; i < n; i += 2) Line(a[i],a[i+1]);
                        break;
                    case 6 or 7 when n > 0:
                        bool horizontal = op == 6;
                        for (; i < n; i++, horizontal = !horizontal)
                            Line(horizontal ? a[i] : 0, horizontal ? 0 : a[i]);
                        break;
                    case 8 or 24:
                        int end = op == 24 ? n-2 : n;
                        if (end < 6 || end%6 != 0) throw Invalid();
                        for (; i < end; i += 6) Curve(a[i],a[i+1],a[i+2],a[i+3],a[i+4],a[i+5]);
                        if (op == 24) Line(a[i],a[i+1]);
                        break;
                    case 25 when n >= 8 && n%2 == 0:
                        for (; i < n-6; i += 2) Line(a[i],a[i+1]);
                        Curve(a[i],a[i+1],a[i+2],a[i+3],a[i+4],a[i+5]);
                        break;
                    case 26 or 27 or 30 or 31 when n >= 4 && n%4 <= 1:
                        bool h = op is 27 or 31, alternate = op >= 30;
                        double first = !alternate && n%4 == 1 ? a[i++] : 0;
                        while (i+3 < n)
                        {
                            double last = n-i == 5 ? a[i+4] : 0;
                            bool endH = alternate ? !h : h;
                            Curve(h ? a[i] : first, h ? first : a[i], a[i+1], a[i+2],
                                endH ? a[i+3] : last, endH ? last : a[i+3]);
                            if (alternate) h = !h;
                            first = 0;
                            i += 4;
                        }
                        break;
                    case 1234 when n == 7:
                        Curve(a[0],0,a[1],a[2],a[3],0);
                        Curve(a[4],0,a[5],-a[2],a[6],0);
                        break;
                    case 1235 when n == 13:
                        Curve(a[0],a[1],a[2],a[3],a[4],a[5]);
                        Curve(a[6],a[7],a[8],a[9],a[10],a[11]);
                        break;
                    case 1236 when n == 9:
                        Curve(a[0],a[1],a[2],a[3],a[4],0);
                        Curve(a[5],0,a[6],a[7],a[8],-a[1]-a[3]-a[7]);
                        break;
                    case 1237 when n == 11:
                        double dx = a[0]+a[2]+a[4]+a[6]+a[8], dy = a[1]+a[3]+a[5]+a[7]+a[9];
                        bool wide = Math.Abs(dx) > Math.Abs(dy);
                        Curve(a[0],a[1],a[2],a[3],a[4],a[5]);
                        Curve(a[6],a[7],a[8],a[9],wide ? a[10] : -dx,wide ? -dy : a[10]);
                        break;
                    default: throw Invalid();
                }
                n = 0;
            }
            if (regions != null && pos == code.Length && (depth > 0 || n == 0)) return depth == 0;
            throw Invalid();
        }
    }
}
