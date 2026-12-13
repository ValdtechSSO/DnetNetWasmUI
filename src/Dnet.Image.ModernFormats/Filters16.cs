// Adapted from Dnet.Image and photon-rs 0.3.3 filters.rs and monochrome.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Invert blue values below 65,535.</summary>
    public ImageDocument16 Neue() => ProcessFrames(Width, Height, BitDepth, (src, dst) =>
    {
        src.CopyTo(dst);
        for (int i = 2; i < src.Length; i += 4)
            if (src[i] != ushort.MaxValue) dst[i] = (ushort)(65535 - src[i]);
    });

    /// <summary>Invert red and green.</summary>
    public ImageDocument16 Lix() => InvertPair(1);

    /// <summary>Invert red and blue.</summary>
    public ImageDocument16 Ryo() => InvertPair(2);

    private ImageDocument16 InvertPair(int other) => ProcessFrames(Width, Height, BitDepth, (src, dst) =>
    {
        src.CopyTo(dst);
        for (int i = 0; i < src.Length; i += 4)
        {
            dst[i] = (ushort)(65535 - src[i]);
            dst[i + other] = (ushort)(65535 - src[i + other]);
        }
    });

    // The palette constants are defined on Photon's byte scale. Only the constants need expansion.
    private static Rgb16 PresetColour(byte r, byte g, byte b) =>
        new((ushort)(r * 257), (ushort)(g * 257), (ushort)(b * 257));

    /// <summary>Apply a preset by its original lowercase name. Unrecognized names use mauve.</summary>
    public ImageDocument16 Filter(string name) => name switch
    {
        "oceanic" => MixWithColour(PresetColour(0, 89, 173), 0.2),
        "islands" => MixWithColour(PresetColour(0, 24, 95), 0.2),
        "marine" => MixWithColour(PresetColour(0, 14, 119), 0.2),
        "seagreen" => MixWithColour(PresetColour(0, 68, 62), 0.2),
        "flagblue" => MixWithColour(PresetColour(0, 0, 131), 0.2),
        "diamante" => MixWithColour(PresetColour(30, 82, 87), 0.1),
        "liquid" => MixWithColour(PresetColour(0, 10, 75), 0.2),
        "radio" => TintedMean(PresetColour(5, 40, 20)),
        "twenties" => TintedMean(PresetColour(18, 12, 20)),
        "rosetint" => TintedMean(PresetColour(80, 20, 31)),
        "bluechrome" => TintedMean(PresetColour(20, 30, 60)),
        "vintage" => MixWithColour(PresetColour(120, 70, 13), 0.2),
        "perfume" => MixWithColour(PresetColour(80, 40, 120), 0.2),
        "serenity" => MixWithColour(PresetColour(10, 40, 90), 0.2),
        "golden" => Golden(),
        "pastel_pink" => PastelPink(),
        "cali" => Cali(),
        "dramatic" => Dramatic(),
        "firenze" => Firenze(),
        "obsidian" => Obsidian(),
        "lofi" => Lofi(),
        _ => TintedMean(PresetColour(90, 40, 80))
    };

    private ImageDocument16 TintedMean(Rgb16 tint = default) => ProcessFrames(Width, Height, 16, (src, dst) =>
    {
        for (int i = 0; i < src.Length; i += 4)
        {
            int mean = (src[i] + src[i + 1] + src[i + 2]) / 3;
            dst[i] = ClampSample(mean + tint.Red);
            dst[i + 1] = ClampSample(mean + tint.Green);
            dst[i + 2] = ClampSample(mean + tint.Blue);
            dst[i + 3] = src[i + 3];
        }
    });

    /// <summary>Increase contrast and HSL saturation.</summary>
    public ImageDocument16 Lofi() => AdjustContrast(30).SaturateHsl(0.2);

    /// <summary>Apply the pastel pink channel offsets and contrast.</summary>
    public ImageDocument16 PastelPink() => Tint(80 * 257, 12 * 257, 20 * 257).AdjustContrast(30);

    /// <summary>Mix in golden orange and increase contrast.</summary>
    public ImageDocument16 Golden() => MixWithColour(PresetColour(235, 145, 50), 0.2).AdjustContrast(30);

    /// <summary>Apply the warm Cali tint and contrast.</summary>
    public ImageDocument16 Cali() => MixWithColour(PresetColour(255, 45, 75), 0.1).AdjustContrast(50);

    /// <summary>Convert to high-contrast greyscale.</summary>
    public ImageDocument16 Dramatic() => TintedMean().AdjustContrast(60);

    /// <summary>Mix a tint into greyscale and increase contrast.</summary>
    public ImageDocument16 MonochromeTint(Rgb16 color) => TintedMean().MixWithColour(color, 0.4).AdjustContrast(60);

    /// <summary>Apply the Violette duotone gradient.</summary>
    public ImageDocument16 DuotoneViolette() => Duotone(PresetColour(16, 228, 248), PresetColour(116, 54, 221));

    /// <summary>Apply the Horizon duotone gradient.</summary>
    public ImageDocument16 DuotoneHorizon() => Duotone(PresetColour(169, 167, 132), PresetColour(150, 24, 149));

    /// <summary>Map luma from the supplied tint towards dark violet.</summary>
    public ImageDocument16 DuotoneTint(Rgb16 color) => Duotone(color, PresetColour(68, 61, 76));

    /// <summary>Apply the Lilac duotone gradient.</summary>
    public ImageDocument16 DuotoneLilac() => Duotone(PresetColour(45, 3, 3), PresetColour(163, 134, 224));

    /// <summary>Apply the Ochre duotone gradient.</summary>
    public ImageDocument16 DuotoneOchre() => Duotone(PresetColour(25, 36, 88), PresetColour(236, 119, 0));

    /// <summary>Apply the Firenze mix, brightness and contrast in that order.</summary>
    public ImageDocument16 Firenze() =>
        MixWithColour(PresetColour(255, 47, 78), 0.1).IncBrightness(30 * 257).AdjustContrast(50);

    /// <summary>Convert to greyscale and raise contrast by 25.</summary>
    public ImageDocument16 Obsidian() => TintedMean().AdjustContrast(25);
}
