namespace Dnet.Image.Advanced;

/// <summary>Reusable RGBA8 point operations. Configure before sharing. Each stage rounds
/// exactly as a separate call, then one lookup pass applies the entire chain.</summary>
public sealed class ImagePipeline8
{
    private readonly RgbaImage ramp = new(256, 1);

    /// <summary>Start with the identity mapping.</summary>
    public ImagePipeline8()
    {
        for (int i = 0; i < 256; i++)
        {
            ramp.Buffer[i * 4] = ramp.Buffer[i * 4 + 1] = ramp.Buffer[i * 4 + 2] = (byte)i;
            ramp.Buffer[i * 4 + 3] = 255;
        }
    }

    /// <summary>Apply a linear-light exposure gain.</summary>
    public ImagePipeline8 Exposure(double stops)
    {
        Photography.Exposure(ramp, stops);
        return this;
    }

    /// <summary>Adjust the red and blue gains.</summary>
    public ImagePipeline8 Temperature(double amount)
    {
        Photography.Temperature(ramp, amount);
        return this;
    }

    /// <summary>Adjust levels and gamma for one or all colour channels.</summary>
    public ImagePipeline8 Levels(byte black, byte white, double gamma = 1,
        PhotoChannel channel = PhotoChannel.Rgb)
    {
        Photography.Levels(ramp, black, white, gamma, channel: channel);
        return this;
    }

    /// <summary>Apply a shape-preserving curve.</summary>
    public ImagePipeline8 Curves(ReadOnlySpan<CurvePoint> points, PhotoChannel channel = PhotoChannel.Rgb)
    {
        Photography.Curves(ramp, points, channel);
        return this;
    }

    /// <summary>Balance from a fixed neutral sample.</summary>
    public ImagePipeline8 WhiteBalance(Rgb neutral)
    {
        Photography.WhiteBalance(ramp, neutral);
        return this;
    }

    /// <summary>Add saturated RGB offsets.</summary>
    public ImagePipeline8 AlterChannels(short red, short green, short blue)
    {
        Channels.AlterChannels(ramp, red, green, blue);
        return this;
    }

    /// <summary>Invert all colour channels.</summary>
    public ImagePipeline8 Invert()
    {
        Channels.Invert(ramp);
        return this;
    }

    /// <summary>Apply to a streaming block in place without retaining its storage.</summary>
    public void Apply(Span<byte> rgba, int width, int firstRow, int rowCount) => Apply(rgba);

    /// <summary>Apply in place, preserving straight alpha and hidden colours.</summary>
    public void Apply(Span<byte> rgba)
    {
        if ((rgba.Length & 3) != 0) throw new ArgumentException("Expected whole RGBA pixels.", nameof(rgba));
        Map(rgba, rgba);
    }

    private void Map(ReadOnlySpan<byte> src, Span<byte> dst)
    {
        var table = ramp.Pixels;
        for (int i = 0; i < src.Length; i += 4)
        {
            dst[i] = table[src[i] * 4];
            dst[i + 1] = table[src[i + 1] * 4 + 1];
            dst[i + 2] = table[src[i + 2] * 4 + 2];
            dst[i + 3] = src[i + 3];
        }
    }

    /// <summary>Update an existing image in place.</summary>
    public void Apply(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Apply(image.Buffer);
    }
}
