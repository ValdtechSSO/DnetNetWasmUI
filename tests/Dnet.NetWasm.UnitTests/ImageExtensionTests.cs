using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.Drawing;
using Dnet.Image.ModernFormats;
using Dnet.Image.Typography;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageExtensionTests
{
    [Fact]
    public void Canvas_clips_and_blends_straight_alpha_without_aliasing()
    {
        var original = new RgbaImage([255,0,0,128, 1,2,3,4], 2, 1);
        var canvas = new DrawingCanvas(original);
        canvas.FillRectangle(-1, 0, 2, 1, new Rgba(0,0,255,128));
        var first = canvas.Snapshot();
        canvas.DrawImage(original, 1, 0);
        canvas.FillRectangle(int.MaxValue, 0, 10, 1, new Rgba(0,0,0,255));
        Assert.Equal(new byte[] {85,0,170,192, 1,2,3,4}, first.Pixels.ToArray());
        Assert.Equal(new byte[] {255,0,0,128, 1,2,3,4}, original.Pixels.ToArray());
        Assert.Equal(130, canvas.Snapshot().Pixels[7]);
    }

    [Fact]
    public void Canvas_antialiases_and_clips_round_shapes()
    {
        var canvas = new DrawingCanvas(5, 5);
        var white = new Rgba(255,255,255,255);
        canvas.FillCircle(2.5, 2.5, 1, white);
        var image = canvas.Snapshot();
        Assert.Equal(255, image.Pixels[12 * 4 + 3]);
        Assert.Equal(128, image.Pixels[13 * 4 + 3]);
        Assert.Equal(0, image.Pixels[3]);
        canvas.DrawLine(-10, 0.5, 20, 0.5, 1, white);
        Assert.All(canvas.Snapshot().Pixels[..20].ToArray(), value => Assert.Equal(255, value));
        Assert.Throws<ArgumentException>(() => canvas.FillCircle(double.NaN, 0, 1, white));
        Assert.Throws<ArgumentOutOfRangeException>(() => canvas.DrawLine(0, 0, 4, 4, 0, white));
    }

    [Theory]
    [InlineData(TextAlignment.Left)]
    [InlineData(TextAlignment.Center)]
    [InlineData(TextAlignment.Right)]
    public void Paragraph_preserves_line_breaks_colour_and_alignment(TextAlignment alignment)
    {
        var caption = Paragraph.Render("Á\r\n\nΩ", 100, 24, new Rgba(5,100,240,128), alignment, 3);
        Assert.Equal(96, caption.Height);
        Assert.All(caption.Pixels.Slice(30 * 400, 36 * 400).ToArray(), b => Assert.Equal(0, b));
        foreach (var top in new[] {0, 66})
        {
            int left = 100, right = -1;
            for (int p = top * 400; p < (top + 30) * 400; p += 4)
            {
                if (caption.Pixels[p + 3] == 0) continue;
                Assert.Equal(new byte[] {5,100,240}, caption.Pixels.Slice(p, 3).ToArray());
                Assert.InRange(caption.Pixels[p + 3], (byte)1, (byte)128);
                left = Math.Min(left, p / 4 % 100);
                right = Math.Max(right, p / 4 % 100);
            }
            Assert.True(left <= right);
            if (alignment == TextAlignment.Left) Assert.Equal(0, left);
            if (alignment == TextAlignment.Right) Assert.Equal(99, right);
            if (alignment == TextAlignment.Center) Assert.InRange(99 - right - left, 0, 1);
        }
    }

    [Fact]
    public void P3_conversion_preserves_alpha_and_neutrals_and_clips_out_of_gamut_values()
    {
        byte[] primaries = [255,0,0,0, 0,255,0,127, 0,0,255,255, 91,91,91,63];
        var image = new RgbaImage(primaries, 4, 1);
        var result = RgbConversion.SrgbToDisplayP3(image);
        Assert.Equal(new byte[] {234,51,35,0, 117,251,76,127, 0,0,245,255, 91,91,91,63}, result.Pixels.ToArray());
        Assert.Equal(primaries, RgbConversion.DisplayP3ToSrgb(image).Pixels.ToArray());
        Channels.Invert(result);
        Assert.Equal(primaries, image.Pixels.ToArray());
    }

    [Fact]
    public void Format_detection_uses_major_and_compatible_brands_and_skips_minor_version()
    {
        Assert.Equal(ModernFormat.Avif, ModernImage.Detect("\0\0\0\u0014ftypmif1\0\0\0\0avif"u8));
        Assert.Equal(ModernFormat.Heic, ModernImage.Detect("\0\0\0\u0010ftypheic\0\0\0\0"u8));
        Assert.Equal(ModernFormat.Unknown, ModernImage.Detect("\0\0\0\u0010ftypmif1heic"u8));
        Assert.Equal(ModernFormat.Unknown, ModernImage.Detect("\0\0\0\u0014ftypavif"u8));
        Assert.Equal(ModernFormat.Unknown, ModernImage.Detect([0,0,0,1,102,116,121,112,255,255,255,255,255,255,255,255]));
    }

    [Fact]
    public void Jpeg_xl_preserves_opaque_bytes_and_obeys_limits()
    {
        // Synthetic payloads test framing only.
        byte[] raw = [255,10,42,99,120];
        var tags = new ImageMetadata("II*\0\u0008\0\0\0\0\0\0\0\0\0"u8, "<x/>"u8);
        var file = JpegXlContainer.Pack(raw, tags);
        Assert.Equal(ModernFormat.JpegXl, ModernImage.Detect(file));
        Assert.Equal(ModernFormat.JpegXl, ModernImage.Detect(raw));
        var decoded = JpegXlContainer.Unpack(file, out var metadata);
        Assert.Equal(raw, decoded);
        Assert.True(metadata.Exif.SequenceEqual(tags.Exif));
        Assert.True(metadata.Xmp.SequenceEqual(tags.Xmp));
        Assert.Throws<InvalidDataException>(() => JpegXlContainer.Unpack(file, out _, new ImageDecodeLimits {MaxMetadataBytes = 17}));
        Assert.Throws<InvalidDataException>(() => JpegXlContainer.Unpack(file, out _, new ImageDecodeLimits {MaxInputBytes = 32}));
        Assert.Throws<NotSupportedException>(() => JpegXlContainer.Pack(raw, new ImageMetadata(icc: [1])));
        for (int i = 0; i < file.Length; i++)
            Assert.Throws<InvalidDataException>(() => JpegXlContainer.Unpack(file.AsSpan(0, i), out _));
    }

    [Fact]
    public void Partial_codestream_boxes_must_be_contiguous_numbered_and_complete()
    {
        byte[] file = [.. Convert.FromHexString("0000000C4A584C200D0A870A00000014667479706A786C20000000006A786C20"),
            .. Convert.FromHexString("0000000E6A786C7000000000FF0A0000000E6A786C7080000001AABB")];
        Assert.Equal(new byte[] {255,10,170,187}, JpegXlContainer.Unpack(file, out _));
        file[^3] = 2;
        Assert.Throws<InvalidDataException>(() => JpegXlContainer.Unpack(file, out _));
        file[^3] = 1;
        file[^6] = 0;
        Assert.Throws<InvalidDataException>(() => JpegXlContainer.Unpack(file, out _));
    }
}
