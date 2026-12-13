// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class SrgbTransfer
{
    private static double[]? s_decode8;
    private static double[]? s_decode16;

    public static double Decode(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    public static double Encode(double value) => value <= 0.0031308 ? value * 12.92 : (1.055 * Math.Pow(value, 1 / 2.4)) - 0.055;

    public static ReadOnlySpan<double> Decode8 => s_decode8 ??= CreateTable(byte.MaxValue);

    public static ReadOnlySpan<double> Decode16 => s_decode16 ??= CreateTable(ushort.MaxValue);

    private static double[] CreateTable(int max)
    {
        var table = new double[max + 1];
        for (var i = 0; i <= max; i++)
        {
            table[i] = Decode((double)i / max);
        }

        return table;
    }
}
