namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Shrink by removing minimum-energy seams, columns before rows. Frames share a seam to keep the canvas aligned.</summary>
    public ImageDocument16 SeamCarve(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (width >= Width && height >= Height) return this;
        ValidateSize(Width, Height);
        var path = new sbyte[Width * Height];
        var seam = new int[Math.Max(Width, Height)];
        var previous = new double[seam.Length];
        var current = new double[seam.Length];
        var result = this;
        while (result.Width > width) result = result.RemoveColumn(path, seam, previous, current);
        if (result.Height <= height) return result;
        result = result.Rotate(90);
        while (result.Width > height) result = result.RemoveColumn(path, seam, previous, current);
        return result.Rotate(-90);
    }

    private ImageDocument16 RemoveColumn(sbyte[] path, int[] seam, double[] previous, double[] current)
    {
        Array.Clear(previous);
        int stride = Width * 4;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int best = x;
                if (x > 0 && previous[x - 1] < previous[best]) best = x - 1;
                if (x + 1 < Width && previous[x + 1] < previous[best]) best = x + 1;
                path[y * Width + x] = (sbyte)(best - x);
                current[x] = previous[best];
            }
            int top = Math.Max(y - 1, 0) * stride, bottom = Math.Min(y + 1, Height - 1) * stride;
            foreach (var frame in frames)
            {
                var pixels = frame.Pixels;
                for (int x = 0; x < Width; x++)
                {
                    int left = Math.Max(0, x - 1) * 4, right = Math.Min(Width - 1, x + 1) * 4;
                    for (int k = 0; k < 4; k++)
                    {
                        int l = left + k, r = right + k, m = x * 4 + k;
                        int tl = pixels[top + l], tr = pixels[top + r];
                        int bl = pixels[bottom + l], br = pixels[bottom + r];
                        double dx = tr - tl + br - bl + 2 * (pixels[y * stride + r] - pixels[y * stride + l]);
                        double dy = bl - tl + br - tr + 2 * (pixels[bottom + m] - pixels[top + m]);
                        current[x] += Math.Sqrt(dx * dx + dy * dy);
                    }
                }
            }
            (previous, current) = (current, previous);
        }

        int column = 0;
        for (int x = 1; x < Width; x++)
            if (previous[x] < previous[column]) column = x;
        for (int y = Height - 1; y >= 0; y--)
        {
            seam[y] = column;
            column += path[y * Width + column];
        }
        return ProcessFrames(Width - 1, Height, BitDepth, (src, dst) =>
        {
            for (int y = 0; y < Height; y++)
            {
                var row = src.Slice(y * stride, stride);
                var output = dst.Slice(y * (stride - 4), stride - 4);
                int cut = seam[y] * 4;
                row[..cut].CopyTo(output);
                row[(cut + 4)..].CopyTo(output[cut..]);
            }
        });
    }
}
