using System;
using System.Runtime.InteropServices;
using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

internal static class Spatial16Scene
{
    private static readonly ImageDocument16 Source = new ImageDocument16([Photography16Scene.Source],
        cicp: new(9, 16, 0, true)).Crop(1, 1, 641, 361);

    internal static byte[] Render(int operation)
    {
        if (operation == 0) return AllOperations();
        var result = operation switch
        {
            1 => Source.Resize(320, 180),
            2 => Source.Rotate(90),
            3 => Source.Sharpen(),
            4 => Source.GaussianBlur(4),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        return MemoryMarshal.AsBytes(result[0].Pixels).ToArray();
    }

    private static byte[] AllOperations()
    {
        var image = Source.Crop(123, 108, 146, 125);
        Rgba16 colour = new(111, 222, 333, 444);
        ImageDocument16[] results =
        [
            image.FlipH(), image.FlipV(), image.Rotate(-90), image.Rotate(180), image.Rotate(-17.5),
            image.ShearX(-0.2), image.ShearY(0.35), image.SeamCarve(20, 15),
            image.PaddingLeft(2, colour), image.PaddingRight(3, colour), image.PaddingTop(4, colour),
            image.PaddingBottom(5, colour), image.PaddingUniform(3, colour), image.Resample(11, 25),
            image.Resize(11, 25, SamplingFilter.Nearest), image.Resize(11, 25, SamplingFilter.Triangle),
            image.Resize(11, 25, SamplingFilter.CatmullRom), image.Resize(11, 25, SamplingFilter.Gaussian),
            image.Resize(11, 25, SamplingFilter.Lanczos3), image.BoxBlur(), image.NoiseReduction(),
            image.Sharpen(), image.EdgeDetection(), image.Identity(), image.DetectHorizontalLines(),
            image.DetectVerticalLines(), image.Detect45DegLines(), image.Detect135DegLines(), image.Laplace(),
            image.EdgeOne(), image.Emboss(), image.SobelHorizontal(), image.PrewittHorizontal(),
            image.SobelVertical(), image.SobelGlobal(), image.GaussianBlur(2)
        ];
        int length = 0;
        foreach (var item in results) length += 2 + item[0].Pixels.Length;
        var samples = new ushort[length];
        int offset = 0;
        foreach (var item in results)
        {
            samples[offset++] = (ushort)item.Width;
            samples[offset++] = (ushort)item.Height;
            item[0].Pixels.CopyTo(samples.AsSpan(offset));
            offset += item[0].Pixels.Length;
        }
        return MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
    }
}
