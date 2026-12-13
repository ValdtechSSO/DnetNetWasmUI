// Adapted from Dnet.Image and photon-rs 0.3.3 noise.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Add one random full-precision offset per pixel to RGBA in column order. Supply samples in [0,1).</summary>
    public ImageDocument16 AddNoiseRand(Func<double>? sample = null) => NoisePixels(sample ?? Random.Shared.NextDouble, false);

    /// <summary>Multiply RGB by independent random factors in column order and make the result opaque. Supply samples in [0,1).</summary>
    public ImageDocument16 PinkNoise(Func<double>? sample = null) => NoisePixels(sample ?? Random.Shared.NextDouble, true);

    private ImageDocument16 NoisePixels(Func<double> sample, bool pink)
    {
        double Next()
        {
            double value = sample();
            if (!(value >= 0 && value < 1)) throw new ArgumentOutOfRangeException(nameof(sample));
            return value;
        }

        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
            {
                int i = (y * Width + x) * 4;
                if (pink)
                {
                    dst[i] = ClampSample((int)(src[i] * .99 * (.6 + Next() * .6)));
                    dst[i + 1] = (ushort)(src[i + 1] * .99 * (.6 + Next() * .1));
                    dst[i + 2] = (ushort)(src[i + 2] * .99 * (.6 + Next() * .4));
                    dst[i + 3] = ushort.MaxValue;
                }
                else
                {
                    int offset = (int)(Next() * (150 * 257));
                    for (int c = i; c < i + 4; c++) dst[c] = ClampSample(src[c] + offset);
                }
            }
        });
    }
}
