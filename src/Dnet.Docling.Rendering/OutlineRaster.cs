using System;
using System.Collections.Generic;
using Dnet.Docling;

namespace Dnet.Docling;

// Scan convert unhinted outlines using nonzero winding. Each subscan integrates
// horizontal coverage analytically. Scratch storage is reused across the page.
internal sealed class OutlineRaster(int width, int height, double scale, Action<int> spend, Action<int,int,int> blend,
    int originX, int originY, int quality)
{
    private readonly record struct Point(double X, double Y);
    private Action<double,double,double,double>? traceLine;
    private readonly List<(Point From, Point To)> edges = [];
    private readonly List<(double X, int Sign)> crossings = [];
    private readonly List<(Point From,Point To)> active = [];
    private readonly double[] coverage = new double[width];
    private double minY, maxY;

    // Compensate for thin unhinted dark stems on light paper. Leave fully
    // covered pixels, multicolor layers, masks and geometric paths unchanged.
    private static readonly byte[] TextCoverage = BuildTextCoverage();

    private static byte[] BuildTextCoverage()
    {
        var table = new byte[256];
        for (int i = 0; i < table.Length; i++)
            table[i] = (byte)Math.Round(255 * (1 - Math.Pow(1 - i / 255d, 1.4)));
        return table;
    }

    public void Draw(DocumentGlyph glyph, bool text)
    {
        for (int i = 0; i < glyph.LayerCount; i++)
        {
            var layer = glyph.GetLayer(i);
            Reset();
            spend(layer.PointCount);
            layer.Trace(traceLine ??= TraceLine,1/(2*quality*scale));
            int rgb = layer.Rgb;
            bool dark = ((rgb >> 16) * 30 + ((rgb >> 8) & 255) * 59 + (rgb & 255) * 11) < 12800;
            Fill(rgb,layer.EvenOdd,samples:quality,enhance:text && dark);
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

    private void Fill(int rgb, bool evenOdd = false, int samples = 4, bool enhance = false)
    {
        int bottom = Math.Min(height, (int)Math.Ceiling(maxY));
        // Large compound paths and dotted strokes can span the whole page.
        // Visit only edges that can cross this subscan, keeping short glyphs
        // on the cheaper direct path.
        bool sweep = edges.Count > 128;
        int cursor = 0;
        if (sweep)
        {
            active.Clear();
            edges.Sort(static (a,b) => Math.Min(a.From.Y,a.To.Y).CompareTo(Math.Min(b.From.Y,b.To.Y)));
        }
        for (int y = Math.Max(0, (int)Math.Floor(minY)); y < bottom; y++)
        {
            spend(sweep ? samples : edges.Count * samples);
            int left = width, right = 0;
            for (int sample = 0; sample < samples; sample++)
            {
                double scan = y + (sample + .5) / samples;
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
                foreach (var (a,b) in sweep ? active : edges)
                {
                    if ((a.Y > scan) == (b.Y > scan)) continue;
                    double x = a.X + (scan - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    crossings.Add((Math.Clamp(x, 0, width), a.Y > b.Y ? 1 : -1));
                }
                crossings.Sort(static (a,b) => a.X.CompareTo(b.X));
                int winding = 0;
                double from = 0;
                foreach (var (to, sign) in crossings)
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
                if (alpha != 0) blend((y*width + x)*4, rgb, enhance ? TextCoverage[alpha] : alpha);
                coverage[x] = 0;
            }
        }
    }
}
