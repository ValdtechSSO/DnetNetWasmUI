using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageFilterPerformanceTests
{
    [Theory]
    [InlineData(1, 5, 1)]
    [InlineData(4, 4, 8)]
    [InlineData(9, 7, 2)]
    [InlineData(12, 14, 5)]
    [InlineData(35, 29, 100)]
    public void Rolling_blur_matches_three_full_separable_passes(int w, int h, int radius)
    {
        var input = Fixture(w, h);
        var frame = new ImageFrame16(input, w, h);
        var output = new ImageDocument16([frame, frame]).GaussianBlur(radius);
        int r = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2 - 1));
        var reference = input;
        for (int pass = 0; pass < 6; pass++)
        {
            var next = reference.ToArray();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            for (int c = 0; c < 3; c++)
            {
                int sum = 0;
                for (int d = -r; d <= r; d++)
                {
                    int xx = pass % 2 == 0 ? Math.Clamp(x + d, 0, w - 1) : x;
                    int yy = pass % 2 == 0 ? y : Math.Clamp(y + d, 0, h - 1);
                    sum += reference[(yy * w + xx) * 4 + c];
                }
                next[(y * w + x) * 4 + c] = (ushort)(sum / (2 * r + 1));
            }
            reference = next;
        }
        Assert.Equal(input, frame.Pixels.ToArray());
        Assert.Equal(reference, output[0].Pixels.ToArray());
        Assert.Equal(reference, output[1].Pixels.ToArray());
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(17, 15)]
    [InlineData(24, 12)]
    public void Fused_sobel_matches_separate_clipped_axes_including_alpha_fallbacks(int w, int h)
    {
        for (int variant = 0; variant < 5; variant++)
        {
            var data = Fixture(w, h);
            for (int p = 0; p < w * h; p++)
                data[p * 4 + 3] = variant switch
                {
                    0 => 65535, 1 => 0,
                    2 => (ushort)(p / w * 331), 3 => (ushort)(p % w * 719),
                    _ => data[p * 4 + 3]
                };
            var doc = new ImageDocument16([new ImageFrame16(data, w, h)]);
            var x = doc.SobelHorizontal()[0].Pixels;
            var y = doc.SobelVertical()[0].Pixels;
            var output = doc.SobelGlobal()[0].Pixels;
            for (int i = 0; i < output.Length; i++)
                Assert.Equal((ushort)Math.Min(65535, Math.Sqrt((double)x[i] * x[i] + (double)y[i] * y[i])), output[i]);
        }
    }

    [Fact]
    public void Frame_copy_and_explicit_ownership_have_different_storage_contracts()
    {
        ushort[] data = [1, 2, 3, 4];
        var copied = new ImageFrame16(data, 1, 1);
        var owned = ImageFrame16.TakeOwnership(data, 1, 1, 3, 5);
        Assert.True(owned.Pixels.Overlaps(data));
        Assert.False(copied.Pixels.Overlaps(data));
        Assert.Equal((3, 5), (owned.Numerator, owned.Denominator));
        Assert.Throws<ArgumentException>(() => ImageFrame16.TakeOwnership([1], 1, 1));
        Assert.Throws<ArgumentNullException>(() => ImageFrame16.TakeOwnership(null!, 1, 1));
    }

    private static ushort[] Fixture(int width, int height)
    {
        var data = new ushort[width * height * 4];
        new Random(139).NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan()));
        for (int i = 2; i < data.Length; i += 4) data[i] = 65535;
        return data;
    }
}
