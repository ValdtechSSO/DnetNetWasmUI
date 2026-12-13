namespace Dnet.Image;

// GIF, WebP and APNG store rectangles. Snapshot before disposal so that callers
// can edit any decoded frame without changing its neighbours.
internal sealed class FrameCanvas(int width, int height, uint background = 0)
{
    internal RgbaImage Image { get; } = Create(width, height, background);

    private static RgbaImage Create(int width, int height, uint background)
    {
        var image = new RgbaImage(width, height);
        if (background != 0) Clear(image.Buffer, background);
        return image;
    }

    private static void Clear(Span<byte> bytes, uint bgra)
    {
        if (bgra == 0) { bytes.Clear(); return; }
        for (int p = 0; p < bytes.Length; p += 4)
        {
            bytes[p] = (byte)(bgra >> 16);
            bytes[p + 1] = (byte)(bgra >> 8);
            bytes[p + 2] = (byte)bgra;
            bytes[p + 3] = (byte)(bgra >> 24);
        }
    }

    internal void Check(int x, int y, int w, int h)
    {
        if (x < 0 || y < 0 || w <= 0 || h <= 0 || w > width - x || h > height - y)
            throw new InvalidDataException("Animation frame outside the canvas.");
    }

    internal RgbaImage Draw(RgbaImage frame, int x, int y, bool blend, int dispose)
    {
        Check(x, y, frame.Width, frame.Height);
        var target = dispose == 2 ? new RgbaImage(Image.Pixels, width, height) : Image;
        for (int row = 0; row < frame.Height; row++)
        {
            var src = frame.Pixels.Slice(row * frame.Width * 4, frame.Width * 4);
            var dst = target.Buffer.AsSpan(((y + row) * width + x) * 4, src.Length);
            if (!blend) { src.CopyTo(dst); continue; }
            for (int p = 0; p < src.Length; p += 4)
            {
                int a = src[p + 3];
                if (a == 0) continue;
                int b = dst[p + 3] * (255 - a), total = a * 255 + b;
                for (int c = p; c < p + 3; c++)
                    dst[c] = (byte)((src[c] * a * 255 + dst[c] * b + total / 2) / total);
                dst[p + 3] = (byte)((total + 127) / 255);
            }
        }
        if (dispose == 2) return target;
        var snapshot = new RgbaImage(target.Pixels, width, height);
        if (dispose == 1)
            for (int row = y; row < y + frame.Height; row++)
                target.Buffer.AsSpan((row * width + x) * 4, frame.Width * 4).Clear();
        return snapshot;
    }
}
