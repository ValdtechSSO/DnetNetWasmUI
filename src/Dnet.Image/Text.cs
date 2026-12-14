// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
// C# rasterization adapted from ab_glyph_rasterizer 0.1.5 and font-rs (Apache-2.0).
// Copyright 2015 Google Inc. All rights reserved. Modifications copyright (C) 2020 Alex Butler.
namespace Dnet.Image;

/// <summary>Single-line white text using the embedded Roboto Regular.</summary>
public static class Text
{
    /// <summary>Draw antialiased glyphs at a signed offset, clipping them to the image.</summary>
    public static void DrawText(RgbaImage image, string text, int x, int y, float fontSize) =>
        Draw(image, text, x, y, fontSize, false);

    /// <summary>Draw a four-pixel black dilation and the original's displaced white text.</summary>
    public static void DrawTextWithBorder(RgbaImage image, string text, int x, int y, float fontSize)
    {
        // imageproc initializes even the empty mask to a distance of width + height.
        if (image.Width + image.Height <= 4)
        {
            Array.Clear(image.Buffer);
            for (var i = 3; i < image.Buffer.Length; i += 4) image.Buffer[i] = 255;
        }
        else Draw(image, text, x, y, fontSize, true);
        DrawText(image, text, x + 10, y - 10, fontSize);
    }

