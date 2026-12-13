// Adapted from Dnet.Image and photon-rs 0.3.3 effects.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Copy a diagonally displaced channel (0–2), making affected pixels opaque and leaving the trailing ten-pixel borders.</summary>
    public ImageDocument16 Offset(int channel, int offset)
    {
        if ((uint)channel > 2) throw new ArgumentOutOfRangeException(nameof(channel));
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        int width = Math.Min(Width - 10, Width - 1 - offset);
        int height = Math.Min(Height - 10, Height - 1 - offset);
        if (width <= 0 || height <= 0) return this;
        int shift = (Width + 1) * offset * 4;
        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            src.CopyTo(dst);
            for (int y = 0; y < height; y++)
            {
                int start = y * Width * 4;
                for (int i = start; i < start + width * 4; i += 4)
                {
                    dst[i + channel] = src[i + shift + channel];
                    dst[i + 3] = ushort.MaxValue;
                }
            }
        });
    }

    /// <summary>Offset the red channel diagonally.</summary>
    public ImageDocument16 OffsetRed(int offset) => Offset(0, offset);

    /// <summary>Offset the green channel diagonally.</summary>
    public ImageDocument16 OffsetGreen(int offset) => Offset(1, offset);

    /// <summary>Offset the blue channel diagonally.</summary>
    public ImageDocument16 OffsetBlue(int offset) => Offset(2, offset);

    /// <summary>Shift two RGB channels horizontally using the left-to-right traversal on a copy.</summary>
    public ImageDocument16 MultipleOffsets(int offset, int first, int second)
    {
        if ((uint)first > 2) throw new ArgumentOutOfRangeException(nameof(first));
        if ((uint)second > 2) throw new ArgumentOutOfRangeException(nameof(second));
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (offset == 0 || offset >= Width || offset >= Height) return this;
        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            src.CopyTo(dst);
            int shift = offset * 4;
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int i = (y * Width + x) * 4;
                if (x + offset < Width - 1 && y + offset < Height - 1)
                    dst[i + first] = dst[i + shift + first];
                if (x > offset && y > offset)
                    dst[i + second] = dst[i - shift + second];
            }
        });
    }

    /// <summary>Threshold the top-left RGB sample of each eligible two-by-two block.</summary>
    public ImageDocument16 Halftone()
    {
        if (Width <= 4 || Height <= 4) return this;
        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            static int Grey(ReadOnlySpan<ushort> p, int i) => 299 * p[i] + 587 * p[i + 1] + 114 * p[i + 2];
            src.CopyTo(dst);
            int stride = Width * 4;
            for (int y = 0; y < Height - 4; y += 2)
            for (int x = 0; x < Width - 4; x += 2)
            {
                int i = y * stride + x * 4;
                int total = Grey(src, i) + Grey(src, i + 4) + Grey(src, i + stride) + Grey(src, i + stride + 4);
                dst[i] = dst[i + 1] = dst[i + 2] = total > 95 * 257 * 4000 ? ushort.MaxValue : (ushort)0;
            }
        });
    }

    /// <summary>Apply the first-pixel primary colour rule, retaining alpha and the last pixel.</summary>
    public ImageDocument16 Primary() => ProcessFrames(Width, Height, BitDepth, (src, dst) =>
    {
        const int threshold = 128 * 257;
        ushort red = src[0] > threshold ? ushort.MaxValue : (ushort)0;
        ushort green = src[1] > threshold || src[2] > threshold ? ushort.MaxValue : (ushort)0;
        ushort blue = src[2] > threshold ? src[2] : (ushort)0;
        for (int i = 0; i < src.Length - 4; i += 4)
        {
            dst[i] = red;
            dst[i + 1] = green;
            dst[i + 2] = blue;
            dst[i + 3] = src[i + 3];
        }
        src[^4..].CopyTo(dst[^4..]);
    });

    /// <summary>Emphasize green near cyan and make all pixels opaque.</summary>
    public ImageDocument16 Colorize() => ProcessFrames(Width, Height, 16, (src, dst) =>
    {
        const long radius = 220 * 257;
        for (int i = 0; i < src.Length; i += 4)
        {
            long r = src[i], g = 65535 - src[i + 1], b = 65535 - src[i + 2];
            if (r * r + g * g + b * b < radius * radius)
            {
                dst[i] = (ushort)(src[i] >> 1);
                dst[i + 1] = (ushort)Math.Min(65535, src[i + 1] * 5 / 4);
                dst[i + 2] = (ushort)(src[i + 2] >> 1);
            }
            else src.Slice(i, 3).CopyTo(dst[i..]);
            dst[i + 3] = ushort.MaxValue;
        }
    });

    /// <summary>Reflect red samples strictly below 51,400 around half that threshold.</summary>
    public ImageDocument16 Solarize() => ProcessFrames(Width, Height, 16, (src, dst) =>
    {
        const int threshold = 200 * 257;
        src.CopyTo(dst);
        for (int i = 0; i < dst.Length; i += 4)
            if (src[i] < threshold) dst[i] = (ushort)(threshold - src[i]);
    });

    /// <summary>Returning variant of Solarize. Both methods return independent pixel buffers.</summary>
    public ImageDocument16 SolarizeRetImg() => Solarize();

    /// <summary>Add a signed RGB offset in 16-bit sample units, except on the last pixel of each frame.</summary>
    public ImageDocument16 AdjustBrightness(int brightness)
    {
        if (brightness is < -65535 or > 65535) throw new ArgumentOutOfRangeException(nameof(brightness));
        if (brightness == 0 || (Width == 1 && Height == 1)) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            for (int i = 0; i < src.Length - 4; i += 4)
            {
                dst[i] = ClampSample(src[i] + brightness);
                dst[i + 1] = ClampSample(src[i + 1] + brightness);
                dst[i + 2] = ClampSample(src[i + 2] + brightness);
                dst[i + 3] = src[i + 3];
            }
            src[^4..].CopyTo(dst[^4..]);
        });
    }

    private static ushort ClampSample(int value) => (ushort)Math.Clamp(value, 0, 65535);

    /// <summary>Increase brightness in 16-bit sample units with saturation.</summary>
    public ImageDocument16 IncBrightness(ushort brightness) => AdjustBrightness(brightness);

    /// <summary>Decrease brightness in 16-bit sample units with saturation.</summary>
    public ImageDocument16 DecBrightness(ushort brightness) => AdjustBrightness(-brightness);

    /// <summary>Apply contrast on the −255 to 255 scale and make all pixels opaque.</summary>
    public ImageDocument16 AdjustContrast(double contrast)
    {
        if (!double.IsFinite(contrast)) throw new ArgumentOutOfRangeException(nameof(contrast));
        contrast = Math.Clamp(contrast, -255, 255);
        double factor = 259 * (contrast + 255) / (255 * (259 - contrast));
        const int pivot = 128 * 257;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            for (int i = 0; i < src.Length; i += 4)
            {
                dst[i] = RoundSample((src[i] - pivot) * factor + pivot);
                dst[i + 1] = RoundSample((src[i + 1] - pivot) * factor + pivot);
                dst[i + 2] = RoundSample((src[i + 2] - pivot) * factor + pivot);
                dst[i + 3] = ushort.MaxValue;
            }
        });
    }

    /// <summary>Add unsigned 16-bit channel offsets and make all pixels opaque.</summary>
    public ImageDocument16 Tint(ushort red, ushort green, ushort blue) =>
        ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            for (int i = 0; i < src.Length; i += 4)
            {
                dst[i] = ClampSample(src[i] + red);
                dst[i + 1] = ClampSample(src[i + 1] + green);
                dst[i + 2] = ClampSample(src[i + 2] + blue);
                dst[i + 3] = ushort.MaxValue;
            }
        });

    /// <summary>Separate horizontal strips with opaque white bands.</summary>
    public ImageDocument16 HorizontalStrips(byte count) => ColorHorizontalStrips(count, new(65535, 65535, 65535));

    /// <summary>Separate horizontal strips with an opaque colour.</summary>
    public ImageDocument16 ColorHorizontalStrips(byte count, Rgb16 color) => Strips(count, color, true);

    /// <summary>Separate vertical strips with opaque white bands.</summary>
    public ImageDocument16 VerticalStrips(byte count) => ColorVerticalStrips(count, new(65535, 65535, 65535));

    /// <summary>Separate vertical strips with an opaque colour.</summary>
    public ImageDocument16 ColorVerticalStrips(byte count, Rgb16 color) => Strips(count, color, false);

    private ImageDocument16 Strips(byte count, Rgb16 color, bool horizontal)
    {
        if (count < 2) return this;
        int dimension = horizontal ? Height : Width;
        int size = dimension / (2 * count - 1);
        if (size == 0) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            src.CopyTo(dst);
            ReadOnlySpan<ushort> rgba = [color.Red, color.Green, color.Blue, ushort.MaxValue];
            ulong fill = MemoryMarshal.Cast<ushort, ulong>(rgba)[0];
            var pixels = MemoryMarshal.Cast<ushort, ulong>(dst);
            for (int band = 1; band < count; band++)
            {
                int start = (band * 2 - 1) * size;
                if (horizontal) pixels.Slice(start * Width, size * Width).Fill(fill);
                else
                    for (int row = 0; row < pixels.Length; row += Width)
                        pixels.Slice(row + start, size).Fill(fill);
            }
        });
    }

    /// <summary>Copy the top-left RGBA sample across each block, including partial edge blocks.</summary>
    public ImageDocument16 Pixelize(int pixelSize)
    {
        if (pixelSize <= 1) return this;
        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            var input = MemoryMarshal.Cast<ushort, ulong>(src);
            var output = MemoryMarshal.Cast<ushort, ulong>(dst);
            for (int y = 0; y < Height; y += pixelSize)
            {
                int end = y + Math.Min(Height - y, pixelSize);
                for (int x = 0; x < Width; x += pixelSize)
                {
                    ulong value = input[y * Width + x];
                    int length = Math.Min(Width - x, pixelSize);
                    for (int row = y; row < end; row++) output.Slice(row * Width + x, length).Fill(value);
                }
            }
        });
    }

    /// <summary>Stretch RGB ranges in each frame. A constant blue channel also disables green stretching.</summary>
    public ImageDocument16 Normalize() => ProcessFrames(Width, Height, 16, (src, dst) =>
    {
        src.CopyTo(dst);
        bool constantBlue = false;
        for (int c = 2; c >= 0; c--)
        {
            if (c == 1 && constantBlue) continue;
            int min = 65535, max = 0;
            for (int i = c; i < src.Length; i += 4)
            {
                min = Math.Min(min, src[i]);
                max = Math.Max(max, src[i]);
            }
            if (c == 2) constantBlue = max == min;
            if (max == min || max - min == 65535) continue;
            uint range = (uint)(max - min);
            for (int i = c; i < src.Length; i += 4)
                dst[i] = (ushort)((uint)(src[i] - min) * 65535u / range);
        }
    });

    /// <summary>Diffuse RGB quantization errors at depths from 1 to 16 using the edge rules.</summary>
    public ImageDocument16 Dither(int depth)
    {
        int mask = (1 << (16 - Math.Clamp(depth, 1, 16))) - 1;
        if (mask == 0 || Width == 1 || Height == 1) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            src.CopyTo(dst);
            int stride = Width * 4;
            for (int y = 0; y < Height - 1; y++)
            for (int x = 0; x < Width - 1; x++)
            for (int c = 0; c < 3; c++)
            {
                int i = y * stride + x * 4 + c;
                int error = dst[i] & mask;
                dst[i] -= (ushort)error;
                dst[i + 4] = ClampSample(dst[i + 4] + error * 7 / 16);
                // At x = 0 the lower-left neighbour is the last pixel of the current row in Photon.
                dst[i + stride - 4] = ClampSample(dst[i + stride - 4] + error * 3 / 16);
                dst[i + stride] = ClampSample(dst[i + stride] + error * 5 / 16);
                dst[i + stride + 4] = ClampSample(dst[i + stride + 4] + error / 16);
            }
        });
    }

    /// <summary>Map integer luma onto a 65,536-step RGB gradient while preserving alpha.</summary>
    public ImageDocument16 Duotone(Rgb16 first, Rgb16 second) => ProcessFrames(Width, Height, 16, (src, dst) =>
    {
        for (int i = 0; i < src.Length; i += 4)
        {
            uint t = (uint)((src[i] * 2126 + src[i + 1] * 7152 + src[i + 2] * 722) / 10000);
            uint inverse = 65536 - t;
            dst[i] = (ushort)((first.Red * inverse + second.Red * t) >> 16);
            dst[i + 1] = (ushort)((first.Green * inverse + second.Green * t) >> 16);
            dst[i + 2] = (ushort)((first.Blue * inverse + second.Blue * t) >> 16);
            dst[i + 3] = src[i + 3];
        }
    });
}
