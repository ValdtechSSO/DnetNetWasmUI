// Adapted from photon-rs 0.3.3 transform.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;

namespace Dnet.Photon;

/// <summary>An eight-bit colour with straight alpha.</summary>
public readonly record struct Rgba(byte Red, byte Green, byte Blue, byte Alpha);

public static partial class Transform
{
    /// <summary>Copy a rectangle with exclusive right and bottom coordinates.</summary>
    public static PhotonImage Crop(PhotonImage image, int x1, int y1, int x2, int y2)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x1);
        ArgumentOutOfRangeException.ThrowIfNegative(y1);
        ArgumentOutOfRangeException.ThrowIfLessThan(x2, x1);
        ArgumentOutOfRangeException.ThrowIfLessThan(y2, y1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x2, image.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(y2, image.Height);
        var output = new PhotonImage(x2 - x1, y2 - y1);
        for (var y = 0; y < output.Height; y++)
            image.Pixels.Slice(((y + y1) * image.Width + x1) * 4, output.Width * 4)
                .CopyTo(output.Buffer.AsSpan(y * output.Width * 4));
        return output;
    }

    /// <summary>Mirror the image horizontally in place.</summary>
    public static void FlipH(PhotonImage image)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        for (var y = 0; y < image.Height; y++) pixels.Slice(y * image.Width, image.Width).Reverse();
    }

    /// <summary>Mirror the image vertically in place.</summary>
    public static void FlipV(PhotonImage image)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        for (var y = 0; y < image.Height / 2; y++)
        {
            var top = y * image.Width;
            var bottom = pixels.Length - top - image.Width;
            for (var x = 0; x < image.Width; x++)
                (pixels[top + x], pixels[bottom + x]) = (pixels[bottom + x], pixels[top + x]);
        }
    }

    /// <summary>Sample at the top-left of each destination cell using integer ratios.</summary>
    public static PhotonImage Resample(PhotonImage image, int width, int height)
    {
        var output = new PhotonImage(width, height);
        if (output.Buffer.Length == 0) return output;
        if (image.Buffer.Length == 0) throw new ArgumentException("An empty source cannot supply pixels.", nameof(image));
        var source = MemoryMarshal.Cast<byte, uint>(image.Pixels);
        var target = MemoryMarshal.Cast<byte, uint>(output.Buffer.AsSpan());
        var columns = new int[width];
        for (var x = 0; x < width; x++) columns[x] = (int)((long)x * image.Width / width);
        for (var y = 0; y < height; y++)
        {
            var row = (int)((long)y * image.Height / height) * image.Width;
            for (var x = 0; x < width; x++) target[y * width + x] = source[row + columns[x]];
        }
        return output;
    }

    /// <summary>Pad all four sides with a solid colour.</summary>
    public static PhotonImage PaddingUniform(PhotonImage image, int padding, Rgba color) =>
        Pad(image, color, padding, padding, padding, padding);

    /// <summary>Pad the left side.</summary>
    public static PhotonImage PaddingLeft(PhotonImage image, int padding, Rgba color) => Pad(image, color, padding, 0, 0, 0);

    /// <summary>Pad the right side.</summary>
    public static PhotonImage PaddingRight(PhotonImage image, int padding, Rgba color) => Pad(image, color, 0, padding, 0, 0);

    /// <summary>Pad the top side.</summary>
    public static PhotonImage PaddingTop(PhotonImage image, int padding, Rgba color) => Pad(image, color, 0, 0, padding, 0);

    /// <summary>Pad the bottom side.</summary>
    public static PhotonImage PaddingBottom(PhotonImage image, int padding, Rgba color) => Pad(image, color, 0, 0, 0, padding);

    private static PhotonImage Pad(PhotonImage image, Rgba color, int left, int right, int top, int bottom)
    {
        if ((left | right | top | bottom) < 0) throw new ArgumentOutOfRangeException("padding");
        var output = new PhotonImage(checked(image.Width + left + right), checked(image.Height + top + bottom));
        var target = MemoryMarshal.Cast<byte, uint>(output.Buffer.AsSpan());
        ReadOnlySpan<byte> rgba = [color.Red, color.Green, color.Blue, color.Alpha];
        var fill = MemoryMarshal.Read<uint>(rgba);
        target[..(top * output.Width)].Fill(fill);
        target[(target.Length - bottom * output.Width)..].Fill(fill);
        for (var y = 0; y < image.Height; y++)
        {
            var row = target.Slice((top + y) * output.Width, output.Width);
            row[..left].Fill(fill);
            row[(left + image.Width)..].Fill(fill);
            image.Pixels.Slice(y * image.Width * 4, image.Width * 4).CopyTo(MemoryMarshal.AsBytes(row[left..]));
        }
        return output;
    }

    /// <summary>Shear horizontally with Photon's fractional pixel carry.</summary>
    public static PhotonImage ShearX(PhotonImage image, float shear) => Shear(image, shear, true);

    /// <summary>Shear vertically with Photon's fractional pixel carry.</summary>
    public static PhotonImage ShearY(PhotonImage image, float shear) => Shear(image, shear, false);

    private static PhotonImage Shear(PhotonImage image, float shear, bool horizontal)
    {
        if (!float.IsFinite(shear)) throw new ArgumentOutOfRangeException(nameof(shear));
        var lines = horizontal ? image.Height : image.Width;
        var length = horizontal ? image.Width : image.Height;
        var extra = checked((int)MathF.Abs(MathF.Floor(shear * lines)));
        var output = horizontal ? new PhotonImage(checked(image.Width + extra), image.Height)
            : new PhotonImage(image.Width, checked(image.Height + extra));
        if (length == 0) return output;
        var step = horizontal ? 4 : image.Width * 4;
        for (var line = 0; line < lines; line++)
        {
            var skew = shear * (line + 0.5f);
            var offset = (int)MathF.Floor(skew) + (shear < 0 ? extra : 0);
            var fraction = MathF.Abs(skew - (int)skew);
            var start = line * (horizontal ? image.Width * 4 : 4);
            var dest = line * (horizontal ? output.Width * 4 : 4) + offset * step;
            // Visit all channels of each pixel together, especially on the strided vertical pass.
            int red = 0, green = 0, blue = 0, alpha = 0;
            for (var i = length - 1; i >= 0; i--)
            {
                var src = start + i * step;
                var dst = dest + i * step;
                output.Buffer[dst] = Shift(image.Buffer[src], fraction, shear >= 0, ref red);
                output.Buffer[dst + 1] = Shift(image.Buffer[src + 1], fraction, shear >= 0, ref green);
                output.Buffer[dst + 2] = Shift(image.Buffer[src + 2], fraction, shear >= 0, ref blue);
                output.Buffer[dst + 3] = Shift(image.Buffer[src + 3], fraction, shear >= 0, ref alpha);
            }
            // Photon overwrites the first sample, even for zero shear.
            output.Buffer[dest] = (byte)red;
            output.Buffer[dest + 1] = (byte)green;
            output.Buffer[dest + 2] = (byte)blue;
            output.Buffer[dest + 3] = (byte)alpha;
        }
        return output;
    }

    private static byte Shift(byte value, float fraction, bool positive, ref int carry)
    {
        var left = (int)(value * fraction);
        if (positive) left = value - left;
        var result = Math.Min(255, value - left + carry);
        carry = left;
        return (byte)result;
    }

    /// <summary>Rotate clockwise in degrees using Photon's quarter turns and three shear passes.</summary>
    public static PhotonImage Rotate(PhotonImage image, float angle)
    {
        if (!float.IsFinite(angle)) throw new ArgumentOutOfRangeException(nameof(angle));
        var normalized = (int)angle % 360;
        if (normalized == 0) return new PhotonImage(image.Pixels, image.Width, image.Height);
        var turns = (normalized + 360) % 360 / 90;
        for (var i = 0; i < turns; i++) image = QuarterTurn(image, true);
        var theta = (angle % 360f - 90 * turns) * (MathF.PI / 180f);
        var alpha = -MathF.Tan(theta * 0.5f);
        return ShearX(ShearY(ShearX(image, alpha), MathF.Sin(theta)), alpha);
    }

    private static PhotonImage QuarterTurn(PhotonImage image, bool clockwise)
    {
        var output = new PhotonImage(image.Height, image.Width);
        var source = MemoryMarshal.Cast<byte, uint>(image.Pixels);
        var target = MemoryMarshal.Cast<byte, uint>(output.Buffer.AsSpan());
        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
            {
                var index = x * image.Height + image.Height - 1 - y;
                target[clockwise ? index : target.Length - 1 - index] = source[y * image.Width + x];
            }
        return output;
    }
}
