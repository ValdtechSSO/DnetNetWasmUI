using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageOptimizationTests
{
    [Fact]
    public void Perceptual_encoding_matches_the_float_formula_on_both_sides_of_every_byte_transition()
    {
        static byte Power(float x) =>
            ColourSpaces.ToByte((ColourMath.Power(x, 1f / 2.4f) * 1.055f - 0.055f) * 255f);

        const float cutoff = 0.0031308f;
        Assert.Equal((byte)0, ColourSpaces.Encode(-1, false));
        Assert.Equal(ColourSpaces.ToByte(cutoff * 12.92f * 255f), ColourSpaces.Encode(cutoff, true));
        Assert.Equal(Power(MathF.BitIncrement(cutoff)), ColourSpaces.Encode(MathF.BitIncrement(cutoff), true));
        Assert.Equal(Power(1), ColourSpaces.Encode(1, true));
        Assert.Equal(Power(1), ColourSpaces.Encode(2, true));
        Assert.Equal(Power(2), ColourSpaces.Encode(2, false));

        // Find transitions from the reference formula independently of the table layout.
        for (int level = Power(cutoff) + 1; level <= Power(1); level++)
        {
            int lo = BitConverter.SingleToInt32Bits(cutoff);
            int hi = BitConverter.SingleToInt32Bits(1);
            while (hi - lo > 1)
            {
                int mid = lo + (hi - lo) / 2;
                if (Power(BitConverter.Int32BitsToSingle(mid)) < level) lo = mid;
                else hi = mid;
            }
            for (int bits = hi - 8; bits <= hi + 8; bits++)
            {
                float value = BitConverter.Int32BitsToSingle(bits);
                Assert.Equal(Power(value), ColourSpaces.Encode(value, true));
            }
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 7)]
    [InlineData(3, 3)]
    [InlineData(6, 5)]
    [InlineData(13, 9)]
    public void Identity_preserves_the_original_memory_and_Photon_alpha_rules(int width, int height)
    {
        foreach (var transparentInterior in new[] { false, true })
        {
            var bytes = Enumerable.Range(0, width * height * 4).Select(i => (byte)(13 * i + 3)).ToArray();
            var expected = new byte[bytes.Length];
            for (int y = 0; y < height - 1; y++)
            for (int x = 0; x < width - 1; x++)
            {
                var i = (y * width + x) * 4;
                if (x != 0 && y != 0)
                {
                    if (transparentInterior) bytes[i + 3] = 0;
                    bytes.AsSpan(i, 4).CopyTo(expected.AsSpan(i));
                }
                else if (transparentInterior || width < 3 || height < 3) expected[i + 3] = bytes[i + 3];
            }
            var image = RgbaImage.TakeOwnership(bytes, width, height);
            var view = image.Pixels;
            Convolution.Identity(image);
            Assert.Equal(expected, image.Pixels.ToArray());
            Assert.True(view.SequenceEqual(expected));
        }
    }

    [Fact]
    public void Repeated_colours_retain_independent_alpha_and_respect_each_call_settings()
    {
        byte[] source = new byte[8193 * 4];
        for (var i = 0; i < source.Length; i += 4)
        {
            source[i] = (byte)(i % 251);
            source[i + 1] = (byte)(i % 251 * 17);
            source[i + 2] = (byte)(i % 251 * 13);
            source[i + 3] = (byte)(i / 4);
        }
        foreach (var operation in new Action<RgbaImage>[]
        {
            i => ColourSpaces.LightenHsluv(i, 0.15f), i => ColourSpaces.DarkenHsluv(i, 0.65f),
            i => ColourSpaces.HueRotateLch(i, -0.5f), i => ColourSpaces.SaturateHsluv(i, 0.7f)
        })
        {
            var image = new RgbaImage(source, 8193, 1);
            operation(image);
            var swatches = new RgbaImage(source.AsSpan(0, 251 * 4), 251, 1);
            operation(swatches);
            for (var i = 0; i < 8193; i++)
            {
                Assert.True(image.Pixels.Slice(4 * i, 3).SequenceEqual(swatches.Pixels.Slice(4 * (i % 251), 3)));
                Assert.Equal(source[i * 4 + 3], image.Pixels[i * 4 + 3]);
            }
        }
    }

    [Theory]
    [InlineData(8192)]
    [InlineData(131072)]
    [InlineData(524288)]
    [InlineData(1048576)]
    public void Adaptive_cache_preserves_every_rgb_key_and_alpha_across_palette_changes(int length)
    {
        var image = new RgbaImage(length, 1);
        var random = new Random(523);
        byte[] palette = new byte[1024 * 4];
        foreach (int distinct in new[] { 2, 512, 16, 512 })
        {
            random.NextBytes(palette);
            // Repeat in pairs so the sample selects a cache, including on the
            // large frame where a slot and a short tag identify the full key.
            for (int i = 0; i < length; i++)
            {
                palette.AsSpan(i / 2 % distinct * 4, 3).CopyTo(image.Buffer.AsSpan(i * 4));
                image.Buffer[i * 4 + 3] = (byte)i;
            }
            var reference = new RgbaImage(palette.AsSpan(0, distinct * 4), distinct, 1);
            ColourSpaces.HueRotateHsluv(reference, .2f);
            ColourSpaces.HueRotateHsluv(image, .2f);
            for (int i = 0; i < length; i++)
            {
                if (image.Pixels[i * 4 + 3] != (byte)i ||
                    !image.Pixels.Slice(i * 4, 3).SequenceEqual(reference.Pixels.Slice(i / 2 % distinct * 4, 3)))
                    Assert.Fail($"Unexpected palette or alpha at pixel {i} of {length}");
            }
        }
    }

    [Fact]
    public void Cache_collision_replaces_only_the_matching_rgb_and_preserves_explicit_opacity()
    {
        if (!BitConverter.IsLittleEndian) return;
        var image = new RgbaImage(1024, 1024);
        for (int i = 0; i < image.Buffer.Length; i += 4)
        {
            image.Buffer[i] = (byte)(i / 8);
            image.Buffer[i + 1] = (byte)(i / 2048);
        }
        var cache = new ColourSpaces.ColourCache(image);
        // 0xa0e8e1 is the multiplicative inverse of 12213025 mod 2^24.
        // The two hashes 0 and 1 therefore share a slot but have different tags.
        uint first = 0x17000000, second = 0xaaa0e8e1;
        Assert.False(cache.TryApply(ref first, out var key, out var slot));
        cache.Store(slot, key, 0x563412, true);
        Assert.False(cache.TryApply(ref second, out var other, out var index));
        Assert.Equal(slot, index);
        uint hit = first;
        Assert.True(cache.TryApply(ref hit, out _, out _));
        Assert.Equal(0xff563412u, hit);
        cache.Store(index, other, 0x123456);
        Assert.False(cache.TryApply(ref first, out _, out _));
        Assert.True(cache.TryApply(ref second, out _, out _));
        Assert.Equal(0xaa123456u, second);
    }

    [Fact]
    public void High_entropy_pixels_take_the_uncached_path()
    {
        var image = new RgbaImage(256, 256);
        new Random(790).NextBytes(image.Buffer);
        var cache = new ColourSpaces.ColourCache(image);
        uint pixel = 0xaa112233;
        Assert.False(cache.TryApply(ref pixel, out var key, out var slot));
        cache.Store(slot, key, 0xff332211);
        Assert.False(cache.TryApply(ref pixel, out _, out _));
        Assert.Equal(0xaa112233u, pixel);
    }

    [Fact]
    public void Reused_colour_storage_invalidates_previous_modes_reference_colours_and_opacity()
    {
        const int length = 4097;
        byte[] source = new byte[4 * length];
        for (int p = 0; p < length; p++)
        {
            source[p * 4] = p % 2 == 0 ? (byte)124 : (byte)255;
            source[p * 4 + 1] = source[p * 4 + 2] = p % 2 == 0 ? (byte)124 : (byte)0;
            source[p * 4 + 3] = (byte)p;
        }
        var image = new RgbaImage(source, length, 1);
        var grey = new Rgb(124, 124, 124);
        var red = new Rgb(255, 0, 0);
        foreach (var operation in new Action<RgbaImage>[]
        {
            i => Channels.SelectiveGreyscale(i, grey),
            i => Channels.SelectiveColorConvert(i, red, grey, .75f),
            i => Channels.SelectiveColorConvert(i, grey, red, .5f),
            i => ColourSpaces.HueRotateHsluv(i, .25f),
            i => ColourSpaces.DarkenLch(i, .5f),
            i => Channels.SelectiveGreyscale(i, red)
        })
        {
            source.CopyTo(image.Buffer, 0);
            operation(image);
            // Below the cache threshold each pixel takes the direct path.
            var expected = new RgbaImage(source.AsSpan(0, 256 * 4), 256, 1);
            operation(expected);
            for (int p = 0; p < length; p++)
                Assert.True(image.Pixels.Slice(4 * p, 4).SequenceEqual(expected.Pixels.Slice(4 * (p % 256), 4)));
        }
    }

    [Fact]
    public void Oil_handles_the_full_small_histogram_without_channel_carries()
    {
        byte[] input = Enumerable.Repeat((byte)255, 31 * 17 * 4).ToArray();
        var image = new RgbaImage(input, 31, 17);
        Effects.Oil(image, 4, 63);
        Assert.Equal(input, image.Pixels.ToArray());
    }

    [Theory]
    [InlineData(4096)]
    [InlineData(131072)]
    [InlineData(524288)]
    [InlineData(1048576)]
    public void Selective_cache_preserves_alpha_only_outside_the_selection(int length)
    {
        var bytes = new byte[4 * length];
        for (int p = 0; p < length; p++)
        {
            bytes[p * 4] = p % 2 == 0 ? (byte)124 : (byte)255;
            bytes[p * 4 + 1] = bytes[p * 4 + 2] = p % 2 == 0 ? (byte)124 : (byte)0;
            bytes[p * 4 + 3] = (byte)p;
        }
        var image = new RgbaImage(bytes, length, 1);
        Channels.SelectiveLighten(image, new Rgb(124, 124, 124), 0.4f);
        var pair = new RgbaImage(bytes.AsSpan(0, 8), 2, 1);
        Channels.SelectiveLighten(pair, new Rgb(124, 124, 124), 0.4f);
        for (int p = 0; p < length; p += 2)
        {
            pair.Pixels[..4].CopyTo(bytes.AsSpan(4 * p));
        }
        Assert.Equal(255, pair.Pixels[3]);
        Assert.Equal(bytes, image.Pixels.ToArray());
    }

    [Theory]
    [InlineData(2, 7, 100, 0)]
    [InlineData(11, 5, 1, 55)]
    [InlineData(17, 15, 2, 55)]
    [InlineData(3, 2, 4, 63)]
    [InlineData(21, 17, 3, 63)]
    [InlineData(21, 17, 4, 63)]
    [InlineData(23, 24, 4, 0)]
    [InlineData(37, 31, 4, 1)]
    [InlineData(21, 17, 4, 64)]
    [InlineData(19, 13, 5, 5000)]
    public void Oil_rolling_rows_match_independent_neighbourhoods(int width, int height, int radius, int intensity)
    {
        var pixels = new byte[width * height * 4];
        new Random(231).NextBytes(pixels);
        var expected = new byte[pixels.Length];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            var indices = new List<int>();
            for (int j = Math.Max(1, y - radius); j <= Math.Min(height - 1, y + radius); j++)
            for (int i = Math.Max(1, x - radius); i <= Math.Min(width - 1, x + radius); i++)
                indices.Add((j * width + i) * 4);
            var winner = indices.GroupBy(i => Math.Round((pixels[i] + pixels[i + 1] + pixels[i + 2])
                    / 3d * intensity / 255d, MidpointRounding.AwayFromZero))
                .OrderByDescending(group => group.Count()).ThenBy(group => group.Key).First();
            int target = (y * width + x) * 4;
            for (int c = 0; c < 3; c++) expected[target + c] = (byte)(winner.Sum(i => pixels[i + c]) / winner.Count());
            expected[target + 3] = 255;
        }
        var image = new RgbaImage(pixels, width, height);
        Effects.Oil(image, radius, intensity);
        Assert.Equal(expected, image.Pixels.ToArray());
    }

    [Theory]
    [InlineData(4, 4, 1)]
    [InlineData(9, 7, 2)]
    [InlineData(18, 19, 100)]
    [InlineData(47, 43, 20)]
    public void Gaussian_rolling_rows_preserve_each_float_truncation_and_alpha(int width, int height, int radius)
    {
        var source = new byte[width * height * 4];
        new Random(944).NextBytes(source);
        var image = new RgbaImage(source, width, height);
        Convolution.GaussianBlur(image, radius);
        int r = Math.Min(radius, Math.Min(width, height) / 2 - 1);
        float scale = 1f / (2 * r + 1);
        for (int pass = 0; pass < 6; pass++)
        {
            var output = source.ToArray();
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            for (int c = 0; c < 3; c++)
            {
                int sum = 0;
                for (int k = -r; k <= r; k++)
                {
                    int xx = pass % 2 == 0 ? Math.Clamp(x + k, 0, width - 1) : x;
                    int yy = pass % 2 == 1 ? Math.Clamp(y + k, 0, height - 1) : y;
                    sum += source[(yy * width + xx) * 4 + c];
                }
                output[(y * width + x) * 4 + c] = (byte)(sum * scale);
            }
            source = output;
        }
        Assert.Equal(source, image.Pixels.ToArray());
    }

    [Fact]
    public void Reused_filter_storage_survives_radius_changes_and_alternating_operations()
    {
        const int width = 257, height = 131;
        var pixels = new byte[width * height * 4];
        var random = new Random(807);
        var shared = new RgbaImage(pixels, width, height);
        foreach (var filter in new Action<RgbaImage>[]
        {
            i => Convolution.GaussianBlur(i, 6), i => Effects.Oil(i, 2, 55),
            i => Convolution.GaussianBlur(i, 1), i => Effects.Oil(i, 4, 97),
            i => Effects.Oil(i, 1, 0), i => Convolution.GaussianBlur(i, 3)
        })
        {
            random.NextBytes(pixels);
            pixels.AsSpan(0, width * 8).Clear();
            pixels.CopyTo(shared.Buffer, 0);
            var fresh = new RgbaImage(pixels, width, height);
            filter(fresh);
            filter(shared);
            Assert.Equal(fresh.Pixels.ToArray(), shared.Pixels.ToArray());
        }
    }

    [Fact]
    public void Filter_storage_is_local_and_large_rings_are_not_retained()
    {
        var image = new RgbaImage(1024, 1024);
        var other = new RgbaImage(1024, 1024);
        var rows = image.FilterRows(1024 * 4 * 7);
        var sums = image.FilterColumns(1024 * 4);
        Assert.NotSame(rows, other.FilterRows(rows.Length));
        Assert.NotSame(sums, other.FilterColumns(sums.Length));
        Assert.NotSame(image.FilterRows(600000), image.FilterRows(600000));
        Assert.NotSame(image.FilterColumns(40000), image.FilterColumns(40000));
        Assert.Same(rows, image.FilterRows(1024 * 4 * 3));
        Assert.Same(sums, image.FilterColumns(766));
    }
}
