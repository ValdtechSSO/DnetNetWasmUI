// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

/// <summary>Random effects with an optional reproducible source of uniform samples in [0, 1).</summary>
public static class Noise
{
    /// <summary>Add a random offset from 0 to 149 to all four channels of each pixel.</summary>
    public static void AddNoiseRand(PhotonImage image, Func<double>? sample = null)
    {
        sample ??= Random.Shared.NextDouble;
        var p = image.Buffer;
        for (var x = 0; x < image.Width; x++)
        for (var y = 0; y < image.Height; y++)
        {
            var i = (y * image.Width + x) * 4;
            var offset = (int)(sample() * 150);
            for (var c = i; c < i + 4; c++) p[c] = (byte)Math.Min(255, p[c] + offset);
        }
    }

    /// <summary>Apply independent random RGB multipliers and set alpha to 255.</summary>
    public static void PinkNoise(PhotonImage image, Func<double>? sample = null)
    {
        sample ??= Random.Shared.NextDouble;
        var p = image.Buffer;
        for (var x = 0; x < image.Width; x++)
        for (var y = 0; y < image.Height; y++)
        {
            var i = (y * image.Width + x) * 4;
            p[i] = (byte)Math.Min(255, p[i] * .99 * (.6 + sample() * .6));
            p[i + 1] = (byte)(p[i + 1] * .99 * (.6 + sample() * .1));
            p[i + 2] = (byte)(p[i + 2] * .99 * (.6 + sample() * .4));
            p[i + 3] = 255;
        }
    }
}
