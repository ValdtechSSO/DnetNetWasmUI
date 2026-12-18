using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Dnet.Docling;

namespace Dnet.Docling;

// Scan convert unhinted outlines using nonzero winding. Each subscan integrates
// horizontal coverage analytically. Scratch storage is reused across the page.
internal sealed class OutlineRaster(int width, int height, double scale, Action<int> spend, Action<int,int,int> blend,
    int originX, int originY, int quality, OutlineRaster.Workspace? workspace=null)
{
    internal readonly record struct Point(double X, double Y);

    // One workspace per page and raster role. Only sequential equal-width
    // bands can share these arrays. Each fill clears the coverage it touched.
    internal sealed class Workspace(int width)
    {
        internal readonly List<(Point From,Point To)> Edges=[];
        internal readonly List<(double X,int Sign)> Crossings=[];
        internal readonly List<(Point From,Point To)> Active=[];
        internal readonly double[] Coverage=new double[width];
        internal readonly ulong[] ScanEdges=new ulong[256];
    }

    private Action<double,double,double,double>? traceLine;
    private readonly List<(Point From, Point To)> edges = workspace?.Edges ?? [];
    private readonly List<(double X, int Sign)> crossings = workspace?.Crossings ?? [];
    private readonly List<(Point From,Point To)> active = workspace?.Active ?? [];
    private readonly double[] coverage = workspace?.Coverage ?? new double[width];
    private double minY, maxY;
    private readonly ulong[] scanEdges=workspace?.ScanEdges ?? new ulong[256];

    public void Draw(DocumentGlyph glyph)
    {
        // The hull of a quadratic outline contains every point of the curve.
        // Skip contours wholly above or below a band before subdividing them.
        if (glyph.PointCount>0)
        {
            double first=glyph.GetPoint(0).Y*scale-originY;
            if (first<0 || first>height)
            {
                int point=1;
                for (;point<glyph.PointCount;point++)
                {
                    double y=glyph.GetPoint(point).Y*scale-originY;
                    if (!(first<0 ? y<0 : y>height)) break;
                }
                if (point==glyph.PointCount) { spend(point); return; }
            }
        }
        for (int i = 0; i < glyph.LayerCount; i++)
        {
            var layer = glyph.GetLayer(i);
            Reset();
            spend(layer.PointCount);
            layer.Trace(traceLine ??= TraceLine,1/(2*quality*scale));
            Fill(layer.Rgb,layer.EvenOdd,samples:quality);
        }
    }

    private void TraceLine(double x1, double y1, double x2, double y2)
    {
        spend(1);
        Line(Pixel(x1,y1,scale),Pixel(x2,y2,scale));
    }

    public void Draw(DocumentPath path, int rgb, int offsetX = 0, int offsetY = 0)
    {
        Reset();
        spend(path.Segments.Count);
        foreach (var (x1,y1,x2,y2) in path.Segments)
        {
            var a = Pixel(x1, y1, scale);
            var b = Pixel(x2, y2, scale);
            Line(new(a.X-offsetX, a.Y-offsetY), new(b.X-offsetX, b.Y-offsetY));
        }
        Fill(rgb, path.EvenOdd, samples:quality/2);
    }

    internal void BeginStroke() => Reset();

    internal void StrokeEdge(double x1,double y1,double x2,double y2)
    {
        if (edges.Count >= 500000) throw new InvalidOperationException("Stroke geometry limit.");
        TraceLine(x1,y1,x2,y2);
    }

    internal void EndStroke(int rgb) => Fill(rgb,samples:quality);

    private void Reset()
    {
        edges.Clear();
        minY = height;
        maxY = 0;
    }

    private Point Pixel(double x, double y, double factor)
    {
        double u = x * factor - originX, v = y * factor - originY;
        if (!double.IsFinite(u) || !double.IsFinite(v)) throw new InvalidOperationException("Invalid outline.");
        return new(Math.Clamp(u, -1e7, 1e7), Math.Clamp(v, -1e7, 1e7));
    }

    private void Line(Point a, Point b)
    {
        if (a.Y == b.Y || Math.Min(a.Y,b.Y) >= height || Math.Max(a.Y,b.Y) <= 0) return;
        minY = Math.Min(minY, Math.Min(a.Y,b.Y));
        maxY = Math.Max(maxY, Math.Max(a.Y,b.Y));
        edges.Add((a,b));
    }

    private void Fill(int rgb, bool evenOdd = false, int samples = 4)
    {
        int bottom = Math.Min(height, (int)Math.Ceiling(maxY));
        // Large compound paths and dotted strokes can span the whole page.
        // Visit only edges that can cross this subscan, keeping short glyphs
        // on the cheaper direct path.
        bool sweep = edges.Count > 128;
        // For small glyphs, bin up to 64 edges by subscan. The centres are
        // exact binary fractions (2, 4, 8 or 16 samples). Preserve insertion
        // order, coverage arithmetic and the original work accounting.
        int top=Math.Max(0,(int)Math.Floor(minY));
        int scans=(bottom-top)*samples;
        if (scans<=0) return;
        bool binned=edges.Count is >=5 and <=64 && scans<=scanEdges.Length;
        if (binned)
        {
            scanEdges.AsSpan(0,scans).Clear();
            var span=CollectionsMarshal.AsSpan(edges);
            for (int i=0;i<span.Length;i++)
            {
                var (a,b)=span[i];
                int first=Math.Max(0,(int)Math.Ceiling((Math.Min(a.Y,b.Y)-top)*samples-.5));
                int end=Math.Min(scans,(int)Math.Ceiling((Math.Max(a.Y,b.Y)-top)*samples-.5));
                ulong bit=1UL<<i;
                for (int j=first;j<end;j++) scanEdges[j]|=bit;
            }
        }
        int cursor = 0;
        if (sweep)
        {
            active.Clear();
            edges.Sort(static (a,b) => Math.Min(a.From.Y,a.To.Y).CompareTo(Math.Min(b.From.Y,b.To.Y)));
        }
        for (int y = top; y < bottom; y++)
        {
            spend(sweep ? samples : edges.Count * samples);
            int left = width, right = 0;
            for (int sample = 0; sample < samples; sample++)
            {
                double scan = y + (sample + .5) / samples;
                if (binned)
                {
                    ulong pair=scanEdges[(y-top)*samples+sample];
                    if (pair==0) continue;
                    ulong second=pair&(pair-1);
                    if (second!=0 && (second&(second-1))==0)
                    {
                        var span=CollectionsMarshal.AsSpan(edges);
                        var (a,b)=span[System.Numerics.BitOperations.TrailingZeroCount(pair)];
                        var (c,d)=span[System.Numerics.BitOperations.TrailingZeroCount(second)];
                        if (!evenOdd && (a.Y>b.Y)==(c.Y>d.Y)) continue;
                        double x1=Math.Clamp(a.X+(scan-a.Y)*(b.X-a.X)/(b.Y-a.Y),0,width);
                        double x2=Math.Clamp(c.X+(scan-c.Y)*(d.X-c.X)/(d.Y-c.Y),0,width);
                        if (x1==x2) continue;
                        if (x1>x2) (x1,x2)=(x2,x1);
                        int start=(int)x1,stop=(int)Math.Ceiling(x2);
                        left=Math.Min(left,start);
                        right=Math.Max(right,stop);
                        for (int x=start;x<stop;x++)
                            coverage[x]+=Math.Min(x+1d,x2)-Math.Max(x,x1);
                        continue;
                    }
                }
                crossings.Clear();
                if (sweep)
                {
                    while (cursor < edges.Count && Math.Min(edges[cursor].From.Y,edges[cursor].To.Y) <= scan)
                        active.Add(edges[cursor++]);
                    spend(active.Count);
                    for (int i = active.Count-1; i >= 0; i--)
                    {
                        if (Math.Max(active[i].From.Y,active[i].To.Y) > scan) continue;
                        active[i] = active[^1];
                        active.RemoveAt(active.Count-1);
                    }
                }
                if (binned)
                {
                    var span=CollectionsMarshal.AsSpan(edges);
                    for (ulong mask=scanEdges[(y-top)*samples+sample];mask!=0;mask&=mask-1)
                    {
                        var (a,b)=span[System.Numerics.BitOperations.TrailingZeroCount(mask)];
                        double x=a.X+(scan-a.Y)*(b.X-a.X)/(b.Y-a.Y);
                        crossings.Add((Math.Clamp(x,0,width),a.Y>b.Y ? 1 : -1));
                    }
                }
                else foreach (var (a,b) in CollectionsMarshal.AsSpan(sweep ? active : edges))
                {
                    if ((a.Y > scan) == (b.Y > scan)) continue;
                    double x = a.X + (scan - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    crossings.Add((Math.Clamp(x, 0, width), a.Y > b.Y ? 1 : -1));
                }
                var hits=CollectionsMarshal.AsSpan(crossings);
                if (hits.Length==0) continue;
                if (hits.Length==2)
                {
                    if (hits[0].X>hits[1].X) (hits[0],hits[1])=(hits[1],hits[0]);
                }
                else if (hits.Length<=8)
                {
                    for (int i=1;i<hits.Length;i++)
                    {
                        var hit=hits[i];
                        int j=i;
                        while (j>0 && hits[j-1].X>hit.X) { hits[j]=hits[j-1]; j--; }
                        hits[j]=hit;
                    }
                }
                else crossings.Sort(static (a,b) => a.X.CompareTo(b.X));
                int winding = 0;
                double from = 0;
                foreach (var (to, sign) in hits)
                {
                    if (winding == 0) from = to;
                    winding = evenOdd ? winding ^ 1 : winding + sign;
                    if (winding != 0 || from >= to) continue;
                    int first = (int)from, end = (int)Math.Ceiling(to);
                    left = Math.Min(left, first);
                    right = Math.Max(right, end);
                    for (int x = first; x < end; x++)
                        coverage[x] += Math.Min(x+1d, to) - Math.Max(x, from);
                }
            }
            if (left >= right) continue;
            spend((right-left) * samples);
            for (int x = left; x < right; x++)
            {
                int alpha = Math.Clamp((int)Math.Round(coverage[x] * (255d / samples)), 0, 255);
                if (alpha != 0) blend((y*width + x)*4, rgb, alpha);
                coverage[x] = 0;
            }
        }
    }
}
