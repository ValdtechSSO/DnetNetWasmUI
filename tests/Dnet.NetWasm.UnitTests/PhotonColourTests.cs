using Dnet.Photon;

namespace Dnet.NetWasm.UnitTests;

public sealed class PhotonColourTests
{
    // Expected RGBA hex is from the repository's Photon 0.3.3 WASM.
    private static PhotonImage Swatches() => new([
        0, 0, 0, 0, 255, 255, 255, 128, 255, 0, 0, 0, 123, 123, 123, 120,
        125, 124, 123, 64, 50, 100, 150, 90, 1, 1, 1, 87, 135, 210, 75, 31
    ], 8, 1);

    private static readonly Rgb Reference = new(124, 124, 124);

    private static void Check(Action<PhotonImage> operation, string hex)
    {
        var image = Swatches();
        operation(image);
        Assert.Equal(Convert.FromHexString(hex), image.Pixels.ToArray());
    }

    [Fact]
    public void Gamma_rounds_and_mixing_truncates_without_changing_alpha()
    {
        Check(i => ColourSpaces.GammaCorrection(i, 0.8f, 1.25f, 2.2f),
            "00000000ffffff80ff000000678eb778698fb7402179c85a0003155773da921f");
        Check(i => ColourSpaces.MixWithColour(i, new Rgb(55, 200, 40), 0.4f),
            "16501000afe9a980af5010005f995978619a5940348c6a5a1650105767ce3d1f");
    }

    [Fact]
    public void Hue_rotation_uses_turns_for_all_four_spaces()
    {
        Check(i => ColourSpaces.HueRotateHsl(i, 0.25f),
            "00000000ffffff807fff00007b7b7b787b7d7b409631965a010101574acad21f");
        Check(i => ColourSpaces.HueRotateHsv(i, 0.25f),
            "00000000ffffff807fff00007b7b7b787b7d7b409631965a010101574acad21f");
        Check(i => ColourSpaces.HueRotateLch(i, 0.25f),
            "00000000fefefe80009600007a7a7a787b7c7b40914b625a0101015700dcfe1f");
        Check(i => ColourSpaces.HueRotateHsluv(i, 0.25f),
            "00000000fefefe806d8900007a7a7b787b7c7b40a92f7a5a0001015752cede1f");
    }

    [Fact]
    public void Unknown_mode_defaults_to_saturation_in_each_space()
    {
        Check(i => ColourSpaces.Hsl(i, "unknown", 0.4f),
            "00000000ffffff80ff000000ac494978ae7c49401d64aa5a0100005784e4381f");
        Check(i => ColourSpaces.Hsv(i, "unknown", 0.4f),
            "00000000ff999980ff0000007b4949787d6349401d5a965a0100005776d22c1f");
        Check(i => ColourSpaces.Lch(i, "unknown", 0.4f),
            "3a000200fed8fe80fe000000c8517c78a57220400069d65a3a0003576cd6071f");
        Check(i => ColourSpaces.Hsluv(i, "unknown", 0.4f),
            "00000000fefefe80fe00000060817c788e785d4026649b5a0100005782d3391f");
    }

    [Fact]
    public void Selective_adjustments_use_degrees_and_make_only_matches_opaque()
    {
        Check(i => Channels.SelectiveHueRotate(i, Reference, 45),
            "00000000ffffff80ff000000fefefeffe6fe96ff0000feff0101015787d24b1f");
        Check(i => Channels.SelectiveSaturate(i, Reference, 0.25f),
            "00000000ffffff80ff000000ad657cff997546ff0067beff0101015787d24b1f");
        Check(i => Channels.SelectiveDesaturate(i, Reference, 0.25f),
            "00000000ffffff80ff0000007b7a7bff7c7c7bff446388ff0101015787d24b1f");
        Check(i => Channels.SelectiveLighten(i, Reference, 0.25f),
            "00000000ffffff80ff0000009a9a9aff9c9b99ff5c88bdff0101015787d24b1f");
    }

    [Fact]
    public void Selective_conversion_uses_a_strict_39_unit_cutoff_and_preserves_alpha()
    {
        Check(i => Channels.SelectiveColorConvert(i, Reference, new Rgb(10, 90, 240), 0.6f),
            "00000000ffffff80ff0000003767c1783867c1401a5ecc5a0101015787d24b1f");
        var image = new PhotonImage([91, 91, 91, 7, 92, 92, 92, 7], 2, 1);
        Channels.SelectiveColorConvert(image, default, new Rgb(250, 20, 90), 1f);
        Assert.Equal(new byte[] { 250, 20, 90, 7, 92, 92, 92, 7 }, image.Pixels.ToArray());
    }

    [Fact]
    public void Greyscale_retains_the_result_discarded_by_the_original_consuming_export()
    {
        // Direct evaluation of channels.rs. The two greys straddle L* = 30.
        var image = new PhotonImage([70, 70, 70, 5, 71, 71, 71, 6, 255, 0, 0, 0, 0, 255, 0, 1, 0, 0, 255, 2], 5, 1);
        Channels.SelectiveGreyscale(image, default);
        Assert.Equal(new byte[] { 70, 70, 70, 5, 71, 71, 71, 255, 76, 76, 76, 255, 150, 150, 150, 255, 28, 28, 28, 255 },
            image.Pixels.ToArray());
    }
}
