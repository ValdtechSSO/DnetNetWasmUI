// Adapted from photon-rs 0.3.3 and imageproc 0.23.0 (see THIRD-PARTY-NOTICES.md).
namespace Dnet.Photon;

public static partial class Transform
{
    /// <summary>Shrink by removing low-energy seams, first columns and then rows. Larger targets retain the source size.</summary>
    public static PhotonImage SeamCarve(PhotonImage image, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (image.Buffer.Length == 0) throw new ArgumentException("Cannot carve an empty image.", nameof(image));
        if (width >= image.Width && height >= image.Height) return new PhotonImage(image.Pixels, image.Width, image.Height);
        var energy = new uint[image.Width * image.Height];
        while (image.Width > width) image = RemoveSeam(image, energy);
        if (image.Height <= height) return image;
        image = QuarterTurn(image, true);
        while (image.Width > height) image = RemoveSeam(image, energy);
        return QuarterTurn(image, false);
    }

    private static PhotonImage RemoveSeam(PhotonImage image, uint[] energy)
    {
        var width = image.Width;
        var stride = width * 4;
        var source = image.Buffer;
        for (var y = 0; y < image.Height; y++)
        {
            var top = y == 0 ? 0 : -stride;
            var bottom = y == image.Height - 1 ? 0 : stride;
            for (var x = 0; x < width; x++)
            {
                var left = x == 0 ? 0 : -4;
                var right = x == width - 1 ? 0 : 4;
                var i = y * width + x;
                uint sum = 0;
                for (var c = 0; c < 4; c++)
                {
                    var p = i * 4 + c;
                    var tl = source[p + top + left];
                    var tr = source[p + top + right];
                    var bl = source[p + bottom + left];
                    var br = source[p + bottom + right];
                    var dx = tr + br - tl - bl + 2 * (source[p + right] - source[p + left]);
                    var dy = bl + br - tl - tr + 2 * (source[p + bottom] - source[p + top]);
                    sum += (uint)MathF.Sqrt(dx * dx + dy * dy);
                }
                var cost = sum / 4;
                if (y != 0)
                {
                    var prev = i - width;
                    var best = energy[prev];
                    if (x > 0) best = Math.Min(best, energy[prev - 1]);
                    if (x < width - 1) best = Math.Min(best, energy[prev + 1]);
                    cost += best;
                }
                energy[i] = cost;
            }
        }

        var row = (image.Height - 1) * width;
        var seam = 0;
        for (var x = 1; x < width; x++)
            if (energy[row + x] < energy[row + seam]) seam = x;
        var minimum = energy[row + seam];
        var output = new PhotonImage(width - 1, image.Height);
        for (var y = image.Height - 1; y >= 0; y--, row -= width)
        {
            var src = image.Pixels.Slice(row * 4, stride);
            var dst = output.Buffer.AsSpan(y * (stride - 4), stride - 4);
            src[..(seam * 4)].CopyTo(dst);
            src[((seam + 1) * 4)..].CopyTo(dst[(seam * 4)..]);
            if (y == 0) break;

            // imageproc carries the previous minimum when the left neighbour does not beat the centre.
            var last = seam;
            var above = row - width + last;
            if (last > 0 && energy[above - 1] < energy[above])
            {
                seam = last - 1;
                minimum = energy[above - 1];
            }
            if (last < width - 1 && energy[above + 1] < minimum)
            {
                seam = last + 1;
                minimum = energy[above + 1];
            }
        }
        return output;
    }
}
