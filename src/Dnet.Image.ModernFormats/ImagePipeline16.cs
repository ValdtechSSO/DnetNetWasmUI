namespace Dnet.Image.ModernFormats;

/// <summary>Reusable RGBA16 point operations. Configure before sharing. Each stage rounds
/// exactly as a separate call, then one lookup pass applies the entire chain.</summary>
public sealed class ImagePipeline16
{
    private ImageDocument16 ramp;

    /// <summary>Use the colour description of a reference document, or untagged sRGB by default.</summary>
    public ImagePipeline16(ImageDocument16? reference = null)
    {
        var values = new ushort[65536 * 4];
        for (int i = 0; i < 65536; i++)
        {
            values[i * 4] = values[i * 4 + 1] = values[i * 4 + 2] = (ushort)i;
            values[i * 4 + 3] = 65535;
        }
        ramp = new ImageDocument16([ImageFrame16.TakeOwnership(values, 256, 256)],
            metadata: reference?.Metadata, cicp: reference?.Cicp);
    }

    /// <summary>Apply a linear-light exposure gain.</summary>
    public ImagePipeline16 Exposure(double stops)
    {
        ramp = ramp.Exposure(stops);
        return this;
    }

    /// <summary>Adjust the red and blue gains.</summary>
    public ImagePipeline16 Temperature(double amount)
    {
        ramp = ramp.Temperature(amount);
        return this;
    }

    /// <summary>Adjust levels and gamma for one or all colour channels.</summary>
    public ImagePipeline16 Levels(ushort black, ushort white, double gamma = 1,
        PhotoChannel channel = PhotoChannel.Rgb)
    {
        ramp = ramp.Levels(black, white, gamma, channel: channel);
        return this;
    }

    /// <summary>Apply a shape-preserving curve.</summary>
    public ImagePipeline16 Curves(ReadOnlySpan<CurvePoint16> points, PhotoChannel channel = PhotoChannel.Rgb)
    {
        ramp = ramp.Curves(points, channel);
        return this;
    }

    /// <summary>Balance from a fixed neutral sample.</summary>
    public ImagePipeline16 WhiteBalance(Rgb16 neutral)
    {
        ramp = ramp.WhiteBalance(neutral);
        return this;
    }

    /// <summary>Add saturated RGB offsets.</summary>
    public ImagePipeline16 AlterChannels(int red, int green, int blue)
    {
        ramp = ramp.AlterChannels(red, green, blue);
        return this;
    }

    /// <summary>Invert all colour channels.</summary>
    public ImagePipeline16 Invert()
    {
        ramp = ramp.Invert();
        return this;
    }

    /// <summary>Apply to a streaming block in place without retaining its storage.</summary>
    public void Apply(Span<ushort> rgba, int width, int firstRow, int rowCount) => Apply(rgba);

    /// <summary>Apply in place, preserving straight alpha and hidden colours.</summary>
    public void Apply(Span<ushort> rgba)
    {
        if ((rgba.Length & 3) != 0) throw new ArgumentException("Expected whole RGBA pixels.", nameof(rgba));
        Map(rgba, rgba);
    }

    private void Map(ReadOnlySpan<ushort> src, Span<ushort> dst)
    {
        var table = ramp[0].Pixels;
        for (int i = 0; i < src.Length; i += 4)
        {
            dst[i] = table[src[i] * 4];
            dst[i + 1] = table[src[i + 1] * 4 + 1];
            dst[i + 2] = table[src[i + 2] * 4 + 2];
            dst[i + 3] = src[i + 3];
        }
    }

    /// <summary>Produce one new frame per input frame, using the configured transfer curves.</summary>
    public ImageDocument16 Apply(ImageDocument16 source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Metadata.Icc.SequenceEqual(ramp.Metadata.Icc) || !Equals(source.Cicp, ramp.Cicp))
            throw new ArgumentException("Configure the pipeline with the source colour description.", nameof(source));
        return source.ApplyPipeline(Map);
    }
}

public sealed partial class ImageDocument16
{
    internal ImageDocument16 ApplyPipeline(ProcessPixels map) => ProcessFrames(Width, Height, 16, map);
}
