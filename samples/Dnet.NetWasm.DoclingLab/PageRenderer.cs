using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;
using Dnet.Photon;

namespace DoclingLab;

public static partial class Exports
{
    private static int outlinedWords, positionedWords;

    [JSExport("outlinedWords")]
    public static int OutlinedWords() => outlinedWords;

    [JSExport("positionedWords")]
    public static int PositionedWords() => positionedWords;

    // Reconstruct from the C# model alone. Do not mix in the original PDF canvas.
    [JSExport("renderPage")]
    public static byte[] RenderPage(int number)
    {
        if (number < 1 || number > document.Pages.Count) throw new ArgumentOutOfRangeException(nameof(number));
        var page = document.Pages[number - 1];
        if (page.Width <= 0 || page.Height <= 0) throw new InvalidDataException("Unknown page size.");
        double scale = Math.Min(3, 1800 / Math.Max(page.Width, page.Height));
        int width = Math.Clamp((int)Math.Ceiling(page.Width * scale), 1, 1800);
        int height = Math.Clamp((int)Math.Ceiling(page.Height * scale), 1, 1800);
        int X(double n) => (int)Math.Clamp(Math.Round(n * scale), 0, width);
        int Y(double n) => (int)Math.Clamp(Math.Round(n * scale), 0, height);
        var bytes = new byte[width * height * 4];
        Array.Fill(bytes, (byte)255);
        long work = 80000000;
        var raster = new OutlineRaster(width, height, scale, Spend, Blend);
        foreach (var s in page.Shapes)
        {
            if (s.Path is { } path)
            {
                raster.Draw(path, s.Rgb);
                continue;
            }
            int x = X(s.X1), y = Y(s.Y1), x2 = X(s.X2), y2 = Y(s.Y2);
            if (s.Filled) Fill(Math.Min(x, x2), Math.Min(y, y2), Math.Max(x, x2), Math.Max(y, y2), s.Rgb);
            else
            {
                int pen = (int)Math.Clamp(Math.Round(scale * s.StrokeWidth), 1, 64);
                int steps = Math.Max(1, Math.Max(Math.Abs(x2 - x), Math.Abs(y2 - y)));
                for (int i = 0; i <= steps; i++)
                {
                    int u = x + (x2-x) * i / steps - pen / 2, v = y + (y2-y) * i / steps - pen / 2;
                    Fill(Math.Max(0, u), Math.Max(0, v), Math.Min(u+pen, width), Math.Min(v+pen, height), s.Rgb);
                }
            }
        }
        var image = PhotonImage.TakeOwnership(bytes, width, height);
        foreach (var b in document.Blocks)
        {
            if (b.PageNumber != number || b.Box is not { } box) continue;
            if (b.ImageIndex is int index)
            {
                int w = X(box.Right) - X(box.Left), h = Y(box.Bottom) - Y(box.Top);
                if (w <= 0 || h <= 0) continue;
                Spend(w * h);
                try
                {
                    var src = PhotonBase64.Base64ToImage(ConvertBase64(document.Images[index]));
                    var resized = Transform.ResizeNearest(src, w, h);
                    int x = X(box.Left), y = Y(box.Top);
                    if (b.ImageClips.Count != 0)
                    {
                        var pixels = resized.Pixels.ToArray();
                        var mask = new byte[w*h];
                        var clipper = new OutlineRaster(w, h, scale, Spend, (at, _, alpha) => mask[at / 4] = (byte)alpha);
                        foreach (var clip in b.ImageClips)
                        {
                            Spend(mask.Length);
                            Array.Clear(mask);
                            clipper.Draw(clip, 0, x, y);
                            for (int i = 0; i < mask.Length; i++)
                                pixels[4*i+3] = (byte)((pixels[4*i+3] * mask[i] + 127) / 255);
                        }
                        resized = PhotonImage.TakeOwnership(pixels, w, h);
                    }
                    Multiple.Watermark(image, resized, x, y);
                }
                catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException) { }
            }
        }
        bytes = image.Pixels.ToArray();
        outlinedWords = positionedWords = 0;
        foreach (var b in document.Blocks)
        {
            if (b.PageNumber != number || b.ImageIndex != null || b.Box is not { } box) continue;
            if (b.Words.Count == 0) Draw(b.Text, box, null);
            foreach (var word in b.Words)
            {
                positionedWords++;
                if (word.Glyphs.Count == 0) Draw(word.Text, word.Box, word.Style);
                else
                {
                    foreach (var glyph in word.Glyphs) raster.Draw(glyph);
                    outlinedWords++;
                }
            }
        }
        var result = PhotonImage.TakeOwnership(bytes, width, height);
        return (page.Rotation == 0 ? result : Transform.Rotate(result, page.Rotation)).GetBytes();

        void Spend(int n)
        {
            if ((work -= n) < 0) throw new InvalidOperationException("Reconstruction work limit.");
        }

        void Fill(int left, int top, int right, int bottom, int rgb)
        {
            Spend(1 + (right-left) * (bottom-top));
            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++) Blend((y * width + x) * 4, rgb, 255);
        }

        void Blend(int at, int rgb, int alpha)
        {
            for (int c = 0; c < 3; c++)
            {
                int color = (rgb >> (16 - 8*c)) & 255;
                bytes[at+c] = (byte)((color * alpha + bytes[at+c] * (255-alpha)) / 255);
            }
        }

        void Draw(string value, DocumentBox box, DocumentTextStyle? style)
        {
            int x = X(box.Left), y = Y(box.Top), w = X(box.Right)-x, h = Y(box.Bottom)-y;
            if (w < 1 || h < 1 || value.Length == 0) return;
            int size = Math.Clamp(h, 2, 128);
            if (value.Length > 1024) value = value[..1024];
            int extent = Math.Min(4096, (value.Length+1) * size);
            Spend(extent * size + w * h + value.Length * size * size);
            var mask = PhotonImage.TakeOwnership(new byte[extent * size * 4], extent, size);
            Dnet.Photon.Text.DrawText(mask, value, 0, 0, size);
            var pixels = mask.Pixels;
            int last = 0;
            for (int j = 0; j < size; j++)
                for (int i = extent-1; i >= last; i--)
                    if (pixels[(j*extent+i)*4] > 0) { last = i+1; break; }
            if (last == 0) return;
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    Blend(((y+j)*width+x+i)*4, style?.Rgb ?? 0, pixels[(j*size/h*extent+i*last/w)*4]);
        }
    }
}
