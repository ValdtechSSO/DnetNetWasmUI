using Dnet.Image.Advanced;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageAdvancedTests
{
    [Fact]
    public void Equalization_uses_full_range_cdf_excluding_transparent_pixels()
    {
        ushort[] a = [1000,1000,1000,1, 1001,1001,1001,123, 45000,45000,45000,65535,
            45000,45000,45000,65535, 23,54321,5189,0];
        AdvancedImage.EqualizeHistogram(a, 5, 1);
        Assert.Equal(new ushort[] { 0,0,0,1, 21845,21845,21845,123, 65535,65535,65535,65535,
            65535,65535,65535,65535, 23,54321,5189,0 }, a);
        byte[] b = [5,5,5,1, 120,120,120,123, 250,250,250,255];
        AdvancedImage.EqualizeHistogram(b, 1, 3);
        Assert.Equal(new byte[] { 0,0,0,1, 128,128,128,123, 255,255,255,255 }, b);
    }

    [Fact]
    public void Flat_or_transparent_images_are_invariant_even_with_partial_tiles()
    {
        foreach (byte alpha in new byte[] { 0, 1, 255 })
        {
            var a = Enumerable.Repeat(new byte[] { 23, 55, 188, alpha }, 19 * 21).SelectMany(p => p).ToArray();
            var b = a.ToArray();
            AdvancedImage.EqualizeHistogram(b, 19, 21);
            AdvancedImage.Clahe(b, 19, 21, 8);
            Assert.Equal(a, b);
        }
    }

    [Fact]
    public void Clahe_clips_and_redistributes_excess_and_preserves_masked_colour()
    {
        var a = new byte[8 * 8 * 4];
        for (int i = 0; i < 64; i++)
        {
            a.AsSpan(i * 4, 3).Fill(i < 48 ? (byte)31 : (byte)191);
            a[i * 4 + 3] = 123;
        }
        var unlimited = a.ToArray();
        AdvancedImage.Clahe(unlimited, 8, 8, 8, 256);
        Assert.Equal(191, unlimited[0]);
        Assert.Equal(255, unlimited[^4]);
        AdvancedImage.Clahe(a, 8, 8, 8, 1);
        // Two retained counts, 62 evenly redistributed. The two CDFs are 9/64 and 49/64.
        Assert.Equal(36, a[0]);
        Assert.Equal(195, a[^4]);
        Assert.Equal(123, a[^1]);
        var wide = new ushort[17 * 19 * 4];
        for (int p = 0; p < wide.Length; p += 4)
        {
            wide.AsSpan(p, 3).Fill((ushort)(1331 + p * 31));
            wide[p + 3] = (ushort)(p % 20 == 0 ? 0 : 51023);
        }
        var original = wide.ToArray();
        AdvancedImage.Clahe(wide, 17, 19, 8, 3);
        int modified = 0;
        for (int p = 0; p < wide.Length; p += 4)
        {
            Assert.Equal(original[p + 3], wide[p + 3]);
            if (wide[p + 3] == 0) Assert.True(wide.AsSpan(p, 4).SequenceEqual(original.AsSpan(p, 4)));
            else if (wide[p] != original[p] && wide[p] % 257 != 0) modified++;
        }
        Assert.True(modified > 150);
    }

    [Fact]
    public void Clahe_blends_between_tile_centres_before_rounding()
    {
        const int w = 16, h = 16;
        var pixels = new byte[w * h * 4];
        // At input 64 the four tile CDFs are 1/4, 1/2, 3/4 and 1.
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int p = (y * w + x) * 4, tile = y / 8 * 2 + x / 8;
            int k = (y % 8) * 8 + x % 8;
            byte value = k == 0 ? (byte)0 : k < 16 * (tile + 1) ? (byte)64 : (byte)192;
            pixels.AsSpan(p, 3).Fill(value);
            pixels[p + 3] = 255;
        }
        AdvancedImage.Clahe(pixels, w, h, 8, 256);
        // Pixel (6,9) is in tile 2. Interpolate the rounded per-tile CDFs.
        double fx = 2.5 / 8, fy = 5.5 / 8;
        double top = 64 + (128 - 64) * fx, bottom = 191 + (255 - 191) * fx;
        Assert.Equal((byte)Math.Round(top + (bottom - top) * fy), pixels[(9 * w + 6) * 4]);
    }

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(1, 7, 9)]
    [InlineData(8, 3, 1)]
    [InlineData(7, 11, 3)]
    public void Separable_morphology_matches_a_square_window(int w, int h, int r)
    {
        var bytes = new byte[w * h * 4];
        new Random(87).NextBytes(bytes);
        foreach (bool alpha in new[] { false, true })
        foreach (var op in new[] { MorphologyOperation.Erode, MorphologyOperation.Dilate, MorphologyOperation.Open, MorphologyOperation.Close })
        {
            var first = op is MorphologyOperation.Dilate or MorphologyOperation.Close;
            var expected = Reference(bytes, first, alpha);
            if (op is MorphologyOperation.Open or MorphologyOperation.Close) expected = Reference(expected, !first, alpha);
            var result = bytes.ToArray();
            AdvancedImage.Morphology(result, w, h, op, r, alpha);
            Assert.Equal(expected, result);
            var wide = bytes.Select(x => (ushort)(32000 + x)).ToArray();
            AdvancedImage.Morphology(wide, w, h, op, r, alpha);
            Assert.Equal(expected.Select(x => (ushort)(32000 + x)), wide);
        }

        byte[] Reference(byte[] src, bool max, bool alpha)
        {
            var dst = src.ToArray();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            for (int c = alpha ? 3 : 0; c < (alpha ? 4 : 3); c++)
            {
                int i = (y * w + x) * 4 + c;
                for (int j = Math.Max(0, y - r); j <= Math.Min(h - 1, y + r); j++)
                for (int k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++)
                {
                    byte value = src[(j * w + k) * 4 + c];
                    dst[i] = max ? Math.Max(dst[i], value) : Math.Min(dst[i], value);
                }
            }
            return dst;
        }
    }

    [Fact]
    public void Metrics_distinguish_alpha_from_luma_and_handle_the_complete_sample_range()
    {
        ushort[] a = [0,0,0,100], b = [0,0,0,200], white = [65535,65535,65535,100];
        var same = AdvancedImage.Compare(a, b, 1, 1);
        Assert.Equal(new ImageComparison(0, 0, 0, 0, double.PositiveInfinity, 1), same);
        var alpha = AdvancedImage.Compare(a, b, 1, 1, true);
        Assert.Equal(2500, alpha.MeanSquaredError);
        Assert.Equal(25, alpha.MeanAbsoluteError);
        Assert.Equal(100, alpha.MaximumDifference);
        Assert.Equal(1, alpha.DifferentPixels);
        Assert.Equal(1, alpha.Ssim);
        Assert.Equal(20 * Math.Log10(65535d / 50), alpha.Psnr, 10);
        var extreme = AdvancedImage.Compare(a, white, 1, 1);
        Assert.Equal(65535d * 65535, extreme.MeanSquaredError);
        Assert.Equal(0, extreme.Psnr);
        Assert.Equal(.0001 / 1.0001, extreme.Ssim, 12);
    }

    [Fact]
    public void Ssim_matches_independent_two_dimensional_gaussian_moments()
    {
        const int w = 13, h = 14;
        byte[] a = new byte[w * h * 4], b = new byte[a.Length];
        for (int i = 0; i < w * h; i++)
        {
            a.AsSpan(i * 4, 4).Fill((byte)(i * 13));
            b.AsSpan(i * 4, 4).Fill((byte)(i * 53));
        }
        double total = 0;
        for (int y = 5; y < h - 5; y++)
        for (int x = 5; x < w - 5; x++)
        {
            double weight = 0, l = 0, r = 0, ll = 0, rr = 0, lr = 0;
            for (int dy = -5; dy <= 5; dy++)
            for (int dx = -5; dx <= 5; dx++)
            {
                int i = ((y + dy) * w + x + dx) * 4;
                double f = Math.Exp(-(dx * dx + dy * dy) / 4.5);
                weight += f;
                l += f * a[i]; r += f * b[i];
                ll += f * a[i] * a[i]; rr += f * b[i] * b[i]; lr += f * a[i] * b[i];
            }
            l /= weight; r /= weight;
            double c1 = Math.Pow(.01 * 255, 2), c2 = Math.Pow(.03 * 255, 2);
            total += ((2 * l * r + c1) / (l * l + r * r + c1)) *
                ((2 * (lr / weight - l * r) + c2) / ((ll + rr) / weight - l * l - r * r + c2));
        }
        var metrics = AdvancedImage.Compare(a, b, w, h);
        Assert.Equal(total / ((w - 10) * (h - 10)), metrics.Ssim, 11);
        Assert.Equal(metrics, AdvancedImage.Compare(b, a, w, h));
    }

    [Fact]
    public void Invalid_geometry_or_parameters_fail_before_mutating_input()
    {
        byte[] a = [3, 7, 11, 255];
        Assert.Throws<ArgumentException>(() => AdvancedImage.EqualizeHistogram(a, 2, 1));
        Assert.Throws<ArgumentException>(() => AdvancedImage.Compare(a, Array.Empty<byte>(), 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Clahe(a, 1, 1, 7));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Clahe(a, 1, 1, 8, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Morphology(a, 1, 1, (MorphologyOperation)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdvancedImage.Morphology(a, 1, 1, MorphologyOperation.Open, -1));
        Assert.Equal(new byte[] { 3, 7, 11, 255 }, a);
    }
}
