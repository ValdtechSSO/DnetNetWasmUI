// C# adaptation of photon-rs 0.3.3 conv.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

/// <summary>Neighbourhood filters on packed RGBA images.</summary>
public static class Convolution
{
    /// <summary>Apply Photon's 3 by 3 box blur, including its border and alpha behaviour.</summary>
    public static void BoxBlur(PhotonImage image)
    {
        var source = image.Buffer;
        if (source.Length == 0) return;
        var target = new byte[source.Length];
        var stride = image.Width * 4;
        var hasAlpha = false;
        for (var y = 1; y < image.Height - 1; y++)
        {
            for (var x = 1; x < image.Width - 1; x++)
            {
                var pixel = y * stride + x * 4;
                for (var c = 0; c < 4; c++)
                {
                    var top = pixel + c - stride;
                    var mid = pixel + c;
                    var bottom = pixel + c + stride;
                    var sum = source[top - 4] + source[top] + source[top + 4]
                        + source[mid - 4] + source[mid] + source[mid + 4]
                        + source[bottom - 4] + source[bottom] + source[bottom + 4];
                    target[mid] = (byte)(sum / 9);
                }
                hasAlpha |= target[pixel + 3] != 0;
            }
        }

        Finish(image, target, hasAlpha);
    }

    private static void Finish(PhotonImage image, byte[] target, bool hasAlpha)
    {
        var source = image.Buffer;
        var stride = image.Width * 4;
        // Photon restores original alpha except in the final row and column if every output alpha is zero.
        if (!hasAlpha)
            for (var y = 0; y < image.Height - 1; y++)
                for (var x = 0; x < image.Width - 1; x++)
                {
                    var alpha = y * stride + x * 4 + 3;
                    target[alpha] = source[alpha];
                }

        target.CopyTo(source, 0);
    }

    /// <summary>Apply Photon's asymmetric noise reduction kernel.</summary>
    public static void NoiseReduction(PhotonImage image) => Apply(image, [0, -1, 7, -1, 5, 9, 0, 7, 9]);

    /// <summary>Sharpen the image.</summary>
    public static void Sharpen(PhotonImage image) => Apply(image, [0, -1, 0, -1, 5, -1, 0, -1, 0]);

    /// <summary>Detect edges using all eight neighbours.</summary>
    public static void EdgeDetection(PhotonImage image) => Apply(image, [-1, -1, -1, -1, 8, -1, -1, -1, -1]);

    /// <summary>Keep interior pixels, applying the usual convolution border rules.</summary>
    public static void Identity(PhotonImage image) => Apply(image, [0, 0, 0, 0, 1, 0, 0, 0, 0]);

    /// <summary>Detect horizontal lines.</summary>
    public static void DetectHorizontalLines(PhotonImage image) => Apply(image, [-1, -1, -1, 2, 2, 2, -1, -1, -1]);

    /// <summary>Detect vertical lines.</summary>
    public static void DetectVerticalLines(PhotonImage image) => Apply(image, [-1, 2, -1, -1, 2, -1, -1, 2, -1]);

    /// <summary>Detect lines at 45 degrees.</summary>
    public static void Detect45DegLines(PhotonImage image) => Apply(image, [-1, -1, 2, -1, 2, -1, 2, -1, -1]);

    /// <summary>Detect lines at 135 degrees.</summary>
    public static void Detect135DegLines(PhotonImage image) => Apply(image, [2, -1, -1, -1, 2, -1, -1, -1, 2]);

    /// <summary>Apply the four-neighbour Laplacian.</summary>
    public static void Laplace(PhotonImage image) => Apply(image, [0, -1, 0, -1, 4, -1, 0, -1, 0]);

    /// <summary>Apply Photon's fractional edge detector.</summary>
    public static void EdgeOne(PhotonImage image) => Apply(image, [0, -2.2f, -0.6f, -0.4f, 2.8f, -0.3f, -0.8f, -1, 2.7f]);

    /// <summary>Apply diagonal embossing.</summary>
    public static void Emboss(PhotonImage image) => Apply(image, [-2, -1, 0, -1, 1, 1, 0, 1, 2]);

    /// <summary>Detect horizontal edges with Sobel.</summary>
    public static void SobelHorizontal(PhotonImage image) => Apply(image, [-1, -2, -1, 0, 0, 0, 1, 2, 1]);

    /// <summary>Apply Photon's horizontal Prewitt kernel.</summary>
    public static void PrewittHorizontal(PhotonImage image) => Apply(image, [5, -3, -3, 5, 0, -3, 5, -3, -3]);

    /// <summary>Detect vertical edges with Sobel.</summary>
    public static void SobelVertical(PhotonImage image) => Apply(image, [-1, 0, 1, -2, 0, 2, -1, 0, 1]);

