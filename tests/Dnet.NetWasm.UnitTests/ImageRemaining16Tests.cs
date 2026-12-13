using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageRemaining16Tests
{
    private static ImageDocument16 Pixels(params ushort[] samples) =>
        new([new ImageFrame16(samples, samples.Length / 4, 1)]);

    [Fact]
    public void Expanded_samples_track_all_29_core_operations()
    {
        const int width = 67, height = 31;
        var source = new byte[width * height * 4];
        new Random(139).NextBytes(source);
        var expanded = Array.ConvertAll(source, c => (ushort)(c * 257));
        var doc = new ImageDocument16([new ImageFrame16(expanded, width, height)], 8);

        void Check(Action<RgbaImage> operation, ImageDocument16 result, int tolerance = 0, bool alphaMayRound = false,
            [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(result))] string name = "")
        {
            var image = new RgbaImage(source, width, height);
            operation(image);
            var actual = result.ToRgba8()[0].Image.Pixels;
            Assert.Equal(image.Pixels.Length, actual.Length);
            for (int i = 0; i < actual.Length; i++)
            {
                int limit = i % 4 == 3 && !alphaMayRound ? 0 : tolerance;
                if (Math.Abs(image.Pixels[i] - actual[i]) > limit)
                    Assert.Fail($"{name} sample {i}: expected {image.Pixels[i]} ±{limit}, got {actual[i]}");
            }
        }

        Check(i => Channels.AlterChannel(i, 2, -13), doc.AlterChannel(2, -13 * 257));
        Check(i => Channels.AlterRedChannel(i, 7), doc.AlterRedChannel(7 * 257));
        Check(i => Channels.AlterGreenChannel(i, 37), doc.AlterGreenChannel(37 * 257));
        Check(i => Channels.AlterBlueChannel(i, -41), doc.AlterBlueChannel(-41 * 257));
        Check(i => Channels.AlterTwoChannels(i, 1, 103, 1, -2), doc.AlterTwoChannels(1, 103 * 257, 1, -2 * 257));
        Check(i => Channels.AlterTwoChannels(i, 2, -35, 0, 11), doc.AlterTwoChannels(2, -35 * 257, 0, 11 * 257));
        Check(i => Channels.AlterChannels(i, 7, -15, 23), doc.AlterChannels(7 * 257, -15 * 257, 23 * 257));
        Check(i => Channels.RemoveChannel(i, 1, 116), doc.RemoveChannel(1, 116 * 257));
        Check(i => Channels.RemoveRedChannel(i, 53), doc.RemoveRedChannel(53 * 257));
        Check(i => Channels.RemoveGreenChannel(i, 151), doc.RemoveGreenChannel(151 * 257));
        Check(i => Channels.RemoveBlueChannel(i, 103), doc.RemoveBlueChannel(103 * 257));
        Check(i => Channels.SwapChannels(i, 0, 2), doc.SwapChannels(0, 2));
        Check(Channels.Invert, doc.Invert());
        Check(i => Monochrome.Apply(i, 101, 19, 34), doc.Monochrome(101 * 257, 19 * 257, 34 * 257), 1);
        Check(Monochrome.Grayscale, doc.Grayscale(), 1);
        Check(Monochrome.Sepia, doc.Sepia(), 1);
        Check(Monochrome.GrayscaleHumanCorrected, doc.GrayscaleHumanCorrected(), 1);
        Check(Monochrome.Desaturate, doc.Desaturate(), 1);
        Check(Monochrome.DecomposeMin, doc.DecomposeMin());
        Check(Monochrome.DecomposeMax, doc.DecomposeMax());
        foreach (byte shades in new byte[] { 0, 1, 2, 8, 255 })
            Check(i => Monochrome.GrayscaleShades(i, shades), doc.GrayscaleShades(shades), 1);
        Check(Monochrome.RGrayscale, doc.RGrayscale());
        Check(Monochrome.GGrayscale, doc.GGrayscale());
        Check(Monochrome.BGrayscale, doc.BGrayscale());
        Check(i => Monochrome.SingleChannelGrayscale(i, 3), doc.SingleChannelGrayscale(3));
        Check(i => Monochrome.Threshold(i, 118), doc.Threshold(118 * 257));
        Check(i => Noise.AddNoiseRand(i, new Random(321).NextDouble), doc.AddNoiseRand(new Random(321).NextDouble), 1, true);
        Check(i => Noise.PinkNoise(i, new Random(154).NextDouble), doc.PinkNoise(new Random(154).NextDouble), 1);
        Check(i => Dnet.Image.Text.DrawText(i, "Ág Ω", -3, 1, 25), doc.DrawText("Ág Ω", -3, 1, 25), 1, true);
        Check(i => Dnet.Image.Text.DrawTextWithBorder(i, "Ág Ω", 0, 8, 24), doc.DrawTextWithBorder("Ág Ω", 0, 8, 24), 1, true);
        Assert.True(doc[0].Pixels.SequenceEqual(expanded));
    }

    [Fact]
    public void Channel_operations_preserve_low_bits_and_use_strict_cutoffs()
    {
        var doc = Pixels(32767, 1, 65534, 3, 32768, 0, 65535, 4);
        Assert.Equal(new ushort[] { 0, 1, 65534, 3, 32768, 0, 65535, 4 }, doc.RemoveRedChannel(32768)[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 32768, 0, 65535, 3, 32769, 0, 65535, 4 }, doc.AlterChannels(1, -3, 2)[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 32766, 1, 65534, 3, 32767, 0, 65535, 4 },
            doc.AlterTwoChannels(0, 65535, 0, -1)[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 32768, 65534, 1, 3, 32767, 65535, 0, 4 }, doc.Invert()[0].Pixels.ToArray());
        Assert.True(doc.SwapChannels(1, 2).SwapChannels(2, 1)[0].Pixels.SequenceEqual(doc[0].Pixels));
        Assert.Same(doc, doc.AlterChannels(0, 0, 0));
        Assert.Same(doc, doc.RemoveChannel(0, 0));
        Assert.Same(doc, doc.SwapChannels(2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AlterChannel(3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.RemoveChannel(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AlterTwoChannels(1, 65536, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AlterChannels(0, int.MinValue, 0));
    }

    [Fact]
    public void Greyscale_mean_luma_shades_and_threshold_use_full_precision()
    {
        var doc = Pixels(1, 2, 4, 17, 65535, 65535, 65535, 19);
        Assert.Equal(new ushort[] { 2, 2, 2, 17, 65535, 65535, 65535, 19 }, doc.Grayscale()[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 1, 1, 1, 17, 65535, 65535, 65535, 19 }, doc.GrayscaleHumanCorrected()[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 25701, 12851, 4, 17, 65535, 65535, 65535, 19 }, doc.Sepia()[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 17, 17, 17, 65535, 19, 19, 19, 65535 }, doc.SingleChannelGrayscale(3)[0].Pixels.ToArray());
        Assert.Equal(34, doc.GrayscaleShades(1024)[0].Pixels[0]);
        Assert.Equal(65535, doc.GrayscaleShades(1)[0].Pixels[0]);
        Assert.Equal(2, doc.GrayscaleShades(65536)[0].Pixels[0]);
        Assert.Equal(0, doc.Threshold(65535)[0].Pixels[4]);
        Assert.Equal(65535, Pixels(10000, 0, 0, 1).Threshold(2126)[0].Pixels[0]);
        Assert.Equal(0, Pixels(9999, 0, 0, 1).Threshold(2126)[0].Pixels[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.SingleChannelGrayscale(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.GrayscaleShades(65537));
    }

    [Fact]
    public void Noise_consumes_column_major_samples_and_preserves_sub_byte_variation()
    {
        var doc = new ImageDocument16([new ImageFrame16(new ushort[16], 2, 2)]);
        var values = new Queue<double>([0, 0.25, 0.5, 0.75]);
        Assert.Equal(new ushort[] { 0,0,0,0, 19275,19275,19275,19275, 9637,9637,9637,9637, 28912,28912,28912,28912 },
            doc.AddNoiseRand(values.Dequeue)[0].Pixels.ToArray());
        Assert.Empty(values);
        var pink = new Queue<double>([0.99, 0.5, 0.25]);
        Assert.Equal(new ushort[] { 65535, 6435, 6930, 65535 },
            Pixels(65535, 10001, 10001, 21).PinkNoise(pink.Dequeue)[0].Pixels.ToArray());
        Assert.Empty(pink);
        Assert.Equal(1, doc.AddNoiseRand(() => 0.00004)[0].Pixels[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.PinkNoise(() => double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AddNoiseRand(() => 1));
    }

    [Fact]
    public void Text_uses_fractional_coverage_and_keeps_untouched_samples()
    {
        var samples = new ushort[60 * 32 * 4];
        samples[^1] = 123;
        var source = new ImageDocument16([new ImageFrame16(samples, 60, 32)]);
        var output = source.DrawText("Á", -2, 1, 27);
        Assert.Equal(123, output[0].Pixels[^1]);
        Assert.Contains(output[0].Pixels.ToArray(), c => c > 123 && c % 257 != 0);
        Assert.True(source[0].Pixels.SequenceEqual(samples));
        Assert.Same(source, source.DrawText("a", 0, 0, 0));
        Assert.Equal(new ushort[] { 0, 0, 0, 65535 }, Pixels(3, 5, 7, 1).DrawTextWithBorder("", 0, 0, 1)[0].Pixels.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => source.DrawText("a", 0, 0, float.NaN));
    }

    [Fact]
    public void Animated_pq_edits_round_trip_from_base64_with_independent_frames_and_limits()
    {
        var a = new ImageFrame16([1, 2, 3, 4, 50007, 40019, 8, 77], 2, 1, 1, 24);
        var b = new ImageFrame16([6, 8, 10, 12, 43211, 22223, 7, 8], 2, 1, 1, 12);
        var doc = new ImageDocument16([a, b], 12, 3, cicp: new(9, 16, 0, true), contentLightLevel: new(1000, 0));
        var samples = new Queue<double>([0, 0.01, 0.02, 0.03]);
        var edited = doc.SwapChannels(1, 2).AlterRedChannel(3).Grayscale().AddNoiseRand(samples.Dequeue);
        Assert.Empty(samples);
        Assert.Equal((16, 3, 2, 24, 12), (edited.BitDepth, edited.PlayCount, edited.FrameCount,
            edited[0].Denominator, edited[1].Denominator));
        Assert.Same(doc.Cicp, edited.Cicp);
        Assert.Null(edited.ContentLightLevel);
        Assert.Equal(3, edited[0].Pixels[0]);
        Assert.Equal(780, edited[1].Pixels[0]);
        var bytes = ModernImage.Encode16(edited, ModernFormat.JpegXl);
        var text = Convert.ToBase64String(bytes);
        var copy = ModernImage.Base64ToImage16(text.TrimEnd('='));
        var utf8 = ModernImage.Base64ToImage16(System.Text.Encoding.ASCII.GetBytes(text));
        Assert.True(copy.IsHdr);
        Assert.Equal(2, copy.FrameCount);
        for (int i = 0; i < 2; i++)
        {
            Assert.True(edited[i].Pixels.SequenceEqual(copy[i].Pixels));
            Assert.True(edited[i].Pixels.SequenceEqual(utf8[i].Pixels));
        }
        Assert.Throws<InvalidDataException>(() => ModernImage.Base64ToImage16(text, new() { MaxInputBytes = 1 }));
        Assert.Throws<InvalidDataException>(() => ModernImage.Base64ToImage16(text, new() { MaxFrames = 1 }));
        Assert.Throws<FormatException>(() => ModernImage.Base64ToImage16("%%%"));
    }
}
