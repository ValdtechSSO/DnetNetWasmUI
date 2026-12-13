using System.Buffers.Binary;
using System.Security.Cryptography;
using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageRemainingTests
{
    private sealed class BrowserHost : IImageBrowser<int, byte[]>
    {
        public (double Left, double Top, double Width, double Height) Rectangle { get; private set; }

        public int Create(int width, int height) => width * height;
        public void DrawImage(int target, int source, double left, double top, double width, double height) =>
            Rectangle = (left, top, width, height);
        public int Width(byte[] data) => 2;
        public int Height(byte[] data) => 1;
        public byte[] CopyPixels(byte[] data) => data.ToArray();
        public byte[] CreateImageData(byte[] pixels, int width, int height) => pixels;
        public void PutImageData(int target, RgbaImage image) => throw new NotSupportedException();
        public byte[] Read(int canvas) => throw new NotSupportedException();
        public void AppendParagraph(string text) => throw new NotSupportedException();
    }

    [Fact]
    public void Existing_browser_hosts_keep_fractional_crops_and_can_refill_an_owned_image()
    {
        var host = new BrowserHost();
        Assert.Equal(12, Transform.CropImageBrowser(host, 0, 3.75, 4.5, .5, .25));
        Assert.Equal((.5, .25, 3.75, 4.5), host.Rectangle);

        var browser = new ImageBrowser<int, byte[]>(host);
        var input = Fixture(2, 1);
        var first = browser.LoadImageData(input);
        var snapshot = browser.ToImageData(first);
        Array.Fill(input, (byte)73);
        Assert.Same(first, browser.LoadImageData(input, first));
        Array.Clear(input);
        Assert.Equal(Fixture(2, 1), snapshot);
        Assert.All(first.Pixels.ToArray(), b => Assert.Equal(73, b));
        var rotated = new RgbaImage(input, 1, 2);
        Assert.NotSame(rotated, browser.LoadImageData(input, rotated));
        Assert.Throws<ArgumentException>(() => browser.LoadImageData([1, 2, 3, 4], first));
    }

    [Fact]
    public void Releasing_one_snapshot_does_not_change_live_copies_on_a_legacy_host()
    {
        var browser = new ImageBrowser<int, byte[]>(new BrowserHost());
        var image = browser.LoadImageData(Fixture(2, 1));
        var retained = browser.ToImageData(image);
        var disposable = browser.ToImageData(image);
        Assert.NotSame(retained, disposable);
        Channels.Invert(image);
        var updated = browser.ToImageData(image, disposable);
        Assert.NotSame(retained, updated);
        Assert.Equal(image.Pixels.ToArray(), updated);
        Assert.Equal(Fixture(2, 1), retained);
        Array.Clear(updated);
        Array.Clear(retained);
        Assert.Equal(new byte[] { 255, 224, 193, 93, 131, 100, 69, 217 }, image.Pixels.ToArray());
    }

    private static byte[] Fixture(int width, int height) =>
        Enumerable.Range(0, width * height * 4).Select(i => (byte)(i * 31 + (i >> 4))).ToArray();

    // Digests computed from the pinned 0.3.3 wasm-bindgen module on these inputs.
    private static void Check(Action<RgbaImage> operation, string expected)
    {
        var image = new RgbaImage(Fixture(257, 85), 257, 85);
        operation(image);
        Assert.Equal(expected, Convert.ToHexStringLower(SHA256.HashData(image.Pixels)));
    }

    [Fact]
    public void Text_matches_Photon_for_every_character_in_the_pinned_font()
    {
        // Read the original format 12 cmap independently of the packed tables.
        // The trailing H also tests each advance, including those of blank glyphs.
        var font = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "src/Dnet.Image/Roboto-Regular.ttf"));
        int Read(int offset) => BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(offset));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        const int cmap = 8674;
        int characters = 0;
        for (int i = 0; i < Read(cmap + 12); i++)
        {
            int group = cmap + 16 + 12 * i;
            for (int scalar = Read(group); scalar <= Read(group + 4); scalar++)
            {
                var image = RgbaImage.TakeOwnership(new byte[92 * 52 * 4], 92, 52);
                Dnet.Image.Text.DrawText(image, char.ConvertFromUtf32(scalar) + "H", 8, 8, 30.25f);
                hash.AppendData(image.Pixels);
                characters++;
            }
        }
        Assert.Equal(896, characters);
        Assert.Equal("19b808825a7fd25c3271f28727abf9e514796f0a18cfc8a86c40182d6bf5ad48",
            Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    [Fact]
    public void Text_matches_Roboto_at_fractional_size_with_compound_glyphs_and_clipping()
    {
        const string text = "Ág fiño Ω!AbÉ";
        Check(i => Dnet.Image.Text.DrawText(i, text, -3, 13, 39.75f),
            "1e12faa226b8c09111396b209dd49f029481d33eb57b9ae42b9f27d6626cff8c");
        Check(i => Dnet.Image.Text.DrawTextWithBorder(i, text, -3, 13, 39.75f),
            "d876b0ce5ae0ac480d4927164a3206d417480d48789eaa180fb2ec7a3d8c6630");
        var tiny = new RgbaImage([100, 50, 1, 21], 1, 1);
        Dnet.Image.Text.DrawTextWithBorder(tiny, "", 0, 0, 12);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, tiny.Pixels.ToArray());
    }

    [Fact]
    public void Watermark_and_blend_preserve_the_second_image_and_clip_signed_offsets()
    {
        var bytes = Fixture(257, 85).Reverse().ToArray();
        var other = new RgbaImage(bytes, 257, 85);
        Check(i => Multiple.Watermark(i, other, -5, 2),
            "fa5594d2c0a24adbabef7217f940341f520c7fe44c8388b19be539f1f735b6e2");
        Check(i => Multiple.Blend(i, other, "Soft Light"),
            "286d1ebf8d393172f2a56c25b6be750abe4654524edb2f129108400d6253bb52");
        Multiple.Watermark(other, other, long.MinValue, long.MaxValue);
        Assert.Equal(bytes, other.Pixels.ToArray());
        var small = new RgbaImage([1, 2, 3, 4], 1, 1);
        Assert.Throws<ArgumentException>(() => Multiple.Blend(other, small, "plus"));
    }

    [Fact]
    public void Gradient_includes_the_green_endpoint_even_when_the_step_rounds_down()
    {
        Check(Multiple.ApplyGradient, "3f747e66cd1d63f39488e21553181509613053721acebb91f68b53637fd19299");
        var gradient = Multiple.CreateGradient(1920, 1);
        Assert.Equal(new byte[] { 89, 255, 89, 255 }, gradient.Pixels[^4..].ToArray());
        Assert.Equal(new byte[] { 255, 89, 89, 255 }, Multiple.CreateGradient(1, 1).Pixels.ToArray());
    }

    [Fact]
    public void Grayscale_alpha_and_shade_rules_match_Photon()
    {
        var image = new RgbaImage([0, 5, 7, 42], 1, 1);
        Monochrome.Grayscale(image);
        Assert.Equal(new byte[] { 4, 4, 4, 42 }, image.Pixels.ToArray());
        Monochrome.SingleChannelGrayscale(image, 3);
        Assert.Equal(new byte[] { 42, 42, 42, 255 }, image.Pixels.ToArray());
        Monochrome.GrayscaleShades(image, 1);
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, image.Pixels.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => Monochrome.SingleChannelGrayscale(image, 4));
    }

    [Fact]
    public void Noise_uses_column_major_samples_and_preserves_the_original_saturation_rules()
    {
        var samples = new Queue<double>([0, .1, .5, .99]);
        var image = new RgbaImage(Enumerable.Repeat((byte)120, 16).ToArray(), 2, 2);
        Noise.AddNoiseRand(image, samples.Dequeue);
        Assert.Equal(new byte[] { 120,120,120,120, 195,195,195,195, 135,135,135,135, 255,255,255,255 }, image.Pixels.ToArray());
        var pixel = new RgbaImage([255, 100, 200, 1], 1, 1);
        samples = new Queue<double>([.99, .5, 0]);
        Noise.PinkNoise(pixel, samples.Dequeue);
        Assert.Equal(new byte[] { 255, 64, 118, 255 }, pixel.Pixels.ToArray());
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(13, 11)]
    [InlineData(33, 15)]
    [InlineData(256, 64)]
    public void Base64_reads_all_three_editor_formats(int width, int height)
    {
        var bytes = Fixture(width, height);
        var image = new RgbaImage(bytes, width, height);
        static RgbaImage Decode(byte[] file) => ImageBase64.Base64ToImage(Convert.ToBase64String(file));
        Assert.Equal(bytes, Decode(image.GetBytes()).Pixels.ToArray());
        Assert.Equal(bytes, Decode(image.GetBytesWebP()).Pixels.ToArray());
        foreach (var quality in new[] { 1, 85, 100 })
            Assert.Equal(Transform.Compress(image, quality).Pixels.ToArray(), Decode(image.GetBytesJpeg(quality)).Pixels.ToArray());
        var solid = new RgbaImage(new byte[width * height * 4], width, height);
        Assert.Equal(solid.Pixels.ToArray(), Decode(solid.GetBytesWebP()).Pixels.ToArray());
    }

    [Fact]
    public void Png_handles_sixteen_bit_rounding_and_packed_palette_transparency()
    {
        var rgba = ImageBase64.Base64ToImage("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABEAYAAACksqPJAAAAGklEQVR4nGNg+C9ksvrsv///GWbODA1tYAAASDYIFuYqF/AAAAAASUVORK5CYII=");
        Assert.Equal(new byte[] { 1, 18, 171, 254, 254, 153, 85, 128 }, rgba.Pixels.ToArray());
        var palette = ImageBase64.Base64ToImage("iVBORw0KGgoAAAANSUhEUgAAAAMAAAABAgMAAABmjvwnAAAACVBMVEUKCwwWGS1jxyCT5GLSAAAAAnRSTlMAaUL9FMQAAAAKSURBVHicY5AAAAAaABktiPQ2AAAAAElFTkSuQmCC");
        Assert.Equal(new byte[] { 10, 11, 12, 0, 22, 25, 45, 105, 99, 199, 32, 255 }, palette.Pixels.ToArray());
    }

    [Fact]
    public void Base64_allows_missing_padding_and_rejects_bad_data()
    {
        Assert.Equal(new byte[] { 1 }, ImageBase64.Base64ToVec("AQ="));
        Assert.Equal(new byte[] { 251, 255 }, ImageBase64.Base64ToVec("+/8"));
        foreach (var value in new[] { "A", "A A==", "    ", "YWJj    ", "YQ==    ", "AB", "AAB", "=", "AQ===", "data:image/png;base64,AA==" })
        {
            Assert.Throws<FormatException>(() => ImageBase64.Base64ToVec(value));
            Assert.Throws<FormatException>(() => ImageBase64.Base64ToVec(System.Text.Encoding.UTF8.GetBytes(value)));
        }
        Assert.Equal(new byte[] { 1 }, ImageBase64.Base64ToVec("AQ="u8));
        Assert.Throws<FormatException>(() => ImageBase64.Base64ToVec([255, 255, 255, 255]));
        Assert.Throws<NotSupportedException>(() => ImageBase64.Base64ToImage("AQ=="));
        var damaged = new RgbaImage([255, 1, 2, 0], 1, 1).GetBytes();
        damaged[19] ^= 1;
        Assert.Throws<InvalidDataException>(() => ImageBase64.Base64ToImage(Convert.ToBase64String(damaged)));
    }

    [Fact]
    public void Taking_ownership_validates_dimensions_and_avoids_the_copying_constructor()
    {
        byte[] source = [10, 20, 30, 40];
        var copy = new RgbaImage(source, 1, 1);
        var adopted = RgbaImage.TakeOwnership(source, 1, 1);
        Channels.Invert(adopted);
        Assert.Equal(new byte[] { 245, 235, 225, 40 }, source);
        Assert.Equal(new byte[] { 10, 20, 30, 40 }, copy.Pixels.ToArray());
        Assert.Throws<ArgumentException>(() => RgbaImage.TakeOwnership([0], 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RgbaImage.TakeOwnership([], -1, 1));
        Assert.Throws<OverflowException>(() => RgbaImage.TakeOwnership([], int.MaxValue, 2));
    }

    [Fact]
    public void Base64_round_trips_all_tail_lengths_with_or_without_padding()
    {
        for (var length = 0; length < 128; length++)
        {
            var bytes = Fixture(32, 1)[..length];
            var encoded = Convert.ToBase64String(bytes);
            Assert.Equal(bytes, ImageBase64.Base64ToVec(encoded));
            Assert.Equal(bytes, ImageBase64.Base64ToVec(encoded.TrimEnd('=')));
            Assert.Equal(bytes, ImageBase64.Base64ToVec(System.Text.Encoding.UTF8.GetBytes(encoded)));
            Assert.Equal(bytes, ImageBase64.Base64ToVec(System.Text.Encoding.UTF8.GetBytes(encoded.TrimEnd('='))));
        }
    }

    [Fact]
    public void Utf8_png_reconstructs_rows_across_multiple_inflate_batches_and_preserves_input()
    {
        const int width = 513, height = 151;
        var pixels = Fixture(width, height);
        var png = new RgbaImage(pixels, width, height).GetBytes();
        var input = System.Text.Encoding.UTF8.GetBytes(Convert.ToBase64String(png));
        var original = input.ToArray();
        var image = ImageBase64.Base64ToImage(input);
        Assert.Equal(pixels, image.Pixels.ToArray());
        Assert.Equal(original, input);
    }

    [Theory]
    [InlineData(71, 3)]
    [InlineData(1024, 97)]
    [InlineData(317, 419)]
    public void Encoded_png_reconstructs_literals_and_long_runs_across_batches(int width, int height)
    {
        var bytes = new byte[width * height * 4];
        var random = new Random(67);
        for (var y = 0; y < height; y += 3)
            random.NextBytes(bytes.AsSpan(y * width * 4, width * 2));
        var png = new RgbaImage(bytes, width, height).GetBytes();
        Assert.Equal(0xed, png[43]); // dynamic Huffman block
        var decoded = ImageBase64.Base64ToImage(Convert.ToBase64String(png));
        Assert.Equal(bytes, decoded.Pixels.ToArray());
    }

    [Fact]
    public void Encoded_png_checks_adler_even_when_the_IDAT_crc_matches()
    {
        var png = new RgbaImage(new byte[64 * 64 * 4], 64, 64).GetBytes();
        Assert.Equal(0xed, png[43]);
        var end = 41 + BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
        png[end - 1] ^= 1;
        var crc = uint.MaxValue;
        foreach (var b in png.AsSpan(37, end - 37))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
        }
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(end), ~crc);
        Assert.Throws<InvalidDataException>(() => ImageBase64.Base64ToImage(Convert.ToBase64String(png)));
    }

    [Fact]
    public void Png_reassembles_three_IDAT_chunks_and_reverses_all_five_filters()
    {
        // Three RGBA pixels per row. Row n uses PNG filter n and the zlib stream is split mid-row.
        const string input = "iVBORw0KGgoAAAANSUhEUgAAAAMAAAAFCAYAAACAcVaiAAAABklEQVR4nGNgkLeGcWOFAAAAEUlEQVSLrZm96+YPcbNQxpLJmy7W1mSQCh8AAAArSURBVNbW1tTU1DCVlpaWlpSUlIBo5leVnTMqKysrK35UVLCUggFIUWkpAKNlHU+ecrAJAAAAAElFTkSuQmCC";
        var image = ImageBase64.Base64ToImage(input);
        Assert.Equal(Fixture(3, 5), image.Pixels.ToArray());
        var corrupt = Convert.FromBase64String(input);
        corrupt[70] ^= 1;
        Assert.Throws<InvalidDataException>(() => ImageBase64.Base64ToImage(Convert.ToBase64String(corrupt)));
    }

    [Fact]
    public void Prefix_readers_stop_at_the_JPEG_marker_and_declared_VP8L_chunk_boundary()
    {
        var image = new RgbaImage(Fixture(33, 17), 33, 17);
        var jpeg = image.GetBytesJpeg(90);
        jpeg[^20] = 255;
        jpeg[^19] = 217;
        Assert.Throws<InvalidDataException>(() => ImageBase64.Base64ToImage(Convert.ToBase64String(jpeg)));
        var webp = image.GetBytesWebP();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(webp.AsSpan(16), webp.Length - 40);
        Assert.Throws<InvalidDataException>(() => ImageBase64.Base64ToImage(Convert.ToBase64String(webp)));
    }

    [Fact]
    public void Webp_literals_and_back_references_resume_at_non_byte_boundaries()
    {
        var random = new Random(733);
        foreach (var width in new[] { 1, 3, 13, 61, 511 })
        {
            var pixels = new byte[width * 23 * 4];
            random.NextBytes(pixels);
            for (var i = 12; i + 20 < pixels.Length; i += 44)
                pixels.AsSpan(i, 20).Fill((byte)i);
            var file = new RgbaImage(pixels, width, 23).GetBytesWebP();
            var decoded = ImageBase64.Base64ToImage(Convert.ToBase64String(file));
            Assert.Equal(pixels, decoded.Pixels.ToArray());
        }
    }
}
