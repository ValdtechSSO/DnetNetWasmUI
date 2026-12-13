using static System.Buffers.Binary.BinaryPrimitives;
using Dnet.Image;
using Dnet.Image.Advanced;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageBlockTests
{
    private static byte[] Fixture(string name) =>
        File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "tools/e2e/image-extensions/fixtures/compat", name));

    private sealed class ShortInput(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(1, count));
    }

    private static RgbaImage Source(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        new Random(733).NextBytes(pixels);
        return RgbaImage.TakeOwnership(pixels, width, height);
    }

    [Fact]
    public void Fused_8_matches_sequential_including_hidden_colours_and_reuse()
    {
        var pipeline = new ImagePipeline8().Exposure(-.5).Temperature(20).Levels(5, 245, 1.1)
            .Curves([new(0, 7), new(127, 200), new(255, 210)], PhotoChannel.Blue)
            .WhiteBalance(new(150, 100, 200)).AlterChannels(10, -20, 45).Invert();
        foreach (int width in new[] { 1, 257, 512 })
        {
            var image = Source(width, 37);
            var expected = new RgbaImage(image.Pixels, width, 37);
            Photography.Exposure(expected, -.5);
            Photography.Temperature(expected, 20);
            Photography.Levels(expected, 5, 245, 1.1);
            Photography.Curves(expected, [new(0, 7), new(127, 200), new(255, 210)], PhotoChannel.Blue);
            Photography.WhiteBalance(expected, new Rgb(150, 100, 200));
            Channels.AlterChannels(expected, 10, -20, 45);
            Channels.Invert(expected);
            pipeline.Apply(image);
            Assert.True(expected.Pixels.SequenceEqual(image.Pixels));
        }
        Assert.Throws<ArgumentException>(() => pipeline.Apply(new byte[5]));
    }

    [Fact]
    public void Fused_16_and_streaming_TIFF_preserve_low_bits_and_delays()
    {
        var values = Enumerable.Range(0, 257 * 259 * 4).Select(i => (ushort)(i * 197 + i / 4)).ToArray();
        var source = new ImageDocument16([new ImageFrame16(values, 257, 259)]);
        var pipe = new ImagePipeline16(source).Exposure(.2).Temperature(-10).Levels(251, 64000, 1.25)
            .Curves([new(0, 1), new(65535, 56000)], PhotoChannel.Red).AlterChannels(15, -12, 72).Invert();
        var expected = source.Exposure(.2).Temperature(-10).Levels(251, 64000, 1.25)
            .Curves([new(0, 1), new(65535, 56000)], PhotoChannel.Red).AlterChannels(15, -12, 72).Invert();
        var actual = pipe.Apply(source);
        Assert.True(expected[0].Pixels.SequenceEqual(actual[0].Pixels));
        Assert.True(source[0].Pixels.SequenceEqual(values));
        var anim = new ImageDocument16([new ImageFrame16(values, 257, 259, 17), source[0]], playCount: 3);
        var result = pipe.Apply(anim);
        Assert.Equal(17, result[0].Numerator);
        Assert.Equal(3, result.PlayCount);
        Assert.True(result[1].Pixels.SequenceEqual(expected[0].Pixels));
        using var output = new MemoryStream();
        ImageStreaming.TransformTiff16(new MemoryStream(source.Encode(ImageFileFormat.Tiff)), output, pipe.Apply, 7);
        Assert.Equal(expected.Encode(ImageFileFormat.Tiff), output.ToArray());
    }

    [Theory]
    [InlineData("420.jpg")]
    [InlineData("444.jpg")]
    [InlineData("411.jpg")]
    [InlineData("422.jpg")]
    [InlineData("440.jpg")]
    [InlineData("gray.jpg")]
    [InlineData("rgb.jpg")]
    public void Sequential_scan_matches_full_JPEG_at_every_row(string name)
    {
        var file = Fixture(name);
        var expected = ImageDocument.Load(file)[0].Image;
        int seen = 0;
        using var output = new MemoryStream();
        ImageStreaming.TransformJpeg8(new ShortInput(file), output, (block, width, row, count) =>
        {
            Assert.Equal(seen, row);
            Assert.True(block.SequenceEqual(expected.Pixels.Slice(row * width * 4, count * width * 4)));
            seen += count;
        }, 84);
        Assert.Equal(expected.Height, seen);
        Assert.Equal(expected.GetBytesJpeg(84), output.ToArray());
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(513, 105)]
    [InlineData(25, 713)]
    public void WebP_crosses_runs_and_block_boundaries(int width, int height)
    {
        var image = Source(width, height);
        if (height > 500) image.Buffer.AsSpan(73, 40000).Clear();
        var file = image.GetBytesWebP();
        var pipeline = new ImagePipeline8().Invert().Temperature(15);
        pipeline.Apply(image);
        foreach (bool adaptive in new[] { false, true })
        {
            using var scratch = adaptive ? new MemoryStream() : null;
            using var output = new MemoryStream();
            ImageStreaming.TransformWebP8(new ShortInput(file), output, pipeline.Apply, 3, scratch: scratch);
            if (adaptive) Assert.Equal(image.GetBytesWebP(), output.ToArray());
            Assert.True(image.Pixels.SequenceEqual(ImageDocument.Load(output.ToArray())[0].Image.Pixels));
        }
    }

    [Theory]
    [InlineData(ImageFileFormat.Tiff)]
    [InlineData(ImageFileFormat.Jpeg)]
    [InlineData(ImageFileFormat.WebP)]
    public void Validate_limits_truncation_and_encoded_bytes(ImageFileFormat format)
    {
        var file = new ImageDocument(Source(259, 213)).Encode(format);
        var pipeline = new ImagePipeline8().Exposure(1);
        byte[] Run(byte[] data, ImageDecodeLimits? bounds = null)
        {
            using var input = new MemoryStream(data);
            using var output = new MemoryStream();
            using var scratch = new MemoryStream();
            switch (format)
            {
                case ImageFileFormat.Jpeg: ImageStreaming.TransformJpeg8(input, output, pipeline.Apply, limits: bounds); break;
                case ImageFileFormat.WebP: ImageStreaming.TransformWebP8(input, output, pipeline.Apply, limits: bounds, scratch: scratch); break;
                default: ImageStreaming.TransformTiff8(input, output, pipeline.Apply, limits: bounds); break;
            }
            Assert.True(input.CanRead && output.CanWrite);
            return output.ToArray();
        }
        var expected = ImageDocument.Load(file);
        pipeline.Apply(expected[0].Image);
        Assert.Equal(expected.Encode(format, stripMetadata: true), Run(file));
        Assert.Throws<InvalidDataException>(() => Run(file, new() { MaxPixels = 100 }));
        Assert.Throws<InvalidDataException>(() => Run(file, new() { MaxInputBytes = file.Length - 1 }));
        Assert.Throws<InvalidDataException>(() => Run(file[..^1]));
    }

    [Fact]
    public void Tiff_accepts_big_endian_RGB_strips_with_relative_offsets_and_rejects_bad_ranges()
    {
        // A 2 by 3 RGB16 image split after two rows, in a stream with a prefix.
        using var file = new MemoryStream();
        file.Write("MM\0*\0\0\0,"u8);
        var rgba = new ushort[24];
        for (int i = 0; i < rgba.Length; i++)
        {
            if (i % 4 == 3) { rgba[i] = 65535; continue; }
            rgba[i] = (ushort)(i * 1703);
            file.WriteByte((byte)(rgba[i] >> 8));
            file.WriteByte((byte)rgba[i]);
        }
        var entries = new TiffEntries(false);
        entries.Long(256, 2);
        entries.Long(257, 3);
        entries.Add(258, 3, 3, [0,16,0,16,0,16]);
        entries.Short(262, 2);
        entries.Add(273, 4, 2, [0,0,0,8,0,0,0,32]);
        entries.Short(277, 3);
        entries.Long(278, 2);
        entries.Add(279, 4, 2, [0,0,0,24,0,0,0,12]);
        entries.Write(file);
        using var input = new MemoryStream([0, 0, ..file.ToArray()]) { Position = 2 };
        using var output = new MemoryStream();
        int calls = 0;
        ImageStreaming.TransformTiff16(input, output, (pixels, width, row, count) =>
        {
            Assert.Equal(2, width);
            Assert.Equal(calls++ * 2, row);
            Assert.Equal(Math.Min(2, 3 - row), count);
            Assert.True(pixels.SequenceEqual(rgba.AsSpan(row * 8, count * 8)));
        });
        Assert.Equal(2, calls);
        Assert.True(ImageDocument16.Load(output.ToArray())[0].Pixels.SequenceEqual(rgba));
        var malformed = file.ToArray();
        WriteInt32BigEndian(malformed.AsSpan(malformed.Length - 12), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => ImageStreaming.TransformTiff16(new MemoryStream(malformed), Stream.Null));
        Assert.Throws<NotSupportedException>(() => ImageStreaming.TransformTiff8(new MemoryStream(file.ToArray()), Stream.Null));
    }

    [Fact]
    public void Streaming_WebP_reuses_one_row_of_history_and_separate_scratch_only_once()
    {
        var image = Source(97, 171);
        using var input = new MemoryStream(image.GetBytesWebP());
        using var scratch = new MemoryStream();
        scratch.WriteByte(71);
        using var output = new MemoryStream();
        int next = 0;
        ImageStreaming.TransformWebP8(input, output, (pixels, width, row, count) =>
        {
            Assert.Equal(next, row);
            Assert.Equal(1, count);
            Assert.True(pixels.SequenceEqual(image.Pixels.Slice(row * width * 4, pixels.Length)));
            next++;
        }, 1, scratch: scratch);
        Assert.Equal(image.Height, next);
        Assert.Equal(71, scratch.GetBuffer()[0]);
        Assert.Equal(1 + image.Pixels.Length, scratch.Length);
        Assert.Equal(image.GetBytesWebP(), output.ToArray());
    }

    [Fact]
    public void Streaming_JPEG_and_WebP_start_output_before_the_end_and_leave_streams_open_on_failure()
    {
        var image = Source(400, 180);
        foreach (bool jpeg in new[] { true, false })
        {
            using var input = new MemoryStream(jpeg ? image.GetBytesJpeg(95) : image.GetBytesWebP());
            using var output = new MemoryStream();
            void Stop(Span<byte> pixels, int width, int first, int count)
            {
                if (first == 0) return;
                Assert.True(input.Position < input.Length && output.Length > 0);
                throw new OperationCanceledException();
            }
            Assert.Throws<OperationCanceledException>(() =>
            {
                if (jpeg) ImageStreaming.TransformJpeg8(input, output, Stop);
                else ImageStreaming.TransformWebP8(input, output, Stop);
            });
            Assert.True(input.CanRead && output.CanWrite);
        }
    }

    [Fact]
    public void Unsupported_profiles_do_not_fall_back_to_full_frame()
    {
        foreach (string name in new[] { "420-progressive.jpg", "420-multi.jpg", "cmyk.jpg", "ycck.jpg" })
            Assert.Throws<NotSupportedException>(() => ImageStreaming.TransformJpeg8(new ShortInput(Fixture(name)), Stream.Null));
        Assert.Throws<NotSupportedException>(() => ImageStreaming.TransformWebP8(new ShortInput(Fixture("opaque.webp")), Stream.Null));
        Assert.Throws<ArgumentException>(() => ImageStreaming.TransformTiff8(new ShortInput([]), Stream.Null));
        var data = new MemoryStream();
        Assert.Throws<ArgumentException>(() => ImageStreaming.TransformWebP8(data, Stream.Null, scratch: data));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageStreaming.TransformWebP8(data, Stream.Null, blockRows: 0));
    }
}
