using System.IO.Compression;
using Dnet.Image;
using Dnet.Image.Advanced;
using Dnet.Image.ModernFormats;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageStreamingTests
{
    [Fact]
    public void Raw8_consumes_exactly_one_raster_and_writes_blocks_before_end_of_input()
    {
        byte[] source = Enumerable.Range(0, 3 * 5 * 4 + 1).Select(i => (byte)i).ToArray();
        using var input = new Forward(new MemoryStream(source), read: true);
        using var sink = new MemoryStream();
        using var output = new Forward(sink, read: false);
        var calls = new List<(int, int)>();
        ImageStreaming.TransformRaw8(input, output, 3, 5, (rgba, width, row, count) =>
        {
            Assert.Equal(3, width);
            Assert.Equal(12 * count, rgba.Length);
            Assert.Equal(12 * (row + count), input.Consumed);
            Assert.Equal(12 * row, sink.Length);
            calls.Add((row, count));
            for (int i = 0; i < rgba.Length; i += 4) rgba[i] ^= 255;
        }, blockRows: 2);
        Assert.Equal([(0, 2), (2, 2), (4, 1)], calls);
        Assert.Equal(60, input.ReadByte());
        for (int i = 0; i < 60; i += 4) source[i] ^= 255;
        Assert.Equal(source[..60], sink.ToArray());
    }

    [Fact]
    public void Raw16_uses_little_endian_and_rejects_truncated_partial_blocks()
    {
        byte[] source = [0x12, 0x34, 3, 4, 5, 6, 0, 0];
        using var output = new MemoryStream();
        ImageStreaming.TransformRaw16(new MemoryStream(source), output, 1, 1, (pixels, _, _, _) =>
        {
            Assert.Equal(0x3412, pixels[0]);
            pixels[1] = 0xABCD;
        });
        Assert.Equal(new byte[] { 0x12, 0x34, 0xCD, 0xAB, 5, 6, 0, 0 }, output.ToArray());
        Assert.Throws<InvalidDataException>(() =>
            ImageStreaming.TransformRaw16(new MemoryStream(source), Stream.Null, 1, 2));
        Assert.Throws<ArgumentException>(() => ImageStreaming.TransformRaw8(output, output, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageStreaming.TransformRaw8(output, Stream.Null, 1, 1, blockRows: 0));
        Assert.Throws<InvalidDataException>(() => ImageStreaming.TransformRaw16(output, Stream.Null, int.MaxValue, 1));
    }

    [Fact]
    public void Png16_preserves_low_bits_and_metadata_with_rows_larger_than_the_history_window()
    {
        const int width = 4101, height = 11;
        var samples = new ushort[width * height * 4];
        for (int i = 0; i < samples.Length; i += 4)
        {
            samples[i] = (ushort)(i / 4);
            samples[i + 1] = (ushort)(i ^ 0x5555);
            samples[i + 2] = 12345;
            samples[i + 3] = i % 36 == 0 ? (ushort)0 : (ushort)36042;
        }
        var metadata = new ImageMetadata(xmp: "<xmp>test</xmp>"u8, icc: "opaque ICC"u8);
        var source = new ImageDocument16([new ImageFrame16(samples, width, height)], metadata: metadata);
        var png = source.Encode(ImageFileFormat.Png);
        using var input = new Forward(new MemoryStream([.. png, 215]), read: true);
        using var sink = new MemoryStream();
        using var output = new Forward(sink, read: false);
        var rows = new List<int>();
        ImageStreaming.TransformPng16(input, output, (pixels, w, row, count) =>
        {
            Assert.Equal(width, w);
            Assert.Equal(Math.Min(3, height - row), count);
            rows.Add(row);
            Assert.True(pixels.SequenceEqual(samples.AsSpan(row * w * 4, w * 4 * count)));
            for (int i = 0; i < pixels.Length; i += 4) pixels[i] ^= 65535;
        }, blockRows: 3);
        Assert.Equal([0, 3, 6, 9], rows);
        Assert.Equal(215, input.ReadByte());
        for (int i = 0; i < samples.Length; i += 4) samples[i] ^= 65535;
        var result = ImageDocument16.Load(sink.ToArray());
        Assert.Equal(samples, result[0].Pixels.ToArray());
        Assert.Equal(metadata.Xmp.ToArray(), result.Metadata.Xmp.ToArray());
        Assert.Equal(metadata.Icc.ToArray(), result.Metadata.Icc.ToArray());
    }

    [Theory]
    [InlineData(CompressionLevel.Optimal, 529, 142, 63)]
    [InlineData(CompressionLevel.NoCompression, 512, 97, 130000)]
    [InlineData(CompressionLevel.Fastest, 3, 4, 1)]
    public void Png8_decodes_independent_zlib_and_keeps_prediction_separate_from_edits(
        CompressionLevel level, int width, int height, int chunkSize)
    {
        int rowBytes = width * 4;
        byte[] source = new byte[rowBytes * height];
        new Random(531).NextBytes(source);
        byte[] lines = new byte[(rowBytes + 1) * height];
        for (int y = 0; y < height; y++)
        {
            int offset = y * rowBytes;
            lines[offset + y] = 2; // Up, including across block boundaries
            for (int i = offset; i < offset + rowBytes; i++)
            {
                if (level == CompressionLevel.Optimal && (i % 5) != 0) source[i] = (byte)(i / 11);
                lines[i + y + 1] = (byte)(source[i] - (y == 0 ? 0 : source[i - rowBytes]));
            }
        }
        byte[] png = Png(width, height, Zlib(lines, level), chunkSize);
        using var input = new Forward(new MemoryStream(png), read: true);
        using var output = new MemoryStream();
        ImageStreaming.TransformPng8(input, output, (pixels, w, row, count) =>
        {
            if (row == 7)
            {
                Assert.True(input.Consumed < png.Length - 12);
                Assert.True(output.Length > 33);
            }
            Assert.True(pixels.SequenceEqual(source.AsSpan(row * rowBytes, count * w * 4)));
            for (int i = 1; i < pixels.Length; i += 4) pixels[i] ^= 255;
        }, blockRows: 7);
        Assert.Equal(png.Length, input.Consumed);
        for (int i = 1; i < source.Length; i += 4) source[i] ^= 255;
        var encoded = output.ToArray();
        Assert.Equal(source, ImageDocument.Load(encoded)[0].Image.Pixels.ToArray());
        using var stream = new MemoryStream(encoded);
        using var forwarded = new MemoryStream();
        ImageStreaming.TransformPng8(stream, forwarded, blockRows: 1);
        Assert.Equal(source, ImageDocument.Load(forwarded.ToArray())[0].Image.Pixels.ToArray());
    }

    [Fact]
    public void All_five_png_filters_match_document_decode_when_every_row_is_edited()
    {
        const int width = 93, height = 15;
        var residuals = new byte[(width * 4 + 1) * height];
        new Random(792).NextBytes(residuals);
        for (int y = 0; y < height; y++) residuals[y * (width * 4 + 1)] = (byte)(y % 5);
        var input = Png(width, height, Zlib(residuals), 17);
        var expected = ImageDocument.Load(input)[0].Image.Pixels.ToArray();
        using var output = new MemoryStream();
        ImageStreaming.TransformPng8(new MemoryStream(input), output, (pixels, _, _, _) =>
        {
            for (int i = 0; i < pixels.Length; i++) pixels[i] ^= 128;
        }, blockRows: 1);
        for (int i = 0; i < expected.Length; i++) expected[i] ^= 128;
        Assert.Equal(expected, ImageDocument.Load(output.ToArray())[0].Image.Pixels.ToArray());
    }

    [Fact]
    public void Encoder_produces_independently_readable_zlib_with_noisy_and_smooth_rows()
    {
        const int width = 8195, height = 7;
        var source = new byte[width * height * 4];
        foreach (bool noisy in new[] { false, true })
        {
            if (noisy) new Random(157).NextBytes(source);
            var input = new ImageDocument(new RgbaImage(source, width, height)).Encode(ImageFileFormat.Png);
            using var png = new MemoryStream();
            ImageStreaming.TransformPng8(new MemoryStream(input), png, blockRows: 3);
            var encoded = png.ToArray();
            Assert.Equal(source, ImageDocument.Load(encoded)[0].Image.Pixels.ToArray());
            using var payload = new MemoryStream();
            for (int i = 8; i < encoded.Length;)
            {
                int size = ReadInt32BigEndian(encoded.AsSpan(i));
                if (encoded.AsSpan(i + 4, 4).SequenceEqual("IDAT"u8)) payload.Write(encoded, i + 8, size);
                i += 12 + size;
            }
            Assert.True(payload.Length < source.Length + 1024);
            payload.Position = 0;
            using var zlib = new ZLibStream(payload, CompressionMode.Decompress);
            var lines = new byte[height * (width * 4 + 1)];
            zlib.ReadExactly(lines);
            Assert.Equal(-1, zlib.ReadByte());
            for (int y = 0; y < height; y++)
                Assert.True(lines.AsSpan((width * 4 + 1) * y + 1, width * 4)
                    .SequenceEqual(source.AsSpan(y * width * 4, width * 4)));
        }
    }

    [Fact]
    public void Png_checks_limits_and_rejects_incompatible_formats_before_decoding()
    {
        var document = new ImageDocument(new RgbaImage(new byte[16], 2, 2), new ImageMetadata(xmp: "test"u8));
        var png = document.Encode(ImageFileFormat.Png);
        foreach (var limits in new ImageDecodeLimits[]
        {
            new() { MaxInputBytes = png.Length - 1 }, new() { MaxPixels = 3 },
            new() { MaxFrames = 0 }, new() { MaxMetadataBytes = 1 }
        })
            Assert.Throws<InvalidDataException>(() =>
                ImageStreaming.TransformPng8(new MemoryStream(png), Stream.Null, limits: limits));
        Assert.Throws<NotSupportedException>(() => ImageStreaming.TransformPng16(new MemoryStream(png), Stream.Null));
        Assert.Throws<NotSupportedException>(() => ImageStreaming.TransformPng8(new MemoryStream(Png(1, 1, [], interlace: 1)), Stream.Null));
        Assert.Throws<InvalidDataException>(() => ImageStreaming.TransformPng8(new MemoryStream(Png(32769, 1, [])), Stream.Null));
    }

    [Fact]
    public void Png_verifies_crc_adler_filters_and_exact_inflated_and_compressed_lengths()
    {
        byte[] valid = Zlib([0, 1, 2, 3, 4]);
        byte[] badAdler = valid.ToArray();
        badAdler[^1] ^= 1;
        byte[] png = Png(1, 1, valid);
        byte[] badCrc = png.ToArray();
        badCrc[^25] ^= 1;
        byte[][] malformed =
        [
            badCrc, png[..^1], Png(1, 1, badAdler), Png(1, 1, valid[..^1]), Png(1, 1, [.. valid, 0]),
            Png(1, 1, Zlib([0, 1, 2, 3])), Png(1, 1, Zlib([0, 1, 2, 3, 4, 5])), Png(1, 1, Zlib([5, 1, 2, 3, 4]))
        ];
        foreach (byte[] bytes in malformed)
            Assert.Throws<InvalidDataException>(() => ImageStreaming.TransformPng8(new MemoryStream(bytes), Stream.Null));
    }

    [Fact]
    public void Tall_png_requires_a_small_constant_allocation_at_fixed_width()
    {
        const int width = 512, height = 1024;
        var png = Png(width, height, Zlib(new byte[(width * 4 + 1) * height]));
        using var input = new MemoryStream(png);
        ImageStreaming.TransformPng8(input, Stream.Null, blockRows: 1);
        input.Position = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        ImageStreaming.TransformPng8(input, Stream.Null, blockRows: 1);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(bytes, 0, 192 * 1024);
    }

    private static byte[] Zlib(byte[] lines, CompressionLevel level = CompressionLevel.Optimal)
    {
        using var destination = new MemoryStream();
        using (var zlib = new ZLibStream(destination, level, leaveOpen: true)) zlib.Write(lines);
        return destination.ToArray();
    }

    // Independent fixture encoder. Empty IDAT chunks on either side of the
    // payload exercise chunk transitions even in the single-chunk cases.
    private static byte[] Png(int width, int height, byte[] payload, int chunkSize = int.MaxValue, byte interlace = 0)
    {
        using var output = new MemoryStream();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        byte[] header = new byte[13];
        WriteInt32BigEndian(header, width);
        WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 6;
        header[12] = interlace;
        Chunk("IHDR"u8, header);
        Chunk("IDAT"u8, []);
        for (int i = 0; i < payload.Length; i += chunkSize)
            Chunk("IDAT"u8, payload.AsSpan(i, Math.Min(chunkSize, payload.Length - i)));
        Chunk("IDAT"u8, []);
        Chunk("IEND"u8, []);
        return output.ToArray();

        void Chunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> field = stackalloc byte[4];
            WriteInt32BigEndian(field, data.Length);
            output.Write(field);
            output.Write(type);
            output.Write(data);
            uint crc = uint.MaxValue;
            for (int i = 0; i < data.Length + 4; i++)
            {
                crc ^= i < 4 ? type[i] : data[i - 4];
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
            }
            WriteUInt32BigEndian(field, ~crc);
            output.Write(field);
        }
    }

    private sealed class Forward(Stream inner, bool read) : Stream
    {
        internal int Consumed { get; private set; }
        public override bool CanRead => read;
        public override bool CanWrite => !read;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        public override int Read(byte[] buffer, int offset, int count)
        {
            int size = inner.Read(buffer, offset, Math.Min(count, 7));
            Consumed += size;
            return size;
        }
    }
}
