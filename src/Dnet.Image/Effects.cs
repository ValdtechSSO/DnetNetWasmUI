// C# adaptation of photon-rs 0.3.3 effects.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image;

/// <summary>Pixel effects. All operations except SolarizeRetImg modify the input image.</summary>
public static partial class Effects
{
    /// <summary>Copy one diagonally offset RGB channel and make affected pixels opaque. Leave the ten-pixel trailing borders alone.</summary>
    public static void Offset(RgbaImage image, int channel, int offset)
    {
        if ((uint)channel > 2) throw new ArgumentOutOfRangeException(nameof(channel));
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        var width = Math.Min(image.Width - 10, image.Width - 1 - offset);
        var height = Math.Min(image.Height - 10, image.Height - 1 - offset);
        if (width <= 0 || height <= 0) return;
        var pixels = image.Buffer;
        var shift = (image.Width + 1) * offset * 4;
        for (var y = 0; y < height; y++)
        {
            var start = y * image.Width * 4;
            for (var i = start; i < start + width * 4; i += 4)
            {
                pixels[i + channel] = pixels[i + shift + channel];
                pixels[i + 3] = 255;
            }
        }
    }

    /// <summary>Offset the red channel diagonally.</summary>
    public static void OffsetRed(RgbaImage image, int offset) => Offset(image, 0, offset);

    /// <summary>Offset the green channel diagonally.</summary>
    public static void OffsetGreen(RgbaImage image, int offset) => Offset(image, 1, offset);

    /// <summary>Offset the blue channel diagonally.</summary>
    public static void OffsetBlue(RgbaImage image, int offset) => Offset(image, 2, offset);

    /// <summary>Shift two channels in opposite horizontal directions using the in-place traversal.</summary>
    public static void MultipleOffsets(RgbaImage image, int offset, int first, int second)
    {
        if ((uint)first > 2) throw new ArgumentOutOfRangeException(nameof(first));
        if ((uint)second > 2) throw new ArgumentOutOfRangeException(nameof(second));
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (offset >= image.Width || offset >= image.Height) return;
        var pixels = image.Buffer;
        var shift = offset * 4;
        for (var y = 0; y < image.Height; y++)
        {
            var start = y * image.Width * 4;
            for (var x = 0; x < image.Width; x++)
            {
                var i = start + x * 4;
                if (x + offset < image.Width - 1 && y + offset < image.Height - 1)
                    pixels[i + first] = pixels[i + shift + first];
                if (x > offset && y > offset)
                    pixels[i + second] = pixels[i - shift + second];
            }
        }
    }

    /// <summary>Apply the original halftone threshold to the top-left pixel of each eligible two-by-two block.</summary>
    public static void Halftone(RgbaImage image)
    {
        var pixels = image.Buffer;
        var stride = image.Width * 4;
        for (var y = 0; y < image.Height - 4; y += 2)
        {
            for (var x = 0; x < image.Width - 4; x += 2)
            {
                var i = y * stride + x * 4;
                var sum = Grey(i) + Grey(i + stride) + Grey(i + 4) + Grey(i + stride + 4);
                // Only px1 is written back in 0.3.3. Its three brighter cases all yield white.
                pixels[i] = pixels[i + 1] = pixels[i + 2] = sum > 95 * 4 ? (byte)255 : (byte)0;
            }
        }

        double Grey(int i) => pixels[i] * 0.299 + pixels[i + 1] * 0.587 + pixels[i + 2] * 0.114;
    }

    /// <summary>Apply the first-pixel primary colour rule, retaining alpha and the last pixel.</summary>
    public static void Primary(RgbaImage image)
    {
        var pixels = image.Buffer;
        if (pixels.Length <= 4) return;
        var red = pixels[0] > 128 ? (byte)255 : (byte)0;
        // A high blue component sets green and retains blue in Photon 0.3.3.
        var green = pixels[1] > 128 || pixels[2] > 128 ? (byte)255 : (byte)0;
        var blue = pixels[2] > 128 ? pixels[2] : (byte)0;
        for (var i = 0; i < pixels.Length - 4; i += 4)
        {
            pixels[i] = red;
            pixels[i + 1] = green;
            pixels[i + 2] = blue;
        }
    }

