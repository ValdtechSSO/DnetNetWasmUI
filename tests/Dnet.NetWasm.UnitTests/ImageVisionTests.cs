using Dnet.Image.Advanced;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageVisionTests
{
    private static ushort[] Solid(int width, int height, ushort sample)
    {
        var image = new ushort[width * height * 4];
        for (int i = 0; i < image.Length; i += 4)
        {
            image[i] = image[i + 1] = image[i + 2] = sample;
            image[i + 3] = 65535;
        }
        return image;
    }

    private static void Ink(ushort[] image, int width, int x, int y, ushort sample = 0)
    {
        image.AsSpan(4 * (y * width + x), 3).Fill(sample);
    }

    [Fact]
    public void Inpainting_advances_in_isotropic_contours_and_does_not_touch_the_known_pixels()
    {
        const int width = 17, height = 11;
        var image = Solid(width, height, 17027);
        var expected = image.ToArray();
        var mask = new byte[width * height];
        for (int y = 0; y < 9; y++)
        for (int x = 5; x < 12; x++)
        {
            image.AsSpan(4 * (y * width + x), 4).Clear();
            mask[y * width + x] = (byte)(x + y);
        }
        var originalMask = mask.ToArray();
        AdvancedImage.Inpaint(image, width, height, mask);
        Assert.Equal(expected, image);
        Assert.Equal(originalMask, mask);

        ushort[] row = [0, 0, 900, 65535, 91, 23, 400, 7, 65534, 456, 400, 65535];
        AdvancedImage.Inpaint(row, 3, 1, [0, 255, 0], 1);
        Assert.Equal(new ushort[] { 0, 0, 900, 65535, 32767, 228, 650, 65535, 65534, 456, 400, 65535 }, row);
        ushort[] transparent = [65535, 0, 0, 0, 0, 0, 0, 0, 7, 1101, 55173, 65535];
        AdvancedImage.Inpaint(transparent, 1, 3, [0, 1, 0]);
        Assert.Equal(new ushort[] { 7, 1101, 55173, 32768 }, transparent[4..8]);
    }

    [Fact]
    public void Inpainting_supports_overlapping_mask_and_rejects_missing_sources_before_writing()
    {
        byte[] image = [0, 1, 0, 255, 0, 0, 0, 255, 254, 255, 64, 255];
        AdvancedImage.Inpaint(image, 3, 1, image.AsSpan(0, 3), 1);
        Assert.Equal(new byte[] { 127, 128, 32, 255 }, image[4..8]);
        var snapshot = image.ToArray();
        Assert.Throws<ArgumentException>(() => AdvancedImage.Inpaint(image, 3, 1, [1, 1, 1]));
        Assert.Throws<ArgumentException>(() => AdvancedImage.Inpaint(image, 3, 1, [1, 0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Inpaint(image, 3, 1, [0, 1, 0], 0));
        Assert.Equal(snapshot, image);
    }

    [Theory]
    [InlineData(1, 8, 2)]
    [InlineData(6, 3, 5)]
    [InlineData(13, 9, 3)]
    public void Bilateral_matches_direct_Gaussian_reference_including_boundary_and_low_alpha(int width, int height, int radius)
    {
        const double spatial = 1.4, range = .18;
        ushort[] src = new ushort[width * height * 4];
        for (int p = 0; p < src.Length; p++)
            src[p] = unchecked((ushort)(p * 8101 + (p >> 1) * 311));
        src[3] = 0;
        src[7] = 1;
        var actual = src.ToArray();
        AdvancedImage.BilateralFilter(actual, width, height, radius, spatial, range);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4;
            Assert.Equal(src[p + 3], actual[p + 3]);
            if (src[p + 3] == 0)
            {
                Assert.Equal(src[p..(p + 4)], actual[p..(p + 4)]);
                continue;
            }

            var sum = new double[3];
            double total = 0;
            for (int j = -radius; j <= radius; j++)
            for (int i = -radius; i <= radius; i++)
            {
                if ((uint)(x + i) >= (uint)width || (uint)(y + j) >= (uint)height) continue;
                int q = p + (j * width + i) * 4;
                double distance = (i * i + j * j) / (spatial * spatial);
                for (int channel = 0; channel < 3; channel++)
                    distance += Math.Pow((src[q + channel] - src[p + channel]) / (range * 65535), 2);
                double weight = src[q + 3] * Math.Exp(-.5 * distance);
                total += weight;
                for (int channel = 0; channel < 3; channel++) sum[channel] += weight * src[q + channel];
            }

            for (int channel = 0; channel < 3; channel++)
                Assert.InRange(Math.Abs(actual[p + channel] - Math.Round(sum[channel] / total)), 0, 1);
        }
    }

    [Fact]
    public void Bilateral_preserves_a_large_edge_while_reducing_noise()
    {
        byte[] image = [10, 10, 10, 255, 18, 18, 18, 255, 10, 10, 10, 255, 255, 255, 255, 255];
        AdvancedImage.BilateralFilter(image, 4, 1);
        Assert.InRange(image[4], (byte)11, (byte)17);
        Assert.Equal(255, image[12]);
    }

    [Fact]
    public void Richardson_Lucy_restores_contrast_after_known_Gaussian_blur()
    {
        const int width = 61;
        var original = Solid(width, 1, 4000);
        for (int x = 23; x < 38; x++) Ink(original, width, x, 0, 54000);
        var blurred = original.ToArray();
        for (int x = 3; x < width - 3; x++)
        {
            double total = 0, sum = 0;
            for (int i = -3; i <= 3; i++)
            {
                double coefficient = Math.Exp(-.5 * i * i);
                sum += coefficient * original[4 * (x + i)];
                total += coefficient;
            }
            Ink(blurred, width, x, 0, (ushort)Math.Round(sum / total));
        }

        double Error(ushort[] a)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Pow(a[i] - original[i], 2);
            return sum;
        }

        var transposed = blurred.ToArray();
        double before = Error(blurred);
        AdvancedImage.Deconvolve(blurred, width, 1, sigma: 1, iterations: 4);
        AdvancedImage.Deconvolve(transposed, 1, width, sigma: 1, iterations: 4);
        Assert.True(Error(blurred) < before * .8);
        for (int i = 0; i < blurred.Length; i++)
            Assert.InRange(Math.Abs(blurred[i] - transposed[i]), 0, 1);
    }

    [Fact]
    public void Deconvolution_ignores_hidden_colours_and_preserves_partial_coverage()
    {
        var src = Solid(11, 4, 33077);
        for (int i = 0; i < src.Length; i += 4)
        {
            src[i + 3] = unchecked((ushort)(i * 2389));
            if (i % 16 != 0) continue;
            src[i] = 63517;
            src[i + 3] = 0;
        }
        var result = src.ToArray();
        AdvancedImage.Deconvolve(result, 11, 4, sigma: 3, iterations: 4);
        Assert.Equal(src, result);
        byte[] tiny = [3, 19, 250, 1];
        AdvancedImage.Deconvolve(tiny, 1, 1, sigma: 8, iterations: 32);
        Assert.Equal(new byte[] { 3, 19, 250, 1 }, tiny);
    }

    [Theory]
    [InlineData(255, 8)]
    [InlineData(187, 12)]
    public void Byte_deconvolution_uses_only_two_or_three_float_planes(int alpha, int bytesPerPixel)
    {
        const int width = 193, height = 157;
        var image = new byte[width * height * 4];
        Array.Fill(image, (byte)alpha);
        AdvancedImage.Deconvolve(image.AsSpan(0, 4), 1, 1, sigma: 1, iterations: 1);
        long start = GC.GetAllocatedBytesForCurrentThread();
        AdvancedImage.Deconvolve(image, width, height, sigma: 1, iterations: 3);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        // Full planes, seven rows for the separable blur and small fixed buffers.
        Assert.InRange(allocated, 0, bytesPerPixel * width * height + 7 * width * sizeof(float) + 4096L);
    }

    [Fact]
    public void Byte_restoration_allocates_by_hole_count_and_filter_radius()
    {
        const int width = 193, height = 157, radius = 3, holes = 15 * 9;
        var image = new byte[width * height * 4];
        var mask = new byte[width * height];
        for (int i = 0; i < image.Length; i++) image[i] = unchecked((byte)(i * 197 + 3));
        for (int y = 10; y < 19; y++) mask.AsSpan(y * width + 15, 15).Fill(255);
        var wide = Array.ConvertAll(image, i => (ushort)(i * 257));
        AdvancedImage.Inpaint(wide, width, height, mask, radius);
        AdvancedImage.Inpaint(new byte[8], 2, 1, [1, 0]);
        long start = GC.GetAllocatedBytesForCurrentThread();
        AdvancedImage.Inpaint(image, width, height, mask, radius);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.InRange(allocated, 0, width * height + 12 * holes + 4096L);
        Assert.Equal(Array.ConvertAll(wide, i => (byte)((i + 128) / 257)), image);

        // A transparent 1x1 pixel skips the colour loop and never rotates
        // the row buffer. Warm the same path without mutating the test input.
        AdvancedImage.BilateralFilter((byte[])image.Clone(), width, height, radius);
        start = GC.GetAllocatedBytesForCurrentThread();
        AdvancedImage.BilateralFilter(image, width, height, radius);
        allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.InRange(allocated, 0, 8 * width * (radius + 1) + 4096L);
    }

    [Fact]
    public void Restoration_at_eight_bits_matches_full_precision_followed_by_rounding()
    {
        const int width = 23, height = 13;
        var image = new byte[width * height * 4];
        var mask = new byte[width * height];
        for (int i = 0; i < image.Length; i++) image[i] = unchecked((byte)(i * 197 + 3));
        for (int i = 0; i < mask.Length; i += 5) mask[i] = 1;
        var wide = Array.ConvertAll(image, i => (ushort)(i * 257));
        void CompareAndResetDepth()
        {
            Assert.Equal(Array.ConvertAll(wide, i => (byte)((i + 128) / 257)), image);
            wide = Array.ConvertAll(image, i => (ushort)(i * 257));
        }

        AdvancedImage.Inpaint(image, width, height, mask);
        AdvancedImage.Inpaint(wide, width, height, mask);
        CompareAndResetDepth();
        AdvancedImage.BilateralFilter(image, width, height);
        AdvancedImage.BilateralFilter(wide, width, height);
        CompareAndResetDepth();
        AdvancedImage.Deconvolve(image, width, height);
        AdvancedImage.Deconvolve(wide, width, height);
        CompareAndResetDepth();
    }

    [Fact]
    public void Sobel_Hough_and_Shi_Tomasi_locate_a_box_at_both_depths()
    {
        const int width = 120, height = 90;
        var image = Solid(width, height, 65535);
        for (int y = 18; y < 69; y++)
        for (int x = 21; x < 92; x++)
            Ink(image, width, x, y);
        var original = image.ToArray();
        var bytes = Array.ConvertAll(image, i => (byte)(i / 257));
        var corners = AdvancedImage.DetectCorners(image, width, height);
        var lines = AdvancedImage.DetectLines(image, width, height, minVotes: 30);
        Assert.Equal(4, corners.Length);
        Assert.Equal(corners, AdvancedImage.DetectCorners(bytes, width, height));
        Assert.Equal(lines, AdvancedImage.DetectLines(bytes, width, height, minVotes: 30));
        foreach (var (x, y) in new[] { (21, 18), (21, 68), (91, 18), (91, 68) })
            Assert.Contains(corners, point => Math.Abs(point.X - x) <= 1 && Math.Abs(point.Y - y) <= 1 && point.Score > 0);
        foreach (int d in new[] { 21, 92 })
            Assert.Contains(lines, line => line.AngleDegrees == 0 && Math.Abs(line.Distance - d) <= 1);
        foreach (int d in new[] { 18, 69 })
            Assert.Contains(lines, line => line.AngleDegrees == 90 && Math.Abs(line.Distance - d) <= 1);
        Assert.Equal(2, AdvancedImage.DetectLines(image, width, height, maxLines: 2).Length);
        Assert.Single(AdvancedImage.DetectCorners(image, width, height, minDistance: 100));
        Assert.Equal(original, image);
    }

    [Fact]
    public void Transparent_noise_and_blank_surfaces_have_no_detectable_geometry()
    {
        var blank = new byte[40 * 30 * 4];
        for (int i = 0; i < blank.Length; i += 4) blank[i] = unchecked((byte)(i * 73));
        var expected = blank.ToArray();
        Assert.Empty(AdvancedImage.DetectCorners(blank, 40, 30));
        Assert.Empty(AdvancedImage.DetectLines(blank, 40, 30));
        Assert.Equal(0, AdvancedImage.Deskew(blank, 40, 30));
        Assert.Equal(expected, blank);
        Assert.Empty(AdvancedImage.DetectLines(Solid(1, 30, 24000), 1, 30));
        Assert.Empty(AdvancedImage.DetectCorners(Solid(3, 3, 20000), 3, 3));
    }

    [Fact]
    public void Hough_can_report_an_oblique_line_with_negative_distance()
    {
        const int width = 120, height = 100;
        var image = Solid(width, height, 65535);
        for (int y = 0; y < height; y++)
        for (int x = y + 20; x < width; x++)
            Ink(image, width, x, y);
        var line = Assert.Single(AdvancedImage.DetectLines(image, width, height, maxLines: 1));
        Assert.Equal(135, line.AngleDegrees);
        Assert.InRange(line.Distance, -16, -12);
        Assert.True(line.Votes >= 90);
    }

    [Theory]
    [InlineData(6.7)]
    [InlineData(-9.1)]
    [InlineData(0)]
    public void Deskew_corrects_slanted_rules_without_changing_the_canvas(double degrees)
    {
        const int width = 240, height = 180;
        var image = Solid(width, height, 65535);
        for (int x = 14; x < width - 14; x++)
        for (int baseline = 35; baseline < 150; baseline += 25)
        {
            int y = baseline + (int)Math.Round((x - 120) * Math.Tan(degrees * Math.PI / 180));
            Ink(image, width, x, y);
            Ink(image, width, x, y + 1);
        }
        var before = image.ToArray();
        var bytes = Array.ConvertAll(image, i => (byte)(i / 257));
        double estimate = AdvancedImage.EstimateSkew(image, width, height);
        Assert.InRange(Math.Abs(degrees - estimate), 0, .35);
        Assert.Equal(estimate, AdvancedImage.EstimateSkew(bytes, width, height));
        Assert.Equal(estimate, AdvancedImage.Deskew(image, width, height));
        Assert.Equal(estimate, AdvancedImage.Deskew(bytes, width, height));
        Assert.Equal(Array.ConvertAll(image, i => (byte)((i + 128) / 257)), bytes);
        if (degrees == 0) Assert.Equal(before, image);
        else
        {
            Assert.Equal(0, image[3]);
            Assert.InRange(Math.Abs(AdvancedImage.EstimateSkew(image, width, height)), 0, .6);
        }
    }

    [Fact]
    public void Invalid_parameters_are_rejected_before_mutating_the_image()
    {
        var image = Solid(5, 6, 5731);
        var before = image.ToArray();
        Assert.Throws<ArgumentException>(() => AdvancedImage.DetectCorners(image, 5, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.DetectLines(image, 5, 6, minVotes: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.DetectCorners(image, 5, 6, quality: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Deskew(image, 5, 6, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Deconvolve(image, 5, 6, sigma: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Deconvolve(image, 5, 6, iterations: 33));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.BilateralFilter(image, 5, 6, rangeSigma: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.BilateralFilter(image, 5, 6, radius: 17));
        Assert.Equal(before, image);
    }
}