    private static void Apply(PhotonImage image, ReadOnlySpan<float> kernel)
    {
        var source = image.Buffer;
        if (source.Length == 0) return;
        var target = new byte[source.Length];
        // Preserve the order of f32 additions, including EdgeOne's nearly zero divisor.
        float divisor = 0;
        foreach (var weight in kernel) divisor += weight;
        if (divisor == 0) divisor = 1;
        var stride = image.Width * 4;
        var hasAlpha = false;
        for (var y = 1; y < image.Height - 1; y++)
        {
            var end = (y + 1) * stride - 4;
            for (var i = y * stride + 4; i < end; i++)
            {
                var top = i - stride;
                var bottom = i + stride;
                float sum = source[top - 4] * kernel[0] + source[top] * kernel[1] + source[top + 4] * kernel[2]
                    + source[i - 4] * kernel[3] + source[i] * kernel[4] + source[i + 4] * kernel[5]
                    + source[bottom - 4] * kernel[6] + source[bottom] * kernel[7] + source[bottom + 4] * kernel[8];
                target[i] = (byte)Math.Clamp(sum / divisor, 0f, 255f);
                hasAlpha |= (i & 3) == 3 && target[i] != 0;
            }
        }
        Finish(image, target, hasAlpha);
    }

    /// <summary>Combine the two clipped Sobel results by magnitude, including alpha.</summary>
    public static void SobelGlobal(PhotonImage image)
    {
        var horizontal = new PhotonImage(image.Pixels, image.Width, image.Height);
        SobelHorizontal(horizontal);
        SobelVertical(image);
        for (var i = 0; i < image.Buffer.Length; i++)
        {
            var x = horizontal.Buffer[i];
            var y = image.Buffer[i];
            image.Buffer[i] = (byte)Math.Min(255, Math.Sqrt(x * x + y * y));
        }
    }

    /// <summary>Blur RGB with three separable box passes, preserving alpha and limiting the radius to the image.</summary>
    public static void GaussianBlur(PhotonImage image, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        if (image.Buffer.Length == 0) return;
        radius = Math.Min(radius, Math.Min(image.Width, image.Height) / 2 - 1);
        // The WASM implementation traps on a one-pixel axis. There is no valid positive radius.
        if (radius <= 0) return;
        var scratch = new byte[image.Buffer.Length];
        var stride = image.Width * 4;
        var scale = 1f / (radius * 2 + 1);
        var sums = new int[stride];
        // For integer sigma, boxes_for_gauss selects the same odd width on all three passes.
        for (var pass = 0; pass < 3; pass++)
        {
            BlurRows(image.Buffer, scratch, radius, stride, scale);
            BlurColumns(scratch, image.Buffer, radius, stride, scale, sums);
        }
    }

    private static void BlurRows(byte[] source, byte[] target, int radius, int stride, float scale)
    {
        for (var row = 0; row < source.Length; row += stride)
        {
            var end = row + stride;
            var red = (radius + 1) * source[row];
            var green = (radius + 1) * source[row + 1];
            var blue = (radius + 1) * source[row + 2];
            for (var j = row + 4; j <= row + radius * 4; j += 4)
            {
                red += source[j];
                green += source[j + 1];
                blue += source[j + 2];
            }
            for (var i = row; i < end; i += 4)
            {
                target[i] = (byte)(red * scale);
                target[i + 1] = (byte)(green * scale);
                target[i + 2] = (byte)(blue * scale);
                var add = i + Math.Min((radius + 1) * 4, end - 4 - i);
                var remove = Math.Max(i - radius * 4, row);
                red += source[add] - source[remove];
                green += source[add + 1] - source[remove + 1];
                blue += source[add + 2] - source[remove + 2];
            }
        }
    }

    private static void BlurColumns(byte[] source, byte[] target, int radius, int stride, float scale, int[] sums)
    {
        // Keep one rolling sum per column so both passes access contiguous memory.
        for (var i = 0; i < stride; i++) sums[i] = (radius + 1) * source[i];
        for (var row = stride; row <= radius * stride; row += stride)
            for (var i = 0; i < stride; i++) sums[i] += source[row + i];

        var last = source.Length - stride;
        for (var row = 0; row <= last; row += stride)
        {
            var add = row + Math.Min((radius + 1) * stride, last - row);
            var remove = Math.Max(row - radius * stride, 0);
            for (var i = 0; i < stride; i += 4)
            {
                target[row + i] = (byte)(sums[i] * scale);
                target[row + i + 1] = (byte)(sums[i + 1] * scale);
                target[row + i + 2] = (byte)(sums[i + 2] * scale);
                sums[i] += source[add + i] - source[remove + i];
                sums[i + 1] += source[add + i + 1] - source[remove + i + 1];
                sums[i + 2] += source[add + i + 2] - source[remove + i + 2];
            }
        }
    }
}
