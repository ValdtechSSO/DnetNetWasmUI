using System.Security.Cryptography;
using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageModernFormatTests
{
    private static byte[] Read(string name) =>
        File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "tools/e2e/image-extensions/fixtures", name));

    // Digests of the independently generated RGBA buffers, after orientation and 16-to-8 bit rounding.
    [Theory]
    [InlineData("lossless-rgba8.avif", "b369ec9466a9b9dea52f3ca90de7497f068c1e99724b7860ade7638cf753c529")]
    [InlineData("lossless-rgba8.heic", "b369ec9466a9b9dea52f3ca90de7497f068c1e99724b7860ade7638cf753c529")]
    [InlineData("lossless-rgba8.jxl", "0df629bd9050c994c7b69b37bfc64349cff4af4fe45c196374a16e4337ca459d")]
    [InlineData("lossless-rgba10.avif", "b4c573ec6864e473a4dd60c4672ca308412ef09c711f4e797d14b64f016c99a6")]
    [InlineData("lossless-groups.jxl", "8147502c20da404bd09f04a7a8cd30b56179c1f741cd09ffb1d8f9a6c615782d")]
    [InlineData("metadata-exif-xmp-icc.avif", "75bff30e1753eb6ca44368fb81b0342ee53fb88c3720695aed9746e825858611")]
    public void Decodes_reference_pixels(string file, string sha256)
    {
        var bytes = Read(file);
        var expected = ModernImage.Detect(bytes) switch
        {
            ModernFormat.Avif => ModernImage.DecodeAvif(bytes),
            ModernFormat.Heic => ModernImage.DecodeHeic(bytes),
            _ => ModernImage.DecodeJpegXl(bytes)
        };
        var doc = ModernImage.Decode(bytes);
        Array.Clear(bytes);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(doc[0].Image.Pixels)));
        Assert.True(doc[0].Image.Pixels.SequenceEqual(expected[0].Image.Pixels));
    }

    [Fact]
    public void Container_orientation_wins_over_exif_and_is_not_applied_twice()
    {
        var bytes = Read("metadata-exif-xmp-icc.avif");
        var doc = ModernImage.Decode(bytes);
        Array.Clear(bytes);
        Assert.Equal(1, doc.Metadata.Orientation);
        Assert.Equal(56, doc.Metadata.Exif.Length);
        Assert.Equal(114, doc.Metadata.Xmp.Length);
        Assert.Equal(444, doc.Metadata.Icc.Length);
        Assert.True(doc[0].Image.Pixels.SequenceEqual(doc.AutoOrient()[0].Image.Pixels));
        var phone = ModernImage.DecodeHeic(Read("phone-grid-420.heic"));
        Assert.Equal((24, 64), (phone.Width, phone.Height));
    }

    [Fact]
    public void Animation_preserves_timing_loops_and_independent_frames()
    {
        var doc = ModernImage.DecodeJpegXl(Read("anim-alpha-three-plays.jxl"));
        Assert.Equal((3, 3), (doc.FrameCount, doc.PlayCount));
        Assert.Equal((1, 10), (doc[0].Numerator, doc[0].Denominator));
        Assert.Equal((3, 20), (doc[1].Numerator, doc[1].Denominator));
        Assert.Equal((1, 4), (doc[2].Numerator, doc[2].Denominator));
        var second = doc[1].Image.Pixels.ToArray();
        Channels.Invert(doc[0].Image);
        Assert.True(doc[1].Image.Pixels.SequenceEqual(second));
        var avif = ModernImage.DecodeAvif(Read("sequence-fragmented-alpha.avif"));
        Assert.Equal((2, 3, 1, 25), (avif.FrameCount, avif.PlayCount, avif[0].Numerator, avif[0].Denominator));
        Assert.Equal(1, avif[0].Image.Pixels[3]);
        var heic = ModernImage.DecodeHeic(Read("sequence-reordered-444.heics"));
        Assert.Equal((5, 1, 24), (heic.FrameCount, heic[4].Numerator, heic[4].Denominator));
    }

    [Theory]
    [InlineData("lossless-rgba8.avif")]
    [InlineData("lossless-rgba8.heic")]
    [InlineData("lossless-rgba8.jxl")]
    public void Rejects_truncation_and_oversized_input_or_canvas(string name)
    {
        var bytes = Read(name);
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode(bytes.AsSpan(0, bytes.Length / 2)));
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode(bytes, new() { MaxInputBytes = bytes.Length - 1 }));
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode(bytes, new() { MaxPixels = 107 }));
        // The HEIC encoder padded this 12 × 9 image to a 64 × 64 coded item.
        int codedPixels = name.EndsWith(".heic", StringComparison.Ordinal) ? 4096 : 108;
        Assert.Equal(12, ModernImage.Decode(bytes, new() { MaxPixels = codedPixels, MaxMetadataBytes = 0 }).Width);
    }

    [Fact]
    public void Enforces_combined_frame_and_metadata_limits()
    {
        var bytes = Read("anim-alpha-three-plays.jxl");
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode(bytes, new() { MaxFrames = 2 }));
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode(bytes, new() { MaxPixels = 239 }));
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode(Read("metadata-exif-xmp-icc.avif"), new() { MaxMetadataBytes = 0 }));
        Assert.Throws<NotSupportedException>(() => ModernImage.Decode("not an image"u8));
    }
}