    private static void Draw(RgbaImage image, string text, int x, int y, float size, bool border)
    {
        if (size == 0) return;
        if (!float.IsFinite(size) || size < 0 || size > 4096) throw new ArgumentOutOfRangeException(nameof(size));
        var line = new LineLayout(size);
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = line.Next(rune.Value, out int left, out int top);
            glyph?.Paint(image, x + left, y + top, border);
        }
    }

    // Both pixel formats use the same glyph positioning and unquantized coverage.
    internal struct LineLayout(float size)
    {
        private readonly float sy = size / 2400f;
        private readonly float sx = size / 2400f * size / size;
        private readonly float baseline = 1900f * (size / 2400f);
        private float caret;

        internal Raster? Next(int scalar, out int left, out int top)
        {
            var id = Roboto.Lookup(scalar);
            var offset = Roboto.Glyph(id);
            var start = caret;
            caret += Roboto.Advance(id) * sx;
            if (offset == Roboto.Glyph(id + 1))
            {
                left = top = 0;
                return null;
            }
            var dx = start - (int)start;
            var dy = baseline - (int)baseline;
            left = (int)MathF.Floor(Roboto.Signed(offset + 2) * sx + dx);
            top = (int)MathF.Floor(-Roboto.Signed(offset + 8) * sy + dy);
            var w = (int)MathF.Ceiling(Roboto.Signed(offset + 6) * sx + dx) - left;
            var h = (int)MathF.Ceiling(-Roboto.Signed(offset + 4) * sy + dy) - top;
            left += (int)start;
            top += (int)baseline;
            var glyph = new Raster(w, h, sx, sy, start - left, baseline - top);
            Roboto.Outline(glyph, offset);
            return glyph;
        }
    }

    internal readonly record struct Point(float X, float Y)
    {
        internal Point Lerp(Point other, float t) => new(X + t * (other.X - X), Y + t * (other.Y - Y));
    }

    // Signed-area rasterization adapted from ab_glyph_rasterizer 0.1.5.
    internal sealed class Raster(int width, int height, float sx, float sy, float dx, float dy)
    {
        private readonly float[] area = new float[checked(width * height + 4)];
        internal int Width => width;
        internal ReadOnlySpan<float> CoverageDeltas => area.AsSpan(0, width * height);

        private Point Scale(Point p) => new(p.X * sx + dx, p.Y * -sy + dy);

        internal void Segment(Point from, Point? control, Point to)
        {
            var a = Scale(from);
            var b = Scale(to);
            var previous = a;
            if (control is { } curve)
            {
                var c = Scale(curve);
                var x = a.X - 2 * c.X + b.X;
                var y = a.Y - 2 * c.Y + b.Y;
                var deviation = x * x + y * y;
                var n = deviation < .333f ? 1 : 1 + (int)MathF.Sqrt(MathF.Sqrt(3 * deviation));
                float t = 0;
                for (var i = 1; i < n; i++)
                {
                    t += 1f / n;
                    var point = a.Lerp(c, t).Lerp(c.Lerp(b, t), t);
                    Line(previous, point);
                    previous = point;
                }
            }
            Line(previous, b);
        }

        private void Line(Point p, Point q)
        {
            if (MathF.Abs(p.Y - q.Y) <= 1.1920929e-7f) return;
            var direction = p.Y < q.Y ? 1 : -1;
            if (direction < 0) (p, q) = (q, p);
            var slope = (q.X - p.X) / (q.Y - p.Y);
            var x = p.X - Math.Min(p.Y, 0) * slope;
            for (var y = Math.Max(0, (int)p.Y); y < height && y < q.Y; y++)
            {
                var span = Math.Min(y + 1, q.Y) - Math.Max(y, p.Y);
                var next = x + slope * span;
                var d = span * direction;
                var lo = Math.Min(x, next);
                var hi = Math.Max(x, next);
                var start = (int)MathF.Floor(lo);
                var end = (int)MathF.Ceiling(hi);
                var i = y * width + start;
                if (i < 0) continue;
                if (end <= start + 1)
                {
                    var middle = .5f * (x + next) - start;
                    area[i] += d - d * middle;
                    area[i + 1] += d * middle;
                }
                else
                {
                    var inv = 1f / (hi - lo);
                    var f = lo - start;
                    var g = hi - end + 1;
                    var first = .5f * inv * (1 - f) * (1 - f);
                    var last = .5f * inv * g * g;
                    area[i] += d * first;
                    if (end == start + 2) area[i + 1] += d * (1 - first - last);
                    else
                    {
                        var second = inv * (1.5f - f);
                        area[i + 1] += d * (second - first);
                        for (var j = start + 2; j < end - 1; j++) area[y * width + j] += d * inv;
                        var penultimate = second + (end - start - 3) * inv;
                        area[y * width + end - 1] += d * (1 - penultimate - last);
                    }
                    area[y * width + end] += d * last;
                }
                x = next;
            }
        }

        // The optional typography package caches only coverage, without an intermediate RGBA image.
        internal byte[] AlphaMask()
        {
            var alpha = new byte[width * height];
            float coverage = 0;
            for (int i = 0; i < alpha.Length; i++)
            {
                coverage += area[i];
                alpha[i] = ColourSpaces.ToByte(255 * MathF.Abs(coverage));
            }
            return alpha;
        }

        internal ushort[] AlphaMask16()
        {
            var alpha = new ushort[width * height];
            float coverage = 0;
            for (int i = 0; i < alpha.Length; i++)
            {
                coverage += area[i];
                alpha[i] = (ushort)(65535 * Math.Min(1, MathF.Abs(coverage)) + .5f);
            }
            return alpha;
        }

        internal void Paint(RgbaImage image, int left, int top, bool border)
        {
            var p = image.Buffer;
            float coverage = 0;
            for (var i = 0; i < width * height; i++)
            {
                coverage += area[i];
                var v = MathF.Abs(coverage);
                var x = left + i % width;
                var y = top + i / width;
                if ((uint)x >= image.Width || (uint)y >= image.Height) continue;
                if (border)
                {
                    if (v * 255 < 1) continue;
                    for (var row = Math.Max(0, y - 4); row <= Math.Min(y + 4, image.Height - 1); row++)
                    for (var col = Math.Max(0, x - 4); col <= Math.Min(x + 4, image.Width - 1); col++)
                    {
                        var j = (row * image.Width + col) * 4;
                        p[j] = p[j + 1] = p[j + 2] = 0;
                        p[j + 3] = 255;
                    }
                }
                else
                {
                    var j = (y * image.Width + x) * 4;
                    for (var c = j; c < j + 4; c++) p[c] = ColourSpaces.ToByte(p[c] * (1 - v) + 255 * v);
                }
            }
        }
    }
}
