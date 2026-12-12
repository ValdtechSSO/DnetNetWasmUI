using System.Security.Cryptography;
using Dnet.Photon;

namespace Dnet.NetWasm.UnitTests;

public sealed class PhotonEncodingTests
{
    // Digests from @silvia-odwyer/photon 0.3.3, using the same RGBA ramp.
    [Theory]
    [InlineData(1, 1, "b9ec10e4af1e324565554a8f95a0df9906fd782074a9a78d3be742ce45e0fc43", "3086da55e328a6b99257a79eb93154ed253c1220c86041923da31c65374079aa")]
    [InlineData(9, 7, "45ab9d309079173285fa9022313c596caf0b3924ac70178edea0ee9563a75ad1", "622ef39b5d194ae6c53ea86fdb52d2e0b0123625b05d67a5c0f46552d1b6decc")]
    [InlineData(129, 141, "3780c28d9b9221267db5c7334ad4180ab0c530d91c44c031d194b252a79a5195", "43e6976ab0d2ed10855753b7d9c028671cd277d9111b87e12005d482c33d1545")]
    public void Lossless_files_match_Photon(int width, int height, string png, string webp)
    {
        var pixels = Ramp(width, height);
        var image = new PhotonImage(pixels, width, height);
        Assert.Equal(png, Convert.ToHexStringLower(SHA256.HashData(image.GetBytes())));
        Assert.Equal(webp, Convert.ToHexStringLower(SHA256.HashData(image.GetBytesWebP())));
        Assert.Equal(pixels, image.Pixels.ToArray());
    }

    [Theory]
    [InlineData(1, "bfe92cee9652d6d203202527d19f40b6bad87d1b3afc42efe81727ee6c73e600")]
    [InlineData(95, "5eeca43543bc3bacdaf792855aaf29fe1b1be2ba89e39072842fba473559f9a6")]
    [InlineData(100, "868081827573587293686c5c634be3beaf33a1d7a44087c3ec0c688a9ac937f5")]
    public void Jpeg_matches_Photon_with_partial_blocks(int quality, string digest)
    {
        var pixels = Ramp(9, 7);
        var image = new PhotonImage(pixels, 9, 7);
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(image.GetBytesJpeg(quality))));
        Assert.Equal(pixels, image.Pixels.ToArray());
    }

    [Fact]
    public void Repeated_pixels_match_Photon_compressed_scanlines_and_runs()
    {
        const int width = 257, height = 153;
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var value = (byte)((i / 4 % width) / 8 + (i / 4 / width) / 4);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
            pixels[i + 3] = 255;
        }
        var image = new PhotonImage(pixels, width, height);
        Assert.Equal("d68d9f9cf3138e5789023555ed08bdc988559fef923a8d6751d8e54ebffda6b9",
            Convert.ToHexStringLower(SHA256.HashData(image.GetBytes())));
        Assert.Equal("3517d4c405be9fc9d76db030ee1c4dfbaae300e20fe2314bddcc7b51ba48a022",
            Convert.ToHexStringLower(SHA256.HashData(image.GetBytesWebP())));
    }

    [Fact]
    public void Encoders_check_dimensions_and_clamp_Jpeg_quality()
    {
        var empty = new PhotonImage([], 1, 0);
        Assert.Throws<InvalidOperationException>(() => empty.GetBytes());
        Assert.Throws<InvalidOperationException>(() => empty.GetBytesJpeg(80));
        Assert.Throws<InvalidOperationException>(() => empty.GetBytesWebP());
        Assert.Throws<InvalidOperationException>(() => new PhotonImage(new byte[65536 * 4], 1, 65536).GetBytesJpeg(80));
        Assert.Throws<InvalidOperationException>(() => new PhotonImage(new byte[16385 * 4], 16385, 1).GetBytesWebP());
        var image = new PhotonImage(Ramp(9, 7), 9, 7);
        Assert.Equal(image.GetBytesJpeg(1), image.GetBytesJpeg(0));
        Assert.Equal(image.GetBytesJpeg(100), image.GetBytesJpeg(255));
    }

    private static byte[] Ramp(int width, int height) =>
        Enumerable.Range(0, width * height * 4).Select(i => (byte)(i * 31 + (i >> 4))).ToArray();
}
