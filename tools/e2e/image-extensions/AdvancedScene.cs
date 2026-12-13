#if !INCLUDE_UHD
using System;
using System.IO;
using System.Runtime.InteropServices;
using Dnet.Image;
using Dnet.Image.Advanced;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

// Desktop and AOT use identical fixtures and operation parameters.
internal static class AdvancedScene
{
    internal const int Width = 160, Height = 96;
    private static readonly ushort[] Wide = new ushort[Width * Height * 4];
    private static readonly byte[] Narrow = new byte[Wide.Length];
    private static readonly byte[] Mask = new byte[Width * Height];
    private static readonly byte[] Png8, Png16;
    private static readonly byte[] Raw16;

    static AdvancedScene()
    {
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int p = (y * Width + x) * 4;
            int value = ((y + 24 - x / 10) % 12 < 3 || (x is > 36 and < 64 && y is > 30 and < 62))
                ? 1200 : 51000;
            for (int c = 0; c < 3; c++)
                Wide[p + c] = (ushort)(value + ((x * 71 + y * 113 + c * 2971) % 10000));
            Wide[p + 3] = (ushort)(x < 6 ? x * 10000 : 65535);
            for (int c = 0; c < 4; c++) Narrow[p + c] = (byte)((Wide[p + c] + 128) / 257);
            if (x is >= 75 and <= 84 && y is >= 34 and <= 51) Mask[y * Width + x] = 1;
        }
        Png8 = new ImageDocument(new RgbaImage(Narrow, Width, Height)).Encode(ImageFileFormat.Png);
        Png16 = new ImageDocument16([new ImageFrame16(Wide, Width, Height)]).Encode(ImageFileFormat.Png);
        Raw16 = MemoryMarshal.AsBytes(Wide.AsSpan()).ToArray();
    }

    private static byte[] Metrics(ImageComparison result)
    {
        double[] scores = [result.DifferentPixels, result.MaximumDifference, result.MeanAbsoluteError,
            result.MeanSquaredError, result.Psnr, result.Ssim];
        for (int i = 0; i < scores.Length; i++) scores[i] = Math.Round(scores[i] * 1e7) / 1e7;
        return MemoryMarshal.AsBytes(scores.AsSpan()).ToArray();
    }

    private static byte[] Lines(ImageLine[] lines)
    {
        var data = new double[lines.Length * 3];
        for (int i = 0; i < lines.Length; i++)
        {
            data[i * 3] = lines[i].AngleDegrees;
            data[i * 3 + 1] = lines[i].Distance;
            data[i * 3 + 2] = lines[i].Votes;
        }
        return MemoryMarshal.AsBytes(data.AsSpan()).ToArray();
    }

    private static byte[] Corners(ImageCorner[] corners)
    {
        var data = new double[corners.Length * 3];
        for (int i = 0; i < corners.Length; i++)
        {
            data[i * 3] = corners[i].X;
            data[i * 3 + 1] = corners[i].Y;
            data[i * 3 + 2] = corners[i].Score;
        }
        return MemoryMarshal.AsBytes(data.AsSpan()).ToArray();
    }

    internal static byte[] Render(int id) => id >= 12 ? Render16(id - 12) : Render8(id);

    private static byte[] Render8(int op)
    {
        if (op == 10 || op == 11)
        {
            using var source = new MemoryStream(op == 10 ? Png8 : Narrow);
            using var target = new MemoryStream();
            if (op == 10) ImageStreaming.TransformPng8(source, target, Invert, blockRows: 7);
            else ImageStreaming.TransformRaw8(source, target, Width, Height, Invert, blockRows: 7);
            return target.ToArray();
        }
        var pixels = Narrow.AsSpan().ToArray();
        switch (op)
        {
            case 0: AdvancedImage.EqualizeHistogram(pixels, Width, Height); break;
            case 1: AdvancedImage.Clahe(pixels, Width, Height, 32); break;
            case 2: AdvancedImage.Morphology(pixels, Width, Height, MorphologyOperation.Open, 3); break;
            case 3:
                for (int i = 0; i < pixels.Length; i += 4) pixels[i] ^= 4;
                return Metrics(AdvancedImage.Compare(Narrow, pixels, Width, Height));
            case 4: AdvancedImage.BilateralFilter(pixels, Width, Height); break;
            case 5: AdvancedImage.Deconvolve(pixels, Width, Height, iterations: 3); break;
            case 6: AdvancedImage.Inpaint(pixels, Width, Height, Mask); break;
            case 7: AdvancedImage.Deskew(pixels, Width, Height); break;
            case 8: return Lines(AdvancedImage.DetectLines(pixels, Width, Height));
            case 9: return Corners(AdvancedImage.DetectCorners(pixels, Width, Height));
            default: throw new ArgumentOutOfRangeException(nameof(op));
        }
        return pixels;

        static void Invert(Span<byte> data, int width, int firstRow, int rows)
        {
            for (int i = 0; i < data.Length; i += 4) data[i] ^= byte.MaxValue;
        }
    }

    private static byte[] Render16(int op)
    {
        if (op == 10 || op == 11)
        {
            using var source = new MemoryStream(op == 10 ? Png16 : Raw16);
            using var target = new MemoryStream();
            if (op == 10) ImageStreaming.TransformPng16(source, target, Invert, blockRows: 7);
            else ImageStreaming.TransformRaw16(source, target, Width, Height, Invert, blockRows: 7);
            return target.ToArray();
        }
        var pixels = Wide.AsSpan().ToArray();
        switch (op)
        {
            case 0: AdvancedImage.EqualizeHistogram(pixels, Width, Height); break;
            case 1: AdvancedImage.Clahe(pixels, Width, Height, 32); break;
            case 2: AdvancedImage.Morphology(pixels, Width, Height, MorphologyOperation.Open, 3); break;
            case 3:
                for (int i = 0; i < pixels.Length; i += 4) pixels[i] ^= 1024;
                return Metrics(AdvancedImage.Compare(Wide, pixels, Width, Height));
            case 4: AdvancedImage.BilateralFilter(pixels, Width, Height); break;
            case 5: AdvancedImage.Deconvolve(pixels, Width, Height, iterations: 3); break;
            case 6: AdvancedImage.Inpaint(pixels, Width, Height, Mask); break;
            case 7: AdvancedImage.Deskew(pixels, Width, Height); break;
            case 8: return Lines(AdvancedImage.DetectLines(pixels, Width, Height));
            case 9: return Corners(AdvancedImage.DetectCorners(pixels, Width, Height));
            default: throw new ArgumentOutOfRangeException(nameof(op));
        }
        return MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();

        static void Invert(Span<ushort> data, int width, int firstRow, int rows)
        {
            for (int i = 0; i < data.Length; i += 4) data[i] ^= ushort.MaxValue;
        }
    }
}
#endif
