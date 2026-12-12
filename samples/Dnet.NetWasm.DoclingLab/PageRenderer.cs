using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;
using Dnet.Photon;

namespace DoclingLab;

public static partial class Exports
{
    private readonly record struct Mark(DocumentPaint Paint, int Index, DocumentShape? Shape, DocumentWord? Word, DocumentBlock? Block);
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
        var marks = new List<Mark>();
        var fallback = new DocumentPaint(int.MaxValue, 1, "Normal", 0);
        foreach (var shape in page.Shapes)
            marks.Add(new(shape.Paint ?? fallback, marks.Count, shape, null, null));
        foreach (var block in document.Blocks)
        {
            if (block.PageNumber != number || block.Box == null) continue;
            if (block.ImageIndex != null || block.Words.Count == 0)
                marks.Add(new(block.Paint ?? fallback, marks.Count, null, null, block));
            else foreach (var word in block.Words)
                marks.Add(new(word.Paint ?? fallback, marks.Count, null, word, null));
        }
        marks.Sort(static (a,b) => a.Paint.Order == b.Paint.Order
            ? a.Index.CompareTo(b.Index) : a.Paint.Order.CompareTo(b.Paint.Order));
        byte[]? mask = null, scratch = null;
        int[]? strokes = null;
        int activeClip = 0, strokeId = 0;
        var paint = fallback;
        var raster = new OutlineRaster(width, height, scale, Spend, Blend);
        outlinedWords = positionedWords = 0;
        foreach (var mark in marks)
        {
            paint = mark.Paint;
            if (paint.Opacity == 0) continue;
            if (paint.Clip != activeClip) SelectClip(paint.Clip);
            // A stroked path is one operation even where pen footprints overlap.
            strokeId = 0;
            if (mark.Shape is { } shape)
            {
                if (!shape.Filled && (paint.Opacity < 1 || activeClip != 0 || paint.BlendMode != "Normal"))
                {
                    strokes ??= new int[width*height];
                    strokeId = paint.Order;
                }
                Shape(shape);
            }
            else if (mark.Word is { } word)
            {
                positionedWords++;
                if (word.Glyphs.Count == 0) Draw(word.Text, word.Box, word.Style);
                else
                {
                    foreach (var glyph in word.Glyphs) raster.Draw(glyph);
                    outlinedWords++;
                }
            }
            else if (mark.Block is { Box: { } box } block)
            {
                if (block.ImageIndex is int index) Picture(block, box, document.Images[index]);
                else Draw(block.Text, box, null);
            }
        }
        var result = PhotonImage.TakeOwnership(bytes, width, height);
        return (page.Rotation == 0 ? result : Transform.Rotate(result, page.Rotation)).GetBytes();

        void Shape(DocumentShape s)
        {
            if (s.Path is { } path)
            {
                raster.Draw(path, s.Rgb);
                return;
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

        void SelectClip(int id)
        {
            activeClip = id;
            if (id == 0) return;
            mask ??= new byte[width*height];
            scratch ??= new byte[width*height];
            var clipper = new OutlineRaster(width, height, scale, Spend, (at, _, alpha) => scratch[at / 4] = (byte)alpha);
            int depth = 0;
            while (id != 0)
            {
                if (++depth > 32 || id < 1 || id > page.Clips.Count) throw new InvalidDataException("Invalid clipping region.");
                var clip = page.Clips[id-1];
                Spend(mask.Length);
                Array.Clear(scratch);
                clipper.Draw(clip.Path, 0);
                if (depth == 1) Array.Copy(scratch, mask, mask.Length);
                else for (int i = 0; i < mask.Length; i++) mask[i] = (byte)((mask[i] * scratch[i] + 127) / 255);
                id = clip.Parent;
            }
        }

        void Picture(DocumentBlock block, DocumentBox box, DocumentImage resource)
        {
            int x = X(box.Left), y = Y(box.Top);
            int w = X(box.Right) - x, h = Y(box.Bottom) - y;
            if (w <= 0 || h <= 0) return;
            Spend(w * h);
            try
            {
                PhotonImage Resize(DocumentImage source) =>
                    Transform.ResizeNearest(PhotonBase64.Base64ToImage(ConvertBase64(source)), w, h);
                var pixels = Resize(resource).Pixels;
                var alphaImage = resource.SoftMask == null ? null : Resize(resource.SoftMask);
                var alphas = alphaImage == null ? ReadOnlySpan<byte>.Empty : alphaImage.Pixels;
                // Older extended JSON used image-local paths without a page clip index.
                byte[]? legacy = null;
                if (activeClip == 0 && block.ImageClips.Count != 0)
                {
                    legacy = new byte[w*h];
                    Array.Fill(legacy, (byte)255);
                    var part = new byte[w*h];
                    var clipper = new OutlineRaster(w, h, scale, Spend, (at, _, alpha) => part[at / 4] = (byte)alpha);
                    foreach (var clip in block.ImageClips)
                    {
                        Spend(part.Length);
                        Array.Clear(part);
                        clipper.Draw(clip, 0, x, y);
                        for (int i = 0; i < part.Length; i++) legacy[i] = (byte)((legacy[i]*part[i]+127)/255);
                    }
                }
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                    {
                        int at = (j*w+i)*4;
                        int alpha = pixels[at+3];
                        if (!alphas.IsEmpty) alpha = (alpha * (resource.InvertMask ? 255 - alphas[at] : alphas[at]) + 127) / 255;
                        if (legacy != null) alpha = (alpha * legacy[at/4]+127)/255;
                        int rgb = (pixels[at] << 16) | (pixels[at+1] << 8) | pixels[at+2];
                        Blend(((y+j)*width+x+i)*4, rgb, alpha);
                    }
            }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException) { }
        }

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
            if (strokeId != 0)
            {
                if (strokes![at/4] == strokeId) return;
                strokes[at/4] = strokeId;
            }
            if (activeClip != 0) alpha = (alpha * mask![at/4] + 127) / 255;
            alpha = (int)Math.Round(alpha * paint.Opacity, MidpointRounding.AwayFromZero);
            if (alpha <= 0) return;
            for (int c = 0; c < 3; c++)
            {
                int color = (rgb >> (16 - 8*c)) & 255, back = bytes[at+c];
                if (paint.BlendMode != "Normal") color = Channel(back, color, paint.BlendMode);
                bytes[at+c] = (byte)((color * alpha + back * (255-alpha) + 127) / 255);
            }
        }

        static int Channel(int back, int source, string mode)
        {
            double b = back / 255d, s = source / 255d;
            double v = mode switch
            {
                "Multiply" => b*s,
                "Screen" => b+s-b*s,
                "Darken" => Math.Min(b,s),
                "Lighten" => Math.Max(b,s),
                "Overlay" => b <= .5 ? 2*b*s : 1-2*(1-b)*(1-s),
                "HardLight" => s <= .5 ? 2*b*s : 1-2*(1-b)*(1-s),
                "SoftLight" => s <= .5 ? b-(1-2*s)*b*(1-b) :
                    b+(2*s-1)*((b <= .25 ? ((16*b-12)*b+4)*b : Math.Sqrt(b))-b),
                "ColorDodge" => b == 0 ? 0 : s == 1 ? 1 : Math.Min(1,b/(1-s)),
                "ColorBurn" => b == 1 ? 1 : s == 0 ? 0 : 1-Math.Min(1,(1-b)/s),
                "Difference" => Math.Abs(b-s),
                "Exclusion" => b+s-2*b*s,
                _ => s
            };
            return (int)Math.Clamp(Math.Round(v*255), 0, 255);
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
