using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageColour16Tests
{
    private static ImageDocument16 Pixels(params ushort[] samples) =>
        new([new ImageFrame16(samples, samples.Length / 4, 1)]);

    private static ImageDocument16 Expand(RgbaImage image) => new([new ImageFrame16(
        Array.ConvertAll(image.Pixels.ToArray(), x => (ushort)(x * 257)), image.Width, image.Height)], 8);

    private static void Compare(RgbaImage expected, ImageDocument16 actual)
    {
        var reduced = actual.ToRgba8()[0].Image.Pixels;
        Assert.Equal(expected.Pixels.Length, reduced.Length);
        for (int i = 0; i < reduced.Length; i++)
            Assert.InRange(Math.Abs(expected.Pixels[i] - reduced[i]), 0, 1);
    }

    [Theory]
    [InlineData("shift_hue", 0.25)]
    [InlineData("lighten", 0.25)]
    [InlineData("darken", 0.25)]
    [InlineData("saturate", 0.25)]
    [InlineData("desaturate", 0.25)]
    [InlineData("unknown", 0.25)]
    public void Colour_spaces_track_core_on_non_neutral_srgb_samples(string mode, double amount)
    {
        byte[] source = [51,100,150,90, 225,112,113,0, 135,210,75,31, 90,13,74,222];
        var doc = Expand(new RgbaImage(source,4,1));
        void Check(Action<RgbaImage,string,float> operation, ImageDocument16 result)
        {
            var image = new RgbaImage(source,4,1);
            operation(image,mode,(float)amount);
            Compare(image,result);
        }
        Check(ColourSpaces.Hsl,doc.Hsl(mode,amount));
        Check(ColourSpaces.Hsv,doc.Hsv(mode,amount));
        Check(ColourSpaces.Lch,doc.Lch(mode,amount));
        Check(ColourSpaces.Hsluv,doc.Hsluv(mode,amount));
    }

    [Fact]
    public void Gamma_mix_and_hue_use_all_sixteen_bits_and_keep_hidden_colour()
    {
        var doc = Pixels(1000,0,0,0, 1001,0,0,1234);
        var mix = doc.MixWithColour(new(1002,101,50003),0.5);
        Assert.Equal(new ushort[] {1001,51,25002,0, 1002,51,25002,1234}, mix[0].Pixels.ToArray());
        var gamma = doc.GammaCorrection(2,1,1);
        Assert.Equal((ushort)Math.Round(Math.Sqrt(1000d / 65535) * 65535), gamma[0].Pixels[0]);
        Assert.NotEqual(gamma[0].Pixels[0],gamma[0].Pixels[4]);
        Assert.Equal(new ushort[] {0,1000,0,0, 0,1001,0,1234}, doc.HueRotateHsv(1d / 3)[0].Pixels.ToArray());
        Assert.Equal(new ushort[] {0,0,1000,0, 0,0,1001,1234}, doc.HueRotateHsl(-1d / 3)[0].Pixels.ToArray());
        Assert.Same(doc, doc.HueRotateLch(2));
        Assert.Same(doc, doc.LightenHsluv(0));
        Assert.Same(doc, doc.GammaCorrection(1,1,1));
        Assert.Equal(1001,doc[0].Pixels[4]);
    }

    [Theory]
    [InlineData(1, 0.21263900587151036)]
    [InlineData(9, 0.2627002120112671)]
    [InlineData(12, 0.2289745640697488)]
    public void Full_desaturation_of_linear_red_recovers_the_declared_primary_luminance(byte primaries, double y)
    {
        var doc = new ImageDocument16([Pixels(65535,0,0,17)[0]], cicp: new(primaries,8,0,true));
        ushort expected = (ushort)Math.Round(65535 * y);
        foreach (var grey in new[] { doc.DesaturateLch(1), doc.DesaturateHsluv(1) })
            Assert.Equal(new ushort[] {expected,expected,expected,17},grey[0].Pixels.ToArray());
    }

    [Theory]
    [InlineData(13)]
    [InlineData(16)]
    [InlineData(18)]
    public void Neutral_ramp_retains_precision_through_perceptual_hue_shifts(byte transfer)
    {
        ushort[] values = [0,0,0,0, 1,1,1,1, 1000,1000,1000,7, 1001,1001,1001,8,
            32768,32768,32768,99, 65534,65534,65534,123, 65535,65535,65535,65535];
        var doc = new ImageDocument16([Pixels(values)[0]],cicp: new(9,transfer,0,true));
        Assert.Equal(values,doc.HueRotateLch(-0.2)[0].Pixels.ToArray());
        Assert.Equal(values,doc.HueRotateHsluv(0.7)[0].Pixels.ToArray());
    }

    [Theory]
    [InlineData(-0.45)]
    [InlineData(0.06)]
    public void Pq_lightness_matches_direct_transfer_on_every_neutral_code(double amount)
    {
        const double m1 = 2610d / 16384, m2 = 2523d / 32;
        const double c1 = 3424d / 4096, c2 = 2413d / 128, c3 = 2392d / 128;
        var samples = new ushort[65536 * 4];
        for (int i = 0; i < 65536; i++)
            samples[4 * i] = samples[4 * i + 1] = samples[4 * i + 2] = (ushort)i;
        var doc = new ImageDocument16([new ImageFrame16(samples,256,256)],cicp:new(9,16,0,true));
        var actual = doc.LightenLch(amount)[0].Pixels;
        for (int i = 0; i < 65536; i++)
        {
            double p = Math.Pow(i / 65535d, 1 / m2);
            double y = Math.Pow(Math.Max(0, p - c1) / (c2 - c3 * p), 1 / m1);
            double light = y > 216d / 24389 ? 116 * Math.Cbrt(y) - 16 : y * 24389 / 27;
            light += (amount > 0 ? 100 - light : light) * amount;
            double adjusted = light > 8 ? Math.Pow((light + 16) / 116, 3) : light * 27 / 24389;
            double scaled = Math.Pow(adjusted, m1);
            double encoded = Math.Pow((c1 + c2 * scaled) / (1 + c3 * scaled), m2);
            for (int k = 0; k < 3; k++) Assert.Equal((ushort)(encoded * 65535 + 0.5), actual[i * 4 + k]);
        }
    }

    [Fact]
    public void Selection_matches_core_cutoffs_opacity_and_legacy_hue_scale()
    {
        byte[] source = [0,0,0,0, 70,70,70,5, 71,71,71,6, 91,91,91,7, 92,92,92,8, 255,0,0,9, 10,20,30,1];
        var doc = Expand(new RgbaImage(source,7,1));
        void Check(Action<RgbaImage> operation, ImageDocument16 result)
        {
            var image = new RgbaImage(source,7,1);
            operation(image);
            Compare(image,result);
        }
        Check(i => Channels.SelectiveColorConvert(i,default,new(10,90,240),1),
            doc.SelectiveColorConvert(default,new(2570,23130,61680),1));
        Check(i => Channels.SelectiveGreyscale(i,default),doc.SelectiveGreyscale(default));
        Check(i => Channels.SelectiveHueRotate(i,default,45),doc.SelectiveHueRotate(default,45,true));
        Check(i => Channels.SelectiveLighten(i,default,0.25f),doc.SelectiveLighten(default,0.25));
        Check(i => Channels.SelectiveDesaturate(i,default,0.25f),doc.SelectiveDesaturate(default,0.25));
    }

    [Fact]
    public void Saturation_gamma_and_mixing_track_core_for_coloured_srgb_samples()
    {
        byte[] source = [51,100,150,90, 225,112,113,0, 135,210,75,31, 90,13,74,222];
        var doc = Expand(new RgbaImage(source,4,1));
        var image = new RgbaImage(source,4,1);
        Channels.SelectiveSaturate(image,new(51,100,150),0.25f);
        Compare(image,doc.SelectiveSaturate(new(51*257,100*257,150*257),0.25));
        image = new RgbaImage(source,4,1);
        ColourSpaces.GammaCorrection(image,0.8f,1.25f,2.2f);
        Compare(image,doc.GammaCorrection(0.8,1.25,2.2));
        image = new RgbaImage(source,4,1);
        ColourSpaces.MixWithColour(image,new(55,200,40),0.4f);
        Compare(image,doc.MixWithColour(new(55*257,200*257,40*257),0.4));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(12)]
    public void Hsluv_saturation_reaches_a_gamut_face_without_changing_luminance(byte primaries)
    {
        var doc = new ImageDocument16([Pixels(10004,22002,45677,101)[0]],cicp:new(primaries,8,0,true));
        var saturated = doc.SaturateHsluv(1);
        var samples = saturated[0].Pixels;
        Assert.True(samples[..3].Contains((ushort)0) || samples[..3].Contains(ushort.MaxValue));
        Assert.Equal(101,samples[3]);
        var neutral = doc.DesaturateHsluv(1)[0].Pixels;
        var restored = saturated.DesaturateHsluv(1)[0].Pixels;
        Assert.InRange(Math.Abs(neutral[0] - restored[0]),0,1);
    }

    [Fact]
    public void Selective_adjustments_leave_distant_samples_and_source_untouched()
    {
        var key = new Rgb16(50000,101,102);
        var doc = Pixels(50000,101,102,7, 0,0,65535,9);
        var converted = doc.SelectiveColorConvert(key,new(50002,201,302),0.5);
        Assert.Equal(new ushort[] {50001,151,202,7, 0,0,65535,9}, converted[0].Pixels.ToArray());
        foreach (var result in new[] { doc.SelectiveHueRotate(key,90),doc.SelectiveSaturate(key,0.3),
            doc.SelectiveDesaturate(key,0.25),doc.SelectiveLighten(key,0.1) })
        {
            Assert.True(result[0].Pixels[4..].SequenceEqual(doc[0].Pixels[4..]));
            Assert.Equal(65535,result[0].Pixels[3]);
        }
        Assert.True(doc.HueRotateLch(0.25)[0].Pixels[..3].SequenceEqual(doc.SelectiveHueRotate(key,90)[0].Pixels[..3]));
        Assert.Equal(7,doc[0].Pixels[3]);
    }

    [Theory]
    [InlineData("over")]
    [InlineData("atop")]
    [InlineData("xor")]
    [InlineData("plus")]
    [InlineData("multiply")]
    [InlineData("burn")]
    [InlineData("difference")]
    [InlineData("Soft Light")]
    [InlineData("screen")]
    [InlineData("hard_light")]
    [InlineData("dodge")]
    [InlineData("exclusion")]
    [InlineData("lighten")]
    [InlineData("darken")]
    [InlineData("overlay")]
    [InlineData("unknown")]
    public void Compositing_tracks_core_on_a_larger_layer_with_variable_alpha(string mode)
    {
        var random = new Random(111);
        byte[] back = new byte[17 * 13 * 4], front = new byte[19 * 14 * 4];
        random.NextBytes(back);
        random.NextBytes(front);
        var first = new RgbaImage(back,17,13);
        var second = new RgbaImage(front,19,14);
        var result = Expand(first).Blend(Expand(second),mode);
        Multiple.Blend(first,second,mode);
        Compare(first,result);
    }

    [Fact]
    public void Over_handles_tiny_alpha_and_watermarks_clip_without_losing_hidden_rgb()
    {
        var back = Pixels(123,456,789,0, 1,2,3,1);
        var layer = Pixels(101,102,103,0, 1001,1002,1003,1);
        Assert.Equal(new ushort[] {0,0,0,0, 501,502,503,2},back.Blend(layer,"over")[0].Pixels.ToArray());
        Assert.Equal(new ushort[] {123,456,789,0, 501,502,503,2},back.Watermark(layer,0,0)[0].Pixels.ToArray());
        Assert.Equal(new ushort[] {1001,1002,1003,1, 1,2,3,1},back.Watermark(layer,-1,0)[0].Pixels.ToArray());
        Assert.Same(back,back.Watermark(layer,long.MinValue,0));
        Assert.Same(back,back.Watermark(layer,0,long.MaxValue));
    }

    [Fact]
    public void Animation_matches_frame_by_frame_or_broadcasts_a_still_and_round_trips_in_jpeg_xl()
    {
        var pq = new CicpColorDescription(9,16,0,true);
        var a = new ImageFrame16([5000,3000,4000,17],1,1,1,24);
        var b = new ImageFrame16([65535,2345,3456,65535],1,1,1,12);
        var doc = new ImageDocument16([a,b],10,3,cicp:pq,contentLightLevel:new(1000,0));
        var still = new ImageDocument16([b],cicp:pq);
        var layer = new ImageDocument16([new ImageFrame16(b.Pixels,1,1,2,48),b],playCount:3,cicp:pq);
        var result = doc.Blend(layer,"over");
        Assert.True(result[0].Pixels.SequenceEqual(b.Pixels));
        Assert.True(doc.Blend(still,"over")[1].Pixels.SequenceEqual(b.Pixels));
        Assert.True(doc.Blend(doc,"over")[0].Pixels[3] < 65535);
        Assert.Equal((16,3,2,24,12),(result.BitDepth,result.PlayCount,result.FrameCount,result[0].Denominator,result[1].Denominator));
        Assert.Null(result.ContentLightLevel);
        Assert.Same(pq,result.Cicp);
        var edited = doc.LightenHsluv(0.1).Blend(layer,"multiply");
        var copy = ModernImage.Decode16(ModernImage.Encode16(edited,ModernFormat.JpegXl));
        Assert.True(copy.IsHdr);
        Assert.True(edited[0].Pixels.SequenceEqual(copy[0].Pixels));
        Assert.True(edited[1].Pixels.SequenceEqual(copy[1].Pixels));
        Assert.Throws<ArgumentException>(() => doc.Blend(new ImageDocument16([a,a],playCount:3,cicp:pq),"over"));
        Assert.Throws<ArgumentException>(() => doc.Blend(new ImageDocument16([a,b],playCount:1,cicp:pq),"over"));
    }

    [Fact]
    public void Gradient_endpoints_use_linear_light()
    {
        var gradient = ImageDocument16.CreateGradient(3,2);
        ushort low = (ushort)Math.Round((1.055 * Math.Pow(0.1,1 / 2.4) - 0.055) * 65535);
        Assert.Equal(new ushort[] {65535,low,low,65535, low,low,65535,65535, low,65535,low,65535},
            gradient[0].Pixels[..12].ToArray());
        Assert.True(gradient[0].Pixels[..12].SequenceEqual(gradient[0].Pixels[12..]));
        Assert.True(gradient.ApplyGradient()[0].Pixels.SequenceEqual(gradient.Blend(gradient,"overlay")[0].Pixels));
    }

    [Fact]
    public void Invalid_inputs_and_incompatible_profiles_are_rejected()
    {
        var doc = Pixels(1,2,3,4);
        var pq = new ImageDocument16([doc[0]],cicp:new(9,16,0,true));
        var icc = new ImageDocument16([doc[0]],metadata:new ImageMetadata(icc:[1,2,3]));
        Assert.Throws<ArgumentException>(() => doc.Blend(pq,"over"));
        Assert.Throws<ArgumentException>(() => doc.Watermark(icc,0,0));
        Assert.Throws<ArgumentException>(() => doc.PaddingLeft(1,default).Blend(doc,"over"));
        Assert.Throws<NotSupportedException>(() => icc.LightenLch(0.3));
        Assert.Throws<NotSupportedException>(() => pq.SelectiveHueRotate(default,75,true));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Hsl("darken",double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.GammaCorrection(0,1,1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.SelectiveColorConvert(default,default,-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.MixWithColour(default,2));
    }
}
