// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class CicpPrimaries
{
    public const byte Bt709 = 1;

    public const byte Bt2020 = 9;

    // The x and y of red, green and blue, then of the white point, over 100,000
    private static ReadOnlySpan<int> Bt709Values => [64000, 33000, 30000, 60000, 15000, 6000, 31270, 32900];
    private static ReadOnlySpan<int> Bt470MValues => [67000, 33000, 21000, 71000, 14000, 8000, 31000, 31600];
    private static ReadOnlySpan<int> Bt470BgValues => [64000, 33000, 29000, 60000, 15000, 6000, 31270, 32900];
    private static ReadOnlySpan<int> Bt601Values => [63000, 34000, 31000, 59500, 15500, 7000, 31270, 32900];
    private static ReadOnlySpan<int> FilmValues => [68100, 31900, 24300, 69200, 14500, 4900, 31000, 31600];
    private static ReadOnlySpan<int> Bt2020Values => [70800, 29200, 17000, 79700, 13100, 4600, 31270, 32900];
    private static ReadOnlySpan<int> DciP3Values => [68000, 32000, 26500, 69000, 15000, 6000, 31400, 35100];
    private static ReadOnlySpan<int> DisplayP3Values => [68000, 32000, 26500, 69000, 15000, 6000, 31270, 32900];
    private static ReadOnlySpan<int> Ebu3213Values => [63000, 34000, 29500, 60500, 15500, 7700, 31270, 32900];

    // SMPTE ST 428-1: the primaries are the X, Y and Z of CIE 1931, and the white point is the equal-energy point
    // (1/3, 1/3), over 3
    private static ReadOnlySpan<int> XyzValues => [3, 0, 0, 3, 0, 0, 1, 1];

    public static bool IsSupported(byte code) => code is 1 or (>= 4 and <= 12) or 22;

    public static int GetDenominator(byte code) => code is 10 ? 3 : 100_000;

    public static bool TryGetChromaticities(byte code, Span<int> chromaticities)
    {
        ReadOnlySpan<int> values = code switch
        {
            Bt709 => Bt709Values,
            4 => Bt470MValues,
            5 => Bt470BgValues,
            6 or 7 => Bt601Values,
            8 => FilmValues,
            Bt2020 => Bt2020Values,
            10 => XyzValues,
            11 => DciP3Values,
            12 => DisplayP3Values,
            22 => Ebu3213Values,
            _ => default,
        };

        if (values.IsEmpty)
            return false;

        values.CopyTo(chromaticities);
        return true;
    }

    public static bool TryGet(byte code, Span<double> primaries, out double whiteX, out double whiteY)
    {
        Span<int> values = stackalloc int[8];
        if (!TryGetChromaticities(code, values))
        {
            whiteX = 0;
            whiteY = 0;
            return false;
        }

        double denominator = GetDenominator(code);
        for (var i = 0; i < 6; i++)
        {
            primaries[i] = values[i] / denominator;
        }

        whiteX = values[6] / denominator;
        whiteY = values[7] / denominator;
        return true;
    }

    public static bool TryGetLuminanceCoefficients(byte code, Span<double> coefficients)
    {
        Span<double> primaries = stackalloc double[6];
        Span<double> matrix = stackalloc double[9];
        if (!TryGet(code, primaries, out var whiteX, out var whiteY) || !ChromaticityMath.TryGetRgbToXyz(primaries, whiteX, whiteY, matrix))
            return false;

        matrix.Slice(3, 3).CopyTo(coefficients);
        return true;
    }
}
