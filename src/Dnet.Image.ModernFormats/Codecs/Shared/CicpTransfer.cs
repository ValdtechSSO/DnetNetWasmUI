// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class CicpTransfer
{
    public const byte Linear = 8;

    public const byte Srgb = 13;

    public const byte Pq = 16;

    public const byte Hlg = 18;

    // H.273 table 3: the alpha and beta of the functions of Rec. ITU-R BT.709, at the precision that makes the two
    // segments of the function meet
    private const double Bt709Alpha = 1.09929682680944;
    private const double Bt709Beta = 0.018053968510807;

    // SMPTE 240M
    private const double Smpte240Alpha = 1.1115;
    private const double Smpte240Beta = 0.0228;

    // SMPTE ST 2084: m1 = 2610 / 16384, m2 = 2523 / 4096 * 128, c1 = 3424 / 4096, c2 = 2413 / 4096 * 32,
    // c3 = 2392 / 4096 * 32
    private const double PqM1 = 2610.0 / 16384;
    private const double PqM2 = 2523.0 / 4096 * 128;
    private const double PqC1 = 3424.0 / 4096;
    private const double PqC2 = 2413.0 / 4096 * 32;
    private const double PqC3 = 2392.0 / 4096 * 32;

    // Rec. ITU-R BT.2100 table 5: a = 0.17883277, b = 1 - 4a, c = 0.5 - a ln(4a)
    private const double HlgA = 0.17883277;
    private const double HlgB = 1 - (4 * HlgA);
    private static readonly double HlgC = 0.5 - (HlgA * Math.Log(4 * HlgA));

    // The code points from 0 to 18, by the function they share
    private const int CurveCount = 19;
    private static readonly double[]?[] Decode8Tables = new double[]?[CurveCount];
    private static readonly double[]?[] Decode16Tables = new double[]?[CurveCount];

    public static bool IsSupported(byte code) => code is 1 or (>= 4 and <= 18);

    public static bool IsHdr(byte code) => code is Pq or Hlg;

    public static double Decode(byte code, double value)
    {
        var v = !(value > 0) ? 0 : value > 1 ? 1 : value;
        switch (GetCurve(code))
        {
            case 1:
                return v < 4.5 * Bt709Beta ? v / 4.5 : Math.Pow((v + (Bt709Alpha - 1)) / Bt709Alpha, 1 / 0.45);

            case 4:
                return Math.Pow(v, 2.2);

            case 5:
                return Math.Pow(v, 2.8);

            case 7:
                return v < 4 * Smpte240Beta ? v / 4 : Math.Pow((v + (Smpte240Alpha - 1)) / Smpte240Alpha, 1 / 0.45);

            case Linear:
                return v;

            case 9:
                return v is 0 ? 0 : Math.Pow(10, (v - 1) * 2);

            case 10:
                return v is 0 ? 0 : Math.Pow(10, (v - 1) * 2.5);

            case Srgb:
                return SrgbTransfer.Decode(v);

            case Pq:
            {
                var p = Math.Pow(v, 1 / PqM2);
                return Math.Pow(Math.Max(p - PqC1, 0) / (PqC2 - (PqC3 * p)), 1 / PqM1);
            }

            case 17:
                return Math.Pow(v, 2.6) * (52.37 / 48);

            case Hlg:
                return v <= 0.5 ? v * v / 3 : (Math.Exp((v - HlgC) / HlgA) + HlgB) / 12;

            default:
                throw new ArgumentOutOfRangeException(nameof(code), code, "The transfer characteristics are not supported.");
        }
    }

    public static double Encode(byte code, double value)
    {
        var l = !(value > 0) ? 0 : value;
        double v;
        switch (GetCurve(code))
        {
            case 1:
                v = l < Bt709Beta ? 4.5 * l : (Bt709Alpha * Math.Pow(l, 0.45)) - (Bt709Alpha - 1);
                break;

            case 4:
                v = Math.Pow(l, 1 / 2.2);
                break;

            case 5:
                v = Math.Pow(l, 1 / 2.8);
                break;

            case 7:
                v = l < Smpte240Beta ? 4 * l : (Smpte240Alpha * Math.Pow(l, 0.45)) - (Smpte240Alpha - 1);
                break;

            case Linear:
                v = l;
                break;

            case 9:
                v = l < 0.01 ? 0 : 1 + (Math.Log10(l) / 2);
                break;

            case 10:
                v = l < Math.Sqrt(10) / 1000 ? 0 : 1 + (Math.Log10(l) / 2.5);
                break;

            case Srgb:
                v = SrgbTransfer.Encode(l);
                break;

            case Pq:
            {
                var y = Math.Pow(l, PqM1);
                v = Math.Pow((PqC1 + (PqC2 * y)) / (1 + (PqC3 * y)), PqM2);
                break;
            }

            case 17:
                v = Math.Pow(48 * l / 52.37, 1 / 2.6);
                break;

            case Hlg:
                v = l <= 1.0 / 12 ? Math.Sqrt(3 * l) : (HlgA * Math.Log((12 * l) - HlgB)) + HlgC;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(code), code, "The transfer characteristics are not supported.");
        }

        return v > 1 ? 1 : v;
    }

    public static ReadOnlySpan<double> GetDecode8(byte code)
    {
        var curve = GetCurve(code);
        if (curve is Srgb)
            return SrgbTransfer.Decode8;

        if (!IsSupported(code))
            throw new ArgumentOutOfRangeException(nameof(code), code, "The transfer characteristics are not supported.");

        return GetOrCreateTable(Decode8Tables, curve, code, byte.MaxValue);
    }

    public static ReadOnlySpan<double> GetDecode16(byte code)
    {
        var curve = GetCurve(code);
        if (curve is Srgb)
            return SrgbTransfer.Decode16;

        if (!IsSupported(code))
            throw new ArgumentOutOfRangeException(nameof(code), code, "The transfer characteristics are not supported.");

        return GetOrCreateTable(Decode16Tables, curve, code, ushort.MaxValue);
    }

    // The functions of Rec. ITU-R BT.709, BT.601, IEC 61966-2-4, BT.1361 and BT.2020 are one function on [0, 1]
    private static int GetCurve(byte code) => code is 6 or 11 or 12 or 14 or 15 ? 1 : code;

    // Threads that need a table at the same time may each compute it: the first one that is published is the table of
    // every caller, so that a table is one instance for the life of the process
    private static double[] GetOrCreateTable(double[]?[] tables, int curve, byte code, int max)
    {
        var table = Volatile.Read(ref tables[curve]);
        if (table is null)
        {
            var created = CreateTable(code, max);
            table = Interlocked.CompareExchange(ref tables[curve], created, null) ?? created;
        }

        return table;
    }

    private static double[] CreateTable(byte code, int max)
    {
        var table = new double[max + 1];
        for (var i = 0; i <= max; i++)
        {
            table[i] = Decode(code, (double)i / max);
        }

        return table;
    }
}
