using System.Security.Cryptography;
using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageOperationTests
{
    // SHA-256 of raw RGBA returned by the repository's Photon 0.3.3 WASM, before any canvas conversion.
    private static RgbaImage Fixture() =>
        new(Enumerable.Range(0, 7 * 5 * 4).Select(i => (byte)(i * 31 + (i >> 4))).ToArray(), 7, 5);

    private static void Verify(RgbaImage result, int width, int height, string hash)
    {
        Assert.Equal((width, height), (result.Width, result.Height));
        Assert.Equal(hash, Convert.ToHexStringLower(SHA256.HashData(result.Pixels)));
    }

    [Fact]
    public void Geometry_matches_Photon_and_leaves_the_source_unchanged()
    {
        var image = Fixture();
        Verify(Transform.ShearX(image, -0.3f), 9, 5, "83a015e0902e2632792e052c0ea2d302d08f1ef7347c32820d146ed504e78afc");
        Verify(Transform.ShearY(image, 0.5f), 7, 8, "6afa1e615fe81d396394617b0b8cd2dad97cf03ceb6d2828f00004729290a815");
        Verify(Transform.Rotate(image, 90), 5, 7, "59e0051572100cffa88dc2b4702b96b7f4c3e9867cdce36ce15cf8763fe36718");
        Verify(Transform.Rotate(image, -17.5f), 24, 17, "4668a3b07492377b31b077d15ff4c45d1ab733a66f35eb5bdf7f64028d68fd64");
        Verify(Transform.Resample(image, 4, 3), 4, 3, "2bacd68efeb4ca7e39b5b9e6fb51843f35fab3dfac1c9f5b5605e6a9f10ed65a");
        Assert.True(Fixture().Pixels.SequenceEqual(image.Pixels));
    }

    [Fact]
    public void Seam_carving_recomputes_RGBA_gradients_after_each_removal_and_never_enlarges()
    {
        var image = Fixture();
        Verify(Transform.SeamCarve(image, 4, 3), 4, 3, "5be1c1667e4cce86cdaf18410a70c0ea6bd0f8ba6d51be31e2a0938a309e15d6");
        var copy = Transform.SeamCarve(image, 100, 100);
        Assert.NotSame(image, copy);
        Assert.True(image.Pixels.SequenceEqual(copy.Pixels));
        Assert.Throws<ArgumentOutOfRangeException>(() => Transform.SeamCarve(image, 0, 1));
    }

    [Fact]
    public void Compress_matches_Photon_JPEG_round_trip_for_partial_blocks()
    {
        var image = Fixture();
        Verify(Transform.Compress(image, 82), 7, 5, "2100e003ff1025b0634f8ebdda68164d90c0f6259c1a994d8aee3945f7ba2083");
        Assert.True(Transform.Compress(image, 100).Pixels.SequenceEqual(Transform.Compress(image, 200).Pixels));
        Assert.True(Transform.Compress(image, 1).Pixels.SequenceEqual(Transform.Compress(image, 0).Pixels));
        Assert.True(Fixture().Pixels.SequenceEqual(image.Pixels));
    }

    [Fact]
    public void Convolutions_match_Photon_including_alpha()
    {
        var image = Fixture();
        Convolution.EdgeOne(image);
        Verify(image, 7, 5, "3fa6d9d495843e8c84786dd74694366a631d8893cc2d1e53b86c2ff814b3dc0d");
        image = Fixture();
        Convolution.NoiseReduction(image);
        Verify(image, 7, 5, "a38143cbc773f98464a20dd77c8020ec19dad45c3d5e7a757ffbff02fdf6e255");
        image = Fixture();
        Convolution.PrewittHorizontal(image);
        Verify(image, 7, 5, "79058003e970794a3fa5e9cec37c9748e1c99321ed1112a9eaec91eb7eb041c4");
        image = Fixture();
        Convolution.SobelGlobal(image);
        Verify(image, 7, 5, "4e684081cef50b7af0a693629e56efec0fbb2e63ef55572255d64d322050cca8");
    }

    // The 3 by 3 filters written with a whole second image, as Photon defines them: an untouched
    // transparent border, and the original alpha restored when no output alpha is left.
    private static byte[] WholeImageFilter(byte[] source, int width, int height, float[] k, bool box)
    {
        var target = new byte[source.Length];
        int stride = width * 4;
        float divisor = 0;
        foreach (float weight in k) divisor += weight;
        if (divisor == 0) divisor = 1;
        bool hasAlpha = false;
        for (int y = 1; y < height - 1; y++)
            for (int i = y * stride + 4; i < (y + 1) * stride - 4; i++)
            {
                int top = i - stride, bottom = i + stride;
                if (box)
                    target[i] = (byte)((source[top - 4] + source[top] + source[top + 4] + source[i - 4] + source[i] + source[i + 4]
                        + source[bottom - 4] + source[bottom] + source[bottom + 4]) / 9);
                else
                {
                    float sum = source[top - 4] * k[0] + source[top] * k[1] + source[top + 4] * k[2]
                        + source[i - 4] * k[3] + source[i] * k[4] + source[i + 4] * k[5]
                        + source[bottom - 4] * k[6] + source[bottom] * k[7] + source[bottom + 4] * k[8];
                    target[i] = (byte)Math.Clamp(sum / divisor, 0f, 255f);
                }
                hasAlpha |= (i & 3) == 3 && target[i] != 0;
            }
        if (!hasAlpha)
            for (int y = 0; y < height - 1; y++)
                for (int x = 0; x < width - 1; x++)
                    target[y * stride + x * 4 + 3] = source[y * stride + x * 4 + 3];
        return target;
    }

    [Theory]
    [InlineData(40, 200)]
    [InlineData(200, 40)]
    [InlineData(37, 91)]
    [InlineData(3, 60)]
    [InlineData(64, 3)]
    [InlineData(5, 4)]
    [InlineData(2, 30)]
    public void Filters_done_in_strips_equal_the_whole_image_definition(int width, int height)
    {
        var filters = new (Action<RgbaImage> Run, float[] Kernel, bool Box)[]
        {
            (Convolution.BoxBlur, [1, 1, 1, 1, 1, 1, 1, 1, 1], true),
            (Convolution.NoiseReduction, [0, -1, 7, -1, 5, 9, 0, 7, 9], false),
            (Convolution.Sharpen, [0, -1, 0, -1, 5, -1, 0, -1, 0], false),
            (Convolution.Laplace, [0, -1, 0, -1, 4, -1, 0, -1, 0], false),
            (Convolution.EdgeOne, [0, -2.2f, -0.6f, -0.4f, 2.8f, -0.3f, -0.8f, -1, 2.7f], false),
            (Convolution.Emboss, [-2, -1, 0, -1, 1, 1, 0, 1, 2], false),
            (Convolution.SobelVertical, [-1, 0, 1, -2, 0, 2, -1, 0, 1], false),
            (Convolution.PrewittHorizontal, [5, -3, -3, 5, 0, -3, 5, -3, -3], false)
        };
        // Alpha kinds: random, opaque, none, and one pixel that differs from the rest in the first, a middle
        // or the last filtered row. A lone covered or uncovered pixel ends Photon's alpha fallback after
        // earlier strips were already written with their original alpha.
        int[] lone = [width + 1, height / 2 * width + 1, Math.Max(0, height - 2) * width + width / 2];
        var kinds = new List<(int Alpha, int Pixel)> { (-1, -1), (255, -1), (0, -1) };
        foreach (int pixel in lone) { kinds.Add((0, pixel)); kinds.Add((255, pixel)); }
        foreach (var (alpha, pixel) in kinds)
        {
            string kind = $"{alpha}/{pixel}";
            var source = new byte[width * height * 4];
            new Random(width * 977 + height + alpha + pixel).NextBytes(source);
            if (alpha >= 0) for (int i = 3; i < source.Length; i += 4) source[i] = (byte)alpha;
            if (pixel >= 0) source[Math.Min(pixel, width * height - 1) * 4 + 3] = (byte)(200 - alpha * 200 / 255);
            foreach (var (run, kernel, box) in filters)
            {
                var image = new RgbaImage(source, width, height);
                var expected = source;
                // Twice on the same image: the second pass reuses the row storage of the first.
                for (int pass = 0; pass < 2; pass++)
                {
                    expected = WholeImageFilter(expected, width, height, kernel, box);
                    run(image);
                    Assert.True(expected.AsSpan().SequenceEqual(image.Pixels), $"{run.Method.Name} {width}x{height} alpha kind {kind} pass {pass}");
                }
            }
        }
    }

    [Theory]
    [InlineData(9, 6, 255)]
    [InlineData(9, 6, 0)]
    [InlineData(9, 6, -1)]
    [InlineData(3, 3, 255)]
    [InlineData(2, 5, 255)]
    [InlineData(1, 1, 255)]
    public void Global_sobel_is_the_magnitude_of_both_gradients_of_the_original(int width, int height, int alpha)
    {
        var source = new byte[width * height * 4];
        new Random(width * 31 + height).NextBytes(source);
        if (alpha >= 0) for (int i = 3; i < source.Length; i += 4) source[i] = (byte)alpha;
        var horizontal = new RgbaImage(source, width, height);
        var vertical = new RgbaImage(source, width, height);
        var image = new RgbaImage(source, width, height);
        Convolution.SobelHorizontal(horizontal);
        Convolution.SobelVertical(vertical);
        Convolution.SobelGlobal(image);
        var expected = new byte[source.Length];
        for (int i = 0; i < expected.Length; i++)
        {
            int x = horizontal.Pixels[i], y = vertical.Pixels[i];
            expected[i] = (byte)Math.Min(255, Math.Sqrt(x * x + y * y));
        }
        Assert.Equal(expected, image.Pixels.ToArray());
    }

    [Fact]
    public void Gaussian_clamps_radius_and_preserves_a_single_row()
    {
        var image = Fixture();
        Convolution.GaussianBlur(image, 5);
        Verify(image, 7, 5, "ec874aa0cf1b8334d19c90ba498bb0ca91bafca16d8a5a4081de6184575c98b7");
        var row = Transform.Crop(image, 0, 0, 7, 1);
        var before = row.Pixels.ToArray();
        Convolution.GaussianBlur(row, 1);
        Assert.Equal(before, row.Pixels.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => Convolution.GaussianBlur(row, -1));
    }

    [Fact]
    public void Flips_padding_and_crop_preserve_pixel_order_and_validate_bounds()
    {
        var image = new RgbaImage([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16], 2, 2);
        Transform.FlipH(image);
        Transform.FlipV(image);
        var padded = Transform.PaddingUniform(image, 1, new Rgba(128, 0, 51, 42));
        Assert.Equal((4, 4), (padded.Width, padded.Height));
        Assert.Equal(new byte[] { 128, 0, 51, 42, 13, 14, 15, 16, 9, 10, 11, 12 },
            Transform.Crop(padded, 0, 1, 3, 2).Pixels.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => Transform.Crop(image, 0, 0, 3, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Transform.PaddingRight(image, -1, default));
        Assert.Throws<OverflowException>(() => Transform.PaddingUniform(image, int.MaxValue, default));
    }
}
