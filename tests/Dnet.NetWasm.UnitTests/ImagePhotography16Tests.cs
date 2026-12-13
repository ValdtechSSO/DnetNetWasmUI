using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImagePhotography16Tests
{
    private static ImageDocument16 Linear(params ushort[] pixels) =>
        new([new ImageFrame16(pixels, pixels.Length / 4, 1)], cicp: new(1, 8, 0, true));

    [Fact]
    public void Histogram_separates_adjacent_codes_ignores_hidden_pixels_and_counts_each_frame()
    {
        var frame = new ImageFrame16([1000,1000,1000,1, 1001,1000,1002,42, 65535,65535,65535,0], 3, 1);
        var doc = new ImageDocument16([frame, frame]);
        var h = doc.Histogram();
        Assert.Equal(65536, h.Red.Length);
        Assert.Equal(2, h.Red[1000]);
        Assert.Equal(2, h.Red[1001]);
        Assert.Equal(4, h.Green[1000]);
        Assert.Equal(2, h.Blue[1002]);
        Assert.Equal(4, h.Luma[1000]);
        Assert.Equal(0, h.Luma[65535]);
        Assert.Equal(2, doc.Histogram(true).Luma[65535]);
    }

    [Fact]
    public void Levels_expand_a_sub_byte_range_with_gamma_on_one_channel()
    {
        var doc = Linear(1000,555,11,0, 1001,555,12,1, 1004,555,13,65535);
        var edited = doc.Levels(1000, 1004, 2, 1, 65535, PhotoChannel.Red);
        Assert.Equal(new ushort[] {1,555,11,0, 32768,555,12,1, 65535,555,13,65535}, edited[0].Pixels.ToArray());
        Assert.Equal(1001, doc[0].Pixels[4]);
        Assert.Equal(0, doc.Levels(1000, 1004, outputBlack: 65535, outputWhite: 0)[0].Pixels[8]);
    }

    [Fact]
    public void Curve_hits_adjacent_control_points_and_extends_the_endpoints()
    {
        var doc = Linear(0,1000,1001,2, 1002,1003,65535,42);
        var edited = doc.Curves([new(1000,11), new(1001,55555), new(1003,9)]);
        var p = edited[0].Pixels;
        Assert.Equal(11, p[0]);
        Assert.Equal(11, p[1]);
        Assert.Equal(55555, p[2]);
        Assert.InRange((int)p[4], 10, 55554);
        Assert.Equal(9, p[5]);
        Assert.Equal(9, p[6]);
        Assert.Equal(42, p[7]);
        Assert.True(doc.Curves([new(0,0), new(65535,65535)])[0].Pixels.SequenceEqual(doc[0].Pixels));
    }

    [Theory]
    [InlineData(2, 44947)]
    [InlineData(8, 65535)]
    [InlineData(13, 44947)]
    [InlineData(16, 37403)]
    [InlineData(18, 43018)]
    public void One_stop_doubles_linear_light_in_the_declared_transfer_curve(byte code, ushort expected)
    {
        var doc = new ImageDocument16([new ImageFrame16([32768,0,65535,17], 1, 1)], cicp: new(9, code, 0, true));
        Assert.Equal(new ushort[] { expected, 0, 65535, 17 }, doc.Exposure(1)[0].Pixels.ToArray());
    }

    [Fact]
    public void Pq_rounding_matches_direct_st2084_for_every_code()
    {
        const double m1 = 2610d / 16384, m2 = 2523d / 32;
        const double c1 = 3424d / 4096, c2 = 2413d / 128, c3 = 2392d / 128;
        var samples = new ushort[65536 * 4];
        for (int i = 0; i < 65536; i++)
        {
            samples[4 * i] = (ushort)i;
            samples[4 * i + 3] = 65535;
        }
        var doc = new ImageDocument16([new ImageFrame16(samples, 256, 256)], cicp: new(9,16,0,true));
        foreach (double stops in new[] { -16, -0.5, 0.25, 1, 16 })
        {
            var actual = doc.Exposure(stops)[0].Pixels;
            double gain = Math.Pow(2, stops);
            for (int i = 0; i < 65536; i++)
            {
                double p = Math.Pow(i / 65535d, 1 / m2);
                double light = Math.Pow(Math.Max(0, p - c1) / (c2 - c3 * p), 1 / m1);
                double y = Math.Pow(Math.Min(1, light * gain), m1);
                double encoded = Math.Pow((c1 + c2 * y) / (1 + c3 * y), m2);
                Assert.Equal((ushort)(encoded * 65535 + 0.5), actual[i * 4]);
            }
        }
    }

    [Fact]
    public void Gains_keep_low_bits_and_use_one_white_balance_across_the_animation()
    {
        var first = new ImageFrame16([1001,2002,3003,2, 65535,0,0,0], 2, 1, 1, 24);
        var second = new ImageFrame16([4004,2002,0,1, 0,0,0,0], 2, 1, 1, 30);
        var doc = new ImageDocument16([first, second], cicp: new(1, 8, 0, true));
        Assert.Same(doc, doc.WhiteBalance());
        var balanced = doc.WhiteBalance(new(1001,2002,3003));
        Assert.Equal(new ushort[] {2002,2002,2002,2}, balanced[0].Pixels[..4].ToArray());
        Assert.Equal(8008, balanced[1].Pixels[0]);
        Assert.Equal(new ushort[] {2002,2002,1502,2}, doc.Temperature(100)[0].Pixels[..4].ToArray());
        Assert.Equal(new ushort[] {2002,4004,6006,2}, doc.Exposure(1)[0].Pixels[..4].ToArray());
        Assert.Equal(1001, doc[0].Pixels[0]);
    }

    [Fact]
    public void Auto_balance_uses_alpha_weighted_means_and_handles_missing_channels()
    {
        var doc = Linear(1,2,3,2, 4,2,6,1);
        Assert.Equal(new ushort[] {1,3,2,2, 5,3,4,1}, doc.WhiteBalance()[0].Pixels.ToArray());
        var red = Linear(65535,0,0,65535);
        Assert.Same(red, red.WhiteBalance());
    }

    [Fact]
    public void Crop_uses_a_shared_rectangle_even_when_content_moves()
    {
        static ImageFrame16 Frame(int x, int y)
        {
            var samples = new ushort[7 * 5 * 4];
            samples[(y * 7 + x) * 4 + 3] = 2;
            samples[3] = 1;
            return new ImageFrame16(samples, 7, 5, 1, 60);
        }
        var doc = new ImageDocument16([Frame(5,3), Frame(2,1)], 12, 3);
        var crop = doc.AutoCrop(alphaThreshold: 1);
        Assert.Equal((4,3,12,3,2), (crop.Width, crop.Height, crop.BitDepth, crop.PlayCount, crop.FrameCount));
        Assert.Equal(2, crop[0].Pixels[^1]);
        Assert.Equal(2, crop[1].Pixels[3]);
        Assert.Equal((1,60), (crop[1].Numerator, crop[1].Denominator));
        Assert.Equal(6, doc.AutoCrop(alphaThreshold: 1, padding: 1).Width);
        Assert.Same(doc, doc.AutoCrop(alphaThreshold: 1, padding: int.MaxValue));
        Assert.Same(doc, doc.AutoCrop(alphaThreshold: 2));
    }

    [Fact]
    public void Crop_tolerance_is_in_full_range_sample_units()
    {
        var doc = Linear(500,500,500,65535, 501,500,500,65535, 500,500,500,65535);
        Assert.Equal(1, doc.AutoCrop().Width);
        Assert.Same(doc, doc.AutoCrop(tolerance: 1));
        Assert.Equal(501, doc.AutoCrop(new(500,500,500))[0].Pixels[0]);
    }

    [Fact]
    public void Adjusted_animation_requires_explicit_downsampling_and_preserves_colour_and_timing()
    {
        var first = new ImageFrame16([12345,23456,34567,54321], 1, 1, 1, 24);
        var doc = new ImageDocument16([first, first], 10, 4, new ImageMetadata(xmp: "photo"u8),
            new(9,16,0,true), new(500,0));
        var adjusted = doc.Exposure(-1);
        Assert.Equal(16, adjusted.BitDepth);
        Assert.Same(doc.Metadata, adjusted.Metadata);
        Assert.Same(doc.Cicp, adjusted.Cicp);
        Assert.Null(adjusted.ContentLightLevel);
        Assert.NotNull(doc.ContentLightLevel);
        Assert.Throws<NotSupportedException>(() => ModernImage.Encode16(adjusted, ModernFormat.Avif));
        var decoded = ModernImage.Decode16(ModernImage.Encode16(adjusted, ModernFormat.JpegXl));
        Assert.Equal((2,4,1,24), (decoded.FrameCount, decoded.PlayCount, decoded[1].Numerator, decoded[1].Denominator));
        Assert.True(decoded[1].Pixels.SequenceEqual(adjusted[1].Pixels));
        Assert.True(decoded.IsHdr);
    }

    [Fact]
    public void Invalid_arguments_and_ambiguous_transfer_are_rejected()
    {
        var doc = Linear(1,2,3,4);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Levels(1,1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Levels(0,1,double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Levels(0,1,channel: (PhotoChannel)9));
        Assert.Throws<ArgumentException>(() => doc.Curves([new(1,0),new(1,1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Exposure(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Temperature(-101));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.WhiteBalance(new(1,0,1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AutoCrop(padding: -1));
        var unknown = new ImageDocument16([doc[0]], cicp: new(1,255,0,true));
        Assert.Throws<NotSupportedException>(() => unknown.Exposure(1));
        var tagged = new ImageDocument16([doc[0]], metadata: new ImageMetadata(icc: [1,2,3]));
        Assert.Throws<NotSupportedException>(() => tagged.Temperature(1));
        Assert.Same(tagged, tagged.Exposure(0));
    }
}
