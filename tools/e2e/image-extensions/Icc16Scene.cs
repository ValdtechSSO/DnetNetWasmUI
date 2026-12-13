using System;
using System.Runtime.InteropServices;
using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

internal static class Icc16Scene
{
    internal static readonly IccProfile[] Profiles =
        [IccProfile.Srgb, IccProfile.DisplayP3, IccProfile.LinearSrgb, IccProfile.A98Rgb, IccProfile.Rec2020];

    internal static readonly ImageDocument16 Source =
        new([Remaining16Scene.Image[0]], metadata: new ImageMetadata(icc: IccProfile.Srgb.Bytes));
    private static readonly RgbTransform16 ToP3 = new(IccProfile.Srgb, IccProfile.DisplayP3);
    private static readonly RgbTransform16 ToSrgb = new(IccProfile.DisplayP3, IccProfile.Srgb);
    private static readonly RgbTransform16 ToRec = new(IccProfile.Srgb, IccProfile.Rec2020);
    private static readonly ImageDocument16 P3 = Source.ConvertIcc(ToP3);

    internal static ushort[] Grid()
    {
        var grid = new ushort[17 * 17 * 17 * 4];
        int p = 0;
        for (int r = 0; r <= 16; r++)
        for (int g = 0; g <= 16; g++)
        for (int b = 0; b <= 16; b++)
        {
            grid[p++] = (ushort)((r * 65535 + 8) / 16);
            grid[p++] = (ushort)((g * 65535 + 8) / 16);
            grid[p++] = (ushort)((b * 65535 + 8) / 16);
            grid[p] = unchecked((ushort)((p - 3) * 157));
            p++;
        }
        return grid;
    }

    private static byte[] AllPairs()
    {
        var grid = Grid();
        var result = new ushort[grid.Length * Profiles.Length * Profiles.Length];
        int offset = 0;
        foreach (var source in Profiles)
        foreach (var destination in Profiles)
        {
            var pixels = result.AsSpan(offset, grid.Length);
            grid.AsSpan().CopyTo(pixels);
            new RgbTransform16(source, destination).ApplyInPlace(pixels);
            offset += grid.Length;
        }
        return MemoryMarshal.AsBytes(result.AsSpan()).ToArray();
    }

    internal static byte[] Adjust(int profile)
    {
        var doc = new ImageDocument16([new ImageFrame16(Grid(), 289, 17)],
            metadata: new ImageMetadata(icc: Profiles[profile].Bytes));
        var adjusted = doc.AdjustPhoto(-0.5, 15, 128, 65000, 1.1).WhiteBalance()
            .HueRotateLch(0.125).SaturateHsluv(0.2).SelectiveLighten(new Rgb16(30000, 15000, 32767), 0.1)
            .ApplyGradient();
        if (!adjusted.Metadata.Icc.SequenceEqual(doc.Metadata.Icc)) throw new InvalidOperationException();
        return MemoryMarshal.AsBytes(adjusted[0].Pixels).ToArray();
    }

    internal static byte[] Render(int operation)
    {
        if (operation == 0) return AllPairs();
        var document = operation switch
        {
            1 or 5 => Source.ConvertIcc(ToP3),
            2 => Source.ConvertIcc(RgbTransform16.FromMetadata(Source.Metadata, IccProfile.DisplayP3)),
            3 => P3.ConvertIcc(ToSrgb),
            4 => Source.ConvertIcc(ToRec),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        return operation == 5 ? document.Encode(ImageFileFormat.Png) : MemoryMarshal.AsBytes(document[0].Pixels).ToArray();
    }
}
