// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class StableMath
{
    // Below, a square may have lost its precision: the square root of the sum would show it
    private const double SmallestSum = 1e-280;

    public static double Length(double x, double y)
    {
        var sum = (x * x) + (y * y);
        return sum is >= SmallestSum and <= double.MaxValue ? Math.Sqrt(sum) : ScaledLength(x, y, 0);
    }

    public static double Length(double x, double y, double z)
    {
        var sum = (x * x) + (y * y) + (z * z);
        return sum is >= SmallestSum and <= double.MaxValue ? Math.Sqrt(sum) : ScaledLength(x, y, z);
    }

    public static double Lerp(double from, double to, double amount)
    {
        var difference = to - from;
        return double.IsFinite(difference) ? from + (amount * difference) : ((1 - amount) * from) + (amount * to);
    }

    public static double GetFraction(double value, double start, double end)
    {
        var range = end - start;
        return double.IsFinite(range) ? (value - start) / range : ((value / 2) - (start / 2)) / ((end / 2) - (start / 2));
    }

    public static double ToHalfTurns(double degrees) => degrees % 360 / 180;

    private static double ScaledLength(double x, double y, double z)
    {
        // The largest component is not a number when one of them is not
        var largest = Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), Math.Abs(z));
        if (largest == 0 || !double.IsFinite(largest))
            return largest;

        var exponent = Math.ILogB(largest);
        x = Math.ScaleB(x, -exponent);
        y = Math.ScaleB(y, -exponent);
        z = Math.ScaleB(z, -exponent);
        return Math.ScaleB(Math.Sqrt((x * x) + (y * y) + (z * z)), exponent);
    }
}
