using System.Buffers.Binary;
using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageDocumentTests
{
    private static RgbaImage Raster(int w = 17, int h = 11, bool alpha = true)
    {
        var bytes = new byte[4 * w * h];
        new Random(43019).NextBytes(bytes);
        if (!alpha)
            for (int i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
        return new RgbaImage(bytes, w, h);
    }

    private static ImageMetadata Tags(int orientation, bool little = true, int profileSize = 128)
    {
        var exif = Convert.FromHexString(little ? "49492A0008000000010012010300010000000100000000000000"
            : "4D4D002A00000008000101120003000000010001000000000000");
        exif[little ? 18 : 19] = (byte)orientation;
        var profile = new byte[profileSize];
        new Random(720).NextBytes(profile);
        return new ImageMetadata(exif, "<x:xmpmeta>àé</x:xmpmeta>"u8, profile);
    }

    [Theory]
    [InlineData(ImageFileFormat.Png)]
    [InlineData(ImageFileFormat.Apng)]
    [InlineData(ImageFileFormat.WebP)]
    [InlineData(ImageFileFormat.Bmp)]
    [InlineData(ImageFileFormat.Tga)]
    [InlineData(ImageFileFormat.Qoi)]
    [InlineData(ImageFileFormat.Ppm)]
    [InlineData(ImageFileFormat.Psd)]
    [InlineData(ImageFileFormat.Tiff)]
    public void Lossless_formats_round_trip_and_leave_inputs_unchanged(ImageFileFormat format)
    {
        foreach (bool alpha in new[] { false, true })
        {
            var image = Raster(alpha: alpha && format != ImageFileFormat.Ppm);
            var expected = image.Pixels.ToArray();
            var bytes = new ImageDocument(image).Encode(format);
            var original = bytes.ToArray();
            Assert.Equal(format, ImageDocument.DetectFormat(bytes));
            var doc = ImageDocument.Load(bytes);
            Assert.Equal(original, bytes);
            Assert.Equal(expected, image.Pixels.ToArray());
            Assert.Equal((17, 11, 1), (doc.Width, doc.Height, doc.FrameCount));
            Assert.Equal(expected, doc[0].Image.Pixels.ToArray());
            Assert.Throws<InvalidDataException>(() => ImageDocument.Load(bytes, new ImageDecodeLimits { MaxPixels = 186 }));
            Assert.Throws<InvalidDataException>(() => ImageDocument.Load(bytes, new ImageDecodeLimits { MaxInputBytes = bytes.Length - 1 }));
        }
    }

    [Theory]
    [InlineData(ImageFileFormat.Jpeg, 150000)]
    [InlineData(ImageFileFormat.WebP, 128)]
    [InlineData(ImageFileFormat.Png, 128)]
    [InlineData(ImageFileFormat.Apng, 128)]
    [InlineData(ImageFileFormat.Psd, 129)]
    [InlineData(ImageFileFormat.Tiff, 129)]
    public void Container_preserves_packets_and_strips_only_on_request(ImageFileFormat format, int size)
    {
        var metadata = Tags(8, false, size);
        var original = new ImageDocument(Raster(alpha: false), metadata);
        byte[] file = original.Encode(format);
        var decoded = ImageDocument.Load(file);
        Assert.Equal(8, decoded.Metadata.Orientation);
        Assert.True(metadata.Exif.SequenceEqual(decoded.Metadata.Exif));
        Assert.True(metadata.Icc.SequenceEqual(decoded.Metadata.Icc));
        Assert.True(metadata.Xmp.SequenceEqual(decoded.Metadata.Xmp));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(file, new ImageDecodeLimits { MaxMetadataBytes = size }));
        Assert.True(ImageDocument.Load(original.Encode(format, stripMetadata: true)).Metadata.IsEmpty);
        Assert.Throws<NotSupportedException>(() => original.Encode(ImageFileFormat.Qoi));
    }

    [Theory]
    [InlineData(1, "123456")]
    [InlineData(2, "321654")]
    [InlineData(3, "654321")]
    [InlineData(4, "456123")]
    [InlineData(5, "142536")]
    [InlineData(6, "415263")]
    [InlineData(7, "635241")]
    [InlineData(8, "362514")]
    public void Orientation_is_applied_once_without_modifying_input(int orientation, string expected)
    {
        foreach (bool little in new[] { false, true })
        {
            var pixels = new byte[24];
            for (int i = 0; i < 6; i++) pixels[4 * i] = (byte)('1' + i);
            var source = new ImageDocument(new RgbaImage(pixels, 3, 2), Tags(orientation, little));
            var result = source.AutoOrient();
            Assert.Equal(orientation >= 5 ? (2, 3) : (3, 2), (result.Width, result.Height));
            for (int i = 0; i < 6; i++) Assert.Equal((byte)expected[i], result[0].Image.Pixels[i * 4]);
            Assert.Equal(orientation, source.Metadata.Orientation);
            Assert.Equal(pixels, source[0].Image.Pixels.ToArray());
            Assert.Equal(1, result.Metadata.Orientation);
            Assert.Same(result, result.AutoOrient());
        }
    }

    [Theory]
    [InlineData(ImageFileFormat.Gif)]
    [InlineData(ImageFileFormat.Apng)]
    [InlineData(ImageFileFormat.WebP)]
    public void Animation_preserves_timing_loops_transparency_and_ownership(ImageFileFormat format)
    {
        var a = new RgbaImage([1,2,3,255, 0,0,0,0], 2, 1);
        var b = new RgbaImage([0,0,0,0, 9,8,7,255], 2, 1);
        foreach (int plays in new[] { 0, 1, 4 })
        {
            var original = new ImageDocument([new ImageFrame(a, 7, 100), new ImageFrame(b, 310)], plays);
            var bytes = original.Encode(format);
            var doc = ImageDocument.Load(bytes);
            Assert.Equal((2, plays), (doc.FrameCount, doc.PlayCount));
            Assert.Equal(70 * doc[0].Denominator, doc[0].Numerator * 1000);
            Assert.Equal(310 * doc[1].Denominator, doc[1].Numerator * 1000);
            Assert.True(a.Pixels.SequenceEqual(doc[0].Image.Pixels));
            Assert.True(b.Pixels.SequenceEqual(doc[1].Image.Pixels));
            var transformed = doc.Map(image => Transform.Crop(image, 0, 0, 1, 1));
            Assert.Equal(1, transformed.Width);
            Assert.Equal(doc[1].Numerator, transformed[1].Numerator);
            Assert.Equal(doc.PlayCount, transformed.PlayCount);
            Channels.Invert(doc[0].Image);
            Assert.True(b.Pixels.SequenceEqual(doc[1].Image.Pixels));
            Assert.Throws<InvalidDataException>(() => ImageDocument.Load(bytes, new ImageDecodeLimits { MaxFrames = 1 }));
            Assert.Throws<InvalidDataException>(() => ImageDocument.Load(bytes, new ImageDecodeLimits { MaxPixels = 3 }));
            Assert.Throws<NotSupportedException>(() => doc.Encode(ImageFileFormat.Png));
        }
    }

    [Fact]
    public void Gif_handles_LZW_growth_and_dictionary_resets()
    {
        var pixels = new byte[193 * 179 * 4];
        var random = new Random(1745);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)random.Next(256);
            pixels[i + 3] = 255;
        }
        var encoded = new ImageDocument(new RgbaImage(pixels, 193, 179)).Encode(ImageFileFormat.Gif);
        Assert.Equal(pixels, ImageDocument.Load(encoded)[0].Image.Pixels.ToArray());
    }

    [Fact]
    public void Gif_composites_partial_frames_and_restores_the_previous_canvas()
    {
        // Three independent one-pixel image descriptors on a two-pixel canvas.
        byte[] bytes = Convert.FromHexString("47494638396102000100800000FF00000000FF" +
            "2C0000000001000100000202440100" +
            "21F9040C010000002C00000000010001000002024C0100" +
            "2C01000000010001000002024C01003B");
        var doc = ImageDocument.Load(bytes);
        Assert.Equal(3, doc.FrameCount);
        Assert.Equal(new byte[] { 255,0,0,255, 0,0,0,0 }, doc[0].Image.Pixels.ToArray());
        Assert.Equal(new byte[] { 0,0,255,255, 0,0,0,0 }, doc[1].Image.Pixels.ToArray());
        Assert.Equal(new byte[] { 255,0,0,255, 0,0,255,255 }, doc[2].Image.Pixels.ToArray());
    }

    [Fact]
    public void Fractional_APNG_timing_is_not_silently_rounded()
    {
        var source = new ImageDocument([new ImageFrame(Raster(alpha: false), 1, 60)], 0);
        var doc = ImageDocument.Load(source.Encode(ImageFileFormat.Apng));
        Assert.Equal((1, 60), (doc[0].Numerator, doc[0].Denominator));
        Assert.Throws<NotSupportedException>(() => doc.Encode(ImageFileFormat.Gif));
        Assert.Throws<NotSupportedException>(() => doc.Encode(ImageFileFormat.WebP));
    }

    [Fact]
    public void Invalid_inputs_and_lossy_conversions_are_explicit()
    {
        var source = new ImageDocument(Raster());
        Assert.Throws<NotSupportedException>(() => source.Encode(ImageFileFormat.Gif));
        Assert.Throws<NotSupportedException>(() => source.Encode(ImageFileFormat.Ppm));
        Assert.Throws<NotSupportedException>(() => new ImageDocument(Raster(30, 30, false)).Encode(ImageFileFormat.Gif));
        Assert.Throws<NotSupportedException>(() => ImageDocument.Load("unknown"u8));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load("P6\n3 5\n255\n"u8));
        var png = source.Encode(ImageFileFormat.Apng);
        png[55] ^= 1;
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(png));
        var riff = source.Encode(ImageFileFormat.WebP);
        BinaryPrimitives.WriteInt32LittleEndian(riff.AsSpan(16), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(riff));
        var qoi = source.Encode(ImageFileFormat.Qoi);
        qoi[^1] = 0;
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(qoi));
        Assert.Equal(1, new ImageMetadata("II*\0\xff\xff\xff\x7f"u8).Orientation);
    }

    [Fact]
    public void Ppm_reads_big_endian_samples_comments_and_a_pixel_starting_with_whitespace()
    {
        var image = ImageDocument.Load("P6\n# test\n1 1\n1023\n\0\0\x02\0\x03\0"u8);
        Assert.Equal(new byte[] { 0,128,191,255 }, image[0].Image.Pixels.ToArray());
        Assert.Equal(new byte[] { 10,35,32,255 }, ImageDocument.Load("P6 1 1 255\n\n# "u8)[0].Image.Pixels.ToArray());
    }

    [Fact]
    public void Gif_quantization_is_explicit_deterministic_and_preserves_binary_alpha()
    {
        var source = Raster(119, 89);
        var original = source.Pixels.ToArray();
        var converted = Transform.QuantizeForGif(source);
        var repeated = Transform.QuantizeForGif(source);
        Assert.Equal(original, source.Pixels.ToArray());
        Assert.True(converted.Pixels.SequenceEqual(repeated.Pixels));
        var colours = new HashSet<uint>();
        for (int p = 0; p < original.Length; p += 4)
        {
            colours.Add(BinaryPrimitives.ReadUInt32LittleEndian(converted.Pixels[p..]));
            Assert.Equal(original[p + 3] < 128 ? 0 : 255, converted.Pixels[p + 3]);
        }
        Assert.InRange(colours.Count, 200, 256);
        var gif = new ImageDocument(converted).Encode(ImageFileFormat.Gif);
        Assert.True(converted.Pixels.SequenceEqual(ImageDocument.Load(gif)[0].Image.Pixels));
        var small = Raster(5, 6, false);
        Assert.True(small.Pixels.SequenceEqual(Transform.QuantizeForGif(small).Pixels));
    }

    [Fact]
    public void Apng_skips_the_poster_blends_partial_frames_and_disposes_to_transparency()
    {
        // Independent zlib streams. The white IDAT poster precedes all three fcTL records.
        var data = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAACGFjVEwAAAADAAAAAM7tusAAAAALSURBVHicY/gPBQAj5Qf5ijR4sw" +
            "AAABpmY1RMAAAAAAAAAAIAAAABAAAAAAAAAAAAAQAAAAD0vjOvAAAAEmZkQVQAAAABeJxj+M/AAEL/AQ/5A/29pjY5AAAAGmZjVEwA" +
            "AAACAAAAAQAAAAEAAAAAAAAAAAABAAABAdRiZzgAAAARZmRBVAAAAAN4nGNg+M/QAAADggGAfMtw9QAAABpmY1RMAAAABAAAAAEAAA" +
            "ABAAAAAQAAAAAAAQAAAACWOstVAAAAEWZkQVQAAAAFeJxj+P///38ACfsD/VxH5zMAAAAASUVORK5CYII=");
        var doc = ImageDocument.Load(data);
        Assert.Equal((3, 0), (doc.FrameCount, doc.PlayCount));
        Assert.Equal((1, 100), (doc[0].Numerator, doc[0].Denominator));
        Assert.Equal(new byte[] { 255,0,0,255, 0,0,255,255 }, doc[0].Image.Pixels.ToArray());
        Assert.Equal(new byte[] { 127,128,0,255, 0,0,255,255 }, doc[1].Image.Pixels.ToArray());
        Assert.Equal(new byte[] { 0,0,0,0, 255,255,255,255 }, doc[2].Image.Pixels.ToArray());
    }
}
