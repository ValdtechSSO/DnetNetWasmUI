using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageCompatibilityTests
{
    private static byte[] Read(string name) =>
        File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "tools/e2e/image-extensions/fixtures/compat", name));

    [Theory]
    [InlineData("420")]
    [InlineData("422")]
    [InlineData("440")]
    [InlineData("444")]
    [InlineData("411")]
    [InlineData("gray")]
    [InlineData("rgb")]
    public void Progressive_refinement_and_restart_intervals_match_sequential_jpeg(string name)
    {
        var baseline = ImageDocument.Load(Read(name + ".jpg"));
        var file = Read(name + "-progressive.jpg");
        var photo = ImageDocument.Load(file);
        Assert.Equal((39, 37), (photo.Width, photo.Height));
        Assert.True(photo[0].Image.Pixels.SequenceEqual(baseline[0].Image.Pixels));
        Assert.True(photo[0].Image.Pixels.SequenceEqual(ImageBase64.Base64ToImage(Convert.ToBase64String(file)).Pixels));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(file, new ImageDecodeLimits { MaxPixels = 1442 }));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(file.AsSpan(0, file.Length - 2)));
    }

    [Fact]
    public void Noninterleaved_jpeg_and_invalid_scans()
    {
        var multi = ImageDocument.Load(Read("420-multi.jpg"));
        Assert.True(multi[0].Image.Pixels.SequenceEqual(ImageDocument.Load(Read("420.jpg"))[0].Image.Pixels));
        var jpeg = Read("420-progressive.jpg");
        int scan = jpeg.AsSpan().IndexOf((ReadOnlySpan<byte>)[255, 218]);
        Assert.True(scan > 0);
        int end = scan + 2 + jpeg[scan + 2] * 256 + jpeg[scan + 3];
        jpeg[end - 1] = 0x31;
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(jpeg));
        jpeg = Read("420-progressive.jpg");
        int restart = jpeg.AsSpan().IndexOf((ReadOnlySpan<byte>)[255, 208]);
        Assert.True(restart > 0);
        jpeg[restart + 1] = 211;
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(jpeg));
    }

    [Theory]
    [InlineData("alpha.webp", true)]
    [InlineData("opaque.webp", false)]
    public void Chromium_vp8_and_compressed_alpha_cross_window_boundaries(string name, bool alpha)
    {
        var file = Read(name);
        Assert.Equal(ModernFormat.WebP, ModernImage.Detect(file));
        var photo = ModernImage.Decode(file);
        Assert.Equal((67, 179), (photo.Width, photo.Height));
        var rgba = photo[0].Image.Pixels;
        for (int y = 0; y < 179; y++)
        for (int x = 0; x < 67; x++)
            Assert.Equal(alpha ? x + y : 255, rgba[4 * (y * 67 + x) + 3]);
        Assert.Throws<InvalidDataException>(() => ModernImage.DecodeWebP(file, new ImageDecodeLimits { MaxPixels = 100 }));
        Assert.Throws<InvalidDataException>(() => ModernImage.DecodeWebP(file.AsSpan(0, file.Length - 1)));
        int chunk = file.AsSpan().IndexOf("VP8 "u8);
        file[chunk + 11] = 0;
        Assert.Throws<InvalidDataException>(() => ModernImage.DecodeWebP(file));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(87, 2)]
    [InlineData(100, 8)]
    public void Vp8_animation_preserves_timing_exact_alpha_and_icc(int quality, int effort)
    {
        var tags = new ImageMetadata(xmp: "<x/>"u8, icc: IccProfile.Srgb.Bytes);
        var a = ModernImage.DecodeWebP(Read("alpha.webp"))[0].Image;
        var b = ModernImage.DecodeWebP(Read("opaque.webp"))[0].Image;
        var doc = new ImageDocument([new(a, 25), new(b, 55)], 3, tags);
        var file = ModernImage.Encode(doc, ModernFormat.WebP, quality, effort);
        Assert.True(file.AsSpan().IndexOf("VP8 "u8) > 0);
        var copy = ModernImage.DecodeWebP(file);
        Assert.Equal((2, 3, 25, 55), (copy.FrameCount, copy.PlayCount, copy[0].Numerator, copy[1].Numerator));
        Assert.True(copy.Metadata.Xmp.SequenceEqual(tags.Xmp));
        Assert.True(copy.Metadata.Icc.SequenceEqual(tags.Icc));
        for (int f = 0; f < 2; f++)
        for (int p = 3; p < a.Pixels.Length; p += 4)
            Assert.Equal(doc[f].Image.Pixels[p], copy[f].Image.Pixels[p]);
        Assert.Throws<InvalidDataException>(() => ModernImage.DecodeWebP(file, new ImageDecodeLimits { MaxFrames = 1 }));
        Assert.Throws<InvalidDataException>(() => ModernImage.DecodeWebP(file, new ImageDecodeLimits { MaxMetadataBytes = 1 }));
    }

    [Fact]
    public void Webp_lossless_default_preserves_hidden_rgb_and_quality_is_validated()
    {
        var source = new ImageDocument(new RgbaImage([1, 2, 3, 0, 10, 20, 30, 240], 2, 1));
        var bytes = ModernImage.EncodeWebP(source);
        Assert.Equal(source.Encode(ImageFileFormat.WebP), bytes);
        Assert.True(source[0].Image.Pixels.SequenceEqual(ModernImage.DecodeWebP(bytes)[0].Image.Pixels));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModernImage.EncodeWebP(source, 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModernImage.EncodeWebP(source, 50, 10));
    }
}
