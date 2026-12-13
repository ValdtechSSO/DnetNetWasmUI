using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageColorManagement16Tests
{
    [Fact]
    public void Full_ramp_matches_the_fixed_point_srgb_equation_and_its_analytic_inverse()
    {
        var input = new ushort[65536 * 4];
        for (int i = 0; i <= 65535; i++)
        {
            input[4 * i] = input[4 * i + 1] = input[4 * i + 2] = (ushort)i;
            input[4 * i + 3] = (ushort)(65535 - i);
        }
        var linear = new RgbTransform16(IccProfile.Srgb, IccProfile.LinearSrgb).Apply(input);
        var srgb = new RgbTransform16(IccProfile.LinearSrgb, IccProfile.Srgb).Apply(input);
        // Independently quantize the sRGB coefficients to the ICC s15Fixed16 representation.
        static double Fixed(double n) => Math.Round(n * 65536) / 65536;
        double a = Fixed(1 / 1.055), b = Fixed(.055 / 1.055), c = Fixed(1 / 12.92);
        double d = Fixed(.04045), g = Fixed(2.4);
        for (int i = 0; i <= 65535; i++)
        {
            double x = i / 65535d;
            double decode = x < d ? c * x : Math.Pow(a * x + b, g);
            double encode = x < c * d ? x / c : (Math.Pow(x, 1 / g) - b) / a;
            Assert.Equal((int)(65535 * decode + .5), linear[4 * i]);
            Assert.Equal((int)(65535 * encode + .5), srgb[4 * i + 1]);
            Assert.Equal(65535 - i, srgb[4 * i + 3]);
        }
    }

    [Fact]
    public void Hidden_rgb_clipping_identity_and_reuse_preserve_the_source()
    {
        ushort[] input = [65535,0,0,0, 0,65535,0,99, 0,0,65535,65535, 32767,32768,32769,1];
        var identity = new RgbTransform16(IccProfile.Srgb, IccProfile.Load(IccProfile.Srgb.Bytes));
        var copy = identity.Apply(input);
        Assert.NotSame(input, copy);
        Assert.Equal(input, copy);
        Assert.Throws<ArgumentException>(() => identity.ApplyInPlace(new ushort[3]));
        var forward = new RgbTransform16(IccProfile.Srgb, IccProfile.DisplayP3);
        var converted = forward.Apply(input);
        forward.ApplyInPlace(copy);
        Assert.Equal(converted, copy);
        Assert.InRange(converted[0], 60000, 60200);
        Assert.Equal(0, converted[3]);
        Assert.True(converted[12] < converted[13] && converted[13] < converted[14]);
        var clipped = new RgbTransform16(IccProfile.DisplayP3, IccProfile.Srgb).Apply(input);
        // Solving the fixed-point D50 columns for pure P3 blue gives 19.8135 green codes in sRGB.
        Assert.Equal(new ushort[] {65535,0,0,0, 0,65535,0,99, 0,20,65535,65535}, clipped[..12]);
        Assert.Equal(65535, input[0]);
    }

    [Fact]
    public void Rejects_mismatched_colour_descriptions_and_requires_explicit_hdr_mapping()
    {
        var frame = new ImageFrame16([1, 1000, 2345, 6], 1, 1);
        var srgb = RgbTransform16.FromMetadata(new ImageMetadata(), IccProfile.DisplayP3);
        var p3 = new ImageMetadata(icc: IccProfile.DisplayP3.Bytes);
        Assert.Throws<ArgumentException>(() => new ImageDocument16([frame], metadata: p3).ConvertIcc(srgb));
        Assert.Throws<InvalidDataException>(() => RgbTransform16.FromMetadata(new ImageMetadata(icc: [1]), IccProfile.Srgb));
        foreach (byte transfer in new byte[] {16, 18})
            Assert.Throws<NotSupportedException>(() => new ImageDocument16([frame], cicp: new(9, transfer, 0, true)).ConvertIcc(srgb));
        Assert.Throws<NotSupportedException>(() => new ImageDocument16([frame], cicp: new(1, 1, 0, true)).ConvertIcc(srgb));
        var source = new ImageDocument16([frame], 10, cicp: new(12, 13, 0, true), contentLightLevel: new(450, 200));
        Assert.Throws<ArgumentException>(() => source.ConvertIcc(srgb));
        var output = source.ConvertIcc(RgbTransform16.FromMetadata(source.Metadata, IccProfile.Srgb, IccProfile.DisplayP3));
        Assert.Null(output.Cicp);
        Assert.Null(output.ContentLightLevel);
        Assert.Equal(16, output.BitDepth);
        Assert.True(output.Metadata.Icc.SequenceEqual(IccProfile.Srgb.Bytes));
    }

    [Fact]
    public void Tagged_stills_and_animation_preserve_samples_and_timing_after_export()
    {
        var first = new ImageFrame16([32767, 32768, 32769, 0, 123, 1234, 12345, 60000], 2, 1, 1, 24);
        var second = new ImageFrame16([0, 2, 4, 6, 65535, 65534, 65533, 65532], 2, 1, 1, 12);
        var tags = new ImageMetadata("II*\0"u8, "<xmp/>"u8, IccProfile.A98Rgb.Bytes);
        var doc = new ImageDocument16([first, second], playCount: 7, metadata: tags);
        var transform = RgbTransform16.FromMetadata(tags, IccProfile.DisplayP3);
        var converted = doc.ConvertIcc(transform);
        Assert.True(converted.Metadata.Exif.SequenceEqual(tags.Exif));
        Assert.True(converted.Metadata.Xmp.SequenceEqual(tags.Xmp));
        var clean = doc.ConvertIcc(transform, keepExifAndXmp: false);
        Assert.True(clean.Metadata.Exif.IsEmpty && clean.Metadata.Xmp.IsEmpty);
        Assert.True(doc.Metadata.Icc.SequenceEqual(IccProfile.A98Rgb.Bytes));
        var apng = ImageDocument16.Load(clean.Encode(ImageFileFormat.Apng));
        Assert.Equal((2, 7), (apng.FrameCount, apng.PlayCount));
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal((doc[i].Numerator, doc[i].Denominator), (apng[i].Numerator, apng[i].Denominator));
            Assert.Equal(transform.Apply(doc[i].Pixels), apng[i].Pixels.ToArray());
        }
        var still = new ImageDocument16([new ImageFrame16(clean[0].Pixels, 2, 1)], metadata: clean.Metadata);
        foreach (var copy in new[] { apng, ImageDocument16.Load(still.Encode(ImageFileFormat.Png)),
            ImageDocument16.Load(still.Encode(ImageFileFormat.Tiff)),
            ModernImage.Decode16(ModernImage.Encode16(still, ModernFormat.JpegXl)) })
        {
            Assert.True(copy.Metadata.Icc.SequenceEqual(IccProfile.DisplayP3.Bytes));
            Assert.True(copy[0].Pixels.SequenceEqual(still[0].Pixels));
        }
    }
}
