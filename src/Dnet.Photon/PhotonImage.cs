// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

/// <summary>A tightly packed, row-major RGBA8 image with its own mutable pixel storage.</summary>
public sealed class PhotonImage
{
    internal byte[] Buffer { get; }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>A read-only view over the image's current pixel buffer.</summary>
    public ReadOnlySpan<byte> Pixels => Buffer;

    /// <summary>Construct an image by copying exactly four bytes per pixel.</summary>
    public PhotonImage(ReadOnlySpan<byte> pixels, int width, int height)
    {
        if (pixels.Length != ByteLength(width, height))
            throw new ArgumentException("Expected four RGBA bytes per pixel.", nameof(pixels));
        Width = width;
        Height = height;
        Buffer = pixels.ToArray();
    }

    /// <summary>Adopt an exclusively owned RGBA array without copying. The caller must relinquish all access.</summary>
    public static PhotonImage TakeOwnership(byte[] pixels, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != ByteLength(width, height))
            throw new ArgumentException("Expected four RGBA bytes per pixel.", nameof(pixels));
        return new PhotonImage(width, height, pixels);
    }

    private PhotonImage(int width, int height, byte[] pixels)
    {
        Buffer = pixels;
        Width = width;
        Height = height;
    }

    internal PhotonImage(int width, int height)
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
    public byte[] GetBytesJpeg(int quality)
    {
        ValidateDimensions(65535);
        return JpegEncoder.Encode(this, Math.Clamp(quality, 1, 100));
    }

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
