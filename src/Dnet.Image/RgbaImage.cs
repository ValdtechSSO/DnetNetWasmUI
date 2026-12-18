// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Image;

/// <summary>A tightly packed, row-major RGBA8 image with its own mutable pixel storage.</summary>
public sealed class RgbaImage
{
    internal byte[] Buffer { get; }

    // A mutable frame can be filtered repeatedly. Keep only a small fraction
    // of its size in reusable row storage and never retain a large-radius ring.
    private byte[]? filterRows;
    private int[]? filterColumns;

    private uint[]? colourEntries;

    internal uint[] ColourEntries(int length)
    {
        // Dimensions never change. Only the storage, never the transformed colours,
        // is shared between adjustments of this frame.
        if (colourEntries == null || colourEntries.Length < length) colourEntries = new uint[length];
        else Array.Clear(colourEntries, 0, length);
        return colourEntries;
    }

    // The most row storage that is kept with the frame. A larger request gets its own array.
    internal int FilterRowLimit => Math.Min(Buffer.Length / 8, 512 * 1024);

    internal byte[] FilterRows(int length)
    {
        if (length > FilterRowLimit) return new byte[length];
        if (filterRows == null || filterRows.Length < length) filterRows = new byte[length];
        return filterRows;
    }

    internal int[] FilterColumns(int length)
    {
        if (length > Math.Min(Buffer.Length / 32, 32768)) return new int[length];
        if (filterColumns == null || filterColumns.Length < length) filterColumns = new int[length];
        return filterColumns;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>A read-only view over the image's current pixel buffer.</summary>
    public ReadOnlySpan<byte> Pixels => Buffer;

    /// <summary>Construct an image by copying exactly four bytes per pixel.</summary>
    public RgbaImage(ReadOnlySpan<byte> pixels, int width, int height)
    {
        if (pixels.Length != ByteLength(width, height))
            throw new ArgumentException("Expected four RGBA bytes per pixel.", nameof(pixels));
        Width = width;
        Height = height;
        Buffer = pixels.ToArray();
    }

    /// <summary>Adopt an exclusively owned RGBA array without copying. The caller must relinquish all access.</summary>
    public static RgbaImage TakeOwnership(byte[] pixels, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != ByteLength(width, height))
            throw new ArgumentException("Expected four RGBA bytes per pixel.", nameof(pixels));
        return new RgbaImage(width, height, pixels);
    }

    private RgbaImage(int width, int height, byte[] pixels)
    {
        Buffer = pixels;
        Width = width;
        Height = height;
    }

    internal RgbaImage(int width, int height)
    {
        Buffer = new byte[ByteLength(width, height)];
        Width = width;
        Height = height;
    }

    /// <summary>Encode the current RGBA pixels as a lossless PNG.</summary>
    public byte[] GetBytes()
    {
        ValidateDimensions(int.MaxValue);
        return PngEncoder.Encode(this);
    }

    /// <summary>Encode RGB as baseline JPEG, ignoring alpha and clamping quality to 1 through 100.</summary>
    public byte[] GetBytesJpeg(int quality) => JpegEncoder.Encode(this, quality);

    /// <summary>Encode RGBA as lossless WebP (VP8L).</summary>
    public byte[] GetBytesWebP()
    {
        ValidateDimensions(16384);
        return WebPEncoder.Encode(this);
    }

    internal void ValidateDimensions(int maximum)
    {
        if (Width == 0 || Height == 0 || Width > maximum || Height > maximum)
            throw new InvalidOperationException("The image dimensions are outside the format's supported range.");
    }

    private static int ByteLength(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        return checked(width * height * 4);
    }
}
