using Dnet.Image;
using Dnet.Image.ModernFormats;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageRaster16Tests
{
    private static ImageFrame16 Frame(int seed, int n = 0, int d = 1000)
    {
        var samples = new ushort[31 * 17 * 4];
        var random = new Random(seed);
        for (int i = 0; i < samples.Length; i++) samples[i] = (ushort)random.Next(65536);
        samples[0] = 65535;
        samples[1] = 32767;
        samples[2] = 32768;
        samples[3] = 0;
        return new ImageFrame16(samples, 31, 17, n, d);
    }

    [Theory]
    [InlineData(ImageFileFormat.Png, true)]
    [InlineData(ImageFileFormat.Apng, false)]
    [InlineData(ImageFileFormat.Tiff, true)]
    [InlineData(ImageFileFormat.Tiff, false)]
    public void Full_precision_and_tags_survive_round_trip(ImageFileFormat format, bool little)
    {
        var exif = Convert.FromHexString(little ? "49492A0008000000010012010300010000000100000000000000"
            : "4D4D002A00000008000101120003000000010001000000000000");
        var metadata = new ImageMetadata(exif, "<x:xmpmeta>á</x:xmpmeta>"u8, [1,2,3,4,5,6,7,8,9]);
        var doc = new ImageDocument16(format switch
        {
            ImageFileFormat.Png => [Frame(11)],
            ImageFileFormat.Tiff => [Frame(11), Frame(22)],
            _ => [Frame(11, 1, 24), Frame(22, 1, 12)]
        }, playCount: format == ImageFileFormat.Apng ? 0 : 1, metadata: metadata);
        var data = doc.Encode(format);
        Assert.Equal(format, ImageDocument.DetectFormat(data));
        var original = data.ToArray();
        var copy = ImageDocument16.Load(data);
        Assert.Equal(original, data);
        Assert.Equal((16, doc.FrameCount, doc.PlayCount), (copy.BitDepth, copy.FrameCount, copy.PlayCount));
        Assert.True(copy.Metadata.Exif.SequenceEqual(exif));
        Assert.True(copy.Metadata.Icc.SequenceEqual(metadata.Icc));
        Assert.True(copy.Metadata.Xmp.SequenceEqual(metadata.Xmp));
        var reduced = ImageDocument.Load(data);
        for (int i = 0; i < doc.FrameCount; i++)
        {
            Assert.True(doc[i].Pixels.SequenceEqual(copy[i].Pixels));
            Assert.Equal((doc[i].Numerator, doc[i].Denominator), (copy[i].Numerator, copy[i].Denominator));
            Assert.True(doc.ToRgba8()[i].Image.Pixels.SequenceEqual(reduced[i].Image.Pixels));
        }
        Assert.True(ImageDocument16.Load(doc.Encode(format, stripMetadata: true)).Metadata.IsEmpty);
        Assert.Throws<InvalidDataException>(() => ImageDocument16.Load(data, new() { MaxMetadataBytes = 2 }));
        Assert.Throws<InvalidDataException>(() => ImageDocument16.Load(data, new() { MaxInputBytes = data.Length - 1 }));
        Assert.Throws<InvalidDataException>(() => ImageDocument16.Load(data, new() { MaxPixels = doc.Width * doc.Height * doc.FrameCount - 1 }));
        if (doc.FrameCount > 1)
            Assert.Throws<InvalidDataException>(() => ImageDocument16.Load(data, new() { MaxFrames = 1 }));
    }

    [Fact]
    public void Png_preserves_colour_description_and_repeated_rows_across_deflate_runs()
    {
        var samples = new ushort[3 * 513 * 4];
        for (int i = 0; i < samples.Length; i++) samples[i] = (ushort)(i % 12);
        var doc = new ImageDocument16([new ImageFrame16(samples, 3, 513)], cicp: new(9,16,0,true));
        var file = doc.Encode(ImageFileFormat.Png);
        Assert.Equal(16, file[24]);
        var decoded = ImageDocument16.Load(file);
        Assert.True(decoded.IsHdr);
        Assert.Equal(doc.Cicp, decoded.Cicp);
        Assert.True(decoded[0].Pixels.SequenceEqual(samples));
        Assert.Throws<NotSupportedException>(() => doc.Encode(ImageFileFormat.Tiff));
        Assert.Null(ImageDocument16.Load(doc.Encode(ImageFileFormat.Tiff, stripMetadata: true)).Cicp);
        file[^13] ^= 1;
        Assert.Throws<InvalidDataException>(() => ImageDocument16.Load(file));
    }

    [Fact]
    public void Independent_png_streams_preserve_transparency_keys_alpha_and_adam7()
    {
        // Constructed from big-endian samples with Node zlib, independently of PngEncoder.
        static ushort[] Read(string data) => ImageDocument16.Load(Convert.FromBase64String(data))[0].Pixels.ToArray();
        Assert.Equal(new ushort[] { 32766,32766,32766,65535, 32767,32767,32767,0, 32768,32768,32768,65535 },
            Read("iVBORw0KGgoAAAANSUhEUgAAAAMAAAABEAAAAABuG5crAAAAAnRSTlN///M2R4wAAAAPSURBVHicY6j/V/+/gQEADfADfCKrJLcAAAAASUVORK5CYII="));
        Assert.Equal(new ushort[] { 43211,43211,43211,1, 65535,65535,65535,65534 },
            Read("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABEAQAAAAOu2tCAAAAEUlEQVR4nGNYcZqB8f////8AFNAFcGfk/PkAAAAASUVORK5CYII="));
        Assert.Equal(new ushort[] { 1,2,3,0, 1,2,4,65535 },
            Read("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABEAIAAAAr0DSeAAAABnRSTlMAAQACAAPJS6v1AAAAEUlEQVR4nGNgYGRgYmAGkywAAE4ADjjpnHEAAAAASUVORK5CYII="));
        var interlaced = Read("iVBORw0KGgoAAAANSUhEUgAAAAUAAAAFEAAAAAGPk5XsAAAAMklEQVR4nAXBhQGDAAADsOIyXAbn5nSSSNRxeaOMf4wmSxSq+Jnj9kSj1ekNsdrsDucHjvkNrdgu+XIAAAAASUVORK5CYII=");
        for (int i = 0; i < 25; i++)
        {
            ushort v = (ushort)(32768 + i);
            Assert.Equal(new ushort[] { v,v,v,65535 }, interlaced.AsSpan(i * 4, 4).ToArray());
        }
    }

    [Fact]
    public void Apng_skips_poster_and_applies_over_previous_and_background_in_order()
    {
        // White poster, then four independent zlib payloads using fdAT.
        var data = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABEAYAAACksqPJAAAACGFjVEwAAAAEAAAAAHzNZtAAAAALSURBVHicY/iPBgCHiQ/xwXBewwAAAB" +
            "pmY1RMAAAAAAAAAAIAAAABAAAAAAAAAAAAAQAAAAD0vjOvAAAAF2ZkQVQAAAABeJxj+P+fgYGBAUb+/w8AO9UH+dxfKnMAAAAaZmNUTAAA" +
            "AAIAAAABAAAAAQAAAAAAAAAAAAEAAAIB/080+wAAABVmZEFUAAAAA3icY2Bg+P+fgaGBAQAL/gJ/PTTMEwAAABpmY1RMAAAABAAAAAEAAA" +
            "ABAAAAAQAAAAAAAQAAAQCPIfoUAAAAFWZkQVQAAAAFeJxjYGBkYGJgZmABAAAnAAs9PpWMAAAAGmZjVEwAAAAGAAAAAQAAAAEAAAAAAAAA" +
            "AAABAAAAALoix3wAAAAVZmRBVAAAAAd4nGNgYGFgZmBiYAQAADsAC2gZ7DgAAAAASUVORK5CYII=");
        var doc = ImageDocument16.Load(data);
        Assert.Equal((4, 0, 1, 100), (doc.FrameCount, doc.PlayCount, doc[0].Numerator, doc[0].Denominator));
        Assert.Equal(new ushort[] { 65535,0,0,65535, 0,0,65535,65535 }, doc[0].Pixels.ToArray());
        Assert.Equal(new ushort[] { 32767,32768,0,65535, 0,0,65535,65535 }, doc[1].Pixels.ToArray());
        Assert.Equal(new ushort[] { 65535,0,0,65535, 1,2,3,4 }, doc[2].Pixels.ToArray());
        Assert.Equal(new ushort[] { 4,3,2,1, 0,0,0,0 }, doc[3].Pixels.ToArray());
    }

    [Fact]
    public void Tiff_planar_associated_alpha_uses_wide_intermediates_and_rejects_cycles()
    {
        var file = Convert.FromHexString("49492A00080000000B00" +
            "000104000100000002000000010104000100000001000000" +
            "020103000400000092000000030103000100000001000000" +
            "06010300010000000200000011010400040000009A000000" +
            "150103000100000004000000160104000100000001000000" +
            "1701040004000000AA0000001C0103000100000002000000" +
            "52010300010000000100000000000000" +
            "1000100010001000BA000000BE000000C2000000C6000000" +
            "04000000040000000400000004000000" +
            "FFFF01000100020000800300FFFF0000");
        var doc = ImageDocument16.Load(file);
        Assert.Equal(new ushort[] { 65535,1,32768,65535, 0,0,0,0 }, doc[0].Pixels.ToArray());
        WriteInt32LittleEndian(file.AsSpan(142), 8);
        Assert.Throws<InvalidDataException>(() => ImageDocument16.Load(file));
    }

    [Fact]
    public void Tiff_orientation_is_applied_once_without_reducing_samples()
    {
        var exif = Convert.FromHexString("49492A0008000000010012010300010000000100000000000000");
        var doc = new ImageDocument16([Frame(37)], metadata: new(exif));
        var data = doc.Encode(ImageFileFormat.Tiff);
        int directory = ReadInt32LittleEndian(data.AsSpan(4));
        int count = ReadUInt16LittleEndian(data.AsSpan(directory));
        for (int i = 0; i < count; i++)
        {
            int p = directory + 2 + i * 12;
            if (ReadUInt16LittleEndian(data.AsSpan(p)) == 274) WriteUInt16LittleEndian(data.AsSpan(p + 8), 6);
        }
        var upright = ImageDocument16.Load(data);
        Assert.Equal((17, 31, 1), (upright.Width, upright.Height, upright.Metadata.Orientation));
        Assert.True(doc.Rotate(90)[0].Pixels.SequenceEqual(upright[0].Pixels));
        Assert.True(upright[0].Pixels.SequenceEqual(ImageDocument16.Load(upright.Encode(ImageFileFormat.Tiff))[0].Pixels));
    }

    [Fact]
    public void Animation_conversion_never_silently_drops_frames_or_timing()
    {
        var doc = new ImageDocument16([Frame(1, 5000, 120000), Frame(2)]);
        Assert.Throws<NotSupportedException>(() => doc.Encode(ImageFileFormat.Png));
        Assert.Throws<NotSupportedException>(() => doc.Encode(ImageFileFormat.Tiff));
        var copy = ImageDocument16.Load(doc.Encode(ImageFileFormat.Apng));
        Assert.Equal((1, 24), (copy[0].Numerator, copy[0].Denominator));
        Assert.Throws<NotSupportedException>(() => new ImageDocument16([Frame(1, 1, 65536)]).Encode(ImageFileFormat.Apng));
        Assert.Throws<NotSupportedException>(() => doc.Encode(ImageFileFormat.Jpeg));
        Assert.Throws<NotSupportedException>(() => ImageDocument16.Load([1, 2, 3]));
    }
}
