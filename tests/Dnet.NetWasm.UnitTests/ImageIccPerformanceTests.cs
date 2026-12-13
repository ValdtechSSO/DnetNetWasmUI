using static System.Buffers.Binary.BinaryPrimitives;
using Dnet.Image;
using Dnet.Image.ColorManagement;
using ImagePrecision;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageIccPerformanceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public void Inverse_curve_index_matches_upper_bound_at_every_transition(int samples)
    {
        // Identity, gamma and a sampled curve with a plateau exercise
        // empty buckets, single transitions and many equal thresholds.
        var payload = new byte[12 + samples * 2];
        "curv"u8.CopyTo(payload);
        WriteInt32BigEndian(payload.AsSpan(8), samples);
        if (samples == 1) WriteUInt16BigEndian(payload.AsSpan(12), 563);
        if (samples == 5)
        {
            ushort[] values = [0, 301, 301, 32600, 65535];
            for (int i = 0; i < samples; i++)
                WriteUInt16BigEndian(payload.AsSpan(12 + i * 2), values[i]);
        }
        var curve = new ToneCurve(payload);
        var encoder = new CurveEncoder16(curve);
        var boundaries = new double[65535];
        for (int i = 0; i < boundaries.Length; i++)
            boundaries[i] = curve.Evaluate(2 * i + 1, 131070, i == 0 ? 0 : boundaries[i - 1]);

        // Walk groups of repeated thresholds without using the bucket index.
        for (int first = 0, end; first < boundaries.Length; first = end)
        {
            double threshold = boundaries[first];
            end = first + 1;
            while (end < boundaries.Length && boundaries[end] == threshold) end++;
            Assert.Equal((ushort)first, encoder.Encode(Math.BitDecrement(threshold)));
            Assert.Equal((ushort)end, encoder.Encode(threshold));
        }
        Assert.Equal((ushort)0, encoder.Encode(0));
        Assert.Equal(ushort.MaxValue, encoder.Encode(1));
    }

    [Fact]
    public void Worker_compaction_preserves_unread_inks_and_the_public_overlap_contract()
    {
        var transform = new IccTransform(LabProfiles.Cmyk(), IccProfile.Srgb.Bytes);
        var values = new ushort[4 * 1031 + 2];
        new Random(43).NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan()));
        var expected = transform.Apply16(values.AsSpan(1, values.Length - 2));
        var original = values.ToArray();
        Assert.Throws<ArgumentException>(() => transform.Convert16(
            values.AsSpan(1, values.Length - 2), values.AsSpan(1, expected.Length)));
        Assert.Throws<ArgumentException>(() => transform.CompactCmyk16(values));
        Assert.Equal(original, values);
        transform.CompactCmyk16(values.AsSpan(1, values.Length - 2));
        Assert.Equal(expected, values.AsSpan(1, expected.Length).ToArray());
        Assert.Equal(original[0], values[0]);
        Assert.True(original.AsSpan(1 + expected.Length).SequenceEqual(values.AsSpan(1 + expected.Length)));
    }

    [Fact]
    public void Caller_buffers_preserve_alpha_across_full_and_partial_blocks_without_allocating()
    {
        const int count = 131;
        var transform = new IccTransform(LabProfiles.Cmyk(), IccProfile.Srgb.Bytes);
        var inks = new byte[5 * count];
        new Random(1986).NextBytes(inks);
        inks[4] = 0;
        inks[^1] = 255;
        var inks16 = Array.ConvertAll(inks, sample => (ushort)(sample * 257));
        var rgba = new byte[4 * count];
        var rgba16 = new ushort[4 * count];
        transform.Convert8(inks, rgba, alpha: true);
        transform.Convert16(inks16, rgba16, alpha: true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        transform.Convert8(inks, rgba, alpha: true);
        transform.Convert16(inks16, rgba16, alpha: true);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(transform.Apply16(inks16, true), rgba16);
        Assert.Equal(Array.ConvertAll(rgba16, sample => (byte)((sample + 128) / 257)), rgba);
        for (int i = 0; i < count; i++) Assert.Equal(inks[i * 5 + 4], rgba[i * 4 + 3]);
    }

    [Fact]
    public void Same_stride_can_convert_in_place_and_invalid_destinations_fail_before_writing()
    {
        var transform = new IccTransform(IccProfile.Srgb.Bytes, IccProfile.DisplayP3.Bytes);
        byte[] rgb = [11, 99, 254, 63, 90, 29];
        ushort[] rgba = [101, 26013, 50614, 1, 268, 44008, 3, 0];
        var expected = transform.Apply8(rgb);
        var expected16 = transform.Apply16(rgba, true);
        transform.Convert8(rgb, rgb);
        transform.Convert16(rgba, rgba, true);
        Assert.Equal(expected, rgb);
        Assert.Equal(expected16, rgba);

        Assert.Throws<ArgumentException>(() => transform.Convert8(rgb.AsSpan(0, 3), rgb.AsSpan(1, 3)));
        Assert.Throws<ArgumentException>(() => transform.Convert16(rgba.AsSpan(2, 4), rgba.AsSpan(0, 4), true));
        Assert.Throws<ArgumentException>(() => transform.Convert8(rgb, rgb.AsSpan(0, 5)));
        Assert.Throws<ArgumentException>(() => transform.Convert16(rgba.AsSpan(0, 4), rgba, true));
        var gray = new IccTransform(LabProfiles.Gray(), IccProfile.Srgb.Bytes);
        Assert.Throws<ArgumentException>(() => gray.Convert8(rgb.AsSpan(0, 2), rgb));
        Assert.Throws<ArgumentException>(() => gray.Convert16(rgba.AsSpan(0, 4), rgba, true));
        Assert.Equal(expected, rgb);
        Assert.Equal(expected16, rgba);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(14)]
    public void Small_and_large_lut16_match_multilinear_ink_formula_with_nonidentity_tables(int n)
    {
        // Four-dimensional grid with X = Z = 0 and a known luminance Y.
        // Generate the nodes and evaluate the same function at fractional coordinates.
        static double Y(double c, double m, double y, double k) =>
            111 * c + 521 * m + 43 * y + 74 * k + 7 * c * y + 11 * m * k;
        var table = new byte[52 + 16 + n * n * n * n * 6 + 12];
        "mft2"u8.CopyTo(table);
        table[8] = 4;
        table[9] = 3;
        table[10] = (byte)n;
        table[49] = table[51] = 2;
        int offset = 52;
        void Write(int sample)
        {
            WriteUInt16BigEndian(table.AsSpan(offset), (ushort)sample);
            offset += 2;
        }
        for (int i = 0; i < 4; i++) { Write(0); Write(i == 0 ? 43690 : 65535); }
        for (int c = 0; c < n; c++)
        for (int m = 0; m < n; m++)
        for (int y = 0; y < n; y++)
        for (int k = 0; k < n; k++)
        {
            Write(0);
            Write((int)Y(c, m, y, k));
            Write(0);
        }
        for (int i = 0; i < 3; i++) { Write(2185); Write(45875); }

        var transform = new IccTransform(LabProfiles.Profile(0x434D594B, (0x41324230, table)), LabProfiles.Gray());
        ushort[] inks = [0, 0, 0, 0, 1, 2, 3, 4, 32811, 54731, 2331, 65535, 65535, 65535, 65535, 65535];
        var gray = new ushort[inks.Length / 4];
        transform.Convert16(inks, gray);
        double step = (n - 1) / 65535d;
        for (int i = 0; i < inks.Length; i += 4)
        {
            double node = Y(inks[i] * step * 2 / 3, inks[i + 1] * step, inks[i + 2] * step, inks[i + 3] * step);
            double luminance = (2185 + node * 2 / 3) / 32768;
            Assert.Equal((ushort)(65535 * luminance + .5), gray[i / 4]);
        }
    }

    [Fact]
    public void Reverse_lut8_matches_trilinear_output_on_all_four_ink_channels()
    {
        const int n = 5;
        var table = new byte[48 + 256 * 7 + n * n * n * 4];
        "mft1"u8.CopyTo(table);
        table[8] = 3;
        table[9] = 4;
        table[10] = n;
        table[13] = table[29] = table[45] = 1;
        int offset = 48;
        for (int i = 0; i < 3 * 256; i++) table[offset++] = (byte)i;
        for (int x = 0; x < n; x++)
        for (int y = 0; y < n; y++)
        for (int z = 0; z < n; z++)
        {
            table[offset++] = (byte)(x * 50);
            table[offset++] = (byte)(y * 33);
            table[offset++] = (byte)(z * 61);
            table[offset++] = (byte)(x * y * z);
        }
        for (int i = 0; i < 4 * 256; i++) table[offset++] = (byte)i;
        var transform = new IccTransform(LabProfiles.Gray(), LabProfiles.Profile(0x434D594B, (0x42324130, table)));
        ushort[] gray = [0, 177, 31121, 52401, 65535];
        var inks = new ushort[4 * gray.Length];
        transform.Convert16(gray, inks);
        for (int i = 0; i < gray.Length; i++)
        {
            double y = gray[i] / 65535d * 128 / 255 * (n - 1), x = y * .9642, z = y * .8249;
            double[] expected = [x * 50, y * 33, z * 61, x * y * z];
            for (int j = 0; j < 4; j++) Assert.Equal((ushort)(expected[j] * 257 + .5), inks[4 * i + j]);
        }
    }

    [Fact]
    public void Jpeg_rgb_reuses_decoder_pixels_and_sets_opaque_alpha()
    {
        var path = Path.Combine(LocalizationTests.FindRoot(), "tools/e2e/image-extensions/fixtures/compat/rgb.jpg");
        var jpeg = File.ReadAllBytes(path);
        var original = ImageDocument.Load(jpeg)[0].Image.Pixels;
        var transform = new IccTransform(IccProfile.Srgb.Bytes, IccProfile.DisplayP3.Bytes);
        var converted = ColorExport.DecodeJpeg(jpeg, IccProfile.DisplayP3, IccProfile.Srgb.Bytes);
        Assert.Equal(transform.Apply8(original, true), converted[0].Image.Pixels.ToArray());
    }
}
