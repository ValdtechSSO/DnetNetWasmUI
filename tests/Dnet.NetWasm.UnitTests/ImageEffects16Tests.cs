using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageEffects16Tests
{
    private static ImageDocument16 Pixels(params ushort[] samples) =>
        new([new ImageFrame16(samples, samples.Length / 4, 1)]);

    [Fact]
    public void Expanded_byte_samples_track_core_effects_and_presets()
    {
        const int width = 17, height = 13;
        var source = new byte[width * height * 4];
        new Random(153).NextBytes(source);
        var expanded = Array.ConvertAll(source, x => (ushort)(x * 257));
        var doc = new ImageDocument16([new ImageFrame16(expanded, width, height)], 8);
        var key = new Rgb(100, 19, 201);
        var key16 = new Rgb16(100 * 257, 19 * 257, 201 * 257);

        // Only round down to the core's precision after completing the high-precision operation.
        void Check(Action<RgbaImage> operation, ImageDocument16 result, int tolerance = 0,
            [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(result))] string name = "")
        {
            var image = new RgbaImage(source, width, height);
            operation(image);
            var actual = result.ToRgba8()[0].Image.Pixels;
            Assert.Equal(image.Pixels.Length, actual.Length);
            for (int i = 0; i < actual.Length; i++)
            {
                int limit = i % 4 == 3 ? 0 : tolerance;
                if (Math.Abs(image.Pixels[i] - actual[i]) > limit)
                    Assert.Fail($"{name} sample {i}: expected {image.Pixels[i]} ±{limit}, got {actual[i]}");
            }
        }

        Check(i => Effects.Offset(i, 0, 1), doc.Offset(0, 1));
        Check(i => Effects.OffsetRed(i, 3), doc.OffsetRed(3));
        Check(i => Effects.OffsetGreen(i, 2), doc.OffsetGreen(2));
        Check(i => Effects.OffsetBlue(i, 1), doc.OffsetBlue(1));
        Check(i => Effects.MultipleOffsets(i, 2, 1, 0), doc.MultipleOffsets(2, 1, 0));
        Check(i => Effects.MultipleOffsets(i, 1, 2, 2), doc.MultipleOffsets(1, 2, 2));
        Check(Effects.Halftone, doc.Halftone());
        Check(Effects.Primary, doc.Primary());
        Check(Effects.Colorize, doc.Colorize(), 1);
        Check(Effects.Solarize, doc.Solarize());
        Check(i => Effects.AdjustBrightness(i, -7), doc.AdjustBrightness(-7 * 257));
        Check(i => Effects.IncBrightness(i, 8), doc.IncBrightness(8 * 257));
        Check(i => Effects.DecBrightness(i, 9), doc.DecBrightness(9 * 257));
        Check(i => Effects.AdjustContrast(i, 30), doc.AdjustContrast(30), 1);
        Check(i => Effects.Tint(i, 7, 9, 12), doc.Tint(7 * 257, 9 * 257, 12 * 257));
        Check(i => Effects.HorizontalStrips(i, 3), doc.HorizontalStrips(3));
        Check(i => Effects.VerticalStrips(i, 3), doc.VerticalStrips(3));
        Check(i => Effects.ColorHorizontalStrips(i, 3, key), doc.ColorHorizontalStrips(3, key16));
        Check(i => Effects.ColorVerticalStrips(i, 3, key), doc.ColorVerticalStrips(3, key16));
        Check(i => Effects.Pixelize(i, 5), doc.Pixelize(5));
        Check(Effects.Normalize, doc.Normalize(), 1);
        Check(i => Effects.Duotone(i, key, default), doc.Duotone(key16, default), 2);
        Check(i => Effects.Oil(i, 2, 20), doc.Oil(2, 20), 1);
        Check(Effects.FrostedGlass, doc.FrostedGlass());
        Check(Filters.Neue, doc.Neue());
        Check(Filters.Lix, doc.Lix());
        Check(Filters.Ryo, doc.Ryo());
        Check(Filters.Lofi, doc.Lofi(), 2);
        Check(Filters.PastelPink, doc.PastelPink(), 1);
        Check(Filters.Golden, doc.Golden(), 2);
        Check(Filters.Cali, doc.Cali(), 2);
        Check(Filters.Dramatic, doc.Dramatic(), 2);
        Check(i => Filters.MonochromeTint(i, key), doc.MonochromeTint(key16), 3);
        Check(Filters.DuotoneViolette, doc.DuotoneViolette(), 2);
        Check(Filters.DuotoneHorizon, doc.DuotoneHorizon(), 2);
        Check(i => Filters.DuotoneTint(i, key), doc.DuotoneTint(key16), 2);
        Check(Filters.DuotoneLilac, doc.DuotoneLilac(), 2);
        Check(Filters.DuotoneOchre, doc.DuotoneOchre(), 2);
        Check(Filters.Firenze, doc.Firenze(), 2);
        Check(Filters.Obsidian, doc.Obsidian(), 2);
        foreach (string name in new[] { "oceanic", "islands", "marine", "seagreen", "flagblue", "diamante",
            "liquid", "radio", "twenties", "rosetint", "bluechrome", "vintage", "perfume", "serenity",
            "golden", "pastel_pink", "cali", "dramatic", "firenze", "obsidian", "lofi", "mauve", "LOFI" })
            Check(i => Filters.Filter(i, name), doc.Filter(name), 2, name);
        Assert.True(doc[0].Pixels.SequenceEqual(expanded));
    }

    [Fact]
    public void Sample_math_keeps_low_bits_saturates_and_respects_the_final_pixel()
    {
        var doc = Pixels(51399, 1, 65534, 3, 51400, 501, 65535, 4);
        Assert.Equal(new ushort[] { 1, 1, 65534, 3, 51400, 501, 65535, 4 }, doc.SolarizeRetImg()[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 51401, 3, 65535, 3, 51400, 501, 65535, 4 }, doc.IncBrightness(2)[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 51397, 0, 65532, 3, 51400, 501, 65535, 4 }, doc.DecBrightness(2)[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 51399, 1, 1, 3, 51400, 501, 65535, 4 }, doc.Neue()[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 65535, 0, 0, 65535, 1, 65535, 32767, 65535 },
            Pixels(65535, 0, 0, 0, 3, 65000, 65535, 1).Colorize()[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 0, 17, 7, 5, 65535, 35, 7, 9 },
            Pixels(1, 17, 7, 5, 65534, 35, 7, 9).Normalize()[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 0, 65535, 65535, 9, 65534, 0, 65535, 1 },
            Pixels(0, 0, 0, 9, 65535, 65535, 65535, 1)
                .Duotone(new(0, 65535, 65535), new(65535, 0, 65535))[0].Pixels.ToArray());
    }

    [Fact]
    public void Dither_diffuses_low_bits_into_unquantized_edges_including_the_left_wrap()
    {
        var doc = new ImageDocument16([new ImageFrame16([4095, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 3, 0, 0, 0, 4], 2, 2)]);
        Assert.Equal(new ushort[] { 4080, 0, 0, 1, 8, 0, 0, 2, 4, 0, 0, 3, 0, 0, 0, 4 },
            doc.Dither(12)[0].Pixels.ToArray());
        Assert.Same(doc, doc.Dither(16));
        Assert.Same(doc, doc.Dither(int.MaxValue));
        Assert.True(doc.Dither(1)[0].Pixels.SequenceEqual(doc.Dither(0)[0].Pixels));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 20)]
    [InlineData(3, 65535)]
    [InlineData(2, 500000)]
    [InlineData(int.MaxValue, 12.5)]
    public void Oil_matches_a_fresh_histogram_at_each_pixel(int radius, double intensity)
    {
        const int width = 8, height = 6;
        var random = new Random(753);
        var samples = new ushort[width * height * 4];
        for (int i = 0; i < samples.Length; i++) samples[i] = (ushort)random.Next(65536);
        var doc = new ImageDocument16([new ImageFrame16(samples, width, height)]);
        var actual = doc.Oil(radius, intensity)[0].Pixels;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            var indices = new List<int>();
            for (int row = 1; row < height; row++)
            for (int col = 1; col < width; col++)
                if (Math.Abs(row - y) <= radius && Math.Abs(col - x) <= radius)
                    indices.Add((row * width + col) * 4);
            var winner = indices.GroupBy(i => Math.Round(
                (samples[i] + samples[i + 1] + samples[i + 2]) * intensity / 196605, MidpointRounding.AwayFromZero))
                .OrderByDescending(group => group.Count()).ThenBy(group => group.Key).First();
            int p = (y * width + x) * 4;
            for (int c = 0; c < 3; c++)
                Assert.Equal((ushort)winner.Average(i => (double)samples[i + c]), actual[p + c]);
            Assert.Equal(ushort.MaxValue, actual[p + 3]);
        }
    }

    [Fact]
    public void Effects_preserve_timing_and_pq_through_a_lossless_animation_round_trip()
    {
        var a = new ImageFrame16([1, 2, 3, 4, 4444, 5, 6, 7, 8, 9, 10, 11, 12001, 13001, 14001, 15001], 2, 2, 1, 24);
        var b = new ImageFrame16([7, 8, 3, 4, 5, 6600, 7, 8, 9, 10, 11, 12, 55001, 65001, 64001, 13], 2, 2, 1, 12);
        var doc = new ImageDocument16([a, b], 10, 3, cicp: new(9, 16, 0, true), contentLightLevel: new(1000, 0));
        Assert.Equal(10, doc.FrostedGlass().BitDepth);
        var edited = doc.Oil(1, 20).Filter("firenze").Dither(12);
        Assert.Equal((16, 3, 2, 24, 12), (edited.BitDepth, edited.PlayCount, edited.FrameCount,
            edited[0].Denominator, edited[1].Denominator));
        Assert.Same(doc.Cicp, edited.Cicp);
        Assert.Null(edited.ContentLightLevel);
        Assert.NotNull(doc.ContentLightLevel);
        Assert.False(edited[0].Pixels.SequenceEqual(edited[1].Pixels));
        var copy = ModernImage.Decode16(ModernImage.Encode16(edited, ModernFormat.JpegXl));
        Assert.True(copy.IsHdr);
        Assert.Equal(2, copy.FrameCount);
        for (int i = 0; i < 2; i++) Assert.True(edited[i].Pixels.SequenceEqual(copy[i].Pixels));
    }

    [Fact]
    public void Invalid_parameters_are_rejected_and_empty_regions_are_no_ops()
    {
        var doc = Pixels(1, 2, 3, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Offset(3, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.MultipleOffsets(-1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AdjustBrightness(65536));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AdjustContrast(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Oil(1, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Oil(0, 1));
        Assert.Throws<ArgumentException>(() => doc.Oil(1, 0));
        Assert.Same(doc, doc.Offset(0, int.MaxValue));
        Assert.Same(doc, doc.VerticalStrips(255));
        Assert.Same(doc, doc.Pixelize(0));
        Assert.Same(doc, doc.Halftone());
    }
}
