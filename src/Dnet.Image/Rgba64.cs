namespace Dnet.Image;

/// <summary>Straight RGBA colour with four full-range unsigned 16-bit components.</summary>
public readonly record struct Rgba64(ushort Red, ushort Green, ushort Blue, ushort Alpha = 65535)
{
    /// <summary>Expand the full 8-bit interval, including both endpoints.</summary>
    public static Rgba64 FromRgba(Rgba c) =>
        new((ushort)(c.Red * 257), (ushort)(c.Green * 257), (ushort)(c.Blue * 257), (ushort)(c.Alpha * 257));

    /// <summary>Round to the nearest 8-bit samples.</summary>
    public Rgba ToRgba() => new(Round(Red), Round(Green), Round(Blue), Round(Alpha));
    internal static byte Round(ushort v) => (byte)((v + 128) / 257);
    internal static ushort Multiply(ushort a, ushort b) => (ushort)(((uint)a * b + 32767) / 65535);

    internal void Over(Span<ushort> pixels, int p, ushort alpha)
    {
        if (alpha == 0) return;
        uint covered = pixels[p + 3];
        // Opaque ink or a transparent destination: the general formula returns exactly the ink.
        if (alpha == 65535 || covered == 0)
        {
            pixels[p] = Red;
            pixels[p + 1] = Green;
            pixels[p + 2] = Blue;
            pixels[p + 3] = alpha;
            return;
        }
        // An opaque destination stays opaque, and the general formula reduces to one 32-bit
        // interpolation per channel with the same rounding.
        if (covered == 65535)
        {
            uint rest = 65535u - alpha;
            pixels[p] = (ushort)((Red * (uint)alpha + pixels[p] * rest + 32767) / 65535);
            pixels[p + 1] = (ushort)((Green * (uint)alpha + pixels[p + 1] * rest + 32767) / 65535);
            pixels[p + 2] = (ushort)((Blue * (uint)alpha + pixels[p + 2] * rest + 32767) / 65535);
            return;
        }
        long source = alpha * 65535L;
        long dest = (long)covered * (65535 - alpha);
        long total = source + dest;
        ushort Mix(ushort src, ushort dst) => (ushort)((src * source + dst * dest + total / 2) / total);
        pixels[p] = Mix(Red, pixels[p]);
        pixels[p + 1] = Mix(Green, pixels[p + 1]);
        pixels[p + 2] = Mix(Blue, pixels[p + 2]);
        pixels[p + 3] = (ushort)((total + 32767) / 65535);
    }
}
