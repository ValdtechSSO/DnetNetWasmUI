using System.IO.Compression;
using Dnet.Image;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImagePhotographyTests
{
    private static readonly RgbaImage First = new([1,2,3,4, 10,20,30,255], 2, 1);
    private static readonly RgbaImage Second = new([50,51,52,53, 201,202,203,204], 2, 1);

    [Fact]
    public void Tiff_keeps_independent_pages_and_rejects_lost_timing()
    {
        var pages = new ImageDocument([new ImageFrame(First), new ImageFrame(Second)]);
        var encoded = pages.Encode(ImageFileFormat.Tiff);
        var original = encoded.ToArray();
        var result = ImageDocument.Load(encoded);
        Assert.Equal(2, result.FrameCount);
        Assert.Equal(original, encoded);
        Assert.True(result[0].Image.Pixels.SequenceEqual(First.Pixels));
        Channels.Invert(result[0].Image);
        Assert.True(result[1].Image.Pixels.SequenceEqual(Second.Pixels));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(encoded, new ImageDecodeLimits { MaxFrames = 1 }));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(encoded, new ImageDecodeLimits { MaxPixels = 3 }));
        Assert.Throws<NotSupportedException>(() => new ImageDocument([new ImageFrame(First, 10)]).Encode(ImageFileFormat.Tiff));
        Assert.Throws<NotSupportedException>(() => new ImageDocument([new ImageFrame(First)], 0).Encode(ImageFileFormat.Tiff));
        Assert.Throws<NotSupportedException>(() => pages.Encode(ImageFileFormat.Psd));
        int start = ReadInt32LittleEndian(encoded.AsSpan(4));
        int link = start + 2 + 12 * ReadUInt16LittleEndian(encoded.AsSpan(start));
        WriteInt32LittleEndian(encoded.AsSpan(link), start);
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(encoded));
    }

    [Fact]
    public void Exif_camera_fields_and_nested_offsets_survive_container_changes()
    {
        // IFD0 at 8, EXIF subdirectory at 74, camera make at 104, capture time at 110.
        byte[] tags = [
            .. Convert.FromHexString("49492A00080000000500" +
                "0F0102000600000068000000" + "100102000300000052350000" +
                "3B0102000400000041646100" + "988202000300000043430000" +
                "69870400010000004A000000" + "00000000" +
                "020003900200140000006E000000" + "34A402000400000035306D00" + "00000000"),
            .. "Canon\0"u8, .. "2026:12:12 11:22:33\0"u8];
        var doc = new ImageDocument(First, new ImageMetadata(tags, "<x/>"u8, [1,2,3]));
        foreach (var format in new[] { ImageFileFormat.Tiff, ImageFileFormat.Psd, ImageFileFormat.Png, ImageFileFormat.Jpeg })
        {
            doc = ImageDocument.Load(doc.Encode(format));
            Assert.Equal("Canon", doc.Metadata.CameraMake);
            Assert.Equal("R5", doc.Metadata.CameraModel);
            Assert.Equal("Ada", doc.Metadata.Artist);
            Assert.Equal("CC", doc.Metadata.Copyright);
            Assert.Equal("2026:12:12 11:22:33", doc.Metadata.DateTimeOriginal);
            Assert.Equal("50m", doc.Metadata.LensModel);
            Assert.True(doc.Metadata.Xmp.SequenceEqual("<x/>"u8));
            Assert.Equal(new byte[] { 1,2,3 }, doc.Metadata.Icc.ToArray());
        }
        WriteInt32LittleEndian(tags.AsSpan(66), int.MaxValue);
        Assert.Null(new ImageMetadata(tags).LensModel);
        Assert.Throws<InvalidDataException>(() => new ImageDocument(First, new ImageMetadata(tags)).Encode(ImageFileFormat.Tiff));
    }

    // Test fixtures are assembled independently of the production TIFF writer.
    private static byte[] Gray(int w, int h, int depth, int compression, byte[] payload, bool tiled = false, int predictor = 1)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write("II*\0"u8);
        writer.Write(8);
        int fields = tiled ? 10 : 9;
        writer.Write((ushort)fields);
        void Entry(ushort id, int value)
        {
            writer.Write(id);
            writer.Write((ushort)4);
            writer.Write(1);
            writer.Write(value);
        }
        Entry(256, w);
        Entry(257, h);
        Entry(258, depth);
        Entry(259, compression);
        Entry(262, 1);
        int data = 14 + fields * 12;
        if (tiled)
        {
            Entry(317, predictor);
            Entry(322, 16);
            Entry(323, 16);
            Entry(324, data);
            Entry(325, payload.Length);
        }
        else
        {
            Entry(273, data);
            Entry(278, h);
            Entry(279, payload.Length);
            Entry(317, predictor);
        }
        writer.Write(0);
        writer.Write(payload);
        return buffer.ToArray();
    }

    private static byte[] Zlib(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal, true)) z.Write(raw);
        return output.ToArray();
    }

    [Fact]
    public void Tiff_decodes_predictors_packed_samples_tiles_and_compression()
    {
        static void Check(byte[] file, params byte[] expected)
        {
            var image = ImageDocument.Load(file)[0].Image;
            Assert.Equal(expected.Length * 4, image.Pixels.Length);
            for (int i = 0; i < expected.Length; i++)
            {
                byte c = expected[i];
                Assert.Equal(new byte[] { c,c,c,255 }, image.Pixels.Slice(i * 4, 4).ToArray());
            }
        }
        Check(Gray(3, 1, 2, 1, [0x1c]), 0,85,255);
        Check(Gray(2, 1, 16, 1, [0x80,0x80,0xff,0xff]), 128,255);
        Check(Gray(3, 1, 8, 32773, [0xfe, 13]), 13,13,13);
        Check(Gray(2, 2, 8, 8, Zlib([254,4,7,9]), predictor: 2), 254,2,7,16);
        // Predictor wrap and an edge tile must preserve every low bit in the wide path.
        var wide = Dnet.Image.ModernFormats.ImageDocument16.Load(Gray(3, 1, 16, 8, Zlib([254,255, 4,0, 1,128]), predictor: 2));
        Assert.Equal(new ushort[] { 65534,65534,65534,65535, 2,2,2,65535, 32771,32771,32771,65535 }, wide[0].Pixels.ToArray());
        var tile16 = new byte[512];
        tile16[0] = 1;
        tile16[33] = 128;
        var edge = Dnet.Image.ModernFormats.ImageDocument16.Load(Gray(1, 2, 16, 32946, Zlib(tile16), true));
        Assert.Equal(new ushort[] { 1,1,1,65535, 32768,32768,32768,65535 }, edge[0].Pixels.ToArray());
        // MSB-first codes 256 (clear), 65, 258 (AA), 257 (stop).
        Check(Gray(3, 1, 8, 5, [0x80,0x10,0x60,0x50,0x10]), 65,65,65);
        var tile = new byte[256];
        tile[0] = 15;
        tile[16] = 42;
        Check(Gray(1, 2, 8, 32946, Zlib(tile), true), 15,42);
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(Gray(1, 1, 8, 32773, [0xfe,13])));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(Gray(2, 1, 8, 5, [0x80,0xff,0xff])));
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(Gray(2, 1, 8, 8, Zlib([1,2,3]))));
    }

    [Fact]
    public void Tiff_reads_planar_rgb_with_associated_alpha()
    {
        // The four planes contain two pixels each. The IFD ends at offset 146.
        byte[] file = Convert.FromHexString("49492A00080000000B00" +
            "000104000100000002000000" + "010104000100000001000000" +
            "020103000400000092000000" + "030103000100000001000000" +
            "060103000100000002000000" + "11010400040000009A000000" +
            "150103000100000004000000" + "160104000100000001000000" +
            "1701040004000000AA000000" + "1C0103000100000002000000" +
            "520103000100000001000000" + "00000000" +
            "0800080008000800" + "BA000000BC000000BE000000C0000000" +
            "02000000020000000200000002000000" + "4000200010008000");
        var image = ImageDocument.Load(file)[0].Image;
        Assert.Equal(new byte[] { 128,64,32,128, 0,0,0,0 }, image.Pixels.ToArray());
    }

    [Fact]
    public void Tiff_reads_indexed_colour_and_validates_the_palette()
    {
        var file = Gray(2, 1, 1, 1, [0x40,0, 255,255,0,0, 0,0,255,255, 0,0,0,0]);
        WriteInt32LittleEndian(file.AsSpan(10 + 4 * 12 + 8), 3); // indexed
        WriteInt32LittleEndian(file.AsSpan(10 + 7 * 12 + 8), 1); // strip length
        var palette = file.AsSpan(10 + 8 * 12);
        WriteUInt16LittleEndian(palette, 320);
        WriteUInt16LittleEndian(palette[2..], 3);
        WriteInt32LittleEndian(palette[4..], 6);
        WriteInt32LittleEndian(palette[8..], 124);
        Assert.Equal(new byte[] { 255,0,0,255, 0,255,0,255 }, ImageDocument.Load(file)[0].Image.Pixels.ToArray());
        WriteInt32LittleEndian(palette[4..], 5);
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(file));
    }

    [Fact]
    public void Psd_reads_16_bit_grayscale_and_alpha_with_prediction()
    {
        byte[] header = Convert.FromHexString("38425053000100000000000000020000000100000002001000010000000000000000000000000003");
        byte[] input = [.. header, .. Zlib([128,128, 127,127, 255,255, 0,1])];
        var image = ImageDocument.Load(input)[0].Image;
        Assert.Equal(new byte[] { 128,128,128,255, 255,255,255,0 }, image.Pixels.ToArray());
    }

    [Fact]
    public void Psd_reads_per_channel_row_lengths_and_zip_prediction()
    {
        byte[] header = Convert.FromHexString("3842505300010000000000000003000000010000000200080003000000000000000000000000");
        byte[] rle = [.. header, 0,1, 0,3,0,2,0,3, 1,10,20, 255,30, 1,40,50];
        byte[] zip = [.. header, 0,3, .. Zlib([10,10,30,0,40,10])];
        foreach (var input in new[] { rle, zip })
        {
            var result = ImageDocument.Load(input);
            Assert.Equal(new byte[] { 10,30,40,255,20,30,50,255 }, result[0].Image.Pixels.ToArray());
        }
        rle[41] = 255;
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(rle));
        zip[^1] ^= 0x10;
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(zip));
    }

    [Theory]
    [InlineData(ImageFileFormat.Tiff)]
    [InlineData(ImageFileFormat.Psd)]
    public void Truncated_containers_are_rejected(ImageFileFormat format)
    {
        var input = new ImageDocument(First).Encode(format);
        for (int size = 4; size < input.Length; size++)
            Assert.Throws<InvalidDataException>(() => ImageDocument.Load(input.AsSpan(0, size)));
    }
}
