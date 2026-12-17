using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageModernEncoderTests
{
    private static RgbaImage Pattern(int width, int height, int offset = 0, bool opaque = false)
    {
        var bytes = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4;
            bytes[p] = (byte)(x * 3 + offset + 13);
            bytes[p + 1] = (byte)(y * 7 + offset);
            bytes[p + 2] = (byte)(x + y + offset);
            bytes[p + 3] = opaque ? (byte)255 : (byte)(x * 8 + y * 2 + offset);
        }
        return RgbaImage.TakeOwnership(bytes, width, height);
    }

    [Theory]
    [InlineData(ModernFormat.Avif)]
    [InlineData(ModernFormat.Heic)]
    [InlineData(ModernFormat.JpegXl)]
    public void Lossless_preserves_pixels_even_under_zero_alpha_and_keeps_source_unchanged(ModernFormat format)
    {
        foreach (var (w, h, opaque) in new[] { (1, 1, false), (17, 23, false), (64, 23, true), (267, 9, false) })
        {
            var source = new ImageDocument(Pattern(w, h, 0, opaque));
            var pixels = source[0].Image.Pixels.ToArray();
            var bytes = ModernImage.Encode(source, format);
            Assert.Equal(format, ModernImage.Detect(bytes));
            var decoded = ModernImage.Decode(bytes);
            Assert.Equal((w, h, 1), (decoded.Width, decoded.Height, decoded.FrameCount));
            Assert.True(pixels.AsSpan().SequenceEqual(decoded[0].Image.Pixels));
            Assert.True(pixels.AsSpan().SequenceEqual(source[0].Image.Pixels));
        }
    }

    [Theory]
    [InlineData(ModernFormat.Avif)]
    [InlineData(ModernFormat.Heic)]
    [InlineData(ModernFormat.JpegXl)]
    public void Lossy_changes_colour_with_bounded_error_and_preserves_every_alpha_byte(ModernFormat format)
    {
        var image = Pattern(17, 23);
        var file = ModernImage.Encode(new ImageDocument(image), format, quality: 85);
        var decoded = ModernImage.Decode(file);
        Assert.Equal((17, 23), (decoded.Width, decoded.Height));
        var actual = decoded[0].Image.Pixels;
        long error = 0;
        for (int i = 0; i < actual.Length; i++)
        {
            if ((i & 3) == 3) Assert.Equal(image.Pixels[i], actual[i]);
            else error += Math.Abs(image.Pixels[i] - actual[i]);
        }
        Assert.InRange(error / (17 * 23 * 3.0), 0.001, 5);
    }

    [Theory]
    [InlineData(ModernFormat.Avif, 0)]
    [InlineData(ModernFormat.Heic, 1)]
    [InlineData(ModernFormat.JpegXl, 3)]
    [InlineData(ModernFormat.Avif, 3)]
    [InlineData(ModernFormat.Heic, 3)]
    [InlineData(ModernFormat.JpegXl, 0)]
    public void Animations_preserve_play_count_exact_time_and_late_alpha(ModernFormat format, int plays)
    {
        var doc = new ImageDocument([
            new ImageFrame(Pattern(17, 23, opaque: true), 1, 30),
            new ImageFrame(Pattern(17, 23, 17), 3, 20),
            new ImageFrame(Pattern(17, 23, 47), 1, 24)
        ], plays);
        var result = ModernImage.Decode(ModernImage.Encode(doc, format));
        Assert.Equal((plays, 3), (result.PlayCount, result.FrameCount));
        for (int i = 0; i < doc.FrameCount; i++)
        {
            Assert.Equal((doc[i].Numerator, doc[i].Denominator), (result[i].Numerator, result[i].Denominator));
            Assert.True(doc[i].Image.Pixels.SequenceEqual(result[i].Image.Pixels));
        }
    }

    // Limits in KiB. Without reuse JPEG XL allocates 47 MiB to encode and 25 MiB to decode these frames,
    // AVIF 7.5 and 7.1 MiB, and HEIC 5.9 MiB to decode. The decoded frames themselves take 2.3 MiB.
    [Theory]
    [InlineData(ModernFormat.JpegXl, 12288, 12288)]
    [InlineData(ModernFormat.Avif, 6144, 5632)]
    [InlineData(ModernFormat.Heic, 4096, 4864)]
    public void Animations_reuse_codec_scratch_between_frames(ModernFormat format, int encodeLimit, int decodeLimit)
    {
        var frames = new ImageFrame[8];
        for (int i = 0; i < frames.Length; i++) frames[i] = new ImageFrame(Pattern(320, 240, i * 9), 80, 1000);
        var source = new ImageDocument(frames, 0);
        var encoded = ModernImage.Encode(source, format, 75);
        var first = ModernImage.Decode(encoded);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var again = ModernImage.Encode(source, format, 75);
        long encodeBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        var second = ModernImage.Decode(encoded);
        long decodeBytes = GC.GetAllocatedBytesForCurrentThread() - before;

        // Reused arrays must not carry one frame, or one operation, into the next.
        Assert.True(encoded.AsSpan().SequenceEqual(again));
        for (int i = 0; i < frames.Length; i++)
            Assert.True(first[i].Image.Pixels.SequenceEqual(second[i].Image.Pixels));
        Assert.InRange(encodeBytes, 1, encodeLimit * 1024L);
        Assert.InRange(decodeBytes, 1, decodeLimit * 1024L);
    }

    [Theory]
    [InlineData(ModernFormat.Avif)]
    [InlineData(ModernFormat.Heic)]
    [InlineData(ModernFormat.JpegXl)]
    public void Lossless_metadata_round_trip(ModernFormat format)
    {
        var file = Path.Combine(LocalizationTests.FindRoot(), "tools/e2e/image-extensions/fixtures/metadata-exif-xmp-icc.avif");
        var doc = ModernImage.DecodeAvif(File.ReadAllBytes(file));
        var result = ModernImage.Decode(ModernImage.Encode(doc, format));
        Assert.True(doc.Metadata.Icc.SequenceEqual(result.Metadata.Icc));
        Assert.True(doc.Metadata.Exif.SequenceEqual(result.Metadata.Exif));
        Assert.True(doc.Metadata.Xmp.SequenceEqual(result.Metadata.Xmp));
        Assert.True(doc[0].Image.Pixels.SequenceEqual(result[0].Image.Pixels));
        if (format == ModernFormat.JpegXl)
            Assert.Throws<NotSupportedException>(() => ModernImage.EncodeJpegXl(doc, quality: 80));
    }

    [Fact]
    public void Rejects_unknown_format_invalid_settings_and_unrepresentable_frame_delays()
    {
        var frame = new ImageFrame(Pattern(2, 1));
        var doc = new ImageDocument(frame.Image);
        Assert.Throws<ArgumentNullException>(() => ModernImage.EncodeAvif(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModernImage.Encode(doc, ModernFormat.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModernImage.EncodeHeic(doc, 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModernImage.EncodeAvif(doc, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModernImage.EncodeJpegXl(doc, effort: 10));
        Assert.Throws<NotSupportedException>(() => ModernImage.EncodeJpegXl(new ImageDocument([frame, frame])));
        var precise = new ImageDocument([new ImageFrame(frame.Image, 1, 65537), new ImageFrame(frame.Image, 1, 65539)]);
        Assert.Throws<NotSupportedException>(() => ModernImage.EncodeAvif(precise));
    }
}
