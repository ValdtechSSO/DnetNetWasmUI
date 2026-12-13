using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageEncodingTests
{
    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 4)]
    [InlineData(3, 257)]
    [InlineData(5, 1026)]
    [InlineData(7, 8195)]
    public void Packed_PNG_codes_match_individual_literals_across_bit_and_group_boundaries(int shift, int length)
    {
        var row = new byte[length];
        for (int i = 0; i < row.Length; i++) row[i] = (byte)(i * 193 + 17);
        var expected = new BitStream();
        var actual = new BitStream();
        int prefix = (1 << shift) - 1;
        expected.Write(prefix, shift);
        actual.Write(prefix, shift);
        foreach (byte value in row) expected.Write(PngEncoder.Codes[value], PngEncoder.Lengths[value]);
        PngEncoder.Compress(actual, row);
        // Include a following symbol to catch a matching last byte with a
        // different pending-bit count. The input has no repeated zeros.
        expected.Write(0x5c3, 11);
        actual.Write(0x5c3, 11);
        Assert.Equal(expected.Finish().ToArray(), actual.Finish().ToArray());
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 3)]
    [InlineData(33, 17)]
    [InlineData(1031, 8)]
    public void WebP_bands_predict_from_the_original_above_row_even_in_place(int width, int rows)
    {
        const int height = 37;
        int stride = width * 4;
        byte[] source = new byte[height * stride];
        new Random(318).NextBytes(source);
        var expected = new byte[source.Length];
        for (int i = 0; i < source.Length; i += 4)
        {
            int origin = i < stride ? i - 4 : i - stride;
            int green = source[i + 1] - (origin < 0 ? 0 : source[origin + 1]);
            for (int c = 0; c < 4; c++)
            {
                int prior = origin >= 0 ? source[origin + c] : c == 3 ? 255 : 0;
                expected[i + c] = (byte)(source[i + c] - prior - (c is 0 or 2 ? green : 0));
            }
        }
        byte[] copy = source.ToArray();
        for (int y = 0; y < height; y += rows)
        {
            var band = copy.AsSpan(y * stride, Math.Min(rows, height - y) * stride);
            WebPEncoder.Predict(band, MemoryMarshal.Cast<byte, uint>(band), stride,
                y == 0 ? default : source.AsSpan((y - 1) * stride, stride));
        }
        if (!BitConverter.IsLittleEndian)
            for (int i = 0; i < copy.Length; i += 4) copy.AsSpan(i, 4).Reverse();
        Assert.Equal(expected, copy);
    }

    [Fact]
    public void Resetting_a_WebP_tree_discards_lengths_when_a_channel_becomes_constant()
    {
        var tree = new WebPEncoder.Huffman(256);
        var bits = new BitStream();
        Array.Fill(tree.Frequency, 1);
        tree.WriteTree(bits);
        Assert.Equal(2048, tree.BitLength());
        tree.Reset();
        tree.Frequency[223] = 4000;
        tree.WriteTree(bits);
        Assert.Equal(0, tree.BitLength());
        Assert.All(tree.Packed(), code => Assert.Equal(0u, code));
    }

    [Fact]
    public void Reused_JPEG_encoder_resets_predictors_bit_stream_and_quality_between_images()
    {
        var encoder = new JpegEncoder();
        var original = new RgbaImage(Ramp(19, 23), 19, 23);
        var snapshot = encoder.EncodeInto(original, 95).ToArray();
        foreach (var (w, h, quality) in new[] { (1, 1, 95), (8, 24, 0), (43, 57, 110), (7, 3, 40), (19, 23, 95) })
        {
            var frame = new RgbaImage(Ramp(w, h), w, h);
            Assert.Equal(frame.GetBytesJpeg(Math.Clamp(quality, 1, 100)), encoder.EncodeInto(frame, quality).ToArray());
        }
        Assert.Equal(original.GetBytesJpeg(95), snapshot);
        Assert.Throws<InvalidOperationException>(() => new RgbaImage([], 0, 0).GetBytesJpeg(95));
    }

    [Fact]
    public void Reused_WebP_predictions_are_overwritten_and_never_alias_previous_exports()
    {
        const int width = 17, height = 13;
        var pixels = Ramp(width, height);
        var first = new RgbaImage(pixels, width, height);
        var opaque = new RgbaImage(Enumerable.Repeat((byte)255, pixels.Length).ToArray(), width, height);
        var buffer = new uint[width * height];
        var bytes = WebPEncoder.Encode(first, buffer);
        Assert.Equal(opaque.GetBytesWebP(), WebPEncoder.Encode(opaque, buffer));
        Assert.Equal(first.GetBytesWebP(), bytes);
        Assert.Equal(bytes, WebPEncoder.Encode(first, buffer));
        Assert.Equal(pixels, first.Pixels.ToArray());
        Assert.Throws<ArgumentException>(() => WebPEncoder.Encode(first, new uint[buffer.Length - 1]));
    }

    [Fact]
    public void Worker_buffers_survive_changing_sizes_transparency_and_incompressible_rows()
    {
        var stream = new BitStream();
        var scratch = new byte[128 * 1024];
        var random = new Random(4108);
        foreach (var (w, h) in new[] { (1, 1), (64, 255), (3, 5), (17, 7), (233, 203), (1, 9), (8, 1) })
        {
            foreach (var noisy in new[] { true, false })
            {
                var pixels = new byte[w * h * 4];
                if (noisy) random.NextBytes(pixels);
                else Array.Fill(pixels, (byte)255);
                var frame = new RgbaImage(pixels, w, h);
                var png = frame.GetBytes();
                Assert.Equal(png, PngEncoder.EncodeInto(frame, stream).ToArray());
                var webp = frame.GetBytesWebP();
                Array.Fill(scratch, (byte)0xab);
                var result = WebPEncoder.EncodeDisposable(frame, ref scratch).ToArray();
                Assert.Equal(webp, result);
                Assert.Equal(pixels, ImageDocument.Load(result)[0].Image.Pixels.ToArray());
            }
        }
    }

    // Digests from @silvia-odwyer/photon 0.3.3, using the same RGBA ramp.
    [Theory]
    [InlineData(1, 1, "b9ec10e4af1e324565554a8f95a0df9906fd782074a9a78d3be742ce45e0fc43", "3086da55e328a6b99257a79eb93154ed253c1220c86041923da31c65374079aa")]
    [InlineData(9, 7, "45ab9d309079173285fa9022313c596caf0b3924ac70178edea0ee9563a75ad1", "622ef39b5d194ae6c53ea86fdb52d2e0b0123625b05d67a5c0f46552d1b6decc")]
    [InlineData(129, 141, "3780c28d9b9221267db5c7334ad4180ab0c530d91c44c031d194b252a79a5195", "43e6976ab0d2ed10855753b7d9c028671cd277d9111b87e12005d482c33d1545")]
    public void Lossless_files_match_Photon(int width, int height, string png, string webp)
    {
        var pixels = Ramp(width, height);
        var image = new RgbaImage(pixels, width, height);
        Assert.Equal(png, Convert.ToHexStringLower(SHA256.HashData(image.GetBytes())));
        Assert.Equal(webp, Convert.ToHexStringLower(SHA256.HashData(image.GetBytesWebP())));
        Assert.Equal(pixels, image.Pixels.ToArray());
    }

    [Theory]
    [InlineData(1, "bfe92cee9652d6d203202527d19f40b6bad87d1b3afc42efe81727ee6c73e600")]
    [InlineData(95, "5eeca43543bc3bacdaf792855aaf29fe1b1be2ba89e39072842fba473559f9a6")]
    [InlineData(100, "868081827573587293686c5c634be3beaf33a1d7a44087c3ec0c688a9ac937f5")]
    public void Jpeg_matches_Photon_with_partial_blocks(int quality, string digest)
    {
        var pixels = Ramp(9, 7);
        var image = new RgbaImage(pixels, 9, 7);
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(image.GetBytesJpeg(quality))));
        Assert.Equal(pixels, image.Pixels.ToArray());
    }

    [Fact]
    public void Repeated_pixels_match_Photon_compressed_scanlines_and_runs()
    {
        const int width = 257, height = 153;
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var value = (byte)((i / 4 % width) / 8 + (i / 4 / width) / 4);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
            pixels[i + 3] = 255;
        }
        var image = new RgbaImage(pixels, width, height);
        Assert.Equal("d68d9f9cf3138e5789023555ed08bdc988559fef923a8d6751d8e54ebffda6b9",
            Convert.ToHexStringLower(SHA256.HashData(image.GetBytes())));
        Assert.Equal("3517d4c405be9fc9d76db030ee1c4dfbaae300e20fe2314bddcc7b51ba48a022",
            Convert.ToHexStringLower(SHA256.HashData(image.GetBytesWebP())));
    }

    [Fact]
    public void Encoders_check_dimensions_and_clamp_Jpeg_quality()
    {
        var empty = new RgbaImage([], 1, 0);
        Assert.Throws<InvalidOperationException>(() => empty.GetBytes());
        Assert.Throws<InvalidOperationException>(() => empty.GetBytesJpeg(80));
        Assert.Throws<InvalidOperationException>(() => empty.GetBytesWebP());
        Assert.Throws<InvalidOperationException>(() => new RgbaImage(new byte[65536 * 4], 1, 65536).GetBytesJpeg(80));
        Assert.Throws<InvalidOperationException>(() => new RgbaImage(new byte[16385 * 4], 16385, 1).GetBytesWebP());
        var image = new RgbaImage(Ramp(9, 7), 9, 7);
        Assert.Equal(image.GetBytesJpeg(1), image.GetBytesJpeg(0));
        Assert.Equal(image.GetBytesJpeg(100), image.GetBytesJpeg(255));
    }

    // Photon 0.3.3 on the identical RGBA bytes. The JPEG digest covers the
    // concatenation of the 100 complete files in ascending quality order.
    [Theory]
    [InlineData(1, 1, "edc7390f05470252baac2ce56e7e6b9db3f1b2798efbde2e3c8fc47863c9da06", "ca2c876d99a7672ccc47b3df758b4e552d0ebda9d78388a8b3a1fb661bc9e55c")]
    [InlineData(7, 13, "ca8477c0d65cf03755530dfb87c134ae6e06c827b2d9d651bb7cc033d38969de", "8ceb7313bc375c834305fea8f3b843331d1ed9a15735564ca2fe78547f991a19")]
    [InlineData(8, 8, "b2ef4a2873326b049b4b022b194fbb4a2e70303e1381b7f599cf0cd5e885ffc8", "a0a914788edce317c05f04773e2feb5a2736f2e6c16afb6c03139fd0ff267075")]
    [InlineData(9, 17, "92a6a7f1a08228ca3c249defe0ab1545fd3b16cd899b921f9cc785f4bd80e79b", "dba722af1a9d8cffe96a5febdf7bc659518c551bdb4829b4c9c4725319e7c549")]
    [InlineData(128, 93, "993fc89fe40ccda0d419ba33c0bc4069c696d5a89599fce6aa957b77ddb4d7ed", "64a02abea6d8382d27095d115ff45a4ac606968c4d9e919e37309cb98753f6dc")]
    public void Noisy_inputs_match_Rust_for_every_Jpeg_quality_and_lossless_WebP(
        int width, int height, string jpeg, string webp)
    {
        var pixels = new byte[width * height * 4];
        uint state = 0x51616;
        for (int i = 0; i < pixels.Length; i++)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            pixels[i] = (byte)(state >> 24);
        }
        var image = new RgbaImage(pixels, width, height);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int quality = 1; quality <= 100; quality++) hash.AppendData(image.GetBytesJpeg(quality));
        Assert.Equal(jpeg, Convert.ToHexStringLower(hash.GetHashAndReset()));
        var encoded = image.GetBytesWebP();
        Assert.Equal(webp, Convert.ToHexStringLower(SHA256.HashData(encoded)));
        Assert.True(pixels.AsSpan().SequenceEqual(ImageDocument.Load(encoded)[0].Image.Pixels));
        Assert.True(image.Pixels.SequenceEqual(pixels));
    }

    [Theory]
    [InlineData(4096, "73e82e55a633713f9d3c8d232ae9e94d24157dcfbdfb8506c3b34627063df247")]
    [InlineData(4097, "fe76cf50cd4bf302ee9283e44a65acddb0473aa80f6c0847e4324299c67e218b")]
    [InlineData(4098, "f729dd0cc8241e283cc3f527b02097bdd101bd7db270ff74a6dbf3e3323f049c")]
    [InlineData(8195, "c24da2413d0f1053d8dfbbc87870370b9ebbf06682c16d6338e7037ff7b98539")]
    public void WebP_splits_runs_at_4096_repetitions(int width, string expected)
    {
        var pixels = new byte[width * 4];
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var image = new RgbaImage(pixels, width, 1);
        Assert.Equal(expected, Convert.ToHexStringLower(SHA256.HashData(image.GetBytesWebP())));
    }

    [Fact]
    public void WebP_preserves_rare_four_channel_literals_at_the_code_length_limit()
    {
        // Invert the predictor so all channels have the same geometric
        // frequency distribution. Rare pixels require up to 60 literal bits.
        const int width = 257, height = 256;
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            int prior = 4 * (i - (i < width ? 1 : width));
            int v = System.Numerics.BitOperations.TrailingZeroCount((uint)(i + 1));
            for (int c = 0; c < 4; c++)
            {
                int origin = i == 0 ? (c == 3 ? 255 : 0) : pixels[prior + c];
                pixels[4 * i + c] = (byte)(origin + (c % 2 == 0 ? 2 * v : v));
            }
        }
        var image = new RgbaImage(pixels, width, height);
        var file = image.GetBytesWebP();
        Assert.Equal("ed98b4901f833992fc8f9b6f0d9cab5d51210d200aafcaf3d1503f8a6fcecbf9",
            Convert.ToHexStringLower(SHA256.HashData(file)));
        Assert.True(ImageDocument.Load(file)[0].Image.Pixels.SequenceEqual(pixels));
        image.GetBytesWebP().AsSpan().Clear();
        Assert.Equal(file, image.GetBytesWebP());
    }

    private static byte[] Ramp(int width, int height) =>
        Enumerable.Range(0, width * height * 4).Select(i => (byte)(i * 31 + (i >> 4))).ToArray();
}
