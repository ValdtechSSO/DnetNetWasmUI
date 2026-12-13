using static System.Buffers.Binary.BinaryPrimitives;
using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.ModernFormats;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageColorManagementTests
{
    private static readonly IccProfile[] Profiles =
        [IccProfile.Srgb, IccProfile.DisplayP3, IccProfile.LinearSrgb, IccProfile.A98Rgb, IccProfile.Rec2020];

    private static RgbaImage Raster() => new([255,0,0,0, 0,255,0,99, 0,0,255,255, 75,75,75,122], 2, 2);

    [Fact]
    public void Built_in_profiles_round_trip_with_independent_bytes_and_standard_ids()
    {
        foreach (var profile in Profiles)
        {
            byte[] copy = profile.Bytes.ToArray();
            Assert.Equal(copy.Length, ReadInt32BigEndian(copy));
            Assert.Equal(0, copy.Length % 4);
            Assert.True(copy.AsSpan().IndexOf(System.Text.Encoding.BigEndianUnicode.GetBytes("Dnet.Image")) >= 0);
            var parsed = IccProfile.Load(copy);
            Assert.Equal(4, parsed.MajorVersion);
            Assert.NotEmpty(parsed.Description);
            Assert.Equal(profile.Description, parsed.Description);
            // ICC.1 section 7.2.18 sets flags, intent and ID to zero for the profile ID.
            copy.AsSpan(44, 4).Clear();
            copy.AsSpan(64, 4).Clear();
            copy.AsSpan(84, 16).Clear();
            Assert.Equal(profile.Bytes.Slice(84, 16).ToArray(), System.Security.Cryptography.MD5.HashData(copy));
            Array.Clear(copy);
            Assert.True(profile.Bytes.SequenceEqual(parsed.Bytes));
            var image = Raster();
            var result = new RgbTransform(parsed, profile).Apply(image);
            Assert.Equal(image.Pixels.ToArray(), result.Pixels.ToArray());
            Channels.Invert(result);
            Assert.Equal(255, image.Pixels[0]);
        }
    }

    [Fact]
    public void Conversion_preserves_alpha_and_transparent_colour_and_clips_out_of_gamut()
    {
        var image = Raster();
        var transform = new RgbTransform(IccProfile.Srgb, IccProfile.DisplayP3);
        var result = transform.Apply(image);
        Assert.Equal(new byte[] {234,51,35,0, 117,251,76,99, 0,0,245,255, 75,75,75,122}, result.Pixels.ToArray());
        var bytes = image.Pixels.ToArray();
        transform.ApplyInPlace(bytes);
        Assert.Equal(result.Pixels.ToArray(), bytes);
        Assert.Equal(Raster().Pixels.ToArray(), image.Pixels.ToArray());
        Assert.Throws<ArgumentException>(() => transform.ApplyInPlace(new byte[5]));
        var clipped = new RgbTransform(IccProfile.DisplayP3, IccProfile.Srgb).Apply(image);
        Assert.Equal(image.Pixels.ToArray(), clipped.Pixels.ToArray());
    }

    [Fact]
    public void Independent_D65_reference_agrees_to_one_code_on_a_17_cubed_colour_grid()
    {
        var pixels = new byte[17 * 17 * 17 * 4];
        int pos = 0;
        for (int r = 0; r <= 16; r++)
        for (int g = 0; g <= 16; g++)
        for (int b = 0; b <= 16; b++)
        {
            pixels[pos++] = (byte)((r * 255 + 8) / 16);
            pixels[pos++] = (byte)((g * 255 + 8) / 16);
            pixels[pos++] = (byte)((b * 255 + 8) / 16);
            pixels[pos++] = 255;
        }

        // Direct D65 transforms avoid using the ICC matrix, fixed-point curve reader
        // or inverse channel lookup from the implementation under test.
        static double Linear(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        static double Bt2020(double v) => v < .018053968510807 ? v * 4.5 : 1.09929682680944 * Math.Pow(v, .45) - .09929682680944;
        static double A98(double v) => Math.Pow(v, 256d / 563);
        static int Delta(double encoded, int actual) => Math.Abs((int)(255 * encoded + .5) - actual);
        var src = new RgbaImage(pixels, 289, 17);
        var p3 = new RgbTransform(IccProfile.Srgb, IccProfile.DisplayP3).Apply(src).Pixels;
        var direct = RgbConversion.SrgbToDisplayP3(src).Pixels;
        var rec = new RgbTransform(IccProfile.Srgb, IccProfile.Rec2020).Apply(src).Pixels;
        var a98 = new RgbTransform(IccProfile.Srgb, IccProfile.A98Rgb).Apply(src).Pixels;
        var linear = new RgbTransform(IccProfile.Srgb, IccProfile.LinearSrgb).Apply(src).Pixels;
        int maximum = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            double r = Linear(pixels[i] / 255d), g = Linear(pixels[i + 1] / 255d), b = Linear(pixels[i + 2] / 255d);
            for (int j = 0; j < 3; j++)
            {
                maximum = Math.Max(maximum, Math.Abs(p3[i + j] - direct[i + j]));
                maximum = Math.Max(maximum, Delta(Linear(pixels[i + j] / 255d), linear[i + j]));
            }
            maximum = Math.Max(maximum, Delta(Bt2020(.627403895935*r + .329283038378*g + .043313065687*b), rec[i]));
            maximum = Math.Max(maximum, Delta(Bt2020(.069097289358*r + .919540395075*g + .011362315567*b), rec[i + 1]));
            maximum = Math.Max(maximum, Delta(Bt2020(.016391438875*r + .088013307877*g + .895595253248*b), rec[i + 2]));
            maximum = Math.Max(maximum, Delta(A98(.715125606855*r + .284874393145*g), a98[i]));
            maximum = Math.Max(maximum, Delta(A98(g), a98[i + 1]));
            maximum = Math.Max(maximum, Delta(A98(.04116194845*g + .95883805155*b), a98[i + 2]));
        }
        Assert.InRange(maximum, 0, 1);
    }

    [Fact]
    public void Rgba16_gains_and_gradients_use_each_embedded_channel_curve()
    {
        // Red has gamma 2. Green and blue are linear, on the same sRGB primaries.
        var metadata = new ImageMetadata(icc: WithRedCurve(Convert.FromHexString("6375727600000000000000010200"), 2));
        var frame = new ImageFrame16([20000, 20000, 20000, 42, 30000, 22000, 21000, 0], 2, 1, 1, 25);
        var doc = new ImageDocument16([frame, frame], 12, 4, metadata);
        var exposed = doc.Exposure(1);
        Assert.Equal(new ushort[] {28284, 40000, 40000, 42, 42426, 44000, 42000, 0}, exposed[0].Pixels.ToArray());
        var warm = doc.Temperature(100);
        Assert.Equal(new ushort[] {28284, 20000, 10000, 42, 42426, 22000, 10500, 0}, warm[0].Pixels.ToArray());
        var neutral = doc.WhiteBalance(new Rgb16(20000, 20000, 20000));
        var values = neutral[0].Pixels;
        Assert.InRange(Math.Abs(values[0] * (double)values[0] / 65535 - values[1]), 0, 1);
        Assert.Equal(values[1], values[2]);
        var gradient = doc.ApplyGradient();
        Assert.True(gradient.Metadata.Icc.SequenceEqual(metadata.Icc));
        Assert.Equal((16, 2, 4, 1, 25), (gradient.BitDepth, gradient.FrameCount, gradient.PlayCount,
            gradient[1].Numerator, gradient[1].Denominator));
        Assert.Equal(20000, doc[0].Pixels[0]);
    }

    [Fact]
    public void Perceptual_edits_use_the_embedded_matrix_instead_of_the_default_primaries()
    {
        var frame = new ImageFrame16([65535,0,0,123, 12345,4567,4321,0], 2, 1);
        foreach (var profile in Profiles)
        {
            var source = new ImageDocument16([frame], metadata: new ImageMetadata(icc: profile.Bytes));
            var grey = source.DesaturateLch(1);
            // D65 relative luminance of the red primary, independent of the D50 matrix reader.
            double y = profile == IccProfile.DisplayP3 ? .22897456 : profile == IccProfile.Rec2020 ? .26270021 :
                profile == IccProfile.A98Rgb ? .29734498 : .21263901;
            var linear = new RgbTransform16(profile, IccProfile.LinearSrgb).Apply(grey[0].Pixels);
            for (int k = 0; k < 3; k++) Assert.InRange(Math.Abs(linear[k] - 65535 * y), 0, 10);
            Assert.Equal(123, linear[3]);
            Assert.Equal(0, linear[7]);
            var edited = source.LightenHsluv(.1).HueRotateLch(.2).WhiteBalance();
            Assert.True(edited.Metadata.Icc.SequenceEqual(profile.Bytes));
            Assert.Equal(123, edited[0].Pixels[3]);
            Assert.Equal(0, edited[0].Pixels[7]);
            var selective = source.SelectiveLighten(new Rgb16(65535, 0, 0), .25);
            Assert.Equal(65535, selective[0].Pixels[3]);
            Assert.True(selective[0].Pixels[4..].SequenceEqual(frame.Pixels[4..]));
        }
    }

    [Fact]
    public void Combined_photo_tables_equal_separate_steps_at_every_code()
    {
        var pixels = new ushort[65536 * 4];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = unchecked((ushort)((i >> 2) + (i & 3) * 991));
        var frame = new ImageFrame16(pixels, 256, 256);
        foreach (var doc in new[] {
            new ImageDocument16([frame]),
            new ImageDocument16([frame], cicp: new(9, 16, 0, true)),
            new ImageDocument16([frame], cicp: new(9, 18, 0, true)),
            new ImageDocument16([frame], metadata: new ImageMetadata(icc: IccProfile.DisplayP3.Bytes)),
            new ImageDocument16([frame], metadata: new ImageMetadata(icc: WithRedCurve(Convert.FromHexString("6375727600000000000000010200"), 2))) })
        {
            var stepwise = doc.Exposure(.65).Temperature(-24).Levels(128, 65000, 1.1);
            var fused = doc.AdjustPhoto(.65, -24, 128, 65000, 1.1);
            Assert.True(stepwise[0].Pixels.SequenceEqual(fused[0].Pixels));
            Assert.True(fused.Metadata.Icc.SequenceEqual(doc.Metadata.Icc));
            Assert.True(doc[0].Pixels.SequenceEqual(pixels));
            Assert.Same(doc, doc.AdjustPhoto(0, 0));
        }
        var hdr = new ImageDocument16([frame], cicp: new(9, 16, 0, true),
            metadata: new ImageMetadata(icc: IccProfile.Srgb.Bytes));
        Assert.Throws<NotSupportedException>(() => hdr.Exposure(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => hdr.AdjustPhoto(0, double.NaN));
    }

    private static int Entry(byte[] bytes, ReadOnlySpan<byte> tag)
    {
        for (int p = 132; p < 132 + ReadInt32BigEndian(bytes.AsSpan(128)) * 12; p += 12)
            if (bytes.AsSpan(p, 4).SequenceEqual(tag)) return p;
        throw new InvalidOperationException();
    }

    private static byte[] WithRedCurve(ReadOnlySpan<byte> curve, byte version = 4)
    {
        var bytes = IccProfile.LinearSrgb.Bytes.ToArray();
        int at = Entry(bytes, "rTRC"u8), end = bytes.Length;
        bytes[8] = version;
        Array.Resize(ref bytes, end + ((curve.Length + 3) & ~3));
        WriteInt32BigEndian(bytes, bytes.Length);
        WriteInt32BigEndian(bytes.AsSpan(at + 4), end);
        WriteInt32BigEndian(bytes.AsSpan(at + 8), curve.Length);
        curve.CopyTo(bytes.AsSpan(end));
        bytes.AsSpan(84, 16).Clear();
        return bytes;
    }

    [Theory]
    [InlineData("637572760000000000000000", 128)]
    [InlineData("6375727600000000000000010200", 64)]
    [InlineData("63757276000000000000000300004000FFFF", 65)]
    public void Version_two_curves_can_differ_per_channel(string hex, int expected)
    {
        var face = IccProfile.Load(WithRedCurve(Convert.FromHexString(hex), 2));
        Assert.Equal(2, face.MajorVersion);
        byte[] bytes = [128,128,128,62];
        new RgbTransform(face, IccProfile.LinearSrgb).ApplyInPlace(bytes);
        Assert.Equal(new byte[] {(byte)expected,128,128,62}, bytes);
        ushort[] samples = [32768, 32767, 32769, 62];
        new RgbTransform16(face, IccProfile.LinearSrgb).ApplyInPlace(samples);
        Assert.Equal(new ushort[] { expected switch { 128 => 32768, 64 => 16384, _ => 16385 }, 32767, 32769, 62 }, samples);
    }

    [Fact]
    public void Rec2020_uses_explicit_zero_offsets_and_reads_earlier_type_three_profiles()
    {
        var old = IccProfile.Rec2020.Bytes.ToArray();
        int at = ReadInt32BigEndian(old.AsSpan(Entry(old, "rTRC"u8) + 4));
        Assert.Equal(4, ReadUInt16BigEndian(old.AsSpan(at + 8)));
        Assert.Equal(0UL, ReadUInt64BigEndian(old.AsSpan(at + 32)));
        WriteUInt16BigEndian(old.AsSpan(at + 8), 3);
        foreach (var tag in new[] { "rTRC"u8.ToArray(), "gTRC"u8.ToArray(), "bTRC"u8.ToArray() })
            WriteInt32BigEndian(old.AsSpan(Entry(old, tag) + 8), 32);
        Array.Resize(ref old, old.Length - 8);
        WriteInt32BigEndian(old, old.Length);
        old.AsSpan(84, 16).Clear();
        var original = IccProfile.Load(old);
        ushort[] samples = [1, 2000, 5319, 0, 5320, 32768, 65534, 1];
        var expected = new RgbTransform16(original, IccProfile.Srgb).Apply(samples);
        Assert.Equal(expected, new RgbTransform16(IccProfile.Rec2020, IccProfile.Srgb).Apply(samples));
    }

    [Fact]
    public void Inverse_sampled_curve_handles_plateaus_and_endpoints()
    {
        var curve = Convert.FromHexString("637572760000000000000004000040004000FFFF");
        var profile = IccProfile.Load(WithRedCurve(curve, 2));
        var inverse = new RgbTransform16(IccProfile.LinearSrgb, profile);
        ushort[] samples = [0, 7, 9, 0, 16384, 123, 234, 99, 65535, 223, 123, 1];
        ushort[] expected = [0, 7, 9, 0, 43690, 123, 234, 99, 65535, 223, 123, 1];
        Assert.Equal(expected, inverse.Apply(samples));
        Assert.Equal(samples, new RgbTransform16(profile, IccProfile.LinearSrgb).Apply(expected));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 3)]
    [InlineData(2, 4)]
    [InlineData(3, 5)]
    [InlineData(4, 7)]
    public void All_parametric_curve_functions_handle_piecewise_transitions(int type, int count)
    {
        var curve = new byte[12 + count * 4];
        "para"u8.CopyTo(curve);
        curve[9] = (byte)type;
        double[] values = [2, 1, 0, type == 2 ? .125 : .5, .5, .125, .125];
        for (int i = 0; i < count; i++) WriteInt32BigEndian(curve.AsSpan(12 + i * 4), (int)(values[i] * 65536));
        var profile = IccProfile.Load(WithRedCurve(curve));
        byte[] bytes = [64,0,0,255, 192,0,0,255];
        new RgbTransform(profile, IccProfile.LinearSrgb).ApplyInPlace(bytes);
        Assert.Equal(type switch { 2 => 48, 3 => 32, 4 => 64, _ => 16 }, bytes[0]);
        Assert.Equal(type is 2 or 4 ? 176 : 145, bytes[4]);
        ushort[] wide = [16384, 1, 2, 0, 49152, 65534, 65535, 7];
        var converted = new RgbTransform16(profile, IccProfile.LinearSrgb).Apply(wide);
        Assert.Equal(type switch { 2 => 12288, 3 => 8192, 4 => 16384, _ => 4096 }, converted[0]);
        Assert.Equal(type is 2 or 4 ? 45056 : 36865, converted[4]);
        var inverse = new RgbTransform16(IccProfile.LinearSrgb, profile).Apply(converted);
        for (int i = 0; i < wide.Length; i++) Assert.InRange(Math.Abs(wide[i] - inverse[i]), 0, 1);
    }

    [Theory]
    [InlineData(ImageFileFormat.Png)]
    [InlineData(ImageFileFormat.Apng)]
    [InlineData(ImageFileFormat.WebP)]
    [InlineData(ImageFileFormat.Tiff)]
    [InlineData(ImageFileFormat.Psd)]
    [InlineData(ImageFileFormat.Jpeg)]
    public void Export_replaces_profile_and_reloads_with_destination_pixels(ImageFileFormat format)
    {
        var doc = new ImageDocument(Raster(), new ImageMetadata(xmp: "<x/>"u8, icc: IccProfile.Srgb.Bytes));
        var output = ColorExport.Encode(doc, format, IccProfile.DisplayP3, untaggedSource: IccProfile.Rec2020);
        var decoded = ImageDocument.Load(output);
        Assert.True(decoded.Metadata.Icc.SequenceEqual(IccProfile.DisplayP3.Bytes));
        Assert.True(decoded.Metadata.Xmp.SequenceEqual("<x/>"u8));
        Assert.True(doc.Metadata.Icc.SequenceEqual(IccProfile.Srgb.Bytes));
        if (format != ImageFileFormat.Jpeg)
            Assert.Equal(RgbConversion.SrgbToDisplayP3(Raster()).Pixels.ToArray(), decoded[0].Image.Pixels.ToArray());
        else
            Assert.Equal(255, decoded[0].Image.Pixels[3]);
    }

    [Theory]
    [InlineData(ImageFileFormat.Apng)]
    [InlineData(ImageFileFormat.WebP)]
    public void All_frames_use_the_same_transform_with_unchanged_timing(ImageFileFormat format)
    {
        var frames = new[] {new ImageFrame(Raster(), 40), new ImageFrame(Raster(), 80)};
        var doc = new ImageDocument(frames, 3, new ImageMetadata([1,2], "<x/>"u8));
        var converted = ColorExport.Convert(doc, IccProfile.DisplayP3);
        Assert.True(converted.Metadata.Exif.SequenceEqual(doc.Metadata.Exif));
        var result = ImageDocument.Load(ColorExport.Encode(doc, format, IccProfile.DisplayP3, keepExifAndXmp: false));
        Assert.True(result.Metadata.Icc.SequenceEqual(IccProfile.DisplayP3.Bytes));
        Assert.True(result.Metadata.Exif.IsEmpty && result.Metadata.Xmp.IsEmpty);
        Assert.Equal(3, result.PlayCount);
        Assert.Equal(2, result.FrameCount);
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal((i + 1) * 40 * result[i].Denominator, result[i].Numerator * 1000);
            Assert.Equal(234, result[i].Image.Pixels[0]);
            Assert.Equal(255, doc[i].Image.Pixels[0]);
        }
    }

    [Fact]
    public void Only_absent_profiles_fall_back_and_unsupported_outputs_never_drop_icc()
    {
        var source = new ImageDocument(new RgbaImage([128,128,128,100], 1, 1));
        Assert.Same(IccProfile.Srgb, IccProfile.FromMetadata(source.Metadata));
        Assert.Equal(188, ColorExport.Convert(source, IccProfile.Srgb, IccProfile.LinearSrgb)[0].Image.Pixels[0]);
        Assert.Throws<InvalidDataException>(() => IccProfile.FromMetadata(new ImageMetadata(icc: [1,2,3])));
        Assert.Throws<NotSupportedException>(() => ColorExport.Encode(source, ImageFileFormat.Gif, IccProfile.Srgb));
    }

    [Fact]
    public void Bad_headers_bounds_duplicate_tags_singular_matrices_and_unsupported_profiles_are_rejected()
    {
        var original = IccProfile.Srgb.Bytes.ToArray();
        for (int size = 0; size < original.Length; size++)
            Assert.Throws<InvalidDataException>(() => IccProfile.Load(original.AsSpan(0, size)));
        byte[] Changed(int offset, ReadOnlySpan<byte> replacement)
        {
            byte[] copy = original.ToArray();
            replacement.CopyTo(copy.AsSpan(offset));
            return copy;
        }
        Assert.Throws<InvalidDataException>(() => IccProfile.Load(Changed(36, "bad!"u8)));
        Assert.Throws<NotSupportedException>(() => IccProfile.Load(Changed(16, "CMYK"u8)));
        Assert.Throws<NotSupportedException>(() => IccProfile.Load(Changed(132, "A2B0"u8)));
        Assert.Throws<InvalidDataException>(() => IccProfile.Load(Changed(132, "rTRC"u8)));
        Assert.Throws<InvalidDataException>(() => IccProfile.Load(Changed(136, [127,255,255,252])));
        Assert.Throws<InvalidDataException>(() => IccProfile.Load(Changed(140, [255,255,255,255])));
        Assert.Throws<InvalidDataException>(() => IccProfile.Load(Changed(Entry(original, "rXYZ"u8) + 4,
            original.AsSpan(Entry(original, "gXYZ"u8) + 4, 4))));
        Assert.Throws<InvalidDataException>(() => IccProfile.Load(WithRedCurve(Convert.FromHexString("637572760000000000000002FFFF0000"))));
    }
}
