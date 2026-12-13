namespace Dnet.Image.Drawing;

public sealed partial class DrawingCanvas
{
    /// <summary>Composite a layer with opacity from zero to one and an optional layer-sized alpha mask.</summary>
    public void DrawLayer(DrawingCanvas layer, int x = 0, int y = 0, double opacity = 1, RgbaImage? mask = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (!(opacity >= 0 && opacity <= 1)) throw new ArgumentOutOfRangeException(nameof(opacity));
        if (mask != null) CheckMask(mask, layer.Width, layer.Height);
        if (opacity == 0) return;
        if (layer.wide != null)
        {
            Blit([], layer.Width, layer.Height, x, y, opacity, mask, wideData: layer == this ? Snapshot16() : layer.wide);
            return;
        }
        var source = layer == this ? pixels.AsSpan().ToArray() : layer.pixels;
        Blit(source, layer.Width, layer.Height, x, y, opacity, mask);
    }

    /// <summary>Draw just the tinted shadow of an image at (x, y) using a separable box blur in user units.</summary>
    public void DrawShadow(RgbaImage source, int x, int y, int blurRadius, Rgba colour)
    {
        DrawShadowCore(source.Pixels, [], source.Width, source.Height, x, y, blurRadius, Rgba64.FromRgba(colour));
    }

    /// <summary>Blur the full-precision alpha of a layer and draw its tinted shadow without painting the layer.</summary>
    public void DrawShadow16(DrawingCanvas source, int x, int y, int blurRadius, Rgba64 colour)
    {
        ArgumentNullException.ThrowIfNull(source);
        DrawShadowCore(source.pixels, source.wide, source.Width, source.Height, x, y, blurRadius, colour);
    }

    private void DrawShadowCore(ReadOnlySpan<byte> data, ReadOnlySpan<ushort> samples, int w, int h,
        int x, int y, int r, Rgba64 colour)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(r);
        if (colour.Alpha == 0) return;
        int width = checked(w + 2 * r), height = checked(h + 2 * r);
        bool high = wide != null || !samples.IsEmpty || colour.Alpha % 257 != 0;
        var alpha = new ushort[checked(width * height)];
        var sums = new long[checked(width * h)];
        // Pad by the kernel radius on every side. Keep unrounded horizontal sums.
        for (int row = 0; row < h; row++)
        {
            long sum = 0;
            int start = row * w * 4 + 3;
            for (int col = 0; col < width; col++)
            {
                if (col < w) sum += samples.IsEmpty ? data[start + col * 4] * (high ? 257 : 1) : samples[start + col * 4];
                if (col > 2 * r)
                {
                    int old = start + (col - 2 * r - 1) * 4;
                    sum -= samples.IsEmpty ? data[old] * (high ? 257 : 1) : samples[old];
                }
                sums[row * width + col] = sum;
            }
        }
        long area = (2L * r + 1) * (2L * r + 1);
        for (int col = 0; col < width; col++)
        {
            long sum = 0;
            for (int row = 0; row < height; row++)
            {
                if (row < h) sum += sums[row * width + col];
                if (row > 2 * r) sum -= sums[(row - 2 * r - 1) * width + col];
                ushort blurred = (ushort)((sum + area / 2) / area);
                alpha[row * width + col] = high ? Rgba64.Multiply(blurred, colour.Alpha)
                    : (ushort)(257 * Multiply((byte)blurred, Rgba64.Round(colour.Alpha)));
            }
        }
        Blit([], width, height, (double)x - r, (double)y - r, 1, null, colour, alpha);
    }

    private void Blit(ReadOnlySpan<byte> data, int width, int height, double x, double y,
        double opacity, RgbaImage? mask, Rgba64? tint = null, ReadOnlySpan<ushort> wideData = default, ReadOnlySpan<ushort> alphaMask = default)
    {
        if (wideData.IsEmpty && matrix == Identity && opacity == 1 && mask == null && tint == null)
        {
            int endX = (int)Math.Clamp(x + width, 0, Width);
            int endY = (int)Math.Clamp(y + height, 0, Height);
            for (int row = (int)Math.Max(0, y); row < endY; row++)
            for (int col = (int)Math.Max(0, x); col < endX; col++)
            {
                int offset = ((row - (int)y) * width + col - (int)x) * 4;
                Paint((row * Width + col) * 4, new Rgba(data[offset], data[offset + 1], data[offset + 2], data[offset + 3]));
            }
            return;
        }
        var a = matrix.Map(x, y);
        var b = matrix.Map(x + width, y);
        var c = matrix.Map(x, y + height);
        var d = matrix.Map(x + width, y + height);
        int left = (int)Math.Clamp(Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)), 0, Width);
        int right = (int)Math.Clamp(Math.Ceiling(Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X))), 0, Width);
        int top = (int)Math.Clamp(Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)), 0, Height);
        int bottom = (int)Math.Clamp(Math.Ceiling(Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y))), 0, Height);
        var inverse = matrix.Inverse();
        for (int row = top; row < bottom; row++)
        for (int col = left; col < right; col++)
        {
            var p = inverse.Map(col + .5, row + .5);
            double u = p.X - x, v = p.Y - y;
            if (!(u >= 0 && u < width && v >= 0 && v < height)) continue;
            int i = (int)v * width + (int)u;
            if (tint is Rgba64 shadow)
            {
                PaintWide((row * Width + col) * 4, shadow with { Alpha = wideData[i] });
                continue;
            }
            if (!wideData.IsEmpty || wide != null)
            {
                int k = i * 4;
                var ink = wideData.IsEmpty
                    ? Rgba64.FromRgba(new(data[k], data[k + 1], data[k + 2], data[k + 3]))
                    : new Rgba64(wideData[k], wideData[k + 1], wideData[k + 2], wideData[k + 3]);
                double a16 = opacity * ink.Alpha;
                if (mask != null) a16 *= mask.Pixels[k + 3] / 255d;
                if (!alphaMask.IsEmpty) a16 *= alphaMask[i] / 65535d;
                PaintWide((row * Width + col) * 4, ink with { Alpha = (ushort)(a16 + .5) });
                continue;
            }
            int offset = i * 4;
            double alpha = data[offset + 3] * opacity;
            if (mask != null) alpha *= mask.Pixels[offset + 3] / 255.0;
            var colour = new Rgba(data[offset], data[offset + 1], data[offset + 2], (byte)(alpha + .5));
            Paint((row * Width + col) * 4, colour);
        }
    }
}
