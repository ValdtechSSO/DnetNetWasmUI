namespace Dnet.Image.ModernFormats;

/// <summary>Full-range colour and straight alpha for margin detection.</summary>
public readonly record struct Rgba16(ushort Red, ushort Green, ushort Blue, ushort Alpha = ushort.MaxValue);

public sealed partial class ImageDocument16
{
    /// <summary>Trim margins around the union of all frames. Omit the background to infer it from matching corners in each frame.</summary>
    public ImageDocument16 AutoCrop(Rgba16? background = null, ushort tolerance = 0, ushort alphaThreshold = 0, int padding = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(padding);
        int left = Width, right = 0, top = Height, bottom = 0;
        int stride = Width * 4;
        foreach (var frame in frames)
        {
            var pixels = frame.Pixels;
            var colour = background ?? new Rgba16(pixels[0], pixels[1], pixels[2], pixels[3]);
            bool match = colour.Alpha > alphaThreshold;
            if (match && !background.HasValue)
            {
                match = SameCorner(pixels, stride - 4) && SameCorner(pixels, pixels.Length - stride)
                    && SameCorner(pixels, pixels.Length - 4);
            }

            bool SameCorner(ReadOnlySpan<ushort> data, int p) => data[p + 3] > alphaThreshold && IsMargin(data, p);

            bool IsMargin(ReadOnlySpan<ushort> data, int p) => data[p + 3] <= alphaThreshold || match &&
                Math.Abs(data[p] - colour.Red) <= tolerance &&
                Math.Abs(data[p + 1] - colour.Green) <= tolerance &&
                Math.Abs(data[p + 2] - colour.Blue) <= tolerance &&
                Math.Abs(data[p + 3] - colour.Alpha) <= tolerance;

            for (int y = 0; y < Height; y++)
            {
                int row = y * stride;
                int x = 0;
                while (x < Width && IsMargin(pixels, row + x * 4)) x++;
                if (x == Width) continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y + 1);
                int end = Width;
                while (end > right && IsMargin(pixels, row + (end - 1) * 4)) end--;
                right = Math.Max(right, end);
            }
        }

        if (bottom == 0) return this;
        left = Math.Max(0, left - padding);
        top = Math.Max(0, top - padding);
        int width = right + Math.Min(Width - right, padding) - left;
        int height = bottom + Math.Min(Height - bottom, padding) - top;
        return Crop(left, top, left + width, top + height);
    }
}
