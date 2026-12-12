using System.Security.Cryptography;
using Dnet.Photon;

namespace Dnet.NetWasm.UnitTests;

public sealed class PhotonEffectTests
{
    // Digests from the pinned Photon 0.3.3 WASM, over every RGBA byte.
    private static void Check(Action<PhotonImage> operation, string expected)
    {
        var source = Enumerable.Range(0, 17 * 13 * 4).Select(i => (byte)(i * 31 + (i >> 4))).ToArray();
        var image = new PhotonImage(source, 17, 13);
        operation(image);
        Assert.Equal(expected, Convert.ToHexStringLower(SHA256.HashData(image.Pixels)));
    }

    [Fact]
    public void Offset_preserves_border_and_reuses_already_written_channel_values()
    {
        Check(i => Effects.OffsetRed(i, 3), "6084c9bb53cdb9dfc5a2994cd3676fd40c3941f23674a7a1c97232bea7ab00c7");
        Check(i => Effects.MultipleOffsets(i, 2, 2, 2), "1113258d43fc038e3a985400d900b38fd219b08d4d8ad71382ac60a2eb339ec2");
        var image = new PhotonImage([1, 2, 3, 4], 1, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => Effects.Offset(image, 3, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Effects.MultipleOffsets(image, 1, 0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Effects.OffsetBlue(image, -1));
    }

    [Fact]
    public void Halftone_dithering_and_strips_match_the_reference_at_partial_edges()
    {
        Check(Effects.Halftone, "9dee65af6b7551862d1bc8eae9511b4138b5958529761acb1ab19f43ad0f70d6");
        Check(i => Effects.Dither(i, 3), "5a962fb51c0bea263fcb2a8773bc91c1b12cc920dac853f0b0e146646abee717");
        Check(i => Effects.ColorHorizontalStrips(i, 3, new Rgb(41, 52, 63)),
            "7243f404a913f28ba95a6baabf79594a8a0b80e25e3ac7518759ec530aed963f");
    }

    [Fact]
    public void Spatial_effects_match_the_reference_on_non_square_input()
    {
        Check(Effects.FrostedGlass, "b38fd73863e29953f99bc539020ae2be76ab11b60cbebd02803e745831d9188a");
        Check(i => Effects.Oil(i, 2, 0), "b3a801c66b9cc0527b04e0240590711a5994c6b3826f9e83bf1d8805c79eb813");
    }

    [Fact]
    public void Oil_ties_prefer_lower_intensity_and_exclude_the_first_row_and_column()
    {
        var image = new PhotonImage([
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 200, 201, 202, 7, 10, 11, 12, 8
        ], 3, 2);
        Assert.Throws<ArgumentOutOfRangeException>(() => Effects.Oil(image, 0, 10));
        Assert.Throws<ArgumentException>(() => Effects.Oil(new PhotonImage([1, 2, 3, 4], 1, 1), 1, 10));
        Effects.Oil(image, 1, 10);
        byte[] row = [200, 201, 202, 255, 10, 11, 12, 255, 10, 11, 12, 255];
        Assert.Equal(row, image.Pixels[..12].ToArray());
        Assert.Equal(row, image.Pixels[12..].ToArray());
    }

    [Fact]
    public void Solarize_copy_is_independent_and_red_threshold_is_exclusive()
    {
        byte[] pixels = [0, 12, 34, 0, 199, 100, 54, 11, 200, 1, 2, 255, 255, 9, 8, 7];
        var image = new PhotonImage(pixels, 2, 2);
        var copy = Effects.SolarizeRetImg(image);
        Assert.NotSame(image, copy);
        Assert.Equal(pixels, image.Pixels.ToArray());
        Assert.Equal(new byte[] { 200, 12, 34, 0, 1, 100, 54, 11, 200, 1, 2, 255, 255, 9, 8, 7 }, copy.Pixels.ToArray());
        Effects.Solarize(image);
        Assert.True(copy.Pixels.SequenceEqual(image.Pixels));
    }

    [Fact]
    public void Primary_and_brightness_keep_the_last_pixel_and_source_alpha()
    {
        var image = new PhotonImage([128, 1, 137, 8, 242, 19, 2, 4, 17, 3, 255, 12], 3, 1);
        Effects.Primary(image);
        Assert.Equal(new byte[] { 0, 255, 137, 8, 0, 255, 137, 4, 17, 3, 255, 12 }, image.Pixels.ToArray());
        Effects.AdjustBrightness(image, -257);
        Assert.Equal(new byte[] { 0, 254, 136, 8, 0, 254, 136, 4, 17, 3, 255, 12 }, image.Pixels.ToArray());
    }

    [Fact]
    public void Normalize_observes_the_blue_condition_and_handles_constant_green_safely()
    {
        var flatBlue = new PhotonImage([42, 13, 73, 4, 45, 50, 73, 6], 2, 1);
        Effects.Normalize(flatBlue);
        Assert.Equal(new byte[] { 0, 13, 73, 4, 255, 50, 73, 6 }, flatBlue.Pixels.ToArray());
        var flatGreen = new PhotonImage([42, 13, 73, 4, 45, 13, 99, 6], 2, 1);
        Effects.Normalize(flatGreen);
        Assert.Equal(new byte[] { 0, 13, 0, 4, 255, 13, 255, 6 }, flatGreen.Pixels.ToArray());
    }

    [Fact]
    public void Small_images_do_not_underflow_and_empty_strips_do_not_write()
    {
        byte[] pixel = [127, 0, 255, 8];
        var image = new PhotonImage(pixel, 1, 1);
        Effects.OffsetGreen(image, 2);
        Effects.Halftone(image);
        Effects.VerticalStrips(image, 10);
        Effects.HorizontalStrips(image, 10);
        Effects.Pixelize(image, int.MaxValue);
        Assert.Equal(pixel, image.Pixels.ToArray());
    }

    [Fact]
    public void Filter_presets_match_composed_operations_and_fallback_uses_mauve()
    {
        Check(Filters.Lofi, "01d6c5fb31b8027b78ae84c300369f9017aaed1b415ab68be31a8fa98dea62a5");
        Check(Filters.Firenze, "1e98317d7de43afb36495b1f35bd669f0280c9188a535678055adcdf1fcd22ac");
        Check(Filters.DuotoneLilac, "ed9f1d11cc0eacae579526006bf0c97d0ea7acf76be0eaccfd42fe5722d2855c");
        const string mauve = "7760238aa1c0d6bfc9ca153f3709de7d6274c80ce92bdb885586b1263bdfa86a";
        Check(i => Filters.Filter(i, "mauve"), mauve);
        Check(i => Filters.Filter(i, "LOFI"), mauve);
    }
}
