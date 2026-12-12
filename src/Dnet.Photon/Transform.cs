// C# adaptation of photon-rs 0.3.3 transform.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
// Filtered sampling adapted from image 0.24.9, imageops/sample.rs (see LICENSE-image-MIT).
namespace Dnet.Photon;

/// <summary>Image transformations. Only the two flips modify the source.</summary>
public static partial class Transform
{
    /// <summary>Resize packed RGBA8 pixels with Photon's selected sampling kernel and return an independent image.</summary>
    public static PhotonImage Resize(PhotonImage image, int width, int height, SamplingFilter filter)
    {
        if (filter == SamplingFilter.Nearest) return ResizeNearest(image, width, height);
        var radius = filter switch
        {
            SamplingFilter.Triangle => 1,
            SamplingFilter.CatmullRom => 2,
            SamplingFilter.Gaussian or SamplingFilter.Lanczos3 => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
        if (width == image.Width && height == image.Height) return new PhotonImage(image.Pixels, width, height);

        var output = new PhotonImage(width, height);
        if (output.Buffer.Length == 0) return output;
        if (image.Buffer.Length == 0) throw new ArgumentException("An empty source cannot supply pixels.", nameof(image));

        var columns = new SampleWindow[width];
        for (var x = 0; x < width; x++)
            columns[x] = Window(image.Width, width, x, radius, filter);

        // Photon samples vertically first and keeps fractional channel values until the horizontal pass.
        var row = new float[image.Width * 4];
        for (var y = 0; y < height; y++)
        {
            var window = Window(image.Height, height, y, radius, filter);
            Array.Clear(row);
            for (var tap = 0; tap < window.Weights.Length; tap++)
            {
                var offset = (window.Start + tap) * row.Length;
                var weight = window.Weights[tap];
                for (var c = 0; c < row.Length; c++)
                    row[c] += image.Buffer[offset + c] * weight;
            }

            for (var x = 0; x < width; x++)
            {
                var column = columns[x];
                var index = column.Start * 4;
                float red = 0, green = 0, blue = 0, alpha = 0;
                foreach (var weight in column.Weights)
                {
                    red += row[index] * weight;
                    green += row[index + 1] * weight;
                    blue += row[index + 2] * weight;
                    alpha += row[index + 3] * weight;
                    index += 4;
                }
                var dst = (y * width + x) * 4;
                output.Buffer[dst] = ToByte(red);
                output.Buffer[dst + 1] = ToByte(green);
                output.Buffer[dst + 2] = ToByte(blue);
                output.Buffer[dst + 3] = ToByte(alpha);
            }
        }
        return output;
    }

    private readonly record struct SampleWindow(int Start, float[] Weights);

    private static SampleWindow Window(int sourceLength, int targetLength, int position, int radius, SamplingFilter filter)
    {
        var ratio = (float)sourceLength / targetLength;
        var scale = Math.Max(1f, ratio);
        var support = radius * scale;
        var centre = (position + 0.5f) * ratio;
        var start = Math.Clamp((int)MathF.Floor(centre - support), 0, sourceLength - 1);
        var end = (int)Math.Clamp((long)MathF.Ceiling(centre + support), start + 1, sourceLength);
        var weights = new float[end - start];
        centre -= 0.5f;
        float sum = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            var distance = (start + i - centre) / scale;
            weights[i] = Kernel(distance, filter);
            sum += weights[i];
        }
        for (var i = 0; i < weights.Length; i++) weights[i] /= sum;
        return new(start, weights);
    }

    private static float Kernel(float distance, SamplingFilter filter)
    {
        var x = MathF.Abs(distance);
        var square = x * x;
        return filter switch
        {
            SamplingFilter.Triangle => Math.Max(0f, 1f - x),
            SamplingFilter.CatmullRom when x < 1f => (9f * (square * x) - 15f * square + 6f) / 6f,
            SamplingFilter.CatmullRom when x < 2f => (-3f * (square * x) + 15f * square - 24f * x + 12f) / 6f,
            SamplingFilter.CatmullRom => 0f,
            SamplingFilter.Gaussian => (1f / (MathF.Sqrt(2f * MathF.PI) * 0.5f)) * ResizeMath.GaussianExp(-square / 0.5f),
            SamplingFilter.Lanczos3 => x < 3f ? Sinc(distance) * Sinc(distance / 3f) : 0f,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
    }

    private static float Sinc(float x)
    {
        if (x == 0f) return 1f;
        var angle = x * MathF.PI;
        return MathF.Sin(angle) / angle;
    }

    // Round halves up after clipping. Adding the half in double precision preserves floats just below a tie.
    private static byte ToByte(float value) => (byte)(Math.Clamp(value, 0f, 255f) + 0.5d);

    /// <summary>Resize an image using Photon's nearest-neighbour sampling mode.</summary>
    public static PhotonImage ResizeNearest(PhotonImage image, int width, int height)
    {
        if (width == image.Width && height == image.Height) return new PhotonImage(image.Pixels, width, height);
        var output = new PhotonImage(width, height);
        if (output.Buffer.Length == 0) return output;
        if (image.Buffer.Length == 0) throw new ArgumentException("An empty source cannot supply pixels.", nameof(image));

        var xRatio = (float)image.Width / width;
        var yRatio = (float)image.Height / height;
        for (var y = 0; y < height; y++)
        {
            var sourceY = Math.Min((int)((y + 0.5f) * yRatio), image.Height - 1);
            for (var x = 0; x < width; x++)
            {
                var sourceX = Math.Min((int)((x + 0.5f) * xRatio), image.Width - 1);
                var from = (sourceY * image.Width + sourceX) * 4;
                image.Buffer.AsSpan(from, 4).CopyTo(output.Buffer.AsSpan((y * width + x) * 4, 4));
            }
        }
        return output;
    }
}
