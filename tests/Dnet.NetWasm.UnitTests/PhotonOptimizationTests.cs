using Dnet.Photon;

namespace Dnet.NetWasm.UnitTests;

public sealed class PhotonOptimizationTests
{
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
            var image = PhotonImage.TakeOwnership(bytes, width, height);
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
        foreach (var operation in new Action<PhotonImage>[]
        {
            i => ColourSpaces.LightenHsluv(i, 0.15f), i => ColourSpaces.DarkenHsluv(i, 0.65f),
            i => ColourSpaces.HueRotateLch(i, -0.5f), i => ColourSpaces.SaturateHsluv(i, 0.7f)
        })
        {
            var image = new PhotonImage(source, 8193, 1);
            operation(image);
            var swatches = new PhotonImage(source.AsSpan(0, 251 * 4), 251, 1);
            operation(swatches);
            for (var i = 0; i < 8193; i++)
            {
                Assert.True(image.Pixels.Slice(4 * i, 3).SequenceEqual(swatches.Pixels.Slice(4 * (i % 251), 3)));
                Assert.Equal(source[i * 4 + 3], image.Pixels[i * 4 + 3]);
            }
        }
    }
}
