using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageSpatial16Tests
{
    private static ImageDocument16 Ramp(int width, int height)
    {
        var samples = new ushort[width * height * 4];
        for (int i = 0; i < samples.Length; i++) samples[i] = (ushort)((i * 193 + 333) % 65536);
        return new ImageDocument16([new ImageFrame16(samples, width, height)]);
    }

    private static ImageDocument16 Expand(RgbaImage image)
    {
        var data = image.Pixels.ToArray();
        return new ImageDocument16([new ImageFrame16(Array.ConvertAll(data, b => (ushort)(257 * b)), image.Width, image.Height)], 8);
    }

    [Fact]
    public void Permutations_and_padding_preserve_every_sample_and_frame_delay()
    {
        var a = new ImageFrame16(Ramp(3, 2)[0].Pixels, 3, 2, 1, 24);
        var b = new ImageFrame16(Ramp(3, 2).FlipH()[0].Pixels, 3, 2, 1, 12);
        var doc = new ImageDocument16([a, b], 12, 3, new ImageMetadata(xmp: "spatial"u8), new(9,16,0,true), new(1000,0));
        var turned = doc.Rotate(90);
        Assert.Equal((2,3,12,3,2), (turned.Width, turned.Height, turned.BitDepth, turned.PlayCount, turned.FrameCount));
        Assert.Same(doc.ContentLightLevel, turned.ContentLightLevel);
        Assert.Same(doc.Metadata, turned.Metadata);
        Assert.Same(doc.Cicp, turned.Cicp);
        Assert.Equal((1,12), (turned[1].Numerator, turned[1].Denominator));
        Assert.True(a.Pixels.Slice(12,4).SequenceEqual(turned[0].Pixels[..4]));
        Assert.True(a.Pixels[..4].SequenceEqual(turned[0].Pixels.Slice(4,4)));
        Assert.True(turned.Rotate(-90)[1].Pixels.SequenceEqual(b.Pixels));
        Assert.True(doc.Rotate(180)[0].Pixels.SequenceEqual(doc.FlipH().FlipV()[0].Pixels));
        Assert.Same(doc, doc.Rotate(720));
        var padded = doc.Pad(new(1,2,3,4), 2,3,1,5);
        Assert.Equal((8,8,16), (padded.Width,padded.Height,padded.BitDepth));
        Assert.Equal(new ushort[] {1,2,3,4}, padded[1].Pixels[^4..].ToArray());
        var cropped = padded.Crop(2,1,5,3);
        Assert.True(cropped[0].Pixels.SequenceEqual(a.Pixels));
        Assert.True(cropped[1].Pixels.SequenceEqual(b.Pixels));
        Assert.Null(cropped.ContentLightLevel);
    }

    [Fact]
    public void Fractional_geometry_keeps_straight_colour_next_to_transparency()
    {
        var doc = new ImageDocument16([new ImageFrame16([501,502,503,65535, 65535,0,0,0], 2, 1)]);
        Assert.Same(doc, doc.ShearY(0));
        foreach (var result in new[] { doc.Rotate(-45), doc.ShearX(0.5), doc.ShearY(-0.5) })
        {
            var p = result[0].Pixels;
            int partial = 0;
            for (int i = 0; i < p.Length; i += 4)
            {
                if (p[i + 3] == 0) continue;
                Assert.Equal(new ushort[] {501,502,503}, p.Slice(i, 3).ToArray());
                if (p[i + 3] < 65535) partial++;
            }
            Assert.True(partial > 0);
        }
    }

    [Fact]
    public void Nearest_and_top_left_are_distinct_and_keep_the_original_depth()
    {
        var doc = new ImageDocument16([Ramp(4, 2)[0]], 10);
        var nearest = doc.Resize(2, 1, SamplingFilter.Nearest);
        var corner = doc.Resample(2, 1);
        Assert.Equal(10, nearest.BitDepth);
        Assert.Equal(10, corner.BitDepth);
        Assert.True(doc[0].Pixels.Slice(20, 4).SequenceEqual(nearest[0].Pixels[..4]));
        Assert.True(doc[0].Pixels[..4].SequenceEqual(corner[0].Pixels[..4]));
        Assert.Equal(16, doc.Resize(2,1).BitDepth);
    }

    [Theory]
    [InlineData(SamplingFilter.Nearest)]
    [InlineData(SamplingFilter.Triangle)]
    [InlineData(SamplingFilter.CatmullRom)]
    [InlineData(SamplingFilter.Gaussian)]
    [InlineData(SamplingFilter.Lanczos3)]
    public void Mixed_axis_resize_tracks_the_core_and_preserves_a_constant_including_low_bits(SamplingFilter filter)
    {
        var image = Ramp(13, 9).ToRgba8()[0].Image;
        var source = Expand(image);
        var actual = source.Resize(7, 17, filter).ToRgba8()[0].Image.Pixels;
        var expected = Transform.Resize(image, 7, 17, filter).Pixels;
        for (int i = 0; i < actual.Length; i++)
            Assert.InRange(Math.Abs(actual[i] - expected[i]), 0, filter == SamplingFilter.Nearest ? 0 : 1);
        var single = new ImageDocument16([new ImageFrame16([1, 101, 65534, 32768], 1, 1)]);
        var constant = single.Resize(3,7,filter);
        for (int i = 0; i < 21; i++) Assert.True(single[0].Pixels.SequenceEqual(constant[0].Pixels.Slice(i * 4,4)));
        Assert.Same(single, single.Resize(1,1,filter));
    }

    [Theory]
    [InlineData(9, 7, 4, 11)]
    [InlineData(7, 5, 13, 2)]
    [InlineData(37, 19, 1, 1)]
    public void Lanczos3_matches_direct_two_dimensional_reference(int width, int height, int w, int h)
    {
        static double Weight(int source, int target, int length, int size)
        {
            double x = ((source + 0.5) * size - (target + 0.5) * length) / Math.Max(length, size);
            if (Math.Abs(x) >= 3) return 0;
            if (x == 0) return 1;
            double a = Math.PI * x;
            return 3 * Math.Sin(a) * Math.Sin(a / 3) / (a * a);
        }
        var doc = Ramp(width, height);
        var result = doc.Resize(w, h);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        for (int c = 0; c < 4; c++)
        {
            double total = 0, sum = 0;
            for (int v = 0; v < height; v++)
            for (int u = 0; u < width; u++)
            {
                double weight = Weight(u, x, width, w) * Weight(v, y, height, h);
                total += weight;
                sum += doc[0].Pixels[(v * width + u) * 4 + c] * weight;
            }
            int expected = (int)Math.Clamp(sum / total + 0.5, 0, 65535);
            Assert.Equal(expected, result[0].Pixels[(y * w + x) * 4 + c]);
        }
    }

    [Fact]
    public void Seam_carving_uses_one_path_for_a_sequence_and_keeps_source_codes()
    {
        var a = Ramp(7,5)[0];
        var inverse = a.Pixels.ToArray();
        for (int i = 0; i < inverse.Length; i++) inverse[i] = (ushort)(65535 - inverse[i]);
        var b = new ImageFrame16(inverse,7,5,1,24);
        var doc = new ImageDocument16([a,b], 12);
        var result = doc.SeamCarve(4,3);
        Assert.Equal((4,3,12,24), (result.Width,result.Height,result.BitDepth,result[1].Denominator));
        for (int i = 0; i < result[0].Pixels.Length; i++)
        {
            Assert.True(a.Pixels.Contains(result[0].Pixels[i]));
            Assert.Equal(65535, result[0].Pixels[i] + result[1].Pixels[i]);
        }
        Assert.Same(doc, doc.SeamCarve(7,7));
        Assert.Equal(4, doc.SeamCarve(1,1)[0].Pixels.Length);
    }

    [Fact]
    public void Seam_energy_combines_frames_before_selecting_a_path()
    {
        var a = new ImageFrame16([0,0,0,1, 0,0,0,1, 65535,0,0,1, 65535,0,0,1], 4, 1);
        var b = new ImageFrame16([0,0,0,1, 1,0,0,1, 1,0,0,1, 1,0,0,1], 4, 1);
        // Only the last pixel has zero energy in both frames. Frame B breaks the tie by one level.
        var result = new ImageDocument16([a, b]).SeamCarve(3, 1);
        Assert.True(result[0].Pixels.SequenceEqual(a.Pixels[..12]));
        Assert.True(result[1].Pixels.SequenceEqual(b.Pixels[..12]));
    }

    [Fact]
    public void Linear_resize_rounds_once_after_both_axes()
    {
        var source = new ImageFrame16([1000,1,0,65535, 1000,1,0,65534, 1000,1,0,65534, 1001,1,0,65535], 2, 2);
        var resized = new ImageDocument16([source]).Resize(1,1,SamplingFilter.Triangle);
        Assert.Equal(new ushort[] {1000,1,0,65535}, resized[0].Pixels.ToArray());
    }

    [Fact]
    public void Invalid_spatial_arguments_fail_before_allocating_images()
    {
        var doc = Ramp(2,2);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Crop(0,0,0,1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Crop(-1,0,1,1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Pad(default, right: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Rotate(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.ShearY(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Resize(2,2,(SamplingFilter)0));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Resize(0,2));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Resize(int.MaxValue,2));
        Assert.Throws<NotSupportedException>(() => doc.Resize(32768,32768));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.SeamCarve(0,1));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.GaussianBlur(-1));
    }

    [Fact]
    public void Convolutions_on_expanded_samples_agree_with_the_core_within_one_output_level()
    {
        (Action<RgbaImage> Standard, Func<ImageDocument16, ImageDocument16> Wide)[] operations =
        [
            (Convolution.BoxBlur, d => d.BoxBlur()),
            (Convolution.NoiseReduction, d => d.NoiseReduction()),
            (Convolution.Sharpen, d => d.Sharpen()),
            (Convolution.EdgeDetection, d => d.EdgeDetection()),
            (Convolution.Identity, d => d.Identity()),
            (Convolution.DetectHorizontalLines, d => d.DetectHorizontalLines()),
            (Convolution.DetectVerticalLines, d => d.DetectVerticalLines()),
            (Convolution.Detect45DegLines, d => d.Detect45DegLines()),
            (Convolution.Detect135DegLines, d => d.Detect135DegLines()),
            (Convolution.Laplace, d => d.Laplace()),
            (Convolution.EdgeOne, d => d.EdgeOne()),
            (Convolution.Emboss, d => d.Emboss()),
            (Convolution.SobelHorizontal, d => d.SobelHorizontal()),
            (Convolution.PrewittHorizontal, d => d.PrewittHorizontal()),
            (Convolution.SobelVertical, d => d.SobelVertical()),
            (Convolution.SobelGlobal, d => d.SobelGlobal())
        ];
        byte[] source = new byte[11 * 7 * 4];
        new Random(248).NextBytes(source);
        foreach (var (standard, wide) in operations)
        {
            var image = new RgbaImage(source, 11, 7);
            var result = wide(Expand(image)).ToRgba8()[0].Image;
            standard(image);
            for (int i = 0; i < source.Length; i++)
                Assert.InRange(Math.Abs(result.Pixels[i] - image.Pixels[i]), 0, 1);
        }
    }

    [Fact]
    public void Convolution_restores_alpha_only_up_to_the_last_row_and_column()
    {
        var samples = new ushort[3 * 3 * 4];
        Array.Fill(samples, ushort.MaxValue);
        var doc = new ImageDocument16([new ImageFrame16(samples,3,3)]);
        var edge = doc.EdgeDetection()[0].Pixels;
        for (int i = 0; i < 9; i++)
        {
            Assert.Equal(0, edge[i * 4]);
            Assert.Equal(i % 3 < 2 && i / 3 < 2 ? 65535 : 0, edge[i * 4 + 3]);
        }
        var box = doc.BoxBlur()[0].Pixels;
        Assert.Equal(65535, box[16]);
        Assert.Equal(65535, box[19]);
        Assert.Equal(0, box[3]);
        Assert.True(doc[0].Pixels.SequenceEqual(samples));
    }

    [Fact]
    public void Sobel_magnitude_saturates_and_does_not_overflow_or_leak_into_later_frames()
    {
        var samples = new ushort[36];
        samples[32] = 65535;
        samples[33] = 30123;
        var image = new ImageDocument16([new ImageFrame16(samples,3,3), new ImageFrame16(new ushort[36],3,3)]);
        var result = image.SobelGlobal();
        Assert.Equal(65535, result[0].Pixels[16]);
        Assert.Equal((int)(30123 * Math.Sqrt(2)), result[0].Pixels[17]);
        Assert.Equal(new ushort[36], result[1].Pixels.ToArray());
    }

    [Fact]
    public void Gaussian_rolling_sums_match_six_direct_passes_and_preserve_alpha()
    {
        var doc = Ramp(10,8);
        var expected = doc[0].Pixels.ToArray();
        const int radius = 3;
        for (int pass = 0; pass < 6; pass++)
        {
            var previous = expected.ToArray();
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 10; x++)
            for (int c = 0; c < 3; c++)
            {
                int sum = 0;
                for (int j = -radius; j <= radius; j++)
                {
                    int u = pass % 2 == 0 ? Math.Clamp(x + j, 0, 9) : x;
                    int v = pass % 2 == 0 ? y : Math.Clamp(y + j, 0, 7);
                    sum += previous[4 * (10 * v + u) + c];
                }
                expected[4 * (10 * y + x) + c] = (ushort)(sum / 7);
            }
        }
        Assert.Equal(expected, doc.GaussianBlur(int.MaxValue)[0].Pixels.ToArray());
        Assert.Same(doc, doc.GaussianBlur(0));
        var row = Ramp(10,1);
        Assert.Same(row, row.GaussianBlur(1));
    }

    [Fact]
    public void Filtered_pq_sequence_survives_jpeg_xl_at_full_precision()
    {
        var ramp = Ramp(19,13);
        var doc = new ImageDocument16([new ImageFrame16(ramp[0].Pixels,19,13,1,24),
            new ImageFrame16(ramp.FlipV()[0].Pixels,19,13,1,12)], 10, 4, cicp: new(9,16,0,true));
        var adjusted = doc.Resize(13,9).Rotate(90).GaussianBlur(2).Sharpen();
        var result = ModernImage.Decode16(ModernImage.Encode16(adjusted, ModernFormat.JpegXl));
        Assert.Equal((16,9,13,2,4), (result.BitDepth,result.Width,result.Height,result.FrameCount,result.PlayCount));
        Assert.True(result.IsHdr);
        for (int i = 0; i < 2; i++)
        {
            Assert.True(result[i].Pixels.SequenceEqual(adjusted[i].Pixels));
            Assert.Equal((1,doc[i].Denominator), (result[i].Numerator,result[i].Denominator));
        }
    }
}
