using System.Security.Cryptography;
using Dnet.Image;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImagePngEncoderTests
{
    // Full PNG digests checked against Photon 0.3.3 get_bytes() on the same RGBA input.
    // Flat rows tie on all predictors. Photon chooses the last filter (Paeth).
    [Theory]
    [InlineData("flat", 1, 1, "eacb1a012fc0820bb358ea06380857fd97d62a420932142014ac89bcc4afbbc3")]
    [InlineData("flat", 1, 88, "f472012d39fc23525159f5f41efcf0bf879a911ade71ec969c1a6ad12347c212")]
    [InlineData("flat", 67, 37, "d6dc347db1a4476cbe10d36835de3416e25dfdb3de9ead3d8713ad722587c95b")]
    [InlineData("flat", 541, 1, "0cccae24e802a59fe7fdcfc255600506364e78d77eb4da3523a747f512feb8a8")]
    // A 257-byte scanline × 255 is exactly one 65,535-byte stored block. Even flat
    // input uses that block in the reference encoder. The noise cases span multiple blocks.
    [InlineData("flat", 64, 255, "27a3d02cc7378b4b4b33b15b75224aa0e1adf059edc79d58708001fac98dbd83")]
    [InlineData("noise", 64, 256, "21f9f1a03df8c6bf9b2c2cf18ad560ea74803485168081adc99c8d65ac9bb59c")]
    [InlineData("noise", 103, 351, "c0e977b8a2205e66741ce96b2e82f630822b81f5524fff04e6bbf513f60d755d")]
    // A block ends just after the filter byte. The next image is wider than a block.
    [InlineData("noise", 54, 303, "cca53a3674d7450bb4dba168711102ec81f0fc97b2c394d7fb4763a455621f3b")]
    [InlineData("noise", 16384, 3, "f57efc782638c8d5806cc2de5e20a53271aef9c9e63cb95ec483fecb596c399a")]
    // Four-byte pixels around vector boundaries and zero runs across eight-byte groups.
    [InlineData("sparse", 3, 57, "463168b8f3254733ec2b3f02b465b3846379b960d112ef76369891944649f667")]
    [InlineData("sparse", 4, 57, "081172b40a7c7ae87c444b29b44dfdc59e34b7c52278d5ca0c7e625435da8ff8")]
    [InlineData("sparse", 5, 57, "bc5ff0c4d8899bf092c57c36a8da2a2001f9861174e33d3797d4bc781bf19f95")]
    [InlineData("sparse", 521, 1, "c2c4853749e8fa3a89df00c34f83669bb43d8724552abacde3f3d99227063cc0")]
    [InlineData("sparse", 513, 111, "c27e47cdb4e25d8ad743de1a329d4d5ee2be727e00aa9e3e06bd8dff9fe92618")]
    [InlineData("ramp", 127, 87, "df15f8501d16e6327b3e180e03073af2b8b3979cb6d9459cab57f2e4aabcc7b8")]
    [InlineData("ramp", 1672, 39, "0e43d0a6e4bee773f07ea4dc3123dee198ca10d6822ff5d6a118b27d9c0c1952")]
    public void Predictor_selection_and_deflate_preserve_reference_bytes(string pattern, int width, int height, string expected)
    {
        var pixels = Fixture(width, height, pattern);
        var image = new RgbaImage(pixels, width, height);
        var png = image.GetBytes();
        Assert.Equal(expected, Convert.ToHexStringLower(SHA256.HashData(png)));
        Assert.True(image.Pixels.SequenceEqual(pixels));
        Assert.True(ImageDocument.Load(png)[0].Image.Pixels.SequenceEqual(pixels));
    }

    [Fact]
    public void DnetImageLab_photo_matches_the_reference_encoder()
    {
        var path = Path.Combine(LocalizationTests.FindRoot(), "samples/DnetImageLab/wwwroot/dolomitas.jpg");
        var image = ImageDocument.Load(File.ReadAllBytes(path))[0].Image;
        Assert.Equal((1672, 941), (image.Width, image.Height));
        Assert.Equal("7fc7a5ee6d7b6f7f4b159fb517304934d7eb92911c2e6f634ec333502d5a9ce0",
            Convert.ToHexStringLower(SHA256.HashData(image.GetBytes())));
    }

    [Fact]
    public void Calls_return_independent_snapshots_and_leave_the_source_intact()
    {
        var pixels = Fixture(129, 111, "sparse");
        var image = new RgbaImage(pixels, 129, 111);
        var first = image.GetBytes();
        var copy = first.ToArray();
        var other = new RgbaImage(Fixture(129, 111, "noise"), 129, 111).GetBytes();
        var second = image.GetBytes();
        Assert.NotSame(first, second);
        Assert.Equal(copy, second);
        second.AsSpan().Clear();
        other.AsSpan().Clear();
        Assert.Equal(copy, first);
        Assert.True(image.Pixels.SequenceEqual(pixels));
        Assert.Equal(copy, image.GetBytes());
    }

    private static byte[] Fixture(int width, int height, string pattern)
    {
        var pixels = new byte[width * height * 4];
        uint state = 0x93457u;
        for (int i = 0; i < pixels.Length; i++)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            int x = i / 4 % width, y = i / 4 / width;
            pixels[i] = pattern switch
            {
                "noise" => (byte)(state >> 24),
                "ramp" => (byte)(17 * x + 7 * y + 67 * (i % 4) + (state >> 29)),
                "sparse" => (byte)((i + y) % (5 + y * 7) == 0 ? state >> 24 : 0),
                "flat" => 0,
                _ => throw new ArgumentOutOfRangeException(nameof(pattern))
            };
        }
        return pixels;
    }
}
