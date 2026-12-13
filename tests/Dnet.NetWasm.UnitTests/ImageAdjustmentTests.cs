using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageAdjustmentTests
{
    private static RgbaImage Ramp()
    {
        var pixels = new byte[256 * 4];
        for (int i = 0; i < 256; i++)
        {
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = (byte)i;
            pixels[i * 4 + 3] = (byte)(255 - i);
        }
        return RgbaImage.TakeOwnership(pixels, 256, 1);
    }

    [Fact]
    public void Histogram_counts_visible_components_and_returns_an_independent_snapshot()
    {
        byte[] source = [255,0,0,255, 0,255,0,128, 0,0,255,1, 255,255,255,0];
        var image = new RgbaImage(source, 4, 1);
        var h = Photography.Histogram(image);
        Assert.Equal(source, image.Pixels.ToArray());
        Assert.Equal(1, Photography.Histogram(image, includeTransparent: true).Luma[255]);
        Channels.Invert(image);
        Assert.Equal((2, 1, 1, 1), (h.Red[0], h.Red[255], h.Green[255], h.Blue[255]));
        Assert.Equal(3, h.Luma.ToArray().Sum());
        Assert.Equal((1, 1, 1, 0), (h.Luma[54], h.Luma[182], h.Luma[18], h.Luma[255]));
    }

    [Fact]
    public void Levels_support_input_clipping_gamma_and_reversed_output_on_one_channel()
    {
        var image = Ramp();
        Photography.Levels(image, 20, 220, 2, 210, 10, PhotoChannel.Green);
        for (int i = 0; i < 256; i++)
        {
            byte expected = (byte)(210.5 - 200 * Math.Sqrt(Math.Clamp((i - 20) / 200d, 0, 1)));
            Assert.Equal(new byte[] { (byte)i, expected, (byte)i, (byte)(255 - i) }, image.Pixels.Slice(4 * i, 4).ToArray());
        }
    }

    [Fact]
    public void Curves_pass_through_knots_without_overshooting_and_extend_the_ends()
    {
        var image = Ramp();
        Photography.Curves(image, [new(10,30), new(80,240), new(120,90), new(121,90), new(200,100)], PhotoChannel.Blue);
        int At(int x) => image.Pixels[4 * x + 2];
        Assert.Equal((30,30,240,90,90,100,100), (At(0),At(10),At(80),At(120),At(121),At(200),At(255)));
        for (int i = 1; i < 256; i++)
        {
            Assert.True(i > 80 && i <= 120 ? At(i) <= At(i - 1) : At(i) >= At(i - 1));
            Assert.Equal((byte)i, image.Pixels[i * 4]);
            Assert.Equal((byte)(255 - i), image.Pixels[i * 4 + 3]);
        }
        var inverted = Ramp();
        Photography.Curves(inverted, [new(0,255), new(255,0)]);
        for (int i = 0; i < 256; i++) Assert.Equal((byte)(255 - i), inverted.Pixels[4 * i]);
    }

    [Fact]
    public void Neutral_settings_keep_every_byte()
    {
        var image = Ramp();
        var expected = image.Pixels.ToArray();
        Photography.Levels(image, 0, 255);
        Photography.Curves(image, [new(0,0), new(70,70), new(255,255)]);
        Photography.Exposure(image, 0);
        Photography.Temperature(image, 0);
        Photography.WhiteBalance(image);
        Photography.WhiteBalance(image, new Rgb(127,127,127));
        Assert.Equal(expected, image.Pixels.ToArray());
    }

    [Fact]
    public void Exposure_and_temperature_use_linear_light_and_preserve_alpha()
    {
        var image = new RgbaImage([1,10,128,7, 64,100,255,0], 2, 1);
        Photography.Exposure(image, 1);
        Assert.Equal(new byte[] {2,18,176,7, 90,138,255,0}, image.Pixels.ToArray());
        foreach (int sign in new[] { -1, 1 })
        {
            var grey = new RgbaImage([128,128,128,61], 1, 1);
            Photography.Temperature(grey, 100 * sign);
            Assert.Equal(sign > 0 ? new byte[] {176,128,92,61} : new byte[] {92,128,176,61}, grey.Pixels.ToArray());
        }
    }

    [Fact]
    public void Manual_and_automatic_balance_neutralise_the_same_cast_and_ignore_hidden_samples()
    {
        byte[] source = [128,64,32,120, 0,255,255,0];
        var image = new RgbaImage(source, 2, 1);
        var manual = new RgbaImage(source, 2, 1);
        Photography.WhiteBalance(image);
        Photography.WhiteBalance(manual, new Rgb(128,64,32));
        Assert.Equal(new byte[] {86,86,86,120}, image.Pixels[..4].ToArray());
        Assert.Equal(manual.Pixels.ToArray(), image.Pixels.ToArray());
        var missing = new RgbaImage([0,24,80,255], 1, 1);
        Photography.WhiteBalance(missing);
        Assert.Equal(new byte[] {0,24,80,255}, missing.Pixels.ToArray());
    }

    [Fact]
    public void Auto_crop_respects_alpha_threshold_tolerance_padding_and_ownership()
    {
        var bytes = new byte[7 * 5 * 4];
        Array.Fill(bytes, (byte)255);
        bytes[4 * (7 + 1)] = 252;
        bytes[4 * (7 + 3)] = 40;
        bytes[4 * (21 + 4)] = 50;
        bytes[4 * 19 + 3] = 4;
        var source = new RgbaImage(bytes, 7, 5);
        var result = Transform.AutoCrop(source, tolerance: 3, alphaThreshold: 4);
        Assert.Equal((2,3), (result.Width, result.Height));
        Assert.Equal(Transform.Crop(source, 3, 1, 5, 4).Pixels.ToArray(), result.Pixels.ToArray());
        Assert.Equal(4, Transform.AutoCrop(source, tolerance: 3, alphaThreshold: 4, padding: 1).Width);
        Assert.Equal(7, Transform.AutoCrop(source, padding: int.MaxValue).Width);
        Channels.Invert(result);
        Assert.Equal(bytes, source.Pixels.ToArray());
    }

    [Fact]
    public void Auto_crop_handles_disjoint_content_unequal_corners_and_blank_images()
    {
        var source = new RgbaImage([1,2,3,0, 4,5,6,255, 7,8,9,0, 3,2,1,120, 12,13,14,0], 5, 1);
        Assert.Equal(Transform.Crop(source, 1, 0, 4, 1).Pixels.ToArray(), Transform.AutoCrop(source).Pixels.ToArray());
        var edges = new RgbaImage([0,0,0,255, 2,2,2,255], 2, 1);
        Assert.Equal(2, Transform.AutoCrop(edges).Width);
        Assert.Equal(1, Transform.AutoCrop(edges, new Rgba(0,0,0,255)).Width);
        var blank = new RgbaImage(new byte[24], 3, 2);
        var copy = Transform.AutoCrop(blank);
        Assert.NotSame(blank, copy);
        Assert.Equal((3,2), (copy.Width, copy.Height));
        Assert.Empty(Transform.AutoCrop(new RgbaImage([], 0, 0)).Pixels.ToArray());
    }

    [Fact]
    public void Invalid_settings_fail_before_mutation()
    {
        var image = Ramp();
        var expected = image.Pixels.ToArray();
        Assert.Throws<ArgumentOutOfRangeException>(() => Photography.Levels(image, 40, 40));
        Assert.Throws<ArgumentOutOfRangeException>(() => Photography.Levels(image, 0, 255, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Photography.Levels(image, 0, 255, channel: (PhotoChannel)5));
        Assert.Throws<ArgumentException>(() => Photography.Curves(image, [new(0,5), new(0,12)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Photography.Curves(image, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => Photography.Exposure(image, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => Photography.Temperature(image, 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => Photography.WhiteBalance(image, new Rgb(0,10,20)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Transform.AutoCrop(image, padding: -1));
        Assert.Equal(expected, image.Pixels.ToArray());
    }
}
