// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class HevcIntraTables
{
    public static ReadOnlySpan<sbyte> IntraPredAngle =>
    [
        0, 0,
        32, 26, 21, 17, 13, 9, 5, 2, 0, -2, -5, -9, -13, -17, -21, -26,
        -32, -26, -21, -17, -13, -9, -5, -2, 0, 2, 5, 9, 13, 17, 21, 26, 32,
    ];

    public static ReadOnlySpan<short> InvAngle =>
    [
        -4096, -1638, -910, -630, -482, -390, -315, -256,
        -315, -390, -482, -630, -910, -1638, -4096,
    ];

    public static ReadOnlySpan<byte> Mode422 =>
    [
        0, 1, 2, 2, 2, 2, 3, 5, 7, 8, 10, 12, 13, 15, 17, 18, 19, 20,
        21, 22, 23, 23, 24, 24, 25, 25, 26, 27, 27, 28, 28, 29, 29, 30, 31,
    ];
}
