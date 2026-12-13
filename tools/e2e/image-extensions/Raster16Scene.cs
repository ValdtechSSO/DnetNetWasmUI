using System;
using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

internal static class Raster16Scene
{
    internal const int Width = 320, Height = 180;
    private static readonly ImageFrame16 First = Frame(0);
    private static readonly ImageFrame16 Second = Frame(1);
    private static readonly ImageDocument16 Still = new([First]);
    private static readonly ImageDocument16 Animation = new([
        new ImageFrame16(First.Pixels, Width, Height, 1, 24),
        new ImageFrame16(Second.Pixels, Width, Height, 1, 12)], playCount: 3);
    private static readonly ImageDocument16 Pages = new([First, Second]);

    private static ImageFrame16 Frame(int index)
    {
        var samples = new ushort[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int p = (y * Width + x) * 4;
            samples[p] = (ushort)((x * 211 + index * 1901) & 65535);
            samples[p + 1] = (ushort)((y * 373 + index * 47) & 65535);
            samples[p + 2] = (ushort)((x * 193 + y * 347 + index * 9631) & 65535);
            samples[p + 3] = (ushort)((x * 131 + y * 103 + index * 523) & 65535);
        }
        // Transparent colours, adjacent codes and both endpoints.
        samples[0] = 65535;
        samples[1] = 32767;
        samples[2] = 32768;
        samples[3] = 0;
        samples[^1] = 65535;
        return new ImageFrame16(samples, Width, Height);
    }

    internal static ImageDocument16 Source(ImageFileFormat format) => format switch
    {
        ImageFileFormat.Png => Still,
        ImageFileFormat.Apng => Animation,
        ImageFileFormat.Tiff => Pages,
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };
}
