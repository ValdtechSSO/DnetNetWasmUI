using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    internal delegate void ProcessPixels(ReadOnlySpan<ushort> source, Span<ushort> destination);

    // Keep the frame loop and metadata policy common to the spatial operations.
    private ImageDocument16 ProcessFrames(int width, int height, int depth, ProcessPixels process, bool permutation = false)
    {
        ValidateSize(width, height);
        var result = new ImageFrame16[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = frames[i];
            var pixels = new ushort[width * height * 4];
            process(frame.Pixels, pixels);
            result[i] = new ImageFrame16(width, height, pixels, frame.Numerator, frame.Denominator);
        }
        return new ImageDocument16(result, depth, PlayCount, Metadata, Cicp,
            permutation ? ContentLightLevel : null, MasteringDisplay);
    }

    private void ValidateSize(int width, int height) => ValidateSize(width, height, FrameCount);

    internal static void ValidateSize(int width, int height, int count)
    {
        if (width is <= 0 or > 32768) throw new ArgumentOutOfRangeException(nameof(width));
        if (height is <= 0 or > 32768) throw new ArgumentOutOfRangeException(nameof(height));
        if ((long)width * height * count > 64 * 1024 * 1024)
            throw new NotSupportedException("The output exceeds 64 Mi pixels across all frames.");
    }

    /// <summary>Copy a nonempty rectangle from every frame. Right and bottom coordinates are exclusive.</summary>
    public ImageDocument16 Crop(int x1, int y1, int x2, int y2)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x1);
        ArgumentOutOfRangeException.ThrowIfNegative(y1);
        if (x2 <= x1 || x2 > Width) throw new ArgumentOutOfRangeException(nameof(x2));
        if (y2 <= y1 || y2 > Height) throw new ArgumentOutOfRangeException(nameof(y2));
        int width = x2 - x1, height = y2 - y1;
        if (width == Width && height == Height) return this;
        return ProcessFrames(width, height, BitDepth, (src, dst) =>
        {
            for (int y = 0; y < height; y++)
                src.Slice(((y + y1) * Width + x1) * 4, width * 4).CopyTo(dst[(y * width * 4)..]);
        });
    }

    /// <summary>Mirror every frame left to right.</summary>
    public ImageDocument16 FlipH() => Reorder(Width, Height, Width - 1, -1, Width);

    /// <summary>Mirror every frame top to bottom.</summary>
    public ImageDocument16 FlipV() => Reorder(Width, Height, Width * (Height - 1), 1, -Width);

    private ImageDocument16 Reorder(int width, int height, int origin, int columnStep, int rowStep) =>
        ProcessFrames(width, height, BitDepth, (src, dst) =>
        {
            var input = MemoryMarshal.Cast<ushort, ulong>(src);
            var output = MemoryMarshal.Cast<ushort, ulong>(dst);
            for (int y = 0; y < height; y++)
            {
                int start = origin + y * rowStep;
                for (int x = 0; x < width; x++) output[y * width + x] = input[start + x * columnStep];
            }
        }, permutation: true);

    /// <summary>Add equal margins of a straight-alpha RGBA16 colour.</summary>
    public ImageDocument16 PaddingUniform(int padding, Rgba16 color) => Pad(color, padding, padding, padding, padding);

    /// <summary>Add a left margin.</summary>
    public ImageDocument16 PaddingLeft(int padding, Rgba16 color) => Pad(color, left: padding);

    /// <summary>Add a right margin.</summary>
    public ImageDocument16 PaddingRight(int padding, Rgba16 color) => Pad(color, right: padding);

    /// <summary>Add a top margin.</summary>
    public ImageDocument16 PaddingTop(int padding, Rgba16 color) => Pad(color, top: padding);

    /// <summary>Add a bottom margin.</summary>
    public ImageDocument16 PaddingBottom(int padding, Rgba16 color) => Pad(color, bottom: padding);

    /// <summary>Add independently sized margins in one pass. The new colour may use all 16 bits.</summary>
    public ImageDocument16 Pad(Rgba16 color, int left = 0, int right = 0, int top = 0, int bottom = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(left);
        ArgumentOutOfRangeException.ThrowIfNegative(right);
        ArgumentOutOfRangeException.ThrowIfNegative(top);
        ArgumentOutOfRangeException.ThrowIfNegative(bottom);
        if ((left | right | top | bottom) == 0) return this;
        int width = checked(Width + left + right), height = checked(Height + top + bottom);
        return ProcessFrames(width, height, 16, (src, dst) =>
        {
            ReadOnlySpan<ushort> rgba = [color.Red, color.Green, color.Blue, color.Alpha];
            ulong fill = MemoryMarshal.Cast<ushort, ulong>(rgba)[0];
            var output = MemoryMarshal.Cast<ushort, ulong>(dst);
            output[..(top * width)].Fill(fill);
            output[(output.Length - bottom * width)..].Fill(fill);
            for (int y = 0; y < Height; y++)
            {
                var row = output.Slice((top + y) * width, width);
                row[..left].Fill(fill);
                row[(left + Width)..].Fill(fill);
                src.Slice(y * Width * 4, Width * 4).CopyTo(MemoryMarshal.Cast<ulong, ushort>(row[left..]));
            }
        });
    }

    /// <summary>Rotate clockwise in degrees on an expanded canvas. Quarter turns are exact pixel permutations.</summary>
    public ImageDocument16 Rotate(double angle)
    {
        if (!double.IsFinite(angle)) throw new ArgumentOutOfRangeException(nameof(angle));
        double degrees = angle % 360;
        if (degrees < 0) degrees += 360;
        switch (degrees)
        {
            case 0: return this;
            case 90: return Reorder(Height, Width, Width * (Height - 1), -Width, 1);
            case 180: return Reorder(Width, Height, Width * Height - 1, -1, -Width);
            case 270: return Reorder(Height, Width, Width - 1, Width, -1);
        }
        double radians = degrees * (Math.PI / 180);
        double cos = Math.Cos(radians), sin = Math.Sin(radians);
        return Warp(cos, sin, -sin, cos);
    }

    /// <summary>Shear horizontally by the given displacement per row.</summary>
    public ImageDocument16 ShearX(double shear) => Warp(1, -CheckShear(shear), 0, 1);

    /// <summary>Shear vertically by the given displacement per column.</summary>
    public ImageDocument16 ShearY(double shear) => Warp(1, 0, -CheckShear(shear), 1);

    private static double CheckShear(double shear) => double.IsFinite(shear) && Math.Abs(shear) <= 32768
        ? shear : throw new ArgumentOutOfRangeException(nameof(shear));

    // The inverse of a unit-determinant 2x2 transform has diagonal entries d and a.
    // Sample at pixel centres and treat the area beyond the image as transparent.
    private ImageDocument16 Warp(double a, double b, double c, double d)
    {
        if (a == 1 && b == 0 && c == 0 && d == 1) return this;
        int width = checked((int)Math.Ceiling(Math.Abs(d) * Width + Math.Abs(b) * Height));
        int height = checked((int)Math.Ceiling(Math.Abs(c) * Width + Math.Abs(a) * Height));
        return ProcessFrames(width, height, 16, (src, dst) =>
        {
            Span<double> sum = stackalloc double[4];
            for (int y = 0; y < height; y++)
            {
                double dy = y - (height - 1) * 0.5;
                for (int x = 0; x < width; x++)
                {
                    double dx = x - (width - 1) * 0.5;
                    double sx = a * dx + b * dy + (Width - 1) * 0.5;
                    double sy = c * dx + d * dy + (Height - 1) * 0.5;
                    int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
                    double fx = sx - ix, fy = sy - iy;
                    sum.Clear();
                    // Interpolate associated colour so transparent borders cannot introduce a dark fringe.
                    for (int j = 0; j < 2; j++)
                    for (int i = 0; i < 2; i++)
                    {
                        if ((uint)(ix + i) >= Width || (uint)(iy + j) >= Height) continue;
                        int p = ((iy + j) * Width + ix + i) * 4;
                        double weight = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy) * src[p + 3];
                        sum[0] += weight * src[p];
                        sum[1] += weight * src[p + 1];
                        sum[2] += weight * src[p + 2];
                        sum[3] += weight;
                    }
                    if (sum[3] < 0.5) continue;
                    int target = (y * width + x) * 4;
                    for (int k = 0; k < 3; k++) dst[target + k] = RoundSample(sum[k] / sum[3]);
                    dst[target + 3] = RoundSample(sum[3]);
                }
            }
        });
    }
}
