using static System.Buffers.Binary.BinaryPrimitives;
using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.Drawing;
using Dnet.Image.ModernFormats;
using Dnet.Image.Typography;
using ImagePrecision;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImagePrecisionTests
{
    [Theory]
    [InlineData(16)]
    [InlineData(18)]
    public void Hdr_recovers_full_precision_and_preserves_playback(byte transfer)
    {
        ushort[] samples = [0, 0, 0, 1, 65535, 65535, 65535, 65535, 197, 20011, 56789, 0];
        var frame = new ImageFrame16(samples, 3, 1, 7, 24);
        var doc = new ImageDocument16([frame, frame], playCount: 3, cicp: new(9, transfer, 0, true));
        var linear = ImageDocumentFloat.FromHdr(doc);
        Assert.Equal(transfer == 16 ? 10000 : 1000, linear[0].Pixels[4], .01);
        var restored = linear.Adjust(3).Adjust(-3).ToHdr16(transfer);
        Assert.Equal(2, restored.FrameCount);
        Assert.Equal(3, restored.PlayCount);
        Assert.Equal(7, restored[1].Numerator);
        Assert.Equal(24, restored[1].Denominator);
        Assert.Equal(samples, restored[1].Pixels.ToArray());
        var mapped = linear.ToneMapToSrgb16();
        Assert.False(mapped.IsHdr);
        Assert.Equal((byte)13, mapped.Cicp!.TransferCharacteristics);
        var expected = doc.ToneMapToSrgb()[0].Image.Pixels;
        var actual = mapped.ToRgba8()[0].Image.Pixels;
        for (int i = 0; i < expected.Length; i++) Assert.InRange(Math.Abs(expected[i] - actual[i]), 0, 1);
    }

    [Fact]
    public void Float_edits_are_unclipped_and_each_curve_matches_its_reference_white()
    {
        float[] data = [203, 203, 203, .5f, -1, 17000, 0, 0];
        var frame = new ImageFrameFloat(data, 2, 1);
        data[0] = 0;
        var linear = new ImageDocumentFloat([frame], 1);
        var edit = linear.Adjust(1, .5, 2, 1);
        Assert.Equal(new float[] { 203, 812, 406, .5f, -1, 68000, 0, 0 }, edit[0].Pixels.ToArray());
        foreach (var (mapper, expected) in new[] { (ToneMapper.Reinhard, .5), (ToneMapper.AcesFit, 2.54 / 3.16),
            (ToneMapper.Hable, .30430056) })
        {
            var result = linear.ToneMapToSrgb16(mapper)[0].Pixels;
            Assert.InRange(Math.Abs(result[0] - 65535 * (1.055 * Math.Pow(expected, 1 / 2.4) - .055)), 0, 2);
            Assert.Equal(32768, result[3]);
            Assert.Equal(0, result[7]);
        }
        Assert.Throws<ArgumentException>(() => new ImageFrameFloat([float.NaN, 0, 0, 1], 1, 1));
        Assert.Throws<ArgumentException>(() => new ImageFrameFloat([0, 0, 0, 2], 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => linear.ToHdr16(13));
        Assert.Throws<ArgumentOutOfRangeException>(() => linear.ToneMapToSrgb16((ToneMapper)7));
    }

    [Fact]
    public void Canvas_preserves_low_bits_through_gradients_clips_and_overlapping_blits()
    {
        var canvas = DrawingCanvas.Create16(3, 1);
        canvas.FillRectangle(0, 0, 3, 1, DrawingBrush.Linear16(.5, 0, 2.5, 0,
            new(0, new(1, 3, 5)), new(1, new(65533, 11, 17))));
        ushort[] expected = [1, 3, 5, 65535, 32767, 7, 11, 65535, 65533, 11, 17, 65535];
        Assert.Equal(expected, canvas.Snapshot16());
        canvas.DrawImage16(canvas.Pixels16, 3, 1, 1, 0);
        Assert.Equal(expected[..8], canvas.Pixels16[4..].ToArray());
        var layer = DrawingCanvas.Create16(3, 1);
        layer.ClipMask16([1, 33333, 65535]);
        layer.FillRectangle(0, 0, 3, 1, new Rgba64(65535, 0, 333));
        Assert.Equal(1, layer.Pixels16[3]);
        Assert.Equal(33333, layer.Pixels16[7]);
        canvas.DrawLayer(layer);
        Assert.Equal(2, canvas.Pixels16[0]);
        Assert.Equal(333, canvas.Pixels16[10]);
        Assert.Equal(32767, expected[4]);
        Assert.Throws<ArgumentException>(() => layer.ClipMask16([0]));
    }

    [Fact]
    public void High_precision_shadow_and_pattern_preserve_fractional_opacity()
    {
        var stamp = DrawingCanvas.Create16(1, 1, [9, 17, 26, 33333]);
        var brush = DrawingBrush.Pattern16(stamp);
        var canvas = DrawingCanvas.Create16(3, 3);
        canvas.DrawShadow16(stamp, 1, 1, 1, new(777, 888, 999));
        Assert.Equal(3704, canvas.Pixels16[3]);
        Assert.Equal(777, canvas.Pixels16[16]);
        stamp.Pixels16.Clear();
        var tile = DrawingCanvas.Create16(1, 1);
        tile.FillRectangle(0, 0, 1, 1, brush);
        Assert.Equal(new ushort[] { 9, 17, 26, 33333 }, tile.Snapshot16());
        tile.DrawImage16([333, 222, 111, 65535], 1, 1, 0, 0, mask: [0]);
        Assert.Equal(9, tile.Pixels16[0]);
    }

    [Fact]
    public void Text_composites_16_bit_glyph_coverage_and_clips_to_surface()
    {
        var ink = new Rgba64(41, 4101, 65534, 54117);
        var style = new TextStyle(32, default) { Colour16 = ink, Underline = true };
        var layout = Paragraph.Layout("ÁV", 80, style);
        var pixels = layout.Render16();
        Assert.Contains(ink.Alpha, pixels);
        var coverage = Paragraph.Layout("ÁV", 80, style with { Colour16 = ink with { Alpha = 65535 } }).Render16();
        Assert.Contains(Enumerable.Range(0, coverage.Length / 4), i => coverage[i * 4 + 3] % 257 != 0);
        var canvas = DrawingCanvas.Create16(50, layout.Height);
        layout.Draw16(canvas.Pixels16, 50, layout.Height, -4);
        for (int i = 0; i < layout.Height; i++)
            Assert.Equal(pixels.AsSpan((80 * i + 4) * 4, 200).ToArray(), canvas.Pixels16.Slice(i * 200, 200).ToArray());
        Assert.Contains((ushort)4101, canvas.Snapshot16());
    }

    [Fact]
    public void Gpos_kerning_is_optional_for_loaded_roboto()
    {
        var font = FontFace.Load(File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "src/Dnet.Image/Roboto-Regular.ttf")));
        var plain = new TextStyle(56, default) { Font = font };
        float Width(TextStyle style) => Paragraph.Layout("AVATAR To", 800, style).Lines[0].Width;
        var positioned = plain with { OpenTypeKerning = true };
        Assert.True(Width(positioned) < Width(plain));
        Assert.Equal(Width(plain), Width(positioned with { Kerning = false }));
    }

    [Fact]
    public void Matrix_intents_and_document_adapter_preserve_alpha_and_validate_tags()
    {
        var input = IccProfile.DisplayP3;
        var output = IccProfile.Srgb;
        var relative = new IccTransform(input.Bytes, output.Bytes);
        var perceptual = new IccTransform(input.Bytes, output.Bytes, IccIntent.Perceptual);
        ushort[] pixels = [0, 65535, 30000, 17, 1031, 11, 65535, 0];
        var reference = new RgbTransform16(input, output).Apply(pixels);
        Assert.Equal(reference, relative.Apply16(pixels, true));
        var doc = new ImageDocument16([new ImageFrame16(pixels, 2, 1)], metadata: new(icc: input.Bytes));
        var transformed = doc.ConvertIcc(perceptual);
        Assert.NotEqual(reference, transformed[0].Pixels.ToArray());
        Assert.Equal(17, transformed[0].Pixels[3]);
        Assert.True(transformed.Metadata.Icc.SequenceEqual(output.Bytes));
        Assert.Throws<ArgumentException>(() => transformed.ConvertIcc(perceptual));
    }

    [Fact]
    public void Grayscale_and_black_compensation_have_known_endpoints()
    {
        var gray = LabProfiles.Gray();
        var rgb = IccProfile.LinearSrgb;
        var forward = new IccTransform(gray, rgb.Bytes);
        var inverse = new IccTransform(rgb.Bytes, gray);
        ushort[] values = [0, 3, 28735, 55555, 65535, 123];
        Assert.Equal(values, inverse.Apply16(forward.Apply16(values, true), true));
        var raised = new IccTransform(gray, LabProfiles.Gray(.25), blackPointCompensation: true);
        Assert.Equal(new ushort[] { 16384, 40960, 65535 }, raised.Apply16([0, 32768, 65535]));
        Assert.Throws<NotSupportedException>(() => raised.ApplyInPlace([1, 2, 3, 4]));
    }

    [Fact]
    public void Cmyk_interpolates_all_four_axes_and_selects_the_requested_table()
    {
        var table = LabProfiles.InkTable();
        var black = LabProfiles.InkTable();
        black.AsSpan(68, 96).Clear();
        var profile = LabProfiles.Profile(0x434D594B, (0x41324230, black), (0x41324231, table));
        var convert = new IccTransform(profile, IccProfile.LinearSrgb.Bytes);
        Array.Clear(profile);
        var actual = convert.Apply16([1234, 30001, 56789, 10020, 7], true);
        int[] inks = [1234, 30001, 56789];
        for (int c = 0; c < 3; c++)
            Assert.InRange(Math.Abs(actual[c] - (65535 - inks[c]) * (1 - 10020 / 65535d)), 0, 4);
        Assert.Equal(7, actual[3]);
        var bytes = convert.Apply8(new byte[4 * 129]);
        Assert.Equal(3 * 129, bytes.Length);
        Assert.All(bytes, value => Assert.Equal(255, value));
        Assert.Throws<ArgumentException>(() => convert.Apply16([1, 2]));
        var fallback = new IccTransform(LabProfiles.Profile(0x434D594B, (0x41324230, black), (0x41324231, table)),
            IccProfile.LinearSrgb.Bytes, IccIntent.Perceptual);
        Assert.Equal(new byte[3], fallback.Apply8([0, 0, 0, 0]));
        table[10] = 255;
        Assert.Throws<InvalidDataException>(() => new IccTransform(LabProfiles.Profile(0x434D594B, (0x41324230, table)), IccProfile.Srgb.Bytes));
    }

    [Theory]
    [InlineData("cmyk.jpg")]
    [InlineData("ycck.jpg")]
    [InlineData("gray-progressive.jpg")]
    public void Jpeg_uses_original_device_samples_and_embedded_profile_before_fallback(string name)
    {
        var jpeg = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(), "tools/e2e/image-extensions/fixtures/compat", name));
        var profile = name.StartsWith("gray", StringComparison.Ordinal) ? LabProfiles.Gray() : LabProfiles.Cmyk();
        byte[] tagged = new byte[jpeg.Length + 18 + profile.Length];
        jpeg.AsSpan(0, 2).CopyTo(tagged);
        tagged[2] = 255;
        tagged[3] = 226;
        WriteUInt16BigEndian(tagged.AsSpan(4), (ushort)(profile.Length + 16));
        "ICC_PROFILE\0"u8.CopyTo(tagged.AsSpan(6));
        tagged[18] = tagged[19] = 1;
        profile.CopyTo(tagged.AsSpan(20));
        jpeg.AsSpan(2).CopyTo(tagged.AsSpan(20 + profile.Length));
        var reference = ImageDocument.Load(jpeg)[0].Image.Pixels;
        var output = ColorExport.DecodeJpeg(tagged, IccProfile.LinearSrgb, IccProfile.DisplayP3.Bytes);
        Assert.True(output.Metadata.Icc.SequenceEqual(IccProfile.LinearSrgb.Bytes));
        var fallback = ColorExport.DecodeJpeg(jpeg, IccProfile.LinearSrgb, profile);
        Assert.True(fallback[0].Image.Pixels.SequenceEqual(output[0].Image.Pixels));
        for (int i = 0; i < reference.Length; i++)
            Assert.InRange(Math.Abs(output[0].Image.Pixels[i] - reference[i]), 0, i % 4 == 3 ? 0 : 1);
        Assert.Throws<InvalidDataException>(() => ColorExport.DecodeJpeg(jpeg, IccProfile.LinearSrgb, IccProfile.Srgb.Bytes));
        Assert.Throws<InvalidDataException>(() => ColorExport.DecodeJpeg(tagged, IccProfile.Srgb, limits: new() { MaxPixels = 1 }));
    }

    [Fact]
    public void Lut8_lab_uses_neutral_128_and_supports_output_inks()
    {
        var table = new byte[48 + 256 * 7 + 8 * 4];
        "mft1"u8.CopyTo(table);
        table[8] = 3;
        table[9] = 4;
        table[10] = 2;
        for (int i = 0; i < 256 * 3; i++) table[48 + i] = (byte)i;
        for (int i = 0; i < 256 * 4; i++) table[848 + i] = (byte)i;
        for (int i = 0; i < 8; i++)
        {
            int p = 816 + 4 * i;
            table[p] = (byte)((i >> 2) * 255);
            table[p + 1] = (byte)(((i >> 1) & 1) * 255);
            table[p + 2] = (byte)((i & 1) * 255);
        }
        var cmyk = LabProfiles.Profile(0x434D594B, (0x42324130, table));
        "Lab "u8.CopyTo(cmyk.AsSpan(20));
        var output = new IccTransform(LabProfiles.Gray(), cmyk);
        Assert.Equal(new byte[] { 0, 128, 128, 0, 4, 255, 128, 128, 0, 7 }, output.Apply8([0, 4, 255, 7], true));
    }

    [Fact]
    public void V4_forward_and_reverse_clut_round_trip_and_reject_bad_offsets()
    {
        var tag = new byte[32 + 36 + 20 + 48 + 36];
        "mAB "u8.CopyTo(tag);
        tag[8] = tag[9] = 3;
        tag[15] = 32;
        tag[27] = 68;
        tag[31] = 136;
        tag[68] = tag[69] = tag[70] = tag[84] = 2;
        for (int i = 0; i < 3; i++)
        {
            "curv"u8.CopyTo(tag.AsSpan(32 + i * 12));
            "curv"u8.CopyTo(tag.AsSpan(136 + i * 12));
        }
        for (int i = 0; i < 8; i++)
        for (int j = 0; j < 3; j++)
            WriteUInt16BigEndian(tag.AsSpan(88 + i * 6 + j * 2), (ushort)(((i >> (2 - j)) & 1) * 65535));
        var input = LabProfiles.Profile(0x52474220, (0x41324230, tag));
        "mBA "u8.CopyTo(tag);
        var output = LabProfiles.Profile(0x52474220, (0x42324130, tag));
        var convert = new IccTransform(input, output);
        ushort[] values = [31, 2059, 65535, 4, 29, 24781];
        Assert.Equal(values, convert.Apply16(values));
        WriteInt32BigEndian(tag.AsSpan(24), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => new IccTransform(input, LabProfiles.Profile(0x52474220, (0x42324130, tag))));
    }
}
