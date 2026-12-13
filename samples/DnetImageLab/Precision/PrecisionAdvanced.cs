using System;
using Dnet.Image.Advanced;
using Dnet.Image.ModernFormats;

namespace ImagePrecision;

internal sealed partial class PrecisionScene
{
    internal const int AdvancedCount = 13;
    internal double Detail { get; private set; }
    internal double Similarity { get; private set; }

    // High-contrast sloping rules, registration marks and a central blemish.
    private static ImageDocument16 Scan()
    {
        const int w = 384, h = 216;
        var pixels = new ushort[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int u = x + (y - h / 2) / 10, v = y - (x - w / 2) / 10;
            bool line = u is >= 46 and < 338 && v is >= 42 and < 187 && v % 24 < 4;
            bool mark = (u is >= 18 and < 34 or >= 350 and < 366) && (v is >= 28 and < 44 or >= 172 and < 188);
            bool spot = Math.Abs(x - w / 2) < 10 && Math.Abs(y - h / 2) < 7;
            int p = (y * w + x) * 4;
            int noise = (x * 7231 + y * 4177 + x * y * 293) % 3101;
            int tone = line || mark ? 4000 : 45400 + x * 26;
            pixels[p] = (ushort)(spot ? 61311 : tone + noise);
            pixels[p + 1] = (ushort)(spot ? 2111 : tone + 2021 + noise);
            pixels[p + 2] = (ushort)(spot ? 17171 : tone + 4817 + noise);
            pixels[p + 3] = 65535;
        }
        return new([ImageFrame16.TakeOwnership(pixels, w, h)]);
    }

    private ImageDocument16 ProcessAdvanced(int operation)
    {
        int w = Image.Width, h = Image.Height;
        ushort[] pixels = Image[0].Pixels.ToArray();
        Detail = Similarity = 0;
        switch (operation)
        {
            case 16: AdvancedImage.EqualizeHistogram(pixels, w, h); break;
            case 17: AdvancedImage.Clahe(pixels, w, h); break;
            case 18: AdvancedImage.BilateralFilter(pixels, w, h); break;
            case 19: AdvancedImage.Deconvolve(pixels, w, h, iterations: 3); break;
            case 20:
                int mw = Math.Max(1, w / 12), mh = Math.Max(1, h / 12);
                if (w * h == 1) break;
                var mask = new byte[w * h];
                for (int y = (h - mh) / 2; y < (h - mh) / 2 + mh; y++)
                    mask.AsSpan(y * w + (w - mw) / 2, mw).Fill(1);
                AdvancedImage.Inpaint(pixels, w, h, mask);
                break;
            case 21: Detail = AdvancedImage.Deskew(pixels, w, h); break;
            case 22:
                var lines = AdvancedImage.DetectLines(pixels, w, h, maxLines: 12);
                Detail = lines.Length;
                foreach (var line in lines)
                {
                    double a = Math.Cos(line.AngleDegrees * Math.PI / 180);
                    double b = Math.Sin(line.AngleDegrees * Math.PI / 180);
                    if (Math.Abs(b) > Math.Abs(a))
                        for (int x = 0; x < w; x++) Highlight(x, (int)Math.Round((line.Distance - x * a) / b));
                    else
                        for (int y = 0; y < h; y++) Highlight((int)Math.Round((line.Distance - y * b) / a), y);
                }
                break;
            case 23:
                var corners = AdvancedImage.DetectCorners(pixels, w, h, maxCorners: 64);
                Detail = corners.Length;
                foreach (var point in corners)
                    for (int d = -3; d <= 3; d++)
                    {
                        Highlight(point.X + d, point.Y);
                        Highlight(point.X, point.Y + d);
                    }
                break;
            case 24: case 25: case 26: case 27:
                AdvancedImage.Morphology(pixels, w, h, (MorphologyOperation)(operation - 24), 2);
                break;
            case 28:
                for (int i = 0; i < pixels.Length; i++)
                    if (i % 4 != 3) pixels[i] = (ushort)((pixels[i] + 128) / 257 * 257);
                var metrics = AdvancedImage.Compare(Image[0].Pixels, pixels, w, h);
                Detail = metrics.Psnr;
                Similarity = metrics.Ssim;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(operation));
        }
        return new([ImageFrame16.TakeOwnership(pixels, w, h)]);

        void Highlight(int x, int y)
        {
            if ((uint)x >= w || (uint)y >= h) return;
            int p = (y * w + x) * 4;
            pixels[p] = pixels[p + 3] = 65535;
            pixels[p + 1] = 3028;
            pixels[p + 2] = 17000;
        }
    }
}
