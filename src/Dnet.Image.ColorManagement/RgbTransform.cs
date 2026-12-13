namespace Dnet.Image.ColorManagement;

/// <summary>Reusable media-relative RGB conversion for straight-alpha RGBA8 pixels.</summary>
public sealed class RgbTransform
{
    private readonly double[]? contributions;
    private readonly IccProfile destination;

    /// <summary>Combine the source matrix and the inverse destination matrix once for all images.</summary>
    public RgbTransform(IccProfile source, IccProfile destination)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        this.destination = destination;
        if (source == destination || source.Bytes.SequenceEqual(destination.Bytes)) return;
        var a = destination.Inverse;
        var b = source.Matrix;
        contributions = new double[9 * 256];
        for (int col = 0; col < 3; col++)
        {
            var linear = (col == 0 ? source.Red : col == 1 ? source.Green : source.Blue).Decode;
            for (int row = 0; row < 3; row++)
            {
                int k = 3 * row;
                double m = a[k] * b[col] + a[k + 1] * b[col + 3] + a[k + 2] * b[col + 6];
                for (int i = 0; i < 256; i++)
                    contributions[3 * (256 * col + i) + row] = linear[i] * m;
            }
        }
    }

    /// <summary>Return an independent image. Clip out-of-gamut channels and preserve every alpha byte.</summary>
    public RgbaImage Apply(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        byte[] result = image.Pixels.ToArray();
        ApplyInPlace(result);
        return RgbaImage.TakeOwnership(result, image.Width, image.Height);
    }

    /// <summary>Convert a caller-owned buffer of consecutive RGBA8 pixels, including fully transparent colours.</summary>
    public void ApplyInPlace(Span<byte> rgba)
    {
        if ((rgba.Length & 3) != 0) throw new ArgumentException("Expected four bytes per pixel.", nameof(rgba));
        var m = contributions;
        if (m == null) return;
        var red = destination.Red;
        var green = destination.Green;
        var blue = destination.Blue;
        for (int p = 0; p < rgba.Length; p += 4)
        {
            int r = rgba[p] * 3, g = 768 + rgba[p + 1] * 3, b = 1536 + rgba[p + 2] * 3;
            rgba[p] = red.Encode(m[r] + m[g] + m[b]);
            rgba[p + 1] = green.Encode(m[r + 1] + m[g + 1] + m[b + 1]);
            rgba[p + 2] = blue.Encode(m[r + 2] + m[g + 2] + m[b + 2]);
        }
    }
}
