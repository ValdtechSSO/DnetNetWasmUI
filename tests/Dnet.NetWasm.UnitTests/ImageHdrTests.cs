using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Dnet.Image;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageHdrTests
{
    private static byte[] Read(string file) =>
        File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "tools/e2e/image-extensions/fixtures", file));

    [Theory]
    [InlineData("lossless-rgba10.avif", 10, "e5ad04c08876c313219ed4454f1ad82a34242c3a71bd35d2edcfcb83242e8f56")]
    [InlineData("hdr/lossless-rgba12.heic", 12, "039ba76c2cfc229bcced0ca8e8116cb0ab0c1d0b7adc07b33810cfec19cc9818")]
    [InlineData("hdr/lossless-rgba16.jxl", 16, "ed76bbacd9dea331903d3828e82b7dc0547d867709fd97d7860fc48d7f120ff2")]
    public void Full_precision_matches_reference_and_round_trips(string file, int depth, string sha256)
    {
        var bytes = Read(file);
        var doc = ModernImage.Decode16(bytes);
        Assert.Equal(depth, doc.BitDepth);
        Assert.False(doc.IsHdr);
        var samples = doc[0].Pixels.ToArray();
        if (!BitConverter.IsLittleEndian)
            for (int i = 0; i < samples.Length; i++)
                samples[i] = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(samples[i]);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan()))));
        Assert.True(doc.ToRgba8()[0].Image.Pixels.SequenceEqual(ModernImage.Decode(bytes)[0].Image.Pixels));
        var result = ModernImage.Decode16(ModernImage.Encode16(doc, ModernImage.Detect(bytes)));
        Assert.Equal(depth, result.BitDepth);
        Assert.True(doc[0].Pixels.SequenceEqual(result[0].Pixels));
    }

    [Theory]
    [InlineData(ModernFormat.Avif, 10)]
    [InlineData(ModernFormat.Avif, 12)]
    [InlineData(ModernFormat.Heic, 10)]
    [InlineData(ModernFormat.Heic, 12)]
    [InlineData(ModernFormat.JpegXl, 10)]
    [InlineData(ModernFormat.JpegXl, 12)]
    [InlineData(ModernFormat.JpegXl, 16)]
    public void Exact_code_values_survive_pq_encoding(ModernFormat format, int depth)
    {
        int max = (1 << depth) - 1;
        var samples = new ushort[17 * 7 * 4];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = (ushort)((((i * 193) & max) * 65535L + max / 2) / max);
        var doc = new ImageDocument16([new ImageFrame16(samples, 17, 7)], depth,
            cicp: new(9, 16, 0, true), contentLightLevel: new(1000, 0));
        Array.Clear(samples);
        var file = ModernImage.Encode16(doc, format, depth);
        var result = ModernImage.Decode16(file);
        Assert.True(result.IsHdr);
        Assert.Equal(depth, result.BitDepth);
        Assert.Equal(doc.Cicp, result.Cicp);
        Assert.Equal(doc.ContentLightLevel, result.ContentLightLevel);
        Assert.NotEqual(0, result[0].Pixels[1]);
        Assert.True(result[0].Pixels.SequenceEqual(doc[0].Pixels));
    }

    [Theory]
    [InlineData(ModernFormat.Avif)]
    [InlineData(ModernFormat.Heic)]
    public void Pq_display_metadata_survives_conversion_to_full_range_rgb(ModernFormat format)
    {
        var doc = ModernImage.Decode16(Read("hdr/hdr-mastering-display.avif"));
        Assert.Equal(new CicpColorDescription(9, 16, 9, false), doc.Cicp);
        Assert.Equal(new ContentLightLevel(4000, 1000), doc.ContentLightLevel);
        Assert.NotNull(doc.MasteringDisplay);
        var result = ModernImage.Decode16(ModernImage.Encode16(doc, format));
        Assert.Equal(new CicpColorDescription(9, 16, 0, true), result.Cicp);
        Assert.Equal(doc.ContentLightLevel, result.ContentLightLevel);
        Assert.Equal(doc.MasteringDisplay, result.MasteringDisplay);
        for (int i = 0; i < doc[0].Pixels.Length; i++)
            Assert.InRange(Math.Abs(doc[0].Pixels[i] - result[0].Pixels[i]), 0, 32);
        Assert.Throws<NotSupportedException>(() => ModernImage.Encode16(doc, ModernFormat.JpegXl));
    }

    [Theory]
    [InlineData("hdr/sequence-alpha-10bit.avif", 4)]
    [InlineData("hdr/sequence-444-10bit.heics", 3)]
    public void Wide_animation_preserves_all_frames_and_delays_in_jpeg_xl(string file, int count)
    {
        var data = Read(file);
        var original = ModernImage.Decode16(data);
        var encoded = ModernImage.Encode16(original, ModernFormat.JpegXl);
        var result = ModernImage.Decode16(encoded);
        Assert.Equal((16, count, original.PlayCount), (result.BitDepth, result.FrameCount, result.PlayCount));
        for (int i = 0; i < count; i++)
        {
            Assert.True(result[i].Pixels.SequenceEqual(original[i].Pixels));
            Assert.Equal((original[i].Numerator, original[i].Denominator), (result[i].Numerator, result[i].Denominator));
        }
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode16(data, new() { MaxFrames = count - 1 }));
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode16(data, new() { MaxPixels = original.Width * original.Height - 1 }));
    }

    [Theory]
    [InlineData("hdr/sequence-alpha-10bit.avif", ModernFormat.Avif)]
    [InlineData("hdr/sequence-444-10bit.heics", ModernFormat.Heic)]
    public void Ten_bit_sequences_keep_timing_colour_and_samples_within_half_a_code_value(string file, ModernFormat format)
    {
        var source = ModernImage.Decode16(Read(file));
        var result = ModernImage.Decode16(ModernImage.Encode16(source, format));
        Assert.Equal((10, source.FrameCount, source.PlayCount), (result.BitDepth, result.FrameCount, result.PlayCount));
        Assert.Equal(source.IsHdr, result.IsHdr);
        Assert.Equal(source.Cicp?.TransferCharacteristics, result.Cicp?.TransferCharacteristics);
        Assert.Equal(source.Cicp?.ColorPrimaries, result.Cicp?.ColorPrimaries);
        for (int i = 0; i < source.FrameCount; i++)
        {
            var before = source[i];
            var after = result[i];
            Assert.Equal((before.Width, before.Height), (after.Width, after.Height));
            Assert.Equal((long)before.Numerator * after.Denominator, (long)after.Numerator * before.Denominator);
            for (int j = 0; j < before.Pixels.Length; j++)
                Assert.InRange(Math.Abs(before.Pixels[j] - after.Pixels[j]), 0, 32);
        }
    }

    [Theory]
    [InlineData(16, 253)]
    [InlineData(18, 235)]
    public void Tone_mapping_scales_luminance_and_preserves_alpha_and_timing(byte transfer, byte white)
    {
        var frame = new ImageFrame16([0,0,0,0, 65535,65535,65535,32768, 0,0,0,65535], 3, 1, 1, 24);
        var doc = new ImageDocument16([frame, frame], playCount: 3, cicp: new(9, transfer, 0, true));
        var result = doc.ToneMapToSrgb();
        Assert.Equal((2, 3, 1, 24), (result.FrameCount, result.PlayCount, result[1].Numerator, result[1].Denominator));
        Assert.Equal(new byte[] { 0,0,0,0, white,white,white,128, 0,0,0,255 }, result[0].Image.Pixels.ToArray());
        Assert.True(result.Metadata.IsEmpty);
        Assert.Equal(65535, frame.Pixels[4]);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.ToneMapToSrgb(double.NaN));
    }

    [Fact]
    public void Reducing_precision_is_explicit_and_unlabelled_input_cannot_be_tone_mapped()
    {
        var doc = ModernImage.Decode16(Read("hdr/lossless-rgba16.jxl"));
        Assert.Throws<NotSupportedException>(() => ModernImage.Encode16(doc, ModernFormat.Avif));
        Assert.Throws<NotSupportedException>(() => ModernImage.Encode16(doc, ModernFormat.Heic));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModernImage.Encode16(doc, ModernFormat.Heic, 16));
        Assert.Throws<NotSupportedException>(() => doc.ToneMapToSrgb());
        var result = ModernImage.Decode16(ModernImage.Encode16(doc, ModernFormat.Heic, 12));
        Assert.Equal(12, result.BitDepth);
        for (int i = 0; i < doc[0].Pixels.Length; i++)
            Assert.InRange(Math.Abs(doc[0].Pixels[i] - result[0].Pixels[i]), 0, 8);
    }
}