    /// <summary>Emphasize green near cyan and make all pixels opaque.</summary>
    public static void Colorize(RgbaImage image)
    {
        var pixels = image.Buffer;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var r = pixels[i];
            var g = 255 - pixels[i + 1];
            var b = 255 - pixels[i + 2];
            if (r * r + g * g + b * b < 220 * 220)
            {
                pixels[i] >>= 1;
                pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] * 5 / 4);
                pixels[i + 2] >>= 1;
            }
            pixels[i + 3] = 255;
        }
    }

    /// <summary>Replace red values below 200 with their difference from 200.</summary>
    public static void Solarize(RgbaImage image)
    {
        var pixels = image.Buffer;
        var start = 0;
        if (PackedSimd.IsSupported)
        {
            var blocks = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels.AsSpan());
            var limit = Vector128.Create(200u).AsByte();
            for (var i = 0; i < blocks.Length; i++)
            {
                var value = blocks[i];
                var keep = PackedSimd.CompareGreaterThanOrEqual(value, limit);
                blocks[i] = (value & keep) | PackedSimd.SubtractSaturate(limit, value);
            }
            start = blocks.Length * 16;
        }
        for (var i = start; i < pixels.Length; i += 4)
            if (pixels[i] < 200) pixels[i] = (byte)(200 - pixels[i]);
    }

    /// <summary>Return an independent solarized image, leaving the input unchanged.</summary>
    public static RgbaImage SolarizeRetImg(RgbaImage image)
    {
        var copy = new RgbaImage(image.Pixels, image.Width, image.Height);
        Solarize(copy);
        return copy;
    }

    /// <summary>Adjust RGB brightness except on the final pixel. Only the low byte of the magnitude is used.</summary>
    public static void AdjustBrightness(RgbaImage image, short brightness) => Brightness(image, brightness % 256);

    /// <summary>Increase RGB brightness with saturation except on the final pixel.</summary>
    public static void IncBrightness(RgbaImage image, byte brightness) => Brightness(image, brightness);

    /// <summary>Decrease RGB brightness with saturation except on the final pixel.</summary>
    public static void DecBrightness(RgbaImage image, byte brightness) => Brightness(image, -brightness);

    private static void Brightness(RgbaImage image, int delta)
    {
        if (delta == 0 || image.Buffer.Length <= 4) return;
        var start = PixelMath.Adjust(image.Buffer.AsSpan(0, image.Buffer.Length - 4), delta, delta, delta);
        if (start > 0)
        {
            for (var i = start; i < image.Buffer.Length - 4; i++)
                if ((i & 3) != 3) image.Buffer[i] = (byte)Math.Clamp(image.Buffer[i] + delta, 0, 255);
            return;
        }
        Span<byte> table = stackalloc byte[256];
        for (var i = 0; i < table.Length; i++) table[i] = (byte)Math.Clamp(i + delta, 0, 255);
        var pixels = image.Buffer;
        for (var i = 0; i < pixels.Length - 4; i += 4)
        {
            pixels[i] = table[pixels[i]];
            pixels[i + 1] = table[pixels[i + 1]];
            pixels[i + 2] = table[pixels[i + 2]];
        }
    }

    /// <summary>Apply contrast in the range −255 to 255 and make all pixels opaque.</summary>
    public static void AdjustContrast(RgbaImage image, float contrast)
    {
        contrast = Math.Clamp(contrast, -255f, 255f);
        var factor = 259f * (contrast + 255f) / (255f * (259f - contrast));
        var offset = -128f * factor + 128f;
        Span<byte> table = stackalloc byte[256];
        for (var i = 0; i < table.Length; i++) table[i] = ColourSpaces.ToByte(i * factor + offset);
        var pixels = image.Buffer;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = table[pixels[i]];
            pixels[i + 1] = table[pixels[i + 1]];
            pixels[i + 2] = table[pixels[i + 2]];
            pixels[i + 3] = 255;
        }
    }

    /// <summary>Add independent unsigned channel offsets and make all pixels opaque.</summary>
    public static void Tint(RgbaImage image, uint red, uint green, uint blue)
    {
        var pixels = image.Buffer;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)Math.Min(255u, pixels[i] + red);
            pixels[i + 1] = (byte)Math.Min(255u, pixels[i + 1] + green);
            pixels[i + 2] = (byte)Math.Min(255u, pixels[i + 2] + blue);
            pixels[i + 3] = 255;
        }
    }

    /// <summary>Separate horizontal image strips with white bands.</summary>
    public static void HorizontalStrips(RgbaImage image, byte count) => ColorHorizontalStrips(image, count, new Rgb(255, 255, 255));

    /// <summary>Separate horizontal image strips with opaque coloured bands.</summary>
    public static void ColorHorizontalStrips(RgbaImage image, byte count, Rgb color) => Strips(image, count, color, true);

    /// <summary>Separate vertical image strips with white bands.</summary>
    public static void VerticalStrips(RgbaImage image, byte count) => ColorVerticalStrips(image, count, new Rgb(255, 255, 255));

    /// <summary>Separate vertical image strips with opaque coloured bands.</summary>
    public static void ColorVerticalStrips(RgbaImage image, byte count, Rgb color) => Strips(image, count, color, false);

    private static void Strips(RgbaImage image, byte count, Rgb color, bool horizontal)
    {
        if (count < 2 || image.Buffer.Length == 0) return;
        var dimension = horizontal ? image.Height : image.Width;
        var size = dimension / unchecked((byte)(2 * count - 1));
        if (size == 0) return;
        ReadOnlySpan<byte> rgba = [color.Red, color.Green, color.Blue, 255];
        var fill = MemoryMarshal.Read<uint>(rgba);
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        for (var band = 1; band < count; band++)
        {
            var start = (band * 2 - 1) * size;
            if (start >= dimension) break;
            var length = Math.Min(dimension - start, size);
            if (horizontal) pixels.Slice(start * image.Width, length * image.Width).Fill(fill);
            else
                for (var row = 0; row < pixels.Length; row += image.Width)
                    pixels.Slice(row + start, length).Fill(fill);
        }
    }

    /// <summary>Fill each block with its top-left RGBA pixel. Sizes below two leave the input unchanged.</summary>
    public static void Pixelize(RgbaImage image, int pixelSize)
    {
        if (pixelSize <= 1 || image.Buffer.Length == 0) return;
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        for (var y = 0; y < image.Height; y += pixelSize)
        {
            var end = y + Math.Min(image.Height - y, pixelSize);
            for (var x = 0; x < image.Width; x += pixelSize)
            {
                var color = pixels[y * image.Width + x];
                var length = Math.Min(image.Width - x, pixelSize);
                for (var row = y; row < end; row++)
                    pixels.Slice(row * image.Width + x, length).Fill(color);
            }
        }
    }

    /// <summary>Stretch RGB ranges using the blue-channel condition for green. Constant channels retain their values.</summary>
    public static void Normalize(RgbaImage image)
    {
        var pixels = image.Buffer;
        var constantBlue = false;
        for (var c = 2; c >= 0; c--)
        {
            if (c == 1 && constantBlue) continue;
            int min = 255, max = 0;
            for (var i = c; i < pixels.Length; i += 4)
            {
                min = Math.Min(min, pixels[i]);
                max = Math.Max(max, pixels[i]);
            }
            // Photon tests the blue range for both blue and green.
            if (c == 2) constantBlue = max == min;
            if (max <= min || max - min == 255) continue;
            for (var i = c; i < pixels.Length; i += 4)
                pixels[i] = (byte)((pixels[i] - min) * 255 / (max - min));
        }
    }

    /// <summary>Diffuse RGB quantization errors with the one-to-eight-bit depth and edge rules.</summary>
    public static void Dither(RgbaImage image, int depth)
    {
        var mask = (1 << (8 - Math.Clamp(depth, 1, 8))) - 1;
        if (mask == 0) return;
        var pixels = image.Buffer;
        var stride = image.Width * 4;
        for (var y = 0; y < image.Height - 1; y++)
        {
            for (var x = 0; x < image.Width - 1; x++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var i = y * stride + x * 4 + c;
                    var error = pixels[i] & mask;
                    pixels[i] -= (byte)error;
                    AddError(pixels, i + 4, error * 7 / 16);
                    // At x = 0 this reaches the current row's last pixel in 0.3.3.
                    AddError(pixels, i + stride - 4, error * 3 / 16);
                    AddError(pixels, i + stride, error * 5 / 16);
                    AddError(pixels, i + stride + 4, error / 16);
                }
            }
        }
    }

    private static void AddError(byte[] pixels, int i, int error) => pixels[i] = (byte)Math.Min(255, pixels[i] + error);

    /// <summary>Map integer luma onto the 256-step RGB gradient while preserving alpha.</summary>
    public static void Duotone(RgbaImage image, Rgb first, Rgb second)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        int start = 0;
        if (PackedSimd.IsSupported)
        {
            var vectors = MemoryMarshal.Cast<uint, Vector128<uint>>(pixels);
            var mask = Vector128.Create(255u);
            var baseRgb = Vector128.Create((uint)(first.Red | first.Green << 8 | first.Blue << 16));
            var dr = Vector128.Create(second.Red - first.Red);
            var dg = Vector128.Create(second.Green - first.Green);
            var db = Vector128.Create(second.Blue - first.Blue);
            for (int j = 0; j < vectors.Length; j++)
            {
                var value = vectors[j];
                var luma = (value & mask) * Vector128.Create(1063u) +
                    ((value >> 8) & mask) * Vector128.Create(3576u) +
                    ((value >> 16) & mask) * Vector128.Create(361u);
                // All sums are exact in f32. The reciprocal rounds upwards and
                // the maximum error stays below the smallest step of 1/5000.
                var t = PackedSimd.ConvertToInt32Saturate(PackedSimd.ConvertToSingle(luma.AsInt32()) * Vector128.Create(0.00020000001f));
                var delta = ((t * dr) >> 8) + (((t * dg) >> 8) << 8) + (((t * db) >> 8) << 16);
                vectors[j] = (value & Vector128.Create(0xff000000u)) | (baseRgb + delta.AsUInt32());
            }
            start = vectors.Length * 4;
            if (start == pixels.Length) return;
        }

        // Prepack the gradient so each output needs just one lookup and one pixel store.
        var r = BitConverter.IsLittleEndian ? 0 : 24;
        var g = BitConverter.IsLittleEndian ? 8 : 16;
        var b = BitConverter.IsLittleEndian ? 16 : 8;
        var alpha = BitConverter.IsLittleEndian ? 0xff000000u : 0xffu;
        Span<uint> gradient = stackalloc uint[256];
        for (var i = 0; i < gradient.Length; i++)
        {
            var inverse = 256 - i;
            var red = (uint)(first.Red * inverse + second.Red * i) >> 8;
            var green = (uint)(first.Green * inverse + second.Green * i) >> 8;
            var blue = (uint)(first.Blue * inverse + second.Blue * i) >> 8;
            gradient[i] = (red << r) | (green << g) | (blue << b);
        }
        for (var i = start; i < pixels.Length; i++)
        {
            var pixel = pixels[i];
            var index = ((byte)(pixel >> r) * 2126 + (byte)(pixel >> g) * 7152 + (byte)(pixel >> b) * 722) / 10000;
            pixels[i] = (pixel & alpha) | gradient[index];
        }
    }
}
