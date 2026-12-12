// C# adaptation of photon-rs 0.3.3 filters.rs and monochrome.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Photon;

/// <summary>In-place Photon presets, including the case-sensitive filter name dispatcher.</summary>
public static class Filters
{
    /// <summary>Invert blue values below 255.</summary>
    public static void Neue(PhotonImage image)
    {
        var pixels = image.Buffer;
        for (var i = 2; i < pixels.Length; i += 4)
            if (pixels[i] < 255) pixels[i] = (byte)(255 - pixels[i]);
    }

    /// <summary>Invert red and green.</summary>
    public static void Lix(PhotonImage image) => InvertPair(image, 1);

    /// <summary>Invert red and blue.</summary>
    public static void Ryo(PhotonImage image) => InvertPair(image, 2);

    private static void InvertPair(PhotonImage image, int other)
    {
        var mask = 255u | (255u << (8 * other));
        if (!BitConverter.IsLittleEndian) mask = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(mask);
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        var start = 0;
        if (PackedSimd.IsSupported)
        {
            var blocks = MemoryMarshal.Cast<uint, Vector128<uint>>(pixels);
            var pair = Vector128.Create(mask);
            for (var i = 0; i < blocks.Length; i++) blocks[i] ^= pair;
            start = blocks.Length * 4;
        }
        for (var i = start; i < pixels.Length; i++) pixels[i] ^= mask;
    }

    /// <summary>Apply a preset by its original lowercase name. Unrecognized names use mauve.</summary>
    public static void Filter(PhotonImage image, string name)
    {
        switch (name)
        {
            case "oceanic": ColourSpaces.MixWithColour(image, new Rgb(0, 89, 173), 0.2f); break;
            case "islands": ColourSpaces.MixWithColour(image, new Rgb(0, 24, 95), 0.2f); break;
            case "marine": ColourSpaces.MixWithColour(image, new Rgb(0, 14, 119), 0.2f); break;
            case "seagreen": ColourSpaces.MixWithColour(image, new Rgb(0, 68, 62), 0.2f); break;
            case "flagblue": ColourSpaces.MixWithColour(image, new Rgb(0, 0, 131), 0.2f); break;
            case "diamante": ColourSpaces.MixWithColour(image, new Rgb(30, 82, 87), 0.1f); break;
            case "liquid": ColourSpaces.MixWithColour(image, new Rgb(0, 10, 75), 0.2f); break;
            case "radio": Monochrome(image, new Rgb(5, 40, 20)); break;
            case "twenties": Monochrome(image, new Rgb(18, 12, 20)); break;
            case "rosetint": Monochrome(image, new Rgb(80, 20, 31)); break;
            case "bluechrome": Monochrome(image, new Rgb(20, 30, 60)); break;
            case "vintage": ColourSpaces.MixWithColour(image, new Rgb(120, 70, 13), 0.2f); break;
            case "perfume": ColourSpaces.MixWithColour(image, new Rgb(80, 40, 120), 0.2f); break;
            case "serenity": ColourSpaces.MixWithColour(image, new Rgb(10, 40, 90), 0.2f); break;
            case "golden": Golden(image); break;
            case "pastel_pink": PastelPink(image); break;
            case "cali": Cali(image); break;
            case "dramatic": Dramatic(image); break;
            case "firenze": Firenze(image); break;
            case "obsidian": Obsidian(image); break;
            case "lofi": Lofi(image); break;
            case "mauve":
            default: Monochrome(image, new Rgb(90, 40, 80)); break;
        }
    }

    private static void Monochrome(PhotonImage image, Rgb tint = default) =>
        Dnet.Photon.Monochrome.Apply(image, tint.Red, tint.Green, tint.Blue);

    /// <summary>Increase contrast and HSL saturation.</summary>
    public static void Lofi(PhotonImage image)
    {
        Effects.AdjustContrast(image, 30);
        ColourSpaces.SaturateHsl(image, 0.2f);
    }

    /// <summary>Apply the pastel pink channel offsets and contrast.</summary>
    public static void PastelPink(PhotonImage image)
    {
        Channels.AlterChannels(image, 80, 12, 20);
        Effects.AdjustContrast(image, 30);
    }

    /// <summary>Mix in golden orange and increase contrast.</summary>
    public static void Golden(PhotonImage image)
    {
        ColourSpaces.MixWithColour(image, new Rgb(235, 145, 50), 0.2f);
        Effects.AdjustContrast(image, 30);
    }

    /// <summary>Apply the warm Cali tint and contrast.</summary>
    public static void Cali(PhotonImage image)
    {
        ColourSpaces.MixWithColour(image, new Rgb(255, 45, 75), 0.1f);
        Effects.AdjustContrast(image, 50);
    }

    /// <summary>Convert to high-contrast greyscale.</summary>
    public static void Dramatic(PhotonImage image)
    {
        Monochrome(image);
        Effects.AdjustContrast(image, 60);
    }

    /// <summary>Mix a tint into greyscale and increase contrast.</summary>
    public static void MonochromeTint(PhotonImage image, Rgb color)
    {
        Monochrome(image);
        ColourSpaces.MixWithColour(image, color, 0.4f);
        Effects.AdjustContrast(image, 60);
    }

    /// <summary>Apply the Violette duotone gradient.</summary>
    public static void DuotoneViolette(PhotonImage image) => Effects.Duotone(image, new Rgb(16, 228, 248), new Rgb(116, 54, 221));

    /// <summary>Apply the Horizon duotone gradient.</summary>
    public static void DuotoneHorizon(PhotonImage image) => Effects.Duotone(image, new Rgb(169, 167, 132), new Rgb(150, 24, 149));

    /// <summary>Map luma from the supplied tint towards dark violet.</summary>
    public static void DuotoneTint(PhotonImage image, Rgb color) => Effects.Duotone(image, color, new Rgb(68, 61, 76));

    /// <summary>Apply the Lilac duotone gradient.</summary>
    public static void DuotoneLilac(PhotonImage image) => Effects.Duotone(image, new Rgb(45, 3, 3), new Rgb(163, 134, 224));

    /// <summary>Apply the Ochre duotone gradient.</summary>
    public static void DuotoneOchre(PhotonImage image) => Effects.Duotone(image, new Rgb(25, 36, 88), new Rgb(236, 119, 0));

    /// <summary>Apply the Firenze mix, brightness and contrast in that order.</summary>
    public static void Firenze(PhotonImage image)
    {
        ColourSpaces.MixWithColour(image, new Rgb(255, 47, 78), 0.1f);
        Effects.IncBrightness(image, 30);
        Effects.AdjustContrast(image, 50);
    }

    /// <summary>Convert to greyscale and raise contrast by 25.</summary>
    public static void Obsidian(PhotonImage image)
    {
        Monochrome(image);
        Effects.AdjustContrast(image, 25);
    }
}
