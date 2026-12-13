namespace Dnet.Image.Advanced;

/// <summary>Analysis and editing of interleaved, straight-alpha RGBA8 and RGBA16 pixels.</summary>
public static partial class AdvancedImage
{
    internal static void Check(int length, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if ((long)width * height * 4 != length)
            throw new ArgumentException("Expected four interleaved RGBA samples per pixel.");
    }

    internal static ushort[] Widen(ReadOnlySpan<byte> pixels)
    {
        var result = new ushort[pixels.Length];
        for (int i = 0; i < result.Length; i++) result[i] = (ushort)(pixels[i] * 257);
        return result;
    }

    internal static void Narrow(ReadOnlySpan<ushort> pixels, Span<byte> destination)
    {
        for (int i = 0; i < pixels.Length; i++) destination[i] = (byte)((pixels[i] + 128) / 257);
    }
}
