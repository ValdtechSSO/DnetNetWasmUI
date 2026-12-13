namespace Dnet.Image;

public static partial class Transform
{
    /// <summary>Copy the bounds of content, trimming transparent margins and a matching RGBA background. Omit the background to infer it from four matching corners. Uniform images retain their dimensions.</summary>
    public static RgbaImage AutoCrop(RgbaImage image, Rgba? background = null, byte tolerance = 0,
        byte alphaThreshold = 0, int padding = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(padding);
        var pixels = image.Buffer;
        int w = image.Width, h = image.Height;
        if (pixels.Length == 0) return new RgbaImage(w, h);

        var colour = background ?? new Rgba(pixels[0], pixels[1], pixels[2], pixels[3]);
        bool matchColour = colour.Alpha > alphaThreshold;
        bool IsMargin(int p) => pixels[p + 3] <= alphaThreshold || matchColour &&
            Math.Abs(pixels[p] - colour.Red) <= tolerance &&
            Math.Abs(pixels[p + 1] - colour.Green) <= tolerance &&
            Math.Abs(pixels[p + 2] - colour.Blue) <= tolerance &&
            Math.Abs(pixels[p + 3] - colour.Alpha) <= tolerance;

        int stride = w * 4;
        if (!background.HasValue && matchColour)
        {
            // A transparent corner must not make an unrelated opaque corner the background.
            bool SameCorner(int p) => pixels[p + 3] > alphaThreshold && IsMargin(p);
            matchColour = SameCorner(stride - 4) && SameCorner(pixels.Length - stride) && SameCorner(pixels.Length - 4);
        }

        // Scan only as far as the current bounds on either side of each row.
        int left = w, right = 0, top = h, bottom = 0;
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            int x = 0;
            while (x < w && IsMargin(row + 4 * x)) x++;
            if (x == w) continue;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            bottom = y + 1;
            int end = w;
            while (end > right && IsMargin(row + 4 * (end - 1))) end--;
            right = Math.Max(right, end);
        }
        if (bottom == 0) return new RgbaImage(image.Pixels, w, h);
        return Crop(image, Math.Max(0, left - padding), Math.Max(0, top - padding),
            right + Math.Min(w - right, padding), bottom + Math.Min(h - bottom, padding));
    }
}
