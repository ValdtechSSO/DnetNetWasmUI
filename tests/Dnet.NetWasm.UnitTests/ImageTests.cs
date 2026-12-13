using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageTests
{
    // RGBA bytes from the vendored Photon 0.3.3 WASM, shrinking X and enlarging Y.
    [Theory]
    [InlineData(SamplingFilter.Nearest, "0018ff00d3002080ffc81eff00d26ffaffc81eff00d26ffa")]
    [InlineData(SamplingFilter.Triangle, "1312a0109703156066515958584d2d7fba9113a01a97459d")]
    [InlineData(SamplingFilter.CatmullRom, "000baf02a600076066505a54574c297fcd9605a6089f4b9d")]
    [InlineData(SamplingFilter.Gaussian, "25198f1e870e205f6551575b594d307ca6891e972b8d4099")]
    [InlineData(SamplingFilter.Lanczos3, "0004b800b1000060654e584f5549257cdc9900a700a34f97")]
    public void Resize_matches_Photon_033_on_mixed_axes(SamplingFilter filter, string expected)
    {
        byte[] source = [0, 24, 255, 0, 50, 8, 2, 43, 211, 0, 32, 128, 255, 200, 30, 255, 70, 53, 0, 2, 0, 210, 111, 250];
        var image = new RgbaImage(source, 3, 2);
        var result = Transform.Resize(image, 2, 3, filter);
        Assert.Equal((2, 3), (result.Width, result.Height));
        Assert.Equal(Convert.FromHexString(expected), result.Pixels.ToArray());
        Assert.Equal(source, image.Pixels.ToArray());
    }

    [Fact]
    public void Resize_preserves_identity_and_validates_filter_even_on_empty_images()
    {
        byte[] pixels = [12, 31, 170, 55, 0, 77, 9, 255];
        var image = new RgbaImage(pixels, 2, 1);
        var copy = Transform.Resize(image, 2, 1, SamplingFilter.Gaussian);
        Assert.Equal(pixels, copy.Pixels.ToArray());
        Channels.Invert(copy);
        Assert.Equal(pixels, image.Pixels.ToArray());
        var empty = Transform.Resize(image, 0, 3, SamplingFilter.Lanczos3);
        Assert.Empty(empty.Pixels.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => Transform.Resize(empty, 0, 3, (SamplingFilter)0));
        Assert.Throws<ArgumentException>(() => Transform.Resize(empty, 1, 1, SamplingFilter.Triangle));
    }

    [Theory]
    [InlineData(1027, 1157, 999, 1156)] // odd stride, nearly no reduction
    [InlineData(4096, 384, 1024, 96)]   // exact strip boundary
    [InlineData(2049, 803, 101, 9)]     // a window wider than one strip
    [InlineData(8000, 257, 1, 1)]       // every strip contributes to one pixel
    [InlineData(19, 17, 7, 17)]
    public void Canvas_reduction_reads_each_line_once_and_preserves_Lanczos3(
        int sourceWidth, int sourceHeight, int width, int height)
    {
        int stride = sourceWidth * 4;
        var pixels = new byte[sourceHeight * stride];
        new Random(1381).NextBytes(pixels);
        var expected = Transform.Resize(new RgbaImage(pixels, sourceWidth, sourceHeight),
            width, height, SamplingFilter.Lanczos3);
        int next = 0;
        var actual = Transform.ReduceLanczos3(sourceWidth, sourceHeight, width, height, (first, count, destination) =>
        {
            Assert.Equal(next, first);
            Assert.InRange(count, 1, sourceHeight - first);
            Assert.Equal(count * stride, destination.Length);
            Assert.True(destination.Length <= 2 * 1024 * 1024);
            pixels.AsSpan(first * stride, destination.Length).CopyTo(destination);
            next += count;
        });
        Assert.Equal(sourceHeight, next);
        Assert.Equal((width, height), (actual.Width, actual.Height));
        Assert.Equal(expected.Pixels.ToArray(), actual.Pixels.ToArray());
    }

    [Theory]
    [InlineData(320, 180, 160, 90, 1)]
    [InlineData(1027, 1157, 217, 361, 37)]
    [InlineData(173, 131, 171, 130, 8)]
    [InlineData(1, 257, 1, 3, 2)]
    [InlineData(513, 1, 5, 1, 1)]
    public void Worker_bands_in_reverse_order_match_the_single_pass_including_seams(
        int sourceWidth, int sourceHeight, int width, int height, int step)
    {
        var pixels = new byte[sourceWidth * sourceHeight * 4];
        new Random(491).NextBytes(pixels);
        var reference = Transform.Resize(new RgbaImage(pixels, sourceWidth, sourceHeight),
            width, height, SamplingFilter.Lanczos3);
        var bands = new Transform.LanczosBands(sourceWidth, sourceHeight, width, height);
        var result = new byte[width * height * 4];
        var output = new byte[width * step * 4];
        for (int first = (height - 1) / step * step; first >= 0; first -= step)
        {
            int rows = Math.Min(step, height - first);
            var (start, count) = bands.InputRange(first, rows);
            var input = pixels.AsSpan(start * sourceWidth * 4, count * sourceWidth * 4);
            bands.Reduce(first, rows, input, output);
            output.AsSpan(0, width * rows * 4).CopyTo(result.AsSpan(first * width * 4));
        }
        Assert.Equal(reference.Pixels.ToArray(), result);
    }

    [Fact]
    public void Worker_rejects_missing_input_halos_and_short_output_buffers()
    {
        var bands = new Transform.LanczosBands(100, 100, 50, 50);
        var (start, count) = bands.InputRange(20, 1);
        Assert.True(start < 40 && start + count > 42);
        var input = new byte[count * 400];
        Assert.Throws<ArgumentException>(() => bands.Reduce(20, 1, input.AsSpan(400), new byte[200]));
        Assert.Throws<ArgumentException>(() => bands.Reduce(20, 1, input, new byte[199]));
        Assert.Throws<ArgumentOutOfRangeException>(() => bands.InputRange(45, 6));
    }

    [Fact]
    public void AlterTwoChannels_reads_both_values_before_writing_and_owns_its_pixels()
    {
        byte[] source = [16, 240, 32, 0, 245, 1, 2, 117];
        var image = new RgbaImage(source, 2, 1);
        Channels.AlterTwoChannels(image, 0, 40, 0, -20);
        Assert.Equal(new byte[] { 0, 240, 32, 0, 225, 1, 2, 117 }, image.Pixels.ToArray());
        Assert.Equal(new byte[] { 16, 240, 32, 0, 245, 1, 2, 117 }, source);
    }

    [Fact]
    public void RemoveChannel_keeps_values_at_the_threshold()
    {
        var image = new RgbaImage([2, 59, 7, 3, 5, 60, 9, 21], 2, 1);
        Channels.RemoveChannel(image, 1, 60);
        Assert.Equal(new byte[] { 2, 0, 7, 3, 5, 60, 9, 21 }, image.Pixels.ToArray());
    }

    [Fact]
    public void Invalid_channel_and_amount_leave_pixels_intact()
    {
        byte[] source = [2, 59, 7, 3];
        var image = new RgbaImage(source, 1, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => Channels.AlterChannels(image, 1, 2, 256));
        Assert.Throws<ArgumentOutOfRangeException>(() => Channels.SwapChannels(image, 0, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Channels.RemoveChannel(image, -1, 0));
        Assert.Equal(source, image.Pixels.ToArray());
    }

    [Fact]
    public void BoxBlur_restores_source_alpha_when_all_filtered_alphas_truncate_to_zero()
    {
        byte[] source = new byte[36];
        source[3] = 8;
        source[16] = 90;
        var image = new RgbaImage(source, 3, 3);
        Convolution.BoxBlur(image);
        byte[] expected = new byte[36];
        expected[3] = 8;
        expected[16] = 10;
        Assert.Equal(expected, image.Pixels.ToArray());
    }

    [Fact]
    public void ResizeNearest_samples_centres_and_returns_independent_storage()
    {
        byte[] source = [0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        var image = new RgbaImage(source, 4, 1);
        var reduced = Transform.ResizeNearest(image, 2, 1);
        Assert.Equal((2, 1), (reduced.Width, reduced.Height));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 9, 10, 11, 12 }, reduced.Pixels.ToArray());
        Channels.Invert(reduced);
        Assert.Equal(source, image.Pixels.ToArray());
    }

    [Fact]
    public void Image_dimensions_require_a_representable_RGBA_buffer()
    {
        Assert.Throws<ArgumentException>(() => new RgbaImage([0, 1, 2], 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RgbaImage([], -1, 0));
        Assert.Throws<OverflowException>(() => new RgbaImage([], int.MaxValue, 2));
        var empty = new RgbaImage([], 0, 1);
        Channels.Invert(empty);
        Assert.Empty(empty.Pixels.ToArray());
    }
}
