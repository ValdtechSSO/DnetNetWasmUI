using System;
using System.Collections.Generic;
using Dnet.Docling;

namespace DoclingLab;

// Scan convert unhinted outlines using nonzero winding. Each subscan integrates
// horizontal coverage analytically. Scratch storage is reused across the page.
internal sealed class OutlineRaster(int width, int height, double scale, Action<int> spend, Action<int,int,int> blend)
{
    private readonly record struct Point(double X, double Y)
    {
        public Point Mid(Point p) => new((X+p.X)*.5, (Y+p.Y)*.5);
    }

    private const int Samples = 4;
    private readonly List<(Point From, Point To)> edges = [];
    private readonly List<(double X, int Sign)> crossings = [];
    private readonly double[] coverage = new double[width];
    private double minY, maxY;

    public void Draw(DocumentGlyph glyph)
    {
        Reset();
        spend(glyph.PointCount);
        int start = 0;
        for (int i = 0; i < glyph.PointCount; i++)
        {
            if (!glyph.GetPoint(i).EndContour) continue;
            Contour(glyph, start, i);
            start = i + 1;
        }
        Fill(glyph.Rgb);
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
        Fill(rgb, path.EvenOdd);
    }

    private void Reset()
    {
        edges.Clear();
        minY = height;
        maxY = 0;
    }

    private static Point Pixel(double x, double y, double factor)
    {
        double u = x * factor, v = y * factor;
        if (!double.IsFinite(u) || !double.IsFinite(v)) throw new InvalidOperationException("Invalid outline.");
        return new(Math.Clamp(u, -1e7, 1e7), Math.Clamp(v, -1e7, 1e7));
    }

    private void Contour(DocumentGlyph glyph, int start, int end)
    {
        var a = glyph.GetPoint(start);
        var b = glyph.GetPoint(end);
        var first = Pixel(a.X, a.Y, scale);
        var last = Pixel(b.X, b.Y, scale);
        if (!a.OnCurve) first = b.OnCurve ? last : first.Mid(last);
        var current = first;
        Point? control = null;
        for (int i = start; i <= end; i++)
        {
            var p = glyph.GetPoint(i);
            var next = Pixel(p.X, p.Y, scale);
            if (p.OnCurve)
            {
                if (control is { } c) Curve(current, c, next);
                else Line(current, next);
                control = null;
                current = next;
            }
            else
            {
                if (control is { } c)
                {
                    var mid = c.Mid(next);
                    Curve(current, c, mid);
                    current = mid;
                }
                control = next;
            }
        }
        if (control is { } final) Curve(current, final, first);
        else Line(current, first);
    }

    private void Curve(Point a, Point b, Point c)
    {
        double bend = Math.Abs(a.X - 2*b.X + c.X) + Math.Abs(a.Y - 2*b.Y + c.Y);
        int steps = (int)Math.Clamp(Math.Ceiling(Math.Sqrt(bend * 2)), 1, 64);
        spend(steps);
        var last = a;
        for (int i = 1; i <= steps; i++)
        {
            double t = (double)i / steps, s = 1 - t;
            var next = new Point(s*s*a.X + 2*s*t*b.X + t*t*c.X, s*s*a.Y + 2*s*t*b.Y + t*t*c.Y);
            Line(last, next);
            last = next;
        }
    }

    private void Line(Point a, Point b)
    {
        if (a.Y == b.Y || Math.Min(a.Y,b.Y) >= height || Math.Max(a.Y,b.Y) <= 0) return;
        minY = Math.Min(minY, Math.Min(a.Y,b.Y));
        maxY = Math.Max(maxY, Math.Max(a.Y,b.Y));
        edges.Add((a,b));
    }

    private void Fill(int rgb, bool evenOdd = false)
    {
        int bottom = Math.Min(height, (int)Math.Ceiling(maxY));
        for (int y = Math.Max(0, (int)Math.Floor(minY)); y < bottom; y++)
        {
            spend(edges.Count * Samples);
            int left = width, right = 0;
            for (int sample = 0; sample < Samples; sample++)
            {
                double scan = y + (sample + .5) / Samples;
                crossings.Clear();
                foreach (var (a,b) in edges)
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
            spend((right-left) * Samples);
            for (int x = left; x < right; x++)
            {
                int alpha = Math.Clamp((int)Math.Round(coverage[x] * (255d / Samples)), 0, 255);
                if (alpha != 0) blend((y*width + x)*4, rgb, alpha);
                coverage[x] = 0;
            }
        }
    }
}
