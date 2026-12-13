using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.ColorManagement;

public sealed partial class IccProfile
{
    /// <summary>sRGB primaries with the sRGB transfer function.</summary>
    public static IccProfile Srgb => Standard.Srgb;
    /// <summary>Display P3 primaries with the sRGB transfer function.</summary>
    public static IccProfile DisplayP3 => Wide.P3;
    /// <summary>sRGB primaries with linear light channel values.</summary>
    public static IccProfile LinearSrgb => Linear.Srgb;
    /// <summary>Adobe RGB (1998) compatible primaries and gamma 563/256.</summary>
    public static IccProfile A98Rgb => A98.Rgb;
    /// <summary>BT.2020 RGB primaries with the extended-precision BT.2020 transfer function.</summary>
    public static IccProfile Rec2020 => Rec.Rgb;

    // D65 primaries converted to ICC D50 with the Bradford transform.
    // Matrices are row-major s15Fixed16 values with row sums equal to the PCS white.
    private static int[] SrgbMatrix => [28576, 25239, 9375, 14581, 46983, 3972, 912, 6361, 46788];
    private static double[] SrgbCurve => [2.4, 1 / 1.055, .055 / 1.055, 1 / 12.92, .04045];

    private static class Standard
    {
        internal static readonly IccProfile Srgb = Create("sRGB",
            [223, 65, 84, 30, 168, 79, 110, 39, 8, 5, 25, 22, 79, 109, 233, 238], SrgbMatrix, SrgbCurve);
    }
    private static class Linear
    {
        internal static readonly IccProfile Srgb = Create("Linear sRGB",
            [251, 145, 220, 175, 6, 69, 96, 224, 14, 149, 4, 35, 189, 220, 46, 19], SrgbMatrix, [1]);
    }
    private static class Wide
    {
        internal static readonly IccProfile P3 = Create("Display P3",
            [13, 97, 2, 188, 185, 196, 220, 150, 18, 196, 242, 197, 14, 93, 43, 55],
            [33759, 19135, 10296, 15807, 45366, 4363, -69, 2745, 51385], SrgbCurve);
    }
    private static class A98
    {
        internal static readonly IccProfile Rgb = Create("A98 RGB",
            [207, 216, 206, 106, 101, 246, 196, 52, 30, 133, 145, 174, 177, 150, 130, 224],
            [39960, 13452, 9778, 20390, 41003, 4143, 1276, 3988, 48797], [563 / 256d]);
    }
    private static class Rec
    {
        private const double Alpha = 1.09929682680944;
        // Type 4 with zero offsets preserves the OETF. ColorSync can substitute a
        // display gamma of 2.4 for the equivalent type 3 BT.2020 representation.
        internal static readonly IccProfile Rgb = Create("Rec. 2020",
            [247, 96, 186, 95, 79, 103, 43, 221, 24, 33, 84, 72, 244, 221, 196, 216],
            [44138, 10857, 8195, 18287, 44260, 2989, -127, 1965, 52223],
            [1 / .45, 1 / Alpha, (Alpha - 1) / Alpha, 1 / 4.5, .018053968510807 * 4.5, 0, 0]);
    }

    private static IccProfile Create(string name, ReadOnlySpan<byte> id, int[] matrix, double[] curve)
    {
        // Deterministic ICC v4 display profile. All three channels share the same TRC payload.
        const int count = 10;
        var bytes = new byte[640];
        void Put(int pos, int value) => WriteInt32BigEndian(bytes.AsSpan(pos), value);
        void Code(int pos, ReadOnlySpan<byte> tag) => tag.CopyTo(bytes.AsSpan(pos));
        Put(8, 0x04400000);
        Code(12, "mntrRGB XYZ "u8);
        Put(24, (2026 << 16) | 12);
        Put(28, 12 << 16);
        Code(36, "acsp"u8);
        Put(64, 1); // Media-relative colorimetric.
        Put(68, 63190);
        Put(72, 65536);
        Put(76, 54061);
        // Precomputed ICC profile IDs keep digest code out of the browser. Tests recompute them.
        Code(84, id);
        Put(128, count);
        int directory = 132, cursor = directory + count * 12;
        void Entry(ReadOnlySpan<byte> tag, int offset, int size)
        {
            Code(directory, tag);
            Put(directory + 4, offset);
            Put(directory + 8, size);
            directory += 12;
        }
        int Add(ReadOnlySpan<byte> tag, ReadOnlySpan<byte> type, int size)
        {
            int p = cursor;
            Entry(tag, p, size);
            Code(p, type);
            cursor += (size + 3) & ~3;
            return p;
        }
        void Label(ReadOnlySpan<byte> tag, string value)
        {
            int p = Add(tag, "mluc"u8, 28 + value.Length * 2);
            Put(p + 8, 1);
            Put(p + 12, 12);
            Code(p + 16, "enUS"u8);
            Put(p + 20, value.Length * 2);
            Put(p + 24, 28);
            for (int i = 0; i < value.Length; i++)
                WriteUInt16BigEndian(bytes.AsSpan(p + 28 + i * 2), value[i]);
        }
        void Column(ReadOnlySpan<byte> name, int col)
        {
            int p = Add(name, "XYZ "u8, 20);
            for (int j = 0; j < 3; j++) Put(p + 8 + 4 * j, matrix[j * 3 + col]);
        }
        Label("desc"u8, name);
        Label("cprt"u8, "Dnet.Image");
        int white = Add("wtpt"u8, "XYZ "u8, 20);
        bytes.AsSpan(68, 12).CopyTo(bytes.AsSpan(white + 8));
        int chad = Add("chad"u8, "sf32"u8, 44);
        ReadOnlySpan<int> bradford = [68674, 1502, -3291, 1939, 64912, -1119, -606, 988, 49262];
        for (int i = 0; i < 9; i++) Put(chad + 8 + i * 4, bradford[i]);
        Column("rXYZ"u8, 0);
        Column("gXYZ"u8, 1);
        Column("bXYZ"u8, 2);
        int length = 12 + 4 * curve.Length;
        int trc = Add("rTRC"u8, "para"u8, length);
        if (curve.Length == 5) Put(trc + 8, 3 << 16);
        if (curve.Length == 7) Put(trc + 8, 4 << 16);
        for (int i = 0; i < curve.Length; i++) Put(trc + 12 + 4 * i, (int)Math.Round(curve[i] * 65536));
        Entry("gTRC"u8, trc, length);
        Entry("bTRC"u8, trc, length);
        Put(0, cursor);
        return Load(bytes.AsSpan(0, cursor));
    }
}
